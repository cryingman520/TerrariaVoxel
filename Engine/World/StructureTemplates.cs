using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace TerrariaVoxel_Dev.Engine.World
{
    internal sealed class StructureTemplates
    {
        private sealed record Template(int Width, int Height, int Length, (Point3 Pos, ushort Id)[] Blocks);
        private readonly Template[] _portals, _ships;

        public StructureTemplates(string dataRoot)
        {
            _portals = Load(dataRoot, "ruined_portal", "portal_1", "portal_2", "portal_3", "portal_4", "portal_5");
            _ships = Load(dataRoot, "shipwreck", "rightsideup_full", "rightsideup_full_degraded", "sideways_fronthalf", "rightsideup_backhalf");
        }

        private static Template[] Load(string root, string group, params string[] names)
        {
            var templates = new List<Template>();
            if (string.IsNullOrEmpty(root)) return templates.ToArray();
            foreach (string name in names)
            {
                try
                {
                    using var source = File.OpenRead(Path.Combine(root, "structure", group, name + ".nbt"));
                    using var zip = new GZipStream(source, CompressionMode.Decompress);
                    using var reader = new BinaryReader(zip);
                    if (reader.ReadByte() != 10) continue;
                    NbtString(reader);
                    var rootTag = (Dictionary<string, object>)Read(reader, 10, 0);
                    if (!Coords(rootTag["size"], out var size) || size.X is < 1 or > 30 || size.Z is < 1 or > 30 || size.Y is < 1 or > 32) continue;
                    if (rootTag["blocks"] is not object[] blocks) continue;
                    var palettes = new List<object[]>();
                    if (rootTag.TryGetValue("palette", out var single) && single is object[] states)
                        palettes.Add(states);
                    if (rootTag.TryGetValue("palettes", out var multiple) && multiple is object[] variants)
                        foreach (var variant in variants)
                            if (variant is object[] alternative) palettes.Add(alternative);
                    foreach (var variant in palettes)
                    {
                        var template = Decode(size, variant, blocks);
                        if (template != null) templates.Add(template);
                    }
                }
                catch (Exception e) when (e is IOException or InvalidDataException or InvalidCastException or KeyNotFoundException or UnauthorizedAccessException) { }
            }
            return templates.ToArray();
        }

        private static Template Decode(Point3 size, object[] states, object[] blocks)
        {
            var palette = new ushort?[states.Length];
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i] is not Dictionary<string, object> state || state["Name"] is not string block) continue;
                string id = Blocks.StripNs(block);
                if (id is "structure_block" or "structure_void" or "jigsaw") continue;
                if (id is "cave_air" or "void_air") id = "air";
                if (Blocks.TryGet(id, out ushort value)) palette[i] = value;
            }
            var placements = new List<(Point3, ushort)>();
            foreach (var value in blocks)
            {
                if (value is not Dictionary<string, object> entry || entry["state"] is not int state ||
                    (uint)state >= palette.Length || palette[state] is not ushort id || !Coords(entry["pos"], out var pos)) continue;
                if ((uint)pos.X < size.X && (uint)pos.Y < size.Y && (uint)pos.Z < size.Z) placements.Add((pos, id));
            }
            return placements.Count == 0 ? null : new Template(size.X, size.Y, size.Z, placements.ToArray());
        }

        internal void Place(long seed, int cx, int cz, Func<int, int, int, ushort> get,
            Action<int, int, int, ushort> set, Func<int, int, Biome> biomeAt)
        {
            int x = cx * 16 + 8, z = cz * 16 + 8;
            Biome biome = biomeAt(x, z);
            bool ocean = BiomeInfo.IsOcean(biome);
            if ((ocean || biome == Biome.Beach) && _ships.Length != 0 && StartChunk(seed, cx, cz, 24, 4, 165745295))
                PlaceTemplate(_ships, true, ocean, cx, cz, seed, get, set);
            else if (_portals.Length != 0 && biome != Biome.River && StartChunk(seed, cx, cz, 40, 15, 34222645))
                PlaceTemplate(_portals, false, ocean, cx, cz, seed, get, set);
        }

        private static bool StartChunk(long seed, int cx, int cz, int spacing, int separation, int salt)
        {
            static int FloorDiv(int value, int divisor) => value / divisor - (value < 0 && value % divisor != 0 ? 1 : 0);
            int gx = FloorDiv(cx, spacing), gz = FloorDiv(cz, spacing);
            var random = new JavaRandom(unchecked(seed + gx * 341873128712L + gz * 132897987541L + salt));
            int x = gx * spacing + random.NextInt(spacing - separation);
            int z = gz * spacing + random.NextInt(spacing - separation);
            return x == cx && z == cz;
        }

        private static void PlaceTemplate(Template[] choices, bool ship, bool ocean, int cx, int cz, long seed,
            Func<int, int, int, ushort> get, Action<int, int, int, ushort> set)
        {
            var random = new JavaRandom(JavaRandom.ChunkSeed(seed, cx, cz, ship ? 165745295 : 34222645));
            Template template = choices[random.NextInt(choices.Length)];
            int rotation = random.NextInt(4);
            int width = (rotation & 1) == 0 ? template.Width : template.Length;
            int length = (rotation & 1) == 0 ? template.Length : template.Width;
            int x = cx * 16 + (32 - width) / 2, z = cz * 16 + (32 - length) / 2;
            int baseY = VoxelWorld.Height;
            for (int ix = 0; ix < 3; ix++)
            for (int iz = 0; iz < 3; iz++)
            {
                int sx = x + ix * (width - 1) / 2, sz = z + iz * (length - 1) / 2;
                int ground = VoxelWorld.Height - 2;
                while (ground > 1 && (!Blocks.IsSolid(get(sx, ground, sz)) || Blocks.Get(get(sx, ground, sz)).Name.EndsWith("_leaves", StringComparison.Ordinal))) ground--;
                baseY = Math.Min(baseY, ground);
            }
            if (ship && ocean) baseY = Math.Min(baseY + 1, WorldGen.SeaLevel - 3);
            else if (ship) baseY = Math.Max(baseY, WorldGen.SeaLevel);
            if (baseY < 4 || baseY + template.Height >= VoxelWorld.Height) return;
            foreach (var (p, id) in template.Blocks)
            {
                var (dx, dz) = rotation switch
                {
                    1 => (template.Length - 1 - p.Z, p.X),
                    2 => (template.Width - 1 - p.X, template.Length - 1 - p.Z),
                    3 => (p.Z, template.Width - 1 - p.X),
                    _ => (p.X, p.Z)
                };
                if (id == B.Air && !ship) continue;
                int y = baseY + p.Y;
                set(x + dx, y, z + dz, ocean && id == B.Air && y <= WorldGen.SeaLevel ? B.Water : id);
            }
        }

        private static bool Coords(object value, out Point3 point)
        {
            point = default;
            if (value is not object[] coords || coords.Length != 3 || coords[0] is not int x ||
                coords[1] is not int y || coords[2] is not int z) return false;
            point = new Point3(x, y, z);
            return true;
        }

        private static int Int(BinaryReader r) => BinaryPrimitives.ReverseEndianness(r.ReadInt32());
        private static string NbtString(BinaryReader r)
        {
            int length = BinaryPrimitives.ReverseEndianness(r.ReadUInt16());
            return Encoding.UTF8.GetString(r.ReadBytes(length));
        }

        private static int Count(BinaryReader r)
        {
            int length = Int(r);
            if (length is < 0 or > 65536) throw new InvalidDataException("Invalid structure NBT length");
            return length;
        }

        private static object Read(BinaryReader r, int type, int depth)
        {
            if (depth >= 32) throw new InvalidDataException("Invalid structure NBT depth");
            switch (type)
            {
                case 1: return r.ReadSByte();
                case 2: return BinaryPrimitives.ReverseEndianness(r.ReadInt16());
                case 3: return Int(r);
                case 4: case 6: return BinaryPrimitives.ReverseEndianness(r.ReadInt64());
                case 5: return Int(r);
                case 7: return r.ReadBytes(Count(r));
                case 8: return NbtString(r);
                case 9:
                    int item = r.ReadByte();
                    var list = new object[Count(r)];
                    for (int i = 0; i < list.Length; i++) list[i] = Read(r, item, depth + 1);
                    return list;
                case 10:
                    var compound = new Dictionary<string, object>();
                    for (int child; (child = r.ReadByte()) != 0;)
                    {
                        string key = NbtString(r);
                        compound[key] = Read(r, child, depth + 1);
                    }
                    return compound;
                case 11: return r.ReadBytes(Count(r) * 4);
                case 12: return r.ReadBytes(Count(r) * 8);
                default: throw new InvalidDataException("Unknown structure NBT tag");
            }
        }
    }
}
