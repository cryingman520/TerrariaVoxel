using System;
using System.Collections.Generic;
using System.Text.Json;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    public enum FurnaceKind { Furnace, BlastFurnace, Smoker, Campfire }

    public readonly record struct CookingRecipe(int ResultId, int ResultCount, int Ticks, float Experience = 0f);

    public sealed partial class RecipeBook
    {
        private readonly HashSet<string> _vanillaOutputs = new(StringComparer.Ordinal);
        private readonly HashSet<string> _loadedOutputs = new(StringComparer.Ordinal);
        private readonly Dictionary<(FurnaceKind kind, int item), CookingRecipe> _cooking = new();
        private readonly Dictionary<int, int> _fuels = new();
        public int VanillaOutputCount => _vanillaOutputs.Count;
        public int LoadedOutputCount => _loadedOutputs.Count;
        public int CookingCount { get; private set; }

        private static string ResultName(JsonElement result)
        {
            if (result.ValueKind == JsonValueKind.String) return Blocks.StripNs(result.GetString());
            if (result.ValueKind != JsonValueKind.Object) return null;
            return result.TryGetProperty("id", out var id) || result.TryGetProperty("item", out id)
                ? Blocks.StripNs(id.GetString()) : null;
        }

        private static bool TryResult(JsonElement output, out int id, out int count)
        {
            count = 1;
            if (!Items.TryGet(ResultName(output), out id)) return false;
            if (output.ValueKind == JsonValueKind.Object)
            {
                // Stack components such as potion contents need a richer stack format.
                if (output.TryGetProperty("components", out var components) &&
                    components.EnumerateObject().MoveNext()) return false;
                if (output.TryGetProperty("count", out var amount)) count = amount.GetInt32();
            }
            return count > 0 && count <= Items.Get(id).MaxStack;
        }

        private static bool TryCookingType(string type, out FurnaceKind kind)
        {
            kind = type switch { "blasting" => FurnaceKind.BlastFurnace, "smoking" => FurnaceKind.Smoker,
                "campfire_cooking" => FurnaceKind.Campfire, _ => FurnaceKind.Furnace };
            return type is "smelting" or "blasting" or "smoking" or "campfire_cooking";
        }

        private bool AddCooking(FurnaceKind kind, JsonElement root)
        {
            var ingredients = Ingredient(root.GetProperty("ingredient"));
            if (ingredients.Count == 0 || !TryResult(root.GetProperty("result"), out int id, out int count)) return false;
            int ticks = root.TryGetProperty("cookingtime", out var time) ? time.GetInt32()
                : kind == FurnaceKind.Furnace ? 200 : 100;
            if (ticks <= 0) return false;
            float xp = root.TryGetProperty("experience", out var experience) ? Math.Max(0f, experience.GetSingle()) : 0f;
            var recipe = new CookingRecipe(id, count, ticks, xp);
            foreach (int ingredient in ingredients) _cooking.TryAdd((kind, ingredient), recipe);
            CookingCount++;
            return true;
        }

        public CookingRecipe? Cooking(FurnaceKind kind, int item)
            => _cooking.TryGetValue((kind, item), out var recipe) ? recipe : null;

        public int FuelTicks(int item) => _fuels.GetValueOrDefault(item);

        private void LoadFuels()
        {
            void Add(int ticks, params string[] entries)
            {
                foreach (string entry in entries)
                {
                    if (entry[0] == '#')
                        foreach (int id in ResolveTag(entry.Substring(1))) _fuels[id] = ticks;
                    else if (Items.TryGet(entry, out int id)) _fuels[id] = ticks;
                }
            }
            // Java 26.2 FuelValues.vanillaBurnTimes, expressed in game ticks.
            Add(20000, "lava_bucket");
            Add(16000, "coal_block");
            Add(2400, "blaze_rod");
            Add(1600, "coal", "charcoal");
            Add(300, "#logs", "#bamboo_blocks", "#planks", "bamboo_mosaic", "#wooden_stairs",
                "bamboo_mosaic_stairs", "#wooden_trapdoors", "#wooden_pressure_plates", "#wooden_shelves",
                "#wooden_fences", "#fence_gates", "note_block", "bookshelf", "chiseled_bookshelf", "lectern",
                "jukebox", "chest", "trapped_chest", "crafting_table", "daylight_detector", "#banners", "bow",
                "fishing_rod", "ladder", "crossbow", "loom", "barrel", "cartography_table", "fletching_table",
                "smithing_table", "composter", "mangrove_roots");
            Add(150, "#wooden_slabs", "bamboo_mosaic_slab");
            Add(200, "#signs", "wooden_shovel", "wooden_sword", "wooden_spear", "wooden_hoe",
                "wooden_axe", "wooden_pickaxe", "#wooden_doors");
            Add(800, "#hanging_signs");
            Add(1200, "#boats");
            Add(100, "#wool", "#wooden_buttons", "stick", "#saplings", "bowl", "dead_bush",
                "short_dry_grass", "tall_dry_grass", "azalea", "flowering_azalea", "leaf_litter");
            Add(67, "#wool_carpets");
            Add(4001, "dried_kelp_block");
            Add(50, "bamboo", "scaffolding");
            foreach (int id in ResolveTag("non_flammable_wood")) _fuels.Remove(id);
        }
    }

    public sealed class FurnaceState
    {
        public readonly ItemStack[] Slots = new ItemStack[3];
        public readonly FurnaceKind Kind;
        public float StoredExperience;
        public int BurnRemaining, BurnTotal, CookProgress, CookTotal, CookingInput;

        public FurnaceState(FurnaceKind kind) => Kind = kind;

        public static bool TryKind(string name, out FurnaceKind kind)
        {
            kind = name switch { "smoker" => FurnaceKind.Smoker, "blast_furnace" => FurnaceKind.BlastFurnace,
                "campfire" or "soul_campfire" => FurnaceKind.Campfire, _ => FurnaceKind.Furnace };
            return name is "furnace" or "blast_furnace" or "smoker" or "campfire" or "soul_campfire";
        }

        public void Tick(RecipeBook recipes)
        {
            if (BurnRemaining > 0) BurnRemaining--;
            ref ItemStack input = ref Slots[0];
            ref ItemStack fuel = ref Slots[1];
            ref ItemStack output = ref Slots[2];
            if (CookingInput != input.Id)
            {
                CookingInput = input.Id;
                CookProgress = 0;
            }
            var recipe = input.IsEmpty ? null : recipes.Cooking(Kind, input.Id);
            CookTotal = recipe?.Ticks ?? 0;
            var result = recipe.GetValueOrDefault();
            bool canCook = recipe.HasValue && (output.IsEmpty || output.Id == result.ResultId) &&
                           output.Count + result.ResultCount <= (Items.Get(result.ResultId)?.MaxStack ?? 0);
            if (Kind != FurnaceKind.Campfire && canCook && BurnRemaining == 0 && !fuel.IsEmpty)
            {
                int ticks = recipes.FuelTicks(fuel.Id);
                if (ticks > 0)
                {
                    BurnRemaining = BurnTotal = Kind == FurnaceKind.Furnace ? ticks : ticks / 2;
                    if (--fuel.Count == 0)
                        fuel = fuel.Def?.Name == "lava_bucket" ? new ItemStack(Items.IdOf("bucket"), 1) : ItemStack.Empty;
                }
            }
            if (canCook && (BurnRemaining > 0 || Kind == FurnaceKind.Campfire))
            {
                if (++CookProgress < result.Ticks) return;
                if (input.Def?.Name == "wet_sponge" && fuel.Def?.Name == "bucket")
                    fuel = new ItemStack(Items.IdOf("water_bucket"), 1);
                if (--input.Count == 0) input = ItemStack.Empty;
                output = new ItemStack(result.ResultId, output.Count + result.ResultCount);
                if (Kind != FurnaceKind.Campfire) StoredExperience += result.Experience;
                CookProgress = 0;
            }
            else CookProgress = BurnRemaining > 0 ? 0 : Math.Max(0, CookProgress - 2);
        }
    }
}
