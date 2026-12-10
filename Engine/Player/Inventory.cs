using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    /// <summary>Java player inventory layout: 0-8 hotbar, 9-35 main storage.</summary>
    public sealed class Inventory
    {
        public const int Size = 36;
        public readonly ItemStack[] Slots = new ItemStack[Size];
        public int Selected;
        public ItemStack Cursor;                 // stack held by the pointer in inventory screens
        public readonly ItemStack[] Craft = new ItemStack[9]; // 2x2 uses indices 0,1,3,4
        public readonly ItemStack[] EnderChest = new ItemStack[27];
        public readonly ItemStack[] Armor = new ItemStack[4]; // head, chest, legs, feet

        public ItemStack Held => Slots[Selected];

        /// <summary>Adds as much as possible (hotbar first, then storage). Returns the remainder.</summary>
        public int Add(int id, int count, int damage = 0) => Add(new ItemStack(id,count,damage));

        public int Add(ItemStack stack)
        {
            int count=stack.Count;
            ItemDef def = stack.Def;
            if (def == null || count <= 0) return count;
            for (int pass = 0; pass < 2 && count > 0; pass++)
            {
                for (int i = 0; i < Size && count > 0; i++)
                {
                    ref ItemStack s = ref Slots[i];
                    if (pass == 0)
                    {
                        if (s.IsEmpty || !s.SameVariant(stack) || s.Count >= def.MaxStack) continue;
                        int move = Math.Min(count, def.MaxStack - s.Count);
                        s.Count += move;
                        count -= move;
                    }
                    else if (s.IsEmpty)
                    {
                        int move = Math.Min(count, def.MaxStack);
                        s = stack.WithCount(move);
                        count -= move;
                    }
                }
            }
            return count;
        }

        public int SpaceFor(int id, int damage = 0) => SpaceFor(new ItemStack(id,1,damage));

        public int SpaceFor(ItemStack stack)
        {
            int max = stack.Def?.MaxStack ?? 0, available = 0;
            foreach (var s in Slots)
                available += s.IsEmpty ? max : s.SameVariant(stack) ? Math.Max(0, max - s.Count) : 0;
            return available;
        }

        public static bool Same(ItemStack a, ItemStack b) => !a.IsEmpty && !b.IsEmpty && a.SameVariant(b);

        public static void MoveTo(ref ItemStack source, ref ItemStack target, int count)
        {
            if (source.IsEmpty || count <= 0) return;
            if (!target.IsEmpty && !Same(source, target))
            {
                if (count >= source.Count) (source, target) = (target, source);
                return;
            }
            int take = Math.Min(Math.Max(0, (source.Def?.MaxStack ?? 1) - target.Count), Math.Min(count, source.Count));
            if (take == 0) return;
            target = source.WithCount(target.Count + take);
            source.Count -= take;
            if (source.Count == 0) source = ItemStack.Empty;
        }

        public void ConsumeHeld(int n = 1)
        {
            ref ItemStack s = ref Slots[Selected];
            s.Count -= n;
            if (s.Count <= 0) s = ItemStack.Empty;
        }

        /// <summary>Damages the held tool; breaks it when durability runs out (Java behaviour).</summary>
        public bool DamageHeld(int amount = 1)
        {
            ref ItemStack s = ref Slots[Selected];
            ItemDef d = s.Def;
            if (d == null || d.Durability <= 0) return false;
            int unbreaking=s.Level(Enchantment.Unbreaking);
            for(int i=0;i<amount;i++)
                if(unbreaking==0 || Random.Shared.Next(unbreaking+1)==0) s.Damage++;
            if (s.Damage >= d.Durability)
            {
                s = ItemStack.Empty;
                return true;
            }
            return false;
        }

        /// <summary>Java mouse click semantics for the cursor stack.</summary>
        public static void Click(ref ItemStack slot, ref ItemStack cursor, bool half = false)
        {
            if (cursor.IsEmpty)
            {
                if (slot.IsEmpty) return;
                if (half && slot.Count > 1)
                {
                    int take = (slot.Count + 1) / 2;
                    cursor = slot.WithCount(take);
                    slot.Count -= take;
                }
                else
                {
                    cursor = slot;
                    slot = ItemStack.Empty;
                }
                return;
            }

            if (slot.IsEmpty)
            {
                if (half)
                {
                    slot = cursor.WithCount(1);
                    cursor.Count--;
                    if (cursor.Count <= 0) cursor = ItemStack.Empty;
                }
                else
                {
                    slot = cursor;
                    cursor = ItemStack.Empty;
                }
                return;
            }

            if (Same(slot, cursor))
            {
                int room = slot.Def.MaxStack - slot.Count;
                int move = Math.Min(room, half ? 1 : cursor.Count);
                slot.Count += move;
                cursor.Count -= move;
                if (cursor.Count <= 0) cursor = ItemStack.Empty;
                return;
            }

            if (!half) (slot, cursor) = (cursor, slot);
        }

        public int[] Serialize() => SerializeStacks(Slots);

        public static int[] SerializeStacks(ItemStack[] stacks)
        {
            var data = new int[1 + stacks.Length * 6];
            data[0] = -701;
            for (int i=0;i<stacks.Length;i++)
            {
                int at=1+i*6;
                ItemStack stack=stacks[i];
                data[at]=stack.Id; data[at+1]=stack.Count; data[at+2]=stack.Damage;
                data[at+3]=(int)(uint)stack.Effects; data[at+4]=(int)(stack.Effects>>32); data[at+5]=stack.Payload;
            }
            return data;
        }

        public void Deserialize(int[] data) => DeserializeStacks(data, Slots);

        public static void DeserializeStacks(int[] data, ItemStack[] stacks)
        {
            if (data==null||data.Length==0) return;
            bool versioned=data[0]==-701;
            int stride=versioned?6:3, start=versioned?1:0;
            for(int i=0,at=start;i<stacks.Length&&at+stride<=data.Length;i++,at+=stride)
            {
                ulong effects=versioned?(uint)data[at+3]|((ulong)(uint)data[at+4]<<32):0UL;
                int payload=versioned?data[at+5]:0;
                var stack=new ItemStack(data[at],data[at+1],Math.Max(0,data[at+2]),effects,payload);
                stacks[i]=stack.Def!=null&&stack.Count>0?stack:ItemStack.Empty;
            }
        }
    }

    public enum RecipeCategory { Misc, Building, Redstone, Equipment }

    public sealed class Recipe
    {
        public int Width, Height;          // shaped pattern size; 0 for shapeless
        public HashSet<int>[] Pattern;     // Width*Height, null = empty cell
        public List<HashSet<int>> Shapeless;
        public int ResultId, ResultCount;
        public bool Transmute;
        public string Name;
        public RecipeCategory Category;

        public bool Fits(int size) => Shapeless != null ? Shapeless.Count <= size * size : Width <= size && Height <= size;
    }

    public sealed record StonecuttingRecipe(string Name, int ResultId, int ResultCount);

    /// <summary>Loads Java Edition crafting and stonecutting recipes and item tags from data files.</summary>
    public sealed partial class RecipeBook
    {
        public readonly List<Recipe> Recipes = new List<Recipe>();
        private readonly Dictionary<int, List<StonecuttingRecipe>> _stonecutting = new();
        public int StonecuttingCount { get; private set; }
        private readonly Dictionary<string, List<string>> _tags = new Dictionary<string, List<string>>();
        public int Skipped;

        public static RecipeBook Load(string dataRoot)
        {
            var book = new RecipeBook();
            string tagDir = Path.Combine(dataRoot, "tags", "item");          // 1.21+
            if (!Directory.Exists(tagDir)) tagDir = Path.Combine(dataRoot, "tags", "items");
            if (Directory.Exists(tagDir))
                foreach (string f in Directory.GetFiles(tagDir, "*.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(f));
                        string name = Path.GetRelativePath(tagDir, f).Replace('\\', '/');
                        name = name.Substring(0, name.Length - 5);
                        var list = new List<string>();
                        foreach (var v in doc.RootElement.GetProperty("values").EnumerateArray())
                            list.Add(v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetProperty("id").GetString());
                        book._tags[name] = list;
                    }
                    catch { /* ignore malformed tag */ }
                }

            string recipeDir = Path.Combine(dataRoot, "recipe");             // 1.21+
            if (!Directory.Exists(recipeDir)) recipeDir = Path.Combine(dataRoot, "recipes");
            if (Directory.Exists(recipeDir))
                foreach (string f in Directory.GetFiles(recipeDir, "*.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(f));
                        var root = doc.RootElement;
                        string name = Path.GetRelativePath(recipeDir, f).Replace('\\', '/');
                        name = name.Substring(0, name.Length - 5);
                        string type = Blocks.StripNs(root.GetProperty("type").GetString());
                        root.TryGetProperty("result", out var output);
                        if (ResultName(output) is string resultName) book._vanillaOutputs.Add(resultName);
                        bool loaded;
                        if (type == "stonecutting") loaded = book.AddStonecutting(root, name);
                        else if (type == "smithing_transform") loaded = book.AddSmithing(root);
                        else if (TryCookingType(type, out var kind)) loaded = book.AddCooking(kind, root);
                        else
                        {
                            var recipe = book.Parse(root, name, type);
                            loaded = recipe != null;
                            if (loaded) book.Recipes.Add(recipe);
                        }
                        if (loaded) book._loadedOutputs.Add(ResultName(output));
                        else book.Skipped++;
                    }
                    catch { book.Skipped++; }
                }

            book.AddFallbacks();
            book.LoadFuels();
            foreach (var list in book._stonecutting.Values)
                list.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
            return book;
        }

        public IReadOnlyList<StonecuttingRecipe> StonecutsFor(int item)
            => _stonecutting.TryGetValue(item, out var recipes) ? recipes : Array.Empty<StonecuttingRecipe>();

        private bool AddStonecutting(JsonElement root, string name)
        {
            var options = Ingredient(root.GetProperty("ingredient"));
            if (options.Count == 0 || !TryResult(root.GetProperty("result"), out int result, out int count)) return false;
            var recipe = new StonecuttingRecipe(name, result, count);
            foreach (int item in options)
            {
                if (!_stonecutting.TryGetValue(item, out var recipes))
                    _stonecutting[item] = recipes = new List<StonecuttingRecipe>();
                recipes.Add(recipe);
            }
            StonecuttingCount++;
            return true;
        }

        private HashSet<int> ResolveTag(string tag)
        {
            var set = new HashSet<int>();
            var visited = new HashSet<string>();
            void Add(string name)
            {
                name = Blocks.StripNs(name);
                if (!visited.Add(name) || !_tags.TryGetValue(name, out var values)) return;
                foreach (string v in values)
                {
                    if (string.IsNullOrEmpty(v)) continue;
                    if (v[0] == '#') Add(v.Substring(1));
                    else if (Items.TryGet(v, out int id)) set.Add(id);
                }
            }
            Add(tag);
            return set;
        }

        private HashSet<int> Ingredient(JsonElement e)
        {
            var set = new HashSet<int>();
            if (e.ValueKind == JsonValueKind.String)
            {
                // 1.21.2+: "minecraft:stick" or "#minecraft:planks"
                string v = e.GetString();
                if (v.StartsWith("#")) set.UnionWith(ResolveTag(v.Substring(1)));
                else if (Items.TryGet(v, out int sid)) set.Add(sid);
                return set;
            }
            if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var x in e.EnumerateArray()) set.UnionWith(Ingredient(x));
                return set;
            }
            if (e.ValueKind == JsonValueKind.Object)
            {
                if (e.TryGetProperty("item", out var item) && Items.TryGet(item.GetString(), out int id)) set.Add(id);
                if (e.TryGetProperty("tag", out var tag)) set.UnionWith(ResolveTag(tag.GetString()));
            }
            return set;
        }

        private Recipe Parse(JsonElement root, string name, string type)
        {
            if (type != "crafting_shaped" && type != "crafting_shapeless" && type != "crafting_transmute") return null;
            if (!TryResult(root.GetProperty("result"), out int resultId, out int count)) return null;
            var recipe = new Recipe { ResultId = resultId, ResultCount = count, Name = name };
            if (type == "crafting_transmute")
            {
                var source = Ingredient(root.GetProperty("input"));
                var material = Ingredient(root.GetProperty("material"));
                source.Remove(resultId);
                if (source.Count == 0 || material.Count == 0) return null;
                recipe.Transmute = true;
                recipe.Shapeless = new List<HashSet<int>> { source, material };
                return recipe;
            }
            if (root.TryGetProperty("category", out var category))
                Enum.TryParse(category.GetString(), ignoreCase: true, out recipe.Category);

            if (type == "crafting_shaped")
            {
                var keys = new Dictionary<char, HashSet<int>>();
                foreach (var p in root.GetProperty("key").EnumerateObject())
                {
                    var set = Ingredient(p.Value);
                    if (set.Count == 0) return null;
                    keys[p.Name[0]] = set;
                }
                var rows = new List<string>();
                foreach (var row in root.GetProperty("pattern").EnumerateArray()) rows.Add(row.GetString());
                recipe.Height = rows.Count;
                recipe.Width = 0;
                foreach (var row in rows) recipe.Width = Math.Max(recipe.Width, row.Length);
                recipe.Pattern = new HashSet<int>[recipe.Width * recipe.Height];
                for (int y = 0; y < rows.Count; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    char ch = rows[y][x];
                    if (ch == ' ') continue;
                    if (!keys.TryGetValue(ch, out var set)) return null;
                    recipe.Pattern[y * recipe.Width + x] = set;
                }
            }
            else
            {
                recipe.Shapeless = new List<HashSet<int>>();
                foreach (var ing in root.GetProperty("ingredients").EnumerateArray())
                {
                    var set = Ingredient(ing);
                    if (set.Count == 0) return null;
                    recipe.Shapeless.Add(set);
                }
            }
            return recipe;
        }

        /// <summary>Basic recipes so crafting works even if the data pack is missing.</summary>
        private void AddFallbacks()
        {
            var loaded = new HashSet<string>(Recipes.ConvertAll(r => r.Name), StringComparer.Ordinal);
            int stick = Items.IdOf("stick"), table = Items.IdOf("crafting_table");
            var anyPlanks = new HashSet<int>();
            foreach (ItemDef item in Items.All)
            {
                if (!item.Name.EndsWith("_planks", StringComparison.Ordinal)) continue;
                anyPlanks.Add(item.Id);
                if (loaded.Contains(item.Name)) continue;
                string wood = item.Name.Substring(0, item.Name.Length - "_planks".Length);
                string[] suffixes = wood is "crimson" or "warped" ? new[] { "_stem", "_hyphae" }
                    : wood == "bamboo" ? new[] { "_block" } : new[] { "_log", "_wood" };
                var logs = new HashSet<int>();
                foreach (string suffix in suffixes)
                foreach (string prefix in new[] { "", "stripped_" })
                    if (Items.TryGet(prefix + wood + suffix, out int id)) logs.Add(id);
                if (logs.Count > 0) Recipes.Add(new Recipe { Shapeless = new List<HashSet<int>> { logs },
                    ResultId = item.Id, ResultCount = wood == "bamboo" ? 2 : 4, Name = item.Name,
                    Category = RecipeCategory.Building });
            }
            if (!loaded.Contains("stick")) Recipes.Add(new Recipe { Width = 1, Height = 2, Pattern = new[] { anyPlanks, anyPlanks }, ResultId = stick, ResultCount = 4, Name = "stick" });
            if (!loaded.Contains("crafting_table")) Recipes.Add(new Recipe { Width = 2, Height = 2, Pattern = new[] { anyPlanks, anyPlanks, anyPlanks, anyPlanks }, ResultId = table, ResultCount = 1, Name = "crafting_table" });
        }

        /// <summary>Matches a w x h grid (row-major) against all recipes; mirrored shaped recipes are accepted like Java.</summary>
        public Recipe Match(ItemStack[] grid, int w, int h)
        {
            int minX = w, minY = h, maxX = -1, maxY = -1, filled = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!grid[y * w + x].IsEmpty)
                {
                    filled++;
                    minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                    minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                }
            if (filled == 0) return null;
            int bw = maxX - minX + 1, bh = maxY - minY + 1;

            foreach (var r in Recipes)
            {
                if (r.Shapeless != null)
                {
                    if (r.Shapeless.Count != filled) continue;
                    var owners = new int[r.Shapeless.Count];
                    Array.Fill(owners, -1);
                    bool ok = true;
                    for (int i = 0; i < w * h && ok; i++)
                    {
                        if (grid[i].IsEmpty) continue;
                        int visited = 0;
                        ok = MatchIngredient(i, ref visited);
                    }
                    if (ok) return r;
                    continue;

                    bool MatchIngredient(int slot, ref int visited)
                    {
                        for (int k = 0; k < owners.Length; k++)
                        {
                            int bit = 1 << k;
                            if ((visited & bit) != 0 || !r.Shapeless[k].Contains(grid[slot].Id)) continue;
                            visited |= bit;
                            if (owners[k] >= 0 && !MatchIngredient(owners[k], ref visited)) continue;
                            owners[k] = slot;
                            return true;
                        }
                        return false;
                    }
                }
                if (r.Width != bw || r.Height != bh) continue;
                for (int mirror = 0; mirror < 2; mirror++)
                {
                    bool ok = true;
                    for (int y = 0; y < bh && ok; y++)
                    for (int x = 0; x < bw && ok; x++)
                    {
                        int px = mirror == 0 ? x : bw - 1 - x;
                        var want = r.Pattern[y * r.Width + px];
                        var have = grid[(minY + y) * w + minX + x];
                        ok = want == null ? have.IsEmpty : !have.IsEmpty && want.Contains(have.Id);
                    }
                    if (ok) return r;
                }
            }
            return null;
        }
    }
}
