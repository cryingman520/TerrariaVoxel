using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed record VillagerOffer(string Name, int BuyId, int BuyCount, int SecondId, int SecondCount,
        int SellId, int SellCount, int MaxUses, int Experience, int Level);

    public sealed class VillagerTrades
    {
        private readonly Dictionary<string, List<VillagerOffer>> _offers = new();

        public VillagerTrades(string dataRoot)
        {
            string root = Path.Combine(dataRoot ?? "", "villager_trade");
            if (!Directory.Exists(root)) return;
            foreach (string directory in Directory.GetDirectories(root))
            {
                string profession = Path.GetFileName(directory);
                var list = new List<VillagerOffer>();
                foreach (string file in Directory.GetFiles(directory, "*.json", SearchOption.AllDirectories))
                {
                    try
                    {
                        string relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
                        if (!int.TryParse(relative.Split('/')[0], out int level)) continue;
                        using var document = JsonDocument.Parse(File.ReadAllText(file));
                        var recipe = document.RootElement;
                        if (recipe.TryGetProperty("given_item_modifiers", out _) ||
                            recipe.TryGetProperty("merchant_predicate", out _) ||
                            recipe.TryGetProperty("double_trade_price_enchantments", out _)) continue;
                        if (!Read(recipe.GetProperty("wants"), out int buy, out int buyCount) ||
                            !Read(recipe.GetProperty("gives"), out int sell, out int sellCount)) continue;
                        int second = 0, secondCount = 0;
                        if (recipe.TryGetProperty("additional_wants", out var secondary) && !Read(secondary, out second, out secondCount)) continue;
                        int max = recipe.TryGetProperty("max_uses", out var maxUses) ? (int)maxUses.GetDouble() : 12;
                        int xp = recipe.TryGetProperty("xp", out var experience) ? (int)experience.GetDouble() : 1;
                        list.Add(new VillagerOffer(relative, buy, buyCount, second, secondCount, sell, sellCount, max, xp, level));
                    }
                    catch (Exception error) when (error is IOException or JsonException or InvalidOperationException or KeyNotFoundException) { }
                }
                list.Sort((a, b) => StringComparer.Ordinal.Compare(a.Name, b.Name));
                _offers[profession] = list;
            }
        }

        private static bool Read(JsonElement stack, out int id, out int count)
        {
            id = 0; count = 1;
            if (stack.ValueKind != JsonValueKind.Object || !stack.TryGetProperty("id", out var name) ||
                !Items.TryGet(name.GetString(), out id)) return false;
            if (stack.TryGetProperty("components", out var components) && components.EnumerateObject().MoveNext()) return false;
            if (stack.TryGetProperty("count", out var amount))
            {
                if (amount.ValueKind != JsonValueKind.Number) return false;
                count = (int)amount.GetDouble();
            }
            return count > 0 && count <= Items.Get(id).MaxStack;
        }

        public List<VillagerOffer> For(Mob villager)
        {
            int level = villager.VillagerXp >= 250 ? 5 : villager.VillagerXp >= 150 ? 4 :
                villager.VillagerXp >= 70 ? 3 : villager.VillagerXp >= 10 ? 2 : 1;
            if (!_offers.TryGetValue(villager.Profession, out var offers)) return new List<VillagerOffer>();
            // Two deterministic offers per unlocked level keep the same villager's choices across saves.
            var result = new List<VillagerOffer>();
            for (int l = 1; l <= level; l++)
            {
                var group = offers.FindAll(offer => offer.Level == l);
                if (group.Count == 0) continue;
                var home = villager.Home ?? new Point3((int)villager.Pos.X, 0, (int)villager.Pos.Z);
                int seed = unchecked(home.X * 73428767 ^ home.Z * 91227153);
                int start = (int)((uint)(seed * 31 + l * 17) % (uint)group.Count);
                for (int i = 0; i < Math.Min(2, group.Count); i++) result.Add(group[(start + i) % group.Count]);
            }
            return result;
        }
    }
}
