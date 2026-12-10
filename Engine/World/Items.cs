using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed class ItemDef
    {
        public int Id;
        public string Name;            // java id, e.g. "wooden_pickaxe"
        public string DisplayName;
        public ushort PlacesBlock;     // 0 = not placeable
        public string Texture;         // item texture name (textures/item/<Texture>.png); null for block items
        public int MaxStack = 64;
        public ToolType Tool;
        public int Tier;               // 1 wood, 2 stone, 3 iron, 4 diamond, (gold = 1 tier but fast)
        public float Speed = 1f;       // Java tool mining speed
        public int Durability;
        public float AttackDamage = 1f;
        public float AttackSpeed = 4f; // Java attack speed (hand = 4)
        public int Nutrition, ConsumeTicks;
        public float SaturationModifier;
        public bool AlwaysEdible;
        public string ConsumeRemainder;
        public bool IsBlock => PlacesBlock != 0;
    }

    public struct ItemStack
    {
        public int Id;
        public int Count;
        public int Damage;
        public ulong Effects;
        public int Payload;

        public ItemStack(int id, int count, int damage = 0, ulong effects = 0, int payload = 0)
        { Id=id; Count=count; Damage=damage; Effects=effects; Payload=payload; }

        public readonly int Level(Enchantment effect) => (int)(Effects >> ((int)effect * 3) & 7UL);
        public void SetLevel(Enchantment effect,int level)
        {
            int shift=(int)effect*3;
            Effects=(Effects&~(7UL<<shift))|((ulong)Math.Clamp(level,0,Enchantments.Limit(effect))<<shift);
        }
        public readonly ItemStack WithCount(int count) => count <= 0 ? Empty : new ItemStack(Id,count,Damage,Effects,Payload);
        public readonly bool SameVariant(ItemStack other) => Id==other.Id && Damage==other.Damage && Effects==other.Effects && Payload==other.Payload;
        public bool IsEmpty => Id == 0 || Count <= 0;
        public static readonly ItemStack Empty = default;
        public ItemDef Def => Items.Get(Id);
        public override string ToString() => IsEmpty ? "empty" : $"{Count}x {Def?.Name}";
    }

    public static class Items
    {
        private static readonly Dictionary<int, ItemDef> ById = new Dictionary<int, ItemDef>();
        private static readonly Dictionary<string, int> ByName = new Dictionary<string, int>();
        private static int _next = 1000;

        static Items()
        {
            foreach (BlockDef b in Blocks.All)
            {
                if (b == null || b.Id == B.Air || !Java26Registries.HasBlockItem(b.Name) || b.Id == B.SnowyGrass) continue;
                Register(new ItemDef { Id = b.Id, Name = b.Name, DisplayName = b.DisplayName, PlacesBlock = b.Id,
                    Texture = b.Layer == RenderLayer.Cross ? b.TexSide : null,
                    MaxStack = b.ShulkerBox ? 1 : Java26Registries.IsAdditionalBlockItem(b.Name) ? JavaStackSize(b.Name) : 64 });
            }

            Simple("stick", "Stick"); Simple("coal", "Coal"); Simple("charcoal", "Charcoal");
            Simple("raw_iron", "Raw Iron"); Simple("raw_gold", "Raw Gold"); Simple("raw_copper", "Raw Copper");
            Simple("iron_ingot", "Iron Ingot"); Simple("gold_ingot", "Gold Ingot"); Simple("copper_ingot", "Copper Ingot");
            Simple("diamond", "Diamond"); Simple("redstone", "Redstone Dust"); Simple("lapis_lazuli", "Lapis Lazuli");
            Simple("flint", "Flint"); Simple("clay_ball", "Clay Ball"); Simple("snowball", "Snowball", 16); Simple("brick", "Brick");

            // Java tool tiers: wood(speed 2, 59), stone(4, 131), iron(6, 250), gold(12, 32), diamond(8, 1561)
            Tools("wooden", "Wooden", 1, 2f, 59);
            Tools("stone", "Stone", 2, 4f, 131);
            Tools("iron", "Iron", 3, 6f, 250);
            Tools("golden", "Golden", 1, 12f, 32);
            Tools("diamond", "Diamond", 4, 8f, 1561);

            // Mob drops (appended so older saves keep their item ids).
            Simple("porkchop", "Raw Porkchop"); Simple("beef", "Raw Beef"); Simple("mutton", "Raw Mutton");
            Simple("chicken", "Raw Chicken"); Simple("rotten_flesh", "Rotten Flesh");
            Simple("leather", "Leather"); Simple("feather", "Feather"); Simple("bone", "Bone");
            Simple("arrow", "Arrow"); Simple("gunpowder", "Gunpowder"); Simple("string", "String");
            Simple("bow", "Bow", 1);

            // Register every non-block item key from Java Edition 26.2 after legacy IDs.
            foreach (string name in Java26Registries.ItemNames)
            {
                if (ByName.ContainsKey(name)) continue;
                Simple(name, Java26Registries.DisplayName(name), JavaStackSize(name));
            }
            foreach (string name in Java26Registries.AdditionalItemNames)
                if (!ByName.ContainsKey(name)) Simple(name, Java26Registries.DisplayName(name), JavaStackSize(name));
            if(Blocks.TryGet("redstone_wire",out ushort wire)&&TryGet("redstone",out int redstone))
                ById[redstone].PlacesBlock=wire;
            foreach(string command in new[]{"command_block","repeating_command_block","chain_command_block"})
                if(Blocks.TryGet(command,out ushort block)&&!ByName.ContainsKey(command))
                    Register(new ItemDef { Id=block,Name=command,DisplayName=Java26Registries.DisplayName(command),PlacesBlock=block });
            foreach (string suffix in new[] { "sword", "axe", "pickaxe", "hoe", "shovel" })
                if (TryGet("netherite_" + suffix, out int id) && TryGet("diamond_" + suffix, out int diamond))
                {
                    var target = ById[id];
                    var original = ById[diamond];
                    target.Tool = original.Tool;
                    target.Tier = 5;
                    target.Speed = 9f;
                    target.Durability = 2031;
                    target.AttackSpeed = original.AttackSpeed;
                    target.AttackDamage = original.AttackDamage + 1f;
                }
            SetDurability("bow",384); SetDurability("crossbow",465); SetDurability("trident",250,9f);
            foreach(string suffix in new[]{"sword","axe","pickaxe","shovel","hoe"})
                if(TryGet("copper_"+suffix,out int copper)&&TryGet("stone_"+suffix,out int stone))
                {
                    var tool=ById[copper]; var sample=ById[stone];
                    tool.Tool=sample.Tool; tool.Tier=2; tool.Speed=5f; tool.Durability=190;
                    tool.AttackSpeed=sample.AttackSpeed; tool.AttackDamage=sample.AttackDamage;
                }
            SetDurability("elytra",432); SetDurability("brush",64); SetDurability("fishing_rod",64);
            foreach(var (material, mul) in new[]{("leather",5),("golden",7),("chainmail",15),("iron",15),("diamond",33),("netherite",37),("copper",8)})
            {
                SetDurability(material+"_helmet",11*mul);
                SetDurability(material+"_chestplate",16*mul);
                SetDurability(material+"_leggings",15*mul);
                SetDurability(material+"_boots",13*mul);
            }
            global::TerrariaVoxel_Dev.Engine.Player.FoodProperties.Apply(ById.Values);
        }

        private static void SetDurability(string name,int durability,float attack=1f)
        {
            if(!TryGet(name,out int id)) return;
            ById[id].Durability=durability;
            ById[id].AttackDamage=attack;
        }

        private static int JavaStackSize(string name)
        {
            if (name == "snowball" || name == "egg" || name == "ender_pearl" || name == "honey_bottle"
                || name == "bucket" || name.EndsWith("_sign", StringComparison.Ordinal)
                || name.EndsWith("_banner", StringComparison.Ordinal)) return 16;
            if (name == "bow" || name == "crossbow" || name == "trident" || name == "shield" || name == "elytra"
                || name == "fishing_rod" || name == "flint_and_steel" || name == "shears" || name == "brush" || name == "mace" || name == "enchanted_book" || Potions.IsBottle(name)
                || name.EndsWith("_sword", StringComparison.Ordinal) || name.EndsWith("_pickaxe", StringComparison.Ordinal)
                || name.EndsWith("_axe", StringComparison.Ordinal) || name.EndsWith("_shovel", StringComparison.Ordinal)
                || name.EndsWith("_hoe", StringComparison.Ordinal) || name.EndsWith("_helmet", StringComparison.Ordinal)
                || name.EndsWith("_chestplate", StringComparison.Ordinal) || name.EndsWith("_leggings", StringComparison.Ordinal)
                || name.EndsWith("_boots", StringComparison.Ordinal) || name.EndsWith("_boat", StringComparison.Ordinal)
                || name.EndsWith("_chest_boat", StringComparison.Ordinal) || name.EndsWith("_minecart", StringComparison.Ordinal)
                || name.StartsWith("music_disc_", StringComparison.Ordinal) || name.EndsWith("_bucket", StringComparison.Ordinal)) return 1;
            return 64;
        }

        private static void Register(ItemDef d)
        {
            ById[d.Id] = d;
            ByName[d.Name] = d.Id;
        }

        private static void Simple(string name, string display, int maxStack = 64)
            => Register(new ItemDef { Id = _next++, Name = name, DisplayName = display, Texture = name, MaxStack = maxStack });

        private static void Tools(string prefix, string display, int tier, float speed, int durability)
        {
            // Java Tier attack bonus: wood 0, stone 1, iron 2, gold 0, diamond 3.
            float bonus = prefix switch { "stone" => 1f, "iron" => 2f, "diamond" => 3f, _ => 0f };
            float axeDmg = prefix switch
            {
                "stone" => 5f,
                "iron" => 6f,
                "diamond" => 7f,
                "netherite" => 8f,
                _ => 4f
            };
            float axeSpd = prefix switch { "wooden" => 0.8f, "stone" => 0.8f, "iron" => 0.9f, _ => 1f };
            (string, string, ToolType, float, float)[] kinds =
            {
                ("pickaxe", "Pickaxe", ToolType.Pickaxe, 2f + bonus, 1.2f), ("axe", "Axe", ToolType.Axe, axeDmg, axeSpd),
                ("shovel", "Shovel", ToolType.Shovel, 2.5f + bonus, 1f), ("sword", "Sword", ToolType.Sword, 4f + bonus, 1.6f), ("hoe", "Hoe", ToolType.Hoe, 1f, 1f)
            };
            foreach (var (k, kd, type, dmg, spd) in kinds)
                Register(new ItemDef { Id = _next++, Name = prefix + "_" + k, DisplayName = display + " " + kd, Texture = prefix + "_" + k,
                    MaxStack = 1, Tool = type, Tier = tier, Speed = speed, Durability = durability, AttackDamage = dmg, AttackSpeed = spd });
        }

        public static ItemDef Get(int id) => ById.TryGetValue(id, out var d) ? d : null;
        public static IEnumerable<ItemDef> All => ById.Values;

        public static bool TryGet(string name, out int id)
        {
            if (name == null) { id = 0; return false; }
            return ByName.TryGetValue(Blocks.StripNs(name), out id);
        }

        public static int IdOf(string name) => TryGet(name, out int id) ? id : 0;

        /// <summary>Java 26.2 block damage per game tick, using the supported tool and player state.</summary>
        public static float DestroyProgressPerTick(BlockDef block, ItemDef tool, bool onGround, bool inWater)
        {
            if (block.Hardness < 0f) return 0f;
            if (block.Hardness == 0f) return 1f;

            float speed = 1f;
            bool correctTool = tool != null && tool.Tool != ToolType.None && tool.Tool == block.Tool;
            if (correctTool) speed = tool.Speed;
            if(tool?.Name=="shears" && (block.IsFoliageTinted||block.Name.EndsWith("_leaves",StringComparison.Ordinal)||block.Name=="cobweb"))
                speed=15f;
            if(tool?.Tool==ToolType.Sword && block.Name=="cobweb") speed=15f;
            if (tool != null && tool.Tool == ToolType.Sword && (block.Id == B.OakLeaves || block.Id == B.BirchLeaves || block.Id == B.SpruceLeaves))
                speed = 1.5f;
            if (inWater) speed /= 5f;
            if (!onGround) speed /= 5f;

            return speed / block.Hardness / (CanHarvest(block, tool) ? 30f : 100f);
        }

        public static float BreakSeconds(BlockDef block, ItemDef tool, bool onGround, bool inWater)
        {
            float perTick = DestroyProgressPerTick(block, tool, onGround, inWater);
            if (perTick <= 0f) return float.PositiveInfinity;
            if (perTick >= 1f) return 0f; // instant break
            int ticks = (int)Math.Ceiling(1f / perTick);
            return ticks / 20f;
        }

        public static bool CanHarvest(BlockDef block, ItemDef tool)
        {
            if (!block.RequiresTool) return true;
            if(block.Name=="cobweb" && (tool?.Tool==ToolType.Sword||tool?.Name=="shears")) return true;
            if (tool == null || tool.Tool != block.Tool) return false;
            // tier: wood=1,gold=1 can mine "needs nothing"(stone, coal), stone=2 needs_stone (iron, lapis, copper), iron=3 needs_iron (gold, diamond, redstone)
            int needed = block.HarvestTier;
            return tool.Tier >= needed;
        }
    }
}
