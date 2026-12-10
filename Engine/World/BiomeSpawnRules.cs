using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    internal readonly record struct SpawnRule(MobKind Kind, int Weight, int Min, int Max);

    internal sealed class BiomeSpawnRules
    {
        private readonly Dictionary<Biome, (SpawnRule[] monsters, SpawnRule[] creatures)> _spawns = new();
        private readonly Dictionary<MobKind, HashSet<int>> _food = new();

        public BiomeSpawnRules(string dataRoot)
        {
            if (string.IsNullOrEmpty(dataRoot)) return;
            foreach (Biome biome in Enum.GetValues<Biome>())
            {
                string file = Path.Combine(dataRoot, "worldgen", "biome", BiomeInfo.ResourceName(biome) + ".json");
                try
                {
                    using var contents = JsonDocument.Parse(File.ReadAllText(file));
                    var spawn = contents.RootElement.GetProperty("spawners");
                    _spawns[biome] = (Read("monster"), Read("creature"));

                    SpawnRule[] Read(string category)
                    {
                        var entries = new List<SpawnRule>();
                        if (!spawn.TryGetProperty(category, out var group) || group.ValueKind != JsonValueKind.Array) return entries.ToArray();
                        foreach (var e in group.EnumerateArray())
                        {
                            var name = Blocks.StripNs(e.GetProperty("type").GetString());
                            if (!Enum.TryParse<MobKind>(name, true, out var kind) || !Enum.IsDefined(kind)) continue;
                            int weight = e.GetProperty("weight").GetInt32();
                            if (weight <= 0) continue;
                            int min = Math.Clamp(e.GetProperty("minCount").GetInt32(), 1, 16);
                            int max = Math.Clamp(e.GetProperty("maxCount").GetInt32(), min, 16);
                            entries.Add(new SpawnRule(kind, weight, min, max));
                        }
                        return entries.ToArray();
                    }
                }
                catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
            }
            foreach (MobKind kind in new[] { MobKind.Pig, MobKind.Cow, MobKind.Sheep, MobKind.Chicken })
            {
                try
                {
                    string id = kind.ToString().ToLowerInvariant() + "_food.json";
                    using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dataRoot, "tags", "item", id)));
                    var items = new HashSet<int>();
                    foreach (var entry in doc.RootElement.GetProperty("values").EnumerateArray())
                        if (entry.ValueKind == JsonValueKind.String && Items.TryGet(entry.GetString(), out int item)) items.Add(item);
                    _food[kind] = items;
                }
                catch (Exception e) when (e is IOException or JsonException or KeyNotFoundException or InvalidOperationException or UnauthorizedAccessException) { }
            }
        }

        public bool TryGet(Biome biome, bool hostile, out SpawnRule[] rules)
        {
            if (!_spawns.TryGetValue(biome, out var group)) { rules = null; return false; }
            rules = hostile ? group.monsters : group.creatures;
            return true;
        }

        public bool Tempts(MobKind kind, int item) => item != 0 && _food.TryGetValue(kind, out var food) && food.Contains(item);
    }
}
