using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum Biome : byte { Ocean, Beach, Plains, Forest, BirchForest, Taiga, SnowyPlains, Desert, Mountains, SnowyPeaks, River,
        Jungle, Savanna, Swamp, Badlands, DarkForest, DeepOcean, SnowyTaiga, FrozenRiver, Meadow,
        NetherWastes, CrimsonForest, WarpedForest, SoulSandValley, BasaltDeltas,
        EndHighlands, EndBarrens, EndMidlands, WarmOcean, ColdOcean, DeepDark, LushCaves, DripstoneCaves,
        SunflowerPlains, FlowerForest, OldGrowthBirchForest, OldGrowthPineTaiga, OldGrowthSpruceTaiga,
        WindsweptHills, WindsweptForest, WindsweptGravellyHills, WindsweptSavanna, SparseJungle, BambooJungle,
        MangroveSwamp, FrozenOcean, DeepFrozenOcean, DeepColdOcean, LukewarmOcean, DeepLukewarmOcean,
        StonyShore, SnowyBeach, Grove, SnowySlopes, JaggedPeaks, FrozenPeaks, StonyPeaks, CherryGrove,
        MushroomFields, ErodedBadlands, WoodedBadlands, IceSpikes, PaleGarden, SmallEndIslands }

    public static class BiomeInfo
    {
        // Java temperature / downfall, used to sample colormap/grass.png and foliage.png.
        public static (float temp, float downfall) Climate(Biome b) => b switch
        {
            Biome.Plains => (0.8f, 0.4f),
            Biome.Forest => (0.7f, 0.8f),
            Biome.BirchForest => (0.6f, 0.6f),
            Biome.Taiga => (0.25f, 0.8f),
            Biome.SnowyPlains => (0.0f, 0.5f),
            Biome.SnowyPeaks => (-0.7f, 0.9f),
            Biome.Desert => (2.0f, 0.0f),
            Biome.Mountains => (0.2f, 0.3f),
            Biome.Beach => (0.8f, 0.4f),
            Biome.River => (0.5f, 0.5f),
            Biome.Jungle => (0.95f, 0.9f),
            Biome.Savanna or Biome.Badlands => (2.0f, 0f),
            Biome.Swamp => (0.8f, 0.9f),
            Biome.DarkForest => (0.7f, 0.8f),
            _ => (0.5f, 0.5f)
        };

        public static string Name(Biome b) => b switch
        {
            Biome.BirchForest => "Birch Forest",
            Biome.SnowyPlains => "Snowy Plains",
            Biome.SnowyPeaks => "Snowy Peaks",
            Biome.Mountains => "Windswept Hills",
            Biome.DarkForest => "Dark Forest",
            Biome.DeepOcean => "Deep Ocean",
            Biome.SnowyTaiga => "Snowy Taiga",
            Biome.FrozenRiver => "Frozen River",
            Biome.NetherWastes => "Nether Wastes",
            Biome.CrimsonForest => "Crimson Forest",
            Biome.WarpedForest => "Warped Forest",
            Biome.EndHighlands=>"End Highlands", Biome.EndMidlands=>"End Midlands", Biome.EndBarrens=>"End Barrens",
            Biome.WarmOcean=>"Warm Ocean", Biome.ColdOcean=>"Cold Ocean", Biome.DeepDark=>"Deep Dark",
            Biome.LushCaves=>"Lush Caves", Biome.DripstoneCaves=>"Dripstone Caves",
            Biome.SoulSandValley => "Soul Sand Valley",
            Biome.BasaltDeltas => "Basalt Deltas",
            _ => b.ToString()
        };

        public static bool IsOcean(Biome b) => Profile(b) is Biome.Ocean or Biome.DeepOcean or Biome.WarmOcean or Biome.ColdOcean;

        public static Biome Profile(Biome biome) => biome switch
        {
            Biome.SunflowerPlains=>Biome.Plains,
            Biome.FlowerForest or Biome.WindsweptForest or Biome.CherryGrove=>Biome.Forest,
            Biome.OldGrowthBirchForest=>Biome.BirchForest,
            Biome.OldGrowthPineTaiga or Biome.OldGrowthSpruceTaiga=>Biome.Taiga,
            Biome.WindsweptHills or Biome.WindsweptGravellyHills or Biome.StonyPeaks=>Biome.Mountains,
            Biome.WindsweptSavanna=>Biome.Savanna, Biome.SparseJungle or Biome.BambooJungle=>Biome.Jungle,
            Biome.Grove=>Biome.SnowyTaiga, Biome.SnowySlopes or Biome.JaggedPeaks or Biome.FrozenPeaks=>Biome.SnowyPeaks,
            Biome.IceSpikes or Biome.SnowyBeach=>Biome.SnowyPlains,
            Biome.PaleGarden=>Biome.DarkForest, Biome.MangroveSwamp=>Biome.Swamp,
            Biome.StonyShore=>Biome.Beach, Biome.WoodedBadlands or Biome.ErodedBadlands=>Biome.Badlands,
            Biome.FrozenOcean=>Biome.ColdOcean,
            Biome.DeepFrozenOcean or Biome.DeepColdOcean or Biome.DeepLukewarmOcean=>Biome.DeepOcean,
            Biome.LukewarmOcean=>Biome.Ocean,
            _=>biome
        };
        public static string ResourceName(Biome b) => Name(b).Replace(' ', '_').ToLowerInvariant();
    }

    /// <summary>
    /// Terrain generator modelled on Minecraft Java's 1.18+ pipeline, scaled to a 0..127 world:
    /// climate parameters (continentalness, erosion, weirdness/peaks-valleys, temperature, humidity) -> height spline,
    /// 3D density for overhangs, surface rules per biome, cheese + spaghetti caves, lava below y=11, classic ore veins.
    /// Thread-safe: all state is read-only after construction.
    /// </summary>
    public sealed partial class WorldGen
    {
        public const int SeaLevel = 63;
        public const int LavaLevel = 10;

        public long Seed { get; }
        public bool Nether { get; }
        public bool End { get; }
        private readonly OctaveNoise _continental, _erosion, _weird, _temperature, _humidity;
        private readonly OctaveNoise _detail, _overhang, _surfaceDepth;
        private readonly OctaveNoise _cheese, _spagA, _spagB, _spagMask;
        private readonly StructureTemplates _structures;
        private readonly Villages _villages;
        public System.Collections.Generic.IEnumerable<VillageSite> VillagesNear(int x, int z) => _villages.Nearby(x, z);
        private static readonly ushort RedSand = Registered("red_sand", B.Sand);
        private static readonly ushort Mud = Registered("mud", B.Dirt);
        private static readonly ushort[] ClayBands = { Registered("terracotta", B.Clay), Registered("orange_terracotta", B.Clay),
            Registered("terracotta", B.Clay), Registered("yellow_terracotta", B.Clay), Registered("brown_terracotta", B.Clay),
            Registered("terracotta", B.Clay), Registered("white_terracotta", B.Clay) };
        private static ushort Registered(string name, ushort fallback) => Blocks.TryGet(name, out var id) ? id : fallback;

        public WorldGen(long seed, string dataRoot = null, bool nether = false, bool end = false)
        {
            Seed = seed;
            Nether = nether && !end;
            End = end;
            _structures = new StructureTemplates(dataRoot);
            var r = new JavaRandom(seed);
            _continental = new OctaveNoise(r, 4);
            _erosion = new OctaveNoise(r, 3);
            _weird = new OctaveNoise(r, 3);
            _temperature = new OctaveNoise(r, 3);
            _humidity = new OctaveNoise(r, 3);
            _detail = new OctaveNoise(r, 4);
            _overhang = new OctaveNoise(r, 3);
            _surfaceDepth = new OctaveNoise(r, 2);
            _cheese = new OctaveNoise(r, 2);
            _spagA = new OctaveNoise(r, 1);
            _spagB = new OctaveNoise(r, 1);
            _spagMask = new OctaveNoise(r, 1);
            _villages = new Villages(this);
        }

        public struct ColumnClimate
        {
            public float Continental, Erosion, Weird, PV, Temperature, Humidity, Mountain;
            public int Height;
            public Biome Biome;
            public bool River;
        }

        private static float Smooth(float a, float b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            t = t * t * (3f - 2f * t);
            return a + (b - a) * t;
        }

        public ColumnClimate Climate(int x, int z)
        {
            if (End) return EndClimate(x, z);
            if (Nether)
            {
                double heat = _temperature.Sample2(x / 115.0, z / 115.0);
                double humidity = _humidity.Sample2(x / 120.0, z / 120.0);
                var biome = heat > 0.18 ? Biome.CrimsonForest : heat < -0.18 ? Biome.WarpedForest :
                    humidity > 0.2 ? Biome.SoulSandValley : humidity < -0.2 ? Biome.BasaltDeltas : Biome.NetherWastes;
                return new ColumnClimate { Biome = biome, Height = NetherFloor(x, z) };
            }
            var c = new ColumnClimate
            {
                Continental = (float)_continental.Sample2(x / 700.0, z / 700.0) * 1.6f,
                Erosion = (float)_erosion.Sample2(x / 450.0, z / 450.0) * 1.6f,
                Weird = (float)_weird.Sample2(x / 300.0, z / 300.0) * 1.6f,
                Temperature = (float)_temperature.Sample2(x / 900.0, z / 900.0) * 1.7f,
                Humidity = (float)_humidity.Sample2(x / 650.0, z / 650.0) * 1.7f
            };
            c.PV = 1f - Math.Abs(3f * Math.Abs(c.Weird) - 2f); // Java "peaks and valleys"

            // Continentalness spline -> base height
            float C = c.Continental;
            float h;
            if (C < -0.45f) h = Smooth(34f, 44f, (C + 0.8f) / 0.35f);
            else if (C < -0.19f) h = Smooth(44f, 56f, (C + 0.45f) / 0.26f);
            else if (C < -0.08f) h = Smooth(56f, 64f, (C + 0.19f) / 0.11f);
            else if (C < 0.15f) h = Smooth(64f, 70f, (C + 0.08f) / 0.23f);
            else h = Smooth(70f, 78f, (C - 0.15f) / 0.5f);

            // Erosion flattens, peaks-and-valleys add relief, mountains need inland + low erosion.
            float inland = Math.Clamp((C + 0.05f) * 2.2f, 0f, 1f);
            float lowErosion = Math.Clamp((0.35f - c.Erosion) / 0.9f, 0f, 1f);
            c.Mountain = inland * lowErosion * lowErosion;
            h += c.PV * 6f * inland * (1f - lowErosion * 0.5f);
            h += c.Mountain * (18f + 34f * Math.Max(0f, c.PV + 0.2f));
            h += (float)_detail.Sample2(x / 40.0, z / 40.0) * 3.5f;

            // Rivers where weirdness crosses zero (valleys), only inland.
            float river = 1f - Math.Abs(c.Weird) / 0.055f;
            if (river > 0f && C > -0.12f && h < 92f)
            {
                c.River = river > 0.35f;
                h = Smooth(h, 58f, river * 1.4f);
            }

            c.Height = Math.Clamp((int)MathF.Round(h), 8, ChunkColumn.Height - 8);
            double mushroomIsland=_detail.Sample2((x+875)/131.0,(z-542)/131.0);
            if(c.Continental<-.34f&&mushroomIsland>.41)
            {
                c.Height=Math.Max(c.Height,65+(int)((mushroomIsland-.41)*23));
                c.Biome=Biome.MushroomFields;
            }
            else c.Biome = SelectBiomeVariant(PickBiome(c),c,x,z);
            return c;
        }

        private static Biome PickBiome(in ColumnClimate c)
        {
            if (c.River && c.Height < SeaLevel) return c.Temperature < -0.45f ? Biome.FrozenRiver : Biome.River;
            if (c.Height < SeaLevel - 1)
            {
                if (c.Continental < -.43f) return Biome.DeepOcean;
                return c.Temperature > .23f ? Biome.WarmOcean : c.Temperature < -.23f ? Biome.ColdOcean : Biome.Ocean;
            }
            if (c.Height < SeaLevel + 6 && c.Erosion > 0.16f && c.Humidity > 0.35f && c.Temperature > -0.10f) return Biome.Swamp;
            if (c.Height <= SeaLevel + 1 && c.Continental < 0.0f && c.Mountain < 0.2f) return c.Temperature < -0.45f ? Biome.SnowyPlains : Biome.Beach;
            if (c.Height > 104) return Biome.SnowyPeaks;
            if (c.Height > 90 && c.Temperature > 0.05f && c.Humidity > 0.15f) return Biome.Meadow;
            if (c.Height > 90 || c.Mountain > 0.55f) return Biome.Mountains;
            if (c.Temperature < -0.45f && c.Humidity > 0.18f) return Biome.SnowyTaiga;
            if (c.Temperature < -0.45f) return Biome.SnowyPlains;
            if (c.Temperature < -0.15f) return Biome.Taiga;
            if (c.Temperature > 0.48f && c.Humidity < -0.14f && c.Continental > 0.15f) return Biome.Badlands;
            if (c.Temperature > 0.45f && c.Humidity < 0.05f) return Biome.Desert;
            if (c.Temperature > 0.28f && c.Humidity < 0.18f) return Biome.Savanna;
            if (c.Temperature > 0.25f && c.Humidity > 0.33f) return Biome.Jungle;
            if (c.Humidity > 0.38f && c.Weird < -0.13f && c.Temperature > -0.08f) return Biome.DarkForest;
            if (c.Humidity > 0.45f) return Biome.BirchForest;
            if (c.Humidity > 0.1f) return Biome.Forest;
            return Biome.Plains;
        }

        /// <summary>Terrain pass for one column (no cross-chunk features). Safe on a worker thread.</summary>
        public ChunkColumn GenerateTerrain(int cx, int cz, out Biome[] biomes)
        {
            if (End) return GenerateEnd(cx, cz, out biomes);
            if (Nether) return GenerateNether(cx, cz, out biomes);
            var col = new ChunkColumn(cx, cz);
            biomes = new Biome[256];
            var heights = new int[256];
            var climates = new ColumnClimate[256];
            int bx = cx * 16, bz = cz * 16;
            var solid = new bool[ChunkColumn.Height];

            for (int lz = 0; lz < 16; lz++)
            for (int lx = 0; lx < 16; lx++)
            {
                var c = Climate(bx + lx, bz + lz);
                climates[(lz << 4) | lx] = c;
                biomes[(lz << 4) | lx] = c.Biome;
            }

            for (int lz = 0; lz < 16; lz++)
            for (int lx = 0; lx < 16; lx++)
            {
                int i = (lz << 4) | lx;
                var c = climates[i];
                int x = bx + lx, z = bz + lz;
                int baseH = c.Height;

                // 3D density for overhangs/cliffs where mountainous; sampled every 4 blocks and interpolated.
                float strength = c.Mountain * 10f;
                int top = baseH;
                Array.Clear(solid);
                if (strength > 0.5f)
                {
                    const int step = 4;
                    int maxY = Math.Min(ChunkColumn.Height - 1, baseH + (int)strength + 4);
                    double prev = _overhang.Sample(x / 28.0, 0, z / 28.0);
                    top = 0;
                    for (int y0 = 0; y0 <= maxY; y0 += step)
                    {
                        double n0 = _overhang.Sample(x / 28.0, y0 / 18.0, z / 28.0);
                        double n1 = _overhang.Sample(x / 28.0, (y0 + step) / 18.0, z / 28.0);
                        for (int k = 0; k < step && y0 + k <= maxY; k++)
                        {
                            int y = y0 + k;
                            double n = n0 + (n1 - n0) * k / step;
                            double density = (baseH - y) + n * strength;
                            solid[y] = density > 0;
                            if (solid[y]) top = y;
                        }
                    }
                    for (int y = 0; y < Math.Min(baseH - (int)strength - 2, ChunkColumn.Height); y++) solid[y] = true;
                }
                else
                {
                    for (int y = 0; y <= baseH; y++) solid[y] = true;
                }
                heights[i] = top;

                Biome biome = c.Biome;
                int dirtDepth = 3 + (int)(_surfaceDepth.Sample2(x / 8.0, z / 8.0) * 1.5 + 0.5);
                bool underwater = top < SeaLevel;

                for (int y = 0; y < ChunkColumn.Height; y++)
                {
                    ushort id = 0;
                    if (y == 0) id = B.Bedrock;
                    else if (y < 5 && Hash.Rand(x, y, z, Seed) < (5 - y) / 5f) id = B.Bedrock;
                    else if (solid[y])
                    {
                        bool isSurface = y + 1 >= ChunkColumn.Height || !solid[y + 1];
                        int depthBelowSurface = 0;
                        for (int k = 1; k <= dirtDepth + 1 && y + k < ChunkColumn.Height; k++)
                        {
                            if (!solid[y + k]) break;
                            depthBelowSurface = k;
                        }
                        bool nearSurface = depthBelowSurface < dirtDepth && y >= top - dirtDepth - 1;
                        id = B.Stone;
                        if (isSurface || nearSurface)
                            id = SurfaceBlock(biome, isSurface, underwater, y, c, x, z);
                    }
                    else if (y <= SeaLevel)
                    {
                        id = B.Water;
                        if (y == SeaLevel && (BiomeInfo.Profile(biome) is Biome.SnowyPlains or Biome.SnowyPeaks or Biome.SnowyTaiga or Biome.FrozenRiver ||
                            biome is Biome.FrozenOcean or Biome.DeepFrozenOcean))
                            id = B.Ice;
                    }

                    // Caves: cheese caverns + spaghetti tunnels, kept away from the sea floor.
                    if (id != 0 && id != B.Bedrock && id != B.Water && id != B.Ice && y > 4)
                    {
                        bool roofSafe = !(underwater && y > top - 6) && !(top < SeaLevel + 3 && y > top - 4);
                        if (roofSafe && y < top - 1 && Carve(x, y, z, top))
                            id = y <= LavaLevel ? B.Lava : (ushort)0;
                    }

                    if (id == B.Stone && y < 24 && Hash.Rand(x, y, z, Seed ^ 0xD5) > (y - 13) / 12f)
                        id = Registered("deepslate", B.Stone);
                    if (id != 0) col.SetRaw(lx, y, lz, id);
                }
            }

            GenerateOres(col, cx, cz, biomes);
            GenerateWaterPlants(col, heights, biomes);
            DecorateCaveBiomesAndReefs(col, heights, biomes);
            if (Blocks.TryGet("snow", out ushort snow))
                for (int z = 0; z < 16; z++)
                for (int x = 0; x < 16; x++)
                {
                    var biome = BiomeInfo.Profile(biomes[z * 16 + x]);
                    int y = heights[z * 16 + x] + 1;
                    if (biome is not (Biome.SnowyPlains or Biome.SnowyPeaks or Biome.SnowyTaiga)
                        && !(biome == Biome.Mountains && y > 97)) continue;
                    if (y >= ChunkColumn.Height || col.Get(x, y, z) != B.Air || !Blocks.IsSolid(col.Get(x, y - 1, z))) continue;
                    int wx = cx * 16 + x, wz = cz * 16 + z;
                    float drift = Hash.Rand(wx, y, wz, Seed ^ 0x570);
                    double field = _detail.Sample2(wx / 16.0, wz / 16.0);
                    if (biome == Biome.SnowyPeaks && y > 106 && field > 0.17 && drift < 0.45f
                        && Blocks.TryGet("powder_snow", out ushort powder))
                    {
                        col.SetRaw(x, y, z, powder);
                        continue;
                    }
                    int maxExtra = biome == Biome.SnowyPeaks ? 7 : 3;
                    int extra = Math.Min(maxExtra, (int)(MathF.Pow(drift, 3.2f) * (maxExtra + 1)));
                    col.SetRaw(x, y, z, snow, (byte)extra);
                }
            col.Biomes = biomes;
            _villages.Generate(col);
            GenerateLandmarks(col);
            col.RecalcAll();
            return col;
        }

        private void GenerateWaterPlants(ChunkColumn col, int[] heights, Biome[] biomes)
        {
            static float TallChance(Biome biome) => biome switch
            {
                Biome.Ocean or Biome.WarmOcean or Biome.ColdOcean => 0.30f, Biome.DeepOcean => 0.80f,
                Biome.River => 0.40f, Biome.Swamp => 0.60f, _ => 0f
            };
            if (!Array.Exists(biomes, biome => TallChance(biome) > 0f)) return;
            if (!Blocks.TryGet("seagrass", out ushort grass) || !Blocks.TryGet("tall_seagrass", out ushort tall) ||
                !Blocks.TryGet("kelp", out ushort kelp) || !Blocks.TryGet("kelp_plant", out ushort stem)) return;

            // SeagrassFeature scatters around its origin by nextInt(8) - nextInt(8). Gather each
            // nearby chunk's attempts into this column so generation order cannot change the result.
            int minX = col.CX * 16, minZ = col.CZ * 16;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                var scatter = new JavaRandom(JavaRandom.ChunkSeed(Seed, col.CX + dx, col.CZ + dz, 0x5347));
                for (int i = 0; i < 64; i++)
                {
                    int x = dx * 16 + scatter.NextInt(16) + scatter.NextInt(8) - scatter.NextInt(8);
                    int z = dz * 16 + scatter.NextInt(16) + scatter.NextInt(8) - scatter.NextInt(8);
                    double roll = scatter.NextDouble();
                    if ((uint)x >= 16 || (uint)z >= 16) continue;
                    int index = z * 16 + x;
                    var biome = biomes[index];
                    float chance = TallChance(biome);
                    if (chance == 0f || (i >= 48 && biome != Biome.Swamp)) continue;
                    int y = heights[index] + 1;
                    if (y > SeaLevel || col.Get(x, y, z) != B.Water ||
                        !VoxelWorld.SupportsWaterPlant("seagrass", col.Get(x, y - 1, z))) continue;
                    if (roll >= chance) col.SetRaw(x, y, z, grass);
                    else if (y < SeaLevel && col.Get(x, y + 1, z) == B.Water)
                    {
                        col.SetRaw(x, y, z, tall);
                        col.SetRaw(x, y + 1, z, tall, 1);
                    }
                }
            }

            // Ocean and Deep Ocean use kelp_cold: noise sampled at 1/80 and multiplied by 120.
            int kelpTries = Math.Max(0, (int)Math.Ceiling(_detail.Sample2(minX / 80.0, minZ / 80.0) * 120));
            var random = new JavaRandom(JavaRandom.ChunkSeed(Seed, col.CX, col.CZ, 0x4B4C50));
            for (int i = 0; i < kelpTries; i++)
            {
                int x = random.NextInt(16), z = random.NextInt(16), index = z * 16 + x;
                if (!BiomeInfo.IsOcean(biomes[index])) continue;
                int y = heights[index] + 1;
                if (y >= SeaLevel || col.Get(x, y, z) != B.Water ||
                    !VoxelWorld.SupportsWaterPlant("kelp", col.Get(x, y - 1, z))) continue;
                int height = Math.Min(2 + random.NextInt(10), SeaLevel - y);
                int top = y;
                while (top < y + height - 1 && col.Get(x, top + 2, z) == B.Water) top++;
                if (col.Get(x, y + 1, z) != B.Water) continue;
                for (int layer = y; layer < top; layer++) col.SetRaw(x, layer, z, stem);
                col.SetRaw(x, top, z, kelp);
            }
        }

        private ushort SurfaceBlock(Biome biome, bool isSurface, bool underwater, int y, in ColumnClimate c, int x, int z)
        {
            if(isSurface&&biome==Biome.MushroomFields) return Registered("mycelium",B.Grass);
            if(biome is Biome.StonyShore or Biome.StonyPeaks or Biome.WindsweptGravellyHills)
                return Hash.Rand(x,y,z,Seed)>.58f?B.Gravel:B.Stone;
            if(biome==Biome.SnowyBeach) return B.Sand;
            biome=BiomeInfo.Profile(biome);
            if (underwater)
            {
                if (biome == Biome.Swamp) return isSurface ? Mud : B.Dirt;
                if (biome is Biome.River or Biome.FrozenRiver) return isSurface ? (Hash.Rand(x, 1, z, Seed) < 0.3f ? B.Clay : B.Sand) : B.Dirt;
                return Hash.Rand(x, 2, z, Seed) < 0.35f ? B.Gravel : B.Sand;
            }
            switch (biome)
            {
                case Biome.Swamp: return isSurface && y <= SeaLevel + 1 && Hash.Rand(x, 3, z, Seed) < 0.36f ? Mud : isSurface ? B.Grass : B.Dirt;
                case Biome.Badlands:
                    if (isSurface && y < SeaLevel + 15) return RedSand;
                    return ClayBands[Math.Abs(y + (int)(_detail.Sample2(x / 45.0, z / 45.0) * 3f)) % ClayBands.Length];
                case Biome.Desert: return y > 50 && !isSurface && Hash.Rand(x, y, z, Seed) < 0.3f ? B.Sandstone : B.Sand;
                case Biome.Beach: return B.Sand;
                case Biome.SnowyPlains: case Biome.SnowyTaiga: return isSurface ? B.Grass : B.Dirt;
                case Biome.SnowyPeaks:
                    return isSurface && y <= 107 && c.Erosion > 0.27f ? B.Gravel : B.Stone;
                case Biome.Mountains:
                    if (y > 96) return B.Stone;
                    return c.Erosion < -0.2f && isSurface && Hash.Rand(x, 3, z, Seed) < 0.4f ? B.Stone : (isSurface ? B.Grass : B.Dirt);
                default: return isSurface ? B.Grass : B.Dirt;
            }
        }

        private bool Carve(int x, int y, int z, int surface)
        {
            // Cheese caves: big caverns deeper down.
            if (y < surface - 12)
            {
                double ch = _cheese.Sample(x / 64.0, y / 40.0, z / 64.0);
                if (ch > 0.42 + (y / 128.0) * 0.12) return true;
            }
            // Spaghetti: two noises both near zero -> long tunnels.
            double mask = _spagMask.Sample(x / 120.0, y / 120.0, z / 120.0);
            double width = 0.055 + mask * 0.02;
            double a = _spagA.Sample(x / 36.0, y / 24.0, z / 36.0);
            if (Math.Abs(a) > width) return false;
            double b = _spagB.Sample(x / 36.0, y / 24.0, z / 36.0);
            return Math.Abs(b) < width;
        }

        // ------------------------------------------------------------- ores (WorldGenMinable algorithm)

        private void GenerateOres(ChunkColumn col, int cx, int cz, Biome[] biomes)
        {
            int sequence = 0;
            ushort deep = Registered("deepslate", B.Stone);
            void Place(ushort ore, int size, int tries, int low, int high, bool peak = false, float buried = 0f,
                Func<Biome, bool> allowed = null)
            {
                ushort deepOre = Registered("deepslate_" + Blocks.Get(ore).Name, ore);
                int salt = 0x0E5 + sequence++ * 641;
                int radius = (size + 3) / 4 + 1;
                for (int oz = -1; oz <= 1; oz++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    var random = new JavaRandom(JavaRandom.ChunkSeed(Seed, cx + ox, cz + oz, salt));
                    for (int i = 0; i < tries; i++)
                    {
                        int x = 16 * ox + random.NextInt(16), z = 16 * oz + random.NextInt(16);
                        int span = high - low + 1;
                        int y = low + (peak ? (random.NextInt(span) + random.NextInt(span)) / 2 : random.NextInt(span));
                        long geometry = random.NextInt(int.MaxValue);
                        if (y + radius < 1 || y - radius >= ChunkColumn.Height ||
                            x + radius < 0 || x - radius >= 16 || z + radius < 0 || z - radius >= 16) continue;
                        if (allowed != null)
                        {
                            var biome = (uint)z < 16 && (uint)x < 16 ? biomes[z * 16 + x]
                                : Climate(cx * 16 + x, cz * 16 + z).Biome;
                            if (!allowed(biome)) continue;
                        }
                        Vein(col, new JavaRandom(geometry), ore, deep, deepOre, size, x, y, z, buried);
                    }
                }
            }

            Place(B.Dirt, 28, 6, 24, 105);
            Place(B.Gravel, 27, 7, 12, 110);
            Place(B.CoalOre, 17, 18, 54, 124);
            Place(B.CoalOre, 17, 16, 28, 95, true, 0.5f);
            Place(B.CopperOre, 10, 16, 24, 90, true);
            Place(B.IronOre, 9, 10, 15, 61, true);
            Place(B.IronOre, 4, 8, 2, 36);
            Place(B.IronOre, 9, 22, 69, 128, true, allowed: b => b is Biome.Mountains or Biome.SnowyPeaks);
            Place(B.GoldOre, 9, 4, 2, 53, true, 0.5f);
            Place(B.GoldOre, 9, 25, 45, 112, allowed: b => b == Biome.Badlands);
            Place(B.RedstoneOre, 8, 4, 2, 38);
            Place(B.RedstoneOre, 8, 8, -20, 22, true);
            Place(B.DiamondOre, 4, 7, -32, 34, true, 0.5f);
            Place(B.DiamondOre, 8, 2, 2, 29, buried: 1f);
            Place(B.LapisOre, 7, 2, 5, 45, true);
            Place(B.LapisOre, 7, 3, 2, 50, buried: 1f);
            if (Blocks.TryGet("emerald_ore", out ushort emerald))
                Place(emerald, 3, 18, 35, 133, true, allowed: b => b is Biome.Mountains or Biome.SnowyPeaks or Biome.Meadow);
        }

        private static void Vein(ChunkColumn col, JavaRandom r, ushort ore, ushort deepStone, ushort deepOre,
            int size, int x, int y, int z, float buried)
        {
            float angle = r.NextFloat() * MathF.PI;
            double x1 = x + MathF.Sin(angle) * size / 8f, x2 = x - MathF.Sin(angle) * size / 8f;
            double z1 = z + MathF.Cos(angle) * size / 8f, z2 = z - MathF.Cos(angle) * size / 8f;
            double y1 = y + r.NextInt(3) - 2, y2 = y + r.NextInt(3) - 2;
            for (int i = 0; i <= size; i++)
            {
                double cxp = x1 + (x2 - x1) * i / size;
                double cyp = y1 + (y2 - y1) * i / size;
                double czp = z1 + (z2 - z1) * i / size;
                double rad = r.NextDouble() * size / 16.0;
                double hr = (Math.Sin(i * Math.PI / size) + 1) * rad + 1;
                double vr = (Math.Sin(i * Math.PI / size) + 1) * rad + 1;
                int minX = (int)Math.Floor(cxp - hr / 2), maxX = (int)Math.Floor(cxp + hr / 2);
                int minY = (int)Math.Floor(cyp - vr / 2), maxY = (int)Math.Floor(cyp + vr / 2);
                int minZ = (int)Math.Floor(czp - hr / 2), maxZ = (int)Math.Floor(czp + hr / 2);
                for (int bx = minX; bx <= maxX; bx++)
                {
                    double dx = (bx + 0.5 - cxp) / (hr / 2);
                    if (dx * dx >= 1 || (uint)bx >= 16) continue;
                    for (int by = minY; by <= maxY; by++)
                    {
                        double dy = (by + 0.5 - cyp) / (vr / 2);
                        if (dx * dx + dy * dy >= 1 || by < 1 || by >= ChunkColumn.Height) continue;
                        for (int bz = minZ; bz <= maxZ; bz++)
                        {
                            double dz = (bz + 0.5 - czp) / (hr / 2);
                            if (dx * dx + dy * dy + dz * dz >= 1 || (uint)bz >= 16) continue;
                            ushort host = col.Get(bx, by, bz);
                            if (host != B.Stone && host != deepStone) continue;
                            bool exposed = col.Get(bx, by + 1, bz) == B.Air || col.Get(bx, by - 1, bz) == B.Air
                                || bx > 0 && col.Get(bx - 1, by, bz) == B.Air || bx < 15 && col.Get(bx + 1, by, bz) == B.Air
                                || bz > 0 && col.Get(bx, by, bz - 1) == B.Air || bz < 15 && col.Get(bx, by, bz + 1) == B.Air;
                            if (exposed && Hash.Rand(col.CX * 16 + bx, by, col.CZ * 16 + bz, ore) < buried) continue;
                            col.SetRaw(bx, by, bz, host == deepStone ? deepOre : ore);
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------- features (trees, plants)

        /// <summary>
        /// Java-style population: decorates the 16x16 area offset by +8 inside the 2x2 block of columns
        /// (cx..cx+1, cz..cz+1), so features never reach further. Writes through <paramref name="set"/>.
        /// </summary>
        public void Decorate(int cx, int cz, Func<int, int, int, ushort> get, Action<int, int, int, ushort> set, Func<int, int, Biome> biomeAt, bool allowStructures = false)
        {
            if (Nether || End) return;
            var r = new JavaRandom(JavaRandom.ChunkSeed(Seed, cx, cz, 0xDEC0));
            int ox = cx * 16 + 8, oz = cz * 16 + 8;
            Biome biome = BiomeInfo.Profile(biomeAt(ox + 8, oz + 8));

            int trees = biome switch
            {
                Biome.Forest => 7 + r.NextInt(4),
                Biome.BirchForest => 8 + r.NextInt(3),
                Biome.Taiga or Biome.SnowyTaiga => 6 + r.NextInt(4),
                Biome.Jungle => 12 + r.NextInt(5),
                Biome.DarkForest => 11 + r.NextInt(3),
                Biome.Savanna => 1 + r.NextInt(2),
                Biome.Swamp => 2 + r.NextInt(2),
                Biome.SnowyPlains => r.NextInt(10) == 0 ? 1 : 0,
                Biome.Mountains => r.NextInt(3) == 0 ? 1 : 0,
                Biome.Plains => r.NextInt(12) == 0 ? 1 : 0,
                _ => 0
            };

            for (int i = 0; i < trees; i++)
            {
                int x = ox + r.NextInt(16), z = oz + r.NextInt(16);
                int y = TopSolid(get, x, z);
                ushort ground = get(x, y, z);
                if (ground != B.Grass && ground != B.Dirt && ground != B.SnowyGrass) continue;
                Biome variant=biomeAt(x,z), b=BiomeInfo.Profile(variant);
                if(variant==Biome.CherryGrove)
                    Oak(r,get,set,x,y+1,z,Registered("cherry_log",B.OakLog),Registered("cherry_leaves",B.OakLeaves),5);
                else if(variant==Biome.PaleGarden)
                    Oak(r,get,set,x,y+1,z,Registered("pale_oak_log",B.OakLog),Registered("pale_oak_leaves",B.OakLeaves),6);
                else if(variant==Biome.MangroveSwamp)
                    Oak(r,get,set,x,y+1,z,Registered("mangrove_log",B.OakLog),Registered("mangrove_leaves",B.OakLeaves),6);
                else if (b == Biome.Jungle)
                    Oak(r, get, set, x, y + 1, z, Registered("jungle_log", B.OakLog), Registered("jungle_leaves", B.OakLeaves), 7);
                else if (b == Biome.DarkForest)
                    Oak(r, get, set, x, y + 1, z, Registered("dark_oak_log", B.OakLog), Registered("dark_oak_leaves", B.OakLeaves), 6);
                else if (b == Biome.Savanna)
                    Oak(r, get, set, x, y + 1, z, Registered("acacia_log", B.OakLog), Registered("acacia_leaves", B.OakLeaves), 5);
                else if (b is Biome.Taiga or Biome.SnowyTaiga or Biome.SnowyPlains || (b == Biome.Mountains && r.NextBool()))
                    Spruce(r, get, set, x, y + 1, z);
                else if (b == Biome.BirchForest || (b == Biome.Forest && r.NextInt(5) == 0))
                    Oak(r, get, set, x, y + 1, z, B.BirchLog, B.BirchLeaves, 5);
                else
                    Oak(r, get, set, x, y + 1, z, B.OakLog, B.OakLeaves, 4);
                if((variant==Biome.FlowerForest||b is Biome.Plains or Biome.BirchForest)&&
                    r.NextInt(variant==Biome.FlowerForest?9:33)==0&&get(x+1,y+3,z)==B.Air)
                    set(x+1,y+3,z,Registered("bee_nest",B.OakPlanks));
            }

            // Ground cover.
            int grassTries = biome switch { Biome.Plains or Biome.Savanna or Biome.Meadow => 40, Biome.Forest or Biome.BirchForest or Biome.DarkForest => 20,
                Biome.Swamp or Biome.Jungle => 23, Biome.Taiga => 10, Biome.Mountains => 6, _ => 0 };
            for (int i = 0; i < grassTries; i++)
            {
                int x = ox + r.NextInt(16), z = oz + r.NextInt(16);
                int y = TopSolid(get, x, z);
                if (get(x, y, z) != B.Grass || get(x, y + 1, z) != 0) continue;
                int roll = r.NextInt(20);
                ushort cover = roll == 0 ? B.Dandelion : roll == 1 ? B.Poppy : B.ShortGrass;
                if (biomeAt(x, z) == Biome.Swamp && roll < 4) cover = Registered("blue_orchid", B.Poppy);
                Biome coverBiome=biomeAt(x,z);
                if(coverBiome==Biome.FlowerForest&&roll<13)
                    cover=Registered(new[]{"allium","cornflower","azure_bluet","oxeye_daisy"}[roll%4],B.Poppy);
                if(coverBiome==Biome.SunflowerPlains&&roll<6) cover=Registered("sunflower",B.Dandelion);
                if(coverBiome==Biome.BambooJungle&&roll<8)
                {
                    for(int h=1;h<=5&&get(x,y+h,z)==B.Air;h++) set(x,y+h,z,Registered("bamboo",B.SugarCane));
                    continue;
                }
                if (BiomeInfo.Profile(coverBiome) == Biome.Jungle && roll < 3) cover = Registered("fern", B.ShortGrass);
                set(x, y + 1, z, cover);
            }

            if (biome is Biome.Desert or Biome.Badlands)
            {
                for (int i = 0; i < 3; i++)
                {
                    int x = ox + r.NextInt(16), z = oz + r.NextInt(16);
                    int y = TopSolid(get, x, z);
                    if (get(x, y, z) != (biome == Biome.Badlands ? RedSand : B.Sand) || get(x, y + 1, z) != 0) continue;
                    if (r.NextInt(2) == 0)
                    {
                        if (get(x + 1, y + 1, z) != 0 || get(x - 1, y + 1, z) != 0 || get(x, y + 1, z + 1) != 0 || get(x, y + 1, z - 1) != 0) continue;
                        int h = 1 + r.NextInt(3);
                        for (int k = 1; k <= h; k++) set(x, y + k, z, B.Cactus);
                    }
                    else set(x, y + 1, z, B.DeadBush);
                }
            }

            // Sugar cane beside water.
            for (int i = 0; i < 10; i++)
            {
                int x = ox + r.NextInt(16), z = oz + r.NextInt(16);
                int y = TopSolid(get, x, z);
                ushort g = get(x, y, z);
                if ((g != B.Sand && g != B.Grass && g != B.Dirt) || get(x, y + 1, z) != 0 || y != SeaLevel) continue;
                if (get(x + 1, y, z) != B.Water && get(x - 1, y, z) != B.Water && get(x, y, z + 1) != B.Water && get(x, y, z - 1) != B.Water) continue;
                int h = 1 + r.NextInt(3);
                for (int k = 1; k <= h; k++) set(x, y + k, z, B.SugarCane);
            }
            if (allowStructures) _structures.Place(Seed, cx, cz, get, set, biomeAt);
        }

        private static int TopSolid(Func<int, int, int, ushort> get, int x, int z)
        {
            for (int y = ChunkColumn.Height - 2; y > 0; y--)
            {
                ushort id = get(x, y, z);
                if (id != 0 && Blocks.Get(id).Layer != RenderLayer.Cross && Blocks.Get(id).Name != "snow" &&
                    !Blocks.Get(id).Name.EndsWith("_leaves", StringComparison.Ordinal))
                    return y;
            }
            return 0;
        }

        private static void Leaf(Func<int, int, int, ushort> get, Action<int, int, int, ushort> set, int x, int y, int z, ushort leaves)
        {
            ushort cur = get(x, y, z);
            if (cur == 0 || Blocks.Get(cur).Layer == RenderLayer.Cross) set(x, y, z, leaves);
        }

        /// <summary>Java TreeFeature with StraightTrunkPlacer + BlobFoliagePlacer(radius 2, height 3).</summary>
        private static void Oak(JavaRandom r, Func<int, int, int, ushort> get, Action<int, int, int, ushort> set,
            int x, int y, int z, ushort log, ushort leaves, int baseHeight)
        {
            int h = baseHeight + r.NextInt(3);
            if (y + h + 2 >= ChunkColumn.Height) return;
            for (int k = 0; k <= h + 1; k++)
            {
                ushort c = get(x, y + k, z);
                if (c != 0 && Blocks.Get(c).Layer != RenderLayer.Cross) return;
            }
            for (int ly = y + h - 3; ly <= y + h; ly++)
            {
                int rel = ly - (y + h);
                int radius = 1 - rel / 2; // 2,2,1,1 from bottom to top
                for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    if (Math.Abs(dx) == radius && Math.Abs(dz) == radius && (r.NextInt(2) == 0 || rel == 0)) continue;
                    Leaf(get, set, x + dx, ly, z + dz, leaves);
                }
            }
            for (int k = 0; k < h; k++) set(x, y + k, z, log);
            set(x, y - 1, z, B.Dirt);
        }

        /// <summary>Java spruce: StraightTrunkPlacer(5,2,1) + SpruceFoliagePlacer.</summary>
        private static void Spruce(JavaRandom r, Func<int, int, int, ushort> get, Action<int, int, int, ushort> set, int x, int y, int z)
        {
            int h = 6 + r.NextInt(4);
            if (y + h + 2 >= ChunkColumn.Height) return;
            for (int k = 0; k <= h; k++)
            {
                ushort c = get(x, y + k, z);
                if (c != 0 && Blocks.Get(c).Layer != RenderLayer.Cross) return;
            }
            int foliageBottom = y + 1 + r.NextInt(2);
            int radius = 0;
            int maxRadius = 2 + r.NextInt(2);
            for (int ly = y + h + 1; ly >= foliageBottom; ly--)
            {
                for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    if (radius > 0 && Math.Abs(dx) == radius && Math.Abs(dz) == radius) continue;
                    Leaf(get, set, x + dx, ly, z + dz, B.SpruceLeaves);
                }
                radius = radius >= maxRadius ? 1 : radius + 1;
            }
            for (int k = 0; k < h; k++) set(x, y + k, z, B.SpruceLog);
            set(x, y - 1, z, B.Dirt);
        }
    }
}
