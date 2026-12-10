using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum LandmarkKind : byte
    {
        Outpost, Fortress, Bastion, Stronghold, EndCity, OceanRuin, Monument, WitchHut, Igloo, AncientCity, Dungeon, TrialChambers, Mansion
    }

    public readonly record struct Landmark(LandmarkKind Kind, int X, int Y, int Z);

    public sealed partial class WorldGen
    {
        private readonly record struct LandmarkRule(LandmarkKind Kind, int Spacing, int Separation, int Salt, int Radius);

        private static readonly LandmarkRule[] SurfaceLandmarks =
        {
            new(LandmarkKind.Outpost, 32, 8, 165745296, 14),
            new(LandmarkKind.Stronghold, 70, 16, 19383012, 25),
            new(LandmarkKind.OceanRuin, 16, 8, 14357621, 11),
            new(LandmarkKind.Monument, 32, 5, 10387314, 23),
            new(LandmarkKind.WitchHut, 28, 8, 14357620, 8),
            new(LandmarkKind.Igloo, 26, 8, 14357618, 8),
            new(LandmarkKind.AncientCity, 24, 8, 20083232, 28),
            new(LandmarkKind.Dungeon, 9, 3, 27948234, 7),
            new(LandmarkKind.TrialChambers, 34, 12, 94251327, 30),
            new(LandmarkKind.Mansion, 80, 20, 10387319, 32)
        };
        private static readonly LandmarkRule[] NetherLandmarks =
            { new(LandmarkKind.Fortress, 27, 4, 30084232, 26), new(LandmarkKind.Bastion, 27, 4, 30084232, 22) };
        private static readonly LandmarkRule[] EndLandmarks = { new(LandmarkKind.EndCity, 20, 11, 10387313, 28) };
        private LandmarkRule[] RealmLandmarks => End ? EndLandmarks : Nether ? NetherLandmarks : SurfaceLandmarks;

        private Landmark? LandmarkAt(LandmarkRule rule, int regionX, int regionZ)
        {
            var random = new JavaRandom(unchecked(Seed + regionX * 341873128712L + regionZ * 132897987541L + rule.Salt));
            int span = rule.Spacing - rule.Separation;
            bool triangular = rule.Kind is LandmarkKind.EndCity or LandmarkKind.Monument or LandmarkKind.Mansion;
            int Offset() => triangular ? (random.NextInt(span) + random.NextInt(span)) / 2 : random.NextInt(span);
            int x = (regionX * rule.Spacing + Offset()) * 16 + 8;
            int z = (regionZ * rule.Spacing + Offset()) * 16 + 8;
            var climate = Climate(x, z);
            int y = climate.Height + 1;
            Biome profile=BiomeInfo.Profile(climate.Biome);
            switch (rule.Kind)
            {
                case LandmarkKind.Outpost:
                    if (profile is not (Biome.Plains or Biome.Savanna or Biome.Desert or Biome.Meadow or Biome.SnowyPlains)
                        || y is < 64 or > 98 || random.NextInt(5) > 1) return null;
                    foreach (var village in VillagesNear(x, z))
                        if (Math.Abs(village.X - x) < 120 && Math.Abs(village.Z - z) < 120) return null;
                    break;
                case LandmarkKind.Fortress:
                case LandmarkKind.Bastion:
                    bool fortress = random.NextInt(5) < 2 || climate.Biome == Biome.BasaltDeltas;
                    if (fortress != (rule.Kind == LandmarkKind.Fortress)) return null;
                    y = Math.Clamp(y, 41, 70);
                    break;
                case LandmarkKind.Stronghold:
                    if (y <= 60 || Math.Abs(x) + Math.Abs(z) < 128) return null;
                    y = Math.Clamp(y - 44, 15, 37);
                    break;
                case LandmarkKind.EndCity:
                    if (climate.Biome != Biome.EndHighlands || (long)x * x + (long)z * z < 190L * 190) return null;
                    y = Math.Clamp(y, 52, 88);
                    break;
                case LandmarkKind.OceanRuin:
                    if (!BiomeInfo.IsOcean(climate.Biome) || y > 59) return null;
                    break;
                case LandmarkKind.Monument:
                    if (profile != Biome.DeepOcean || y > 55) return null;
                    y = Math.Clamp(y, 24, 44);
                    break;
                case LandmarkKind.WitchHut:
                    if (profile != Biome.Swamp || y > 73) return null;
                    y = Math.Max(66, y);
                    break;
                case LandmarkKind.Igloo:
                    if (profile is not (Biome.SnowyPlains or Biome.SnowyTaiga or Biome.SnowyPeaks)
                        || y is < 64 or > 110) return null;
                    break;
                case LandmarkKind.Dungeon:
                    if(y<46) return null;
                    y=19+random.NextInt(28);
                    break;
                case LandmarkKind.TrialChambers:
                    if(y<55) return null;
                    y=17+random.NextInt(12);
                    break;
                case LandmarkKind.Mansion:
                    if(profile!=Biome.DarkForest||y is <64 or >99) return null;
                    break;
                case LandmarkKind.AncientCity:
                    if (profile is not (Biome.Mountains or Biome.SnowyPeaks or Biome.Meadow or Biome.DarkForest)
                        && climate.Erosion > -0.08f) return null;
                    y = 12 + random.NextInt(8);
                    break;
            }
            return new Landmark(rule.Kind, x, y, z);
        }

        public Landmark? FindLandmark(LandmarkKind kind, int x, int z, int radius = 12)
        {
            foreach (var rule in RealmLandmarks)
            {
                if (rule.Kind != kind) continue;
                int side = rule.Spacing * 16;
                int rx = (int)Math.Floor(x / (double)side), rz = (int)Math.Floor(z / (double)side);
                Landmark? nearest = null;
                long best = long.MaxValue;
                for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    if (LandmarkAt(rule, rx + dx, rz + dz) is not Landmark site) continue;
                    long sx = (long)site.X - x, sz = (long)site.Z - z, distance = sx * sx + sz * sz;
                    if (distance >= best) continue;
                    best = distance;
                    nearest = site;
                }
                return nearest;
            }
            return null;
        }

        private void GenerateLandmarks(ChunkColumn column)
        {
            int x = column.CX * 16, z = column.CZ * 16;
            foreach (var rule in RealmLandmarks)
            {
                int side = rule.Spacing * 16;
                int minRX = (int)Math.Floor((x - rule.Radius) / (double)side);
                int minRZ = (int)Math.Floor((z - rule.Radius) / (double)side);
                int maxRX = (int)Math.Floor((x + 15 + rule.Radius) / (double)side);
                int maxRZ = (int)Math.Floor((z + 15 + rule.Radius) / (double)side);
                for (int rz = minRZ; rz <= maxRZ; rz++)
                for (int rx = minRX; rx <= maxRX; rx++)
                    if (LandmarkAt(rule, rx, rz) is Landmark site &&
                        x <= site.X + rule.Radius && x + 15 >= site.X - rule.Radius &&
                        z <= site.Z + rule.Radius && z + 15 >= site.Z - rule.Radius)
                        new LandmarkBuilder(column, site, Seed).Build();
            }
        }

        private sealed class LandmarkBuilder
        {
            private readonly Landmark _site;
            private readonly ChunkColumn _column;
            private readonly long _seed;
            private readonly int _minX, _minZ;
            private readonly ushort _chest = Registered("chest", B.CraftingTable);

            public LandmarkBuilder(ChunkColumn column, Landmark site, long seed)
            {
                _column = column; _site = site; _seed = seed;
                _minX = column.CX * 16 - site.X; _minZ = column.CZ * 16 - site.Z;
            }

            private bool Local(int x, int z) => (uint)(x - _minX) < 16 && (uint)(z - _minZ) < 16;
            private void Set(int x, int y, int z, ushort id, byte meta = 0)
            {
                if (Local(x,z)) _column.SetRaw(x - _minX, y + _site.Y, z - _minZ, id, meta);
            }

            private Point3 Cell(int x, int y, int z) => new(_site.X + x, _site.Y + y, _site.Z + z);
            private void Chest(int x, int y, int z)
            {
                if (!Local(x,z)) return;
                Set(x,y,z,_chest);
                (_column.LandmarkChests ??= new()).Add((Cell(x,y,z), _site.Kind));
            }
            private void Spawner(int x,int y,int z,MobKind kind,bool trial=false)
                => Set(x,y,z,Registered(trial?"trial_spawner":"spawner",B.Air),(byte)kind);

            private void Spawn(int x, int y, int z, MobKind type, bool captain = false)
            {
                if (Local(x,z)) (_column.LandmarkMobs ??= new()).Add((Cell(x,y,z), type, captain));
            }

            private void Fill(int x0, int y0, int z0, int x1, int y1, int z1, ushort id)
            {
                for (int z = Math.Max(z0, _minZ); z <= Math.Min(z1, _minZ + 15); z++)
                for (int x = Math.Max(x0, _minX); x <= Math.Min(x1, _minX + 15); x++)
                for (int y = y0; y <= y1; y++) Set(x, y, z, id);
            }

            private void Room(int x, int y, int z, int width, int depth, int height, ushort wall, ushort floor, bool wet = false)
            {
                Fill(x-width,y,z-depth,x+width,y+height,z+depth,wall);
                Fill(x-width,y,z-depth,x+width,y,z+depth,floor);
                Fill(x-width+1,y+1,z-depth+1,x+width-1,y+height-1,z+depth-1,wet ? B.Water : B.Air);
                Fill(x-1,y+1,z-depth,x+1,y+2,z-depth,wet ? B.Water : B.Air);
            }

            private void Steps(int x, int y, int z, int length, int direction, ushort material)
            {
                for (int step=0; step<length; step++)
                {
                    Fill(x, y + step, z + step * direction, x + 1, y + step, z + step * direction, material);
                    Fill(x, y + step + 1, z + step * direction, x + 1, y + step + 3, z + step * direction, B.Air);
                }
            }

            public void Build()
            {
                ushort stone = Registered("stone_bricks", B.Cobblestone);
                ushort deepslate = Registered("deepslate_bricks", stone);
                ushort nether = Registered("nether_bricks", B.Bricks);
                ushort blackstone = Registered("polished_blackstone_bricks", nether);
                ushort prismarine = Registered("prismarine_bricks", stone);
                ushort light = Registered("sea_lantern", B.Glass);
                switch (_site.Kind)
                {
                    case LandmarkKind.Outpost:
                        Fill(-7,-3,-6,7,0,6,stone);
                        Room(0,0,0,5,4,5,B.SprucePlanks,stone);
                        Room(0,5,0,4,3,4,B.SprucePlanks,B.SpruceLog);
                        Steps(-3,0,-3,5,1,B.SprucePlanks);
                        Fill(-4,9,-4,4,9,4,B.SprucePlanks);
                        for (int x=-4; x<=4; x+=2) { Set(x,10,-4,B.SpruceLog); Set(x,10,4,B.SpruceLog); }
                        Chest(2,6,1);
                        Spawn(2,1,2,MobKind.Pillager,true);
                        Spawn(9,1,2,MobKind.Allay);
                        Spawn(-8,1,-3,MobKind.Pillager);
                        Spawn(3,6,0,MobKind.Pillager);
                        Room(9,0,1,2,2,3,Registered("iron_bars", B.Glass),stone);
                        Spawn(9,1,1,MobKind.IronGolem);
                        break;
                    case LandmarkKind.Fortress:
                        Fill(-24,-1,-2,24,0,2,nether);
                        Fill(-2,-1,-24,2,0,24,nether);
                        for (int x=-24; x<=24; x+=6)
                        {
                            Fill(x,-18,-2,x+1,-1,2,nether);
                            Set(x,1,-2,nether); Set(x,1,2,nether);
                        }
                        Room(14,0,0,6,5,5,nether,nether);
                        Fill(8,1,-1,8,2,1,B.Air);
                        Room(0,0,17,5,4,6,nether,nether);
                        Chest(16,1,2);
                        Chest(2,1,19);
                        Fill(-3,0,22,3,0,23,Registered("soul_sand",B.Dirt));
                        for (int x=-3; x<=3; x++) Set(x,1,23,Registered("nether_wart",B.Air),3);
                        Spawner(14,1,-1,MobKind.Blaze);
                        Spawn(1,1,16,MobKind.WitherSkeleton);
                        Spawn(-12,1,1,MobKind.WitherSkeleton);
                        break;
                    case LandmarkKind.Bastion:
                        Fill(-18,-12,-14,18,0,14,blackstone);
                        Room(0,0,0,16,12,9,blackstone,blackstone);
                        Fill(-11,1,-11,11,7,11,B.Air);
                        Fill(-4,1,-4,4,1,4,B.Lava);
                        Room(-10,1,7,5,4,5,blackstone,blackstone);
                        Room(10,4,6,5,4,5,blackstone,blackstone);
                        Steps(7,0,-8,5,1,blackstone);
                        for(int x=-2;x<=2;x++) Set(x,2,4,Registered("gold_block",B.GoldOre));
                        Chest(-12,2,8);
                        Chest(12,5,7);
                        Chest(2,2,5);
                        Spawn(-8,2,6,MobKind.PiglinBrute);
                        Spawn(8,5,6,MobKind.PiglinBrute);
                        Spawn(-5,1,-2,MobKind.Piglin);
                        Spawn(7,1,0,MobKind.Piglin);
                        break;
                    case LandmarkKind.Stronghold:
                        Room(0,0,4,8,7,5,stone,stone);
                        Room(-15,1,4,5,5,5,stone,stone);
                        Room(14,0,4,5,5,5,stone,stone);
                        Fill(-9,1,3,9,3,5,B.Air);
                        Fill(-19,0,3,-8,0,5,stone);
                        Fill(8,0,3,18,0,5,stone);
                        Fill(3,1,-2,3,4,1,Registered("iron_bars",B.Glass));
                        Chest(-16,2,6);
                        Chest(17,1,6);
                        ushort frame = Registered("end_portal_frame",stone);
                        for (int offset=-1;offset<=1;offset++)
                        {
                            Set(offset,1,2,frame); Set(offset,1,6,frame,2);
                            Set(-2,1,4+offset,frame,1); Set(2,1,4+offset,frame,3);
                        }
                        Set(-2,1,4,frame,5);
                        Set(0,1,2,frame,4);
                        Set(0,2,-1,B.Torch);
                        Fill(-7,1,-1,-6,47,0,B.Air);
                        Fill(-7,1,-2,-7,43,-2,stone);
                        Fill(-7,1,-1,-7,43,-1,Registered("ladder",B.Air));
                        Spawn(2,1,0,MobKind.Silverfish);
                        break;
                    case LandmarkKind.EndCity:
                        ushort endBrick = Registered("end_stone_bricks",stone);
                        ushort purpur = Registered("purpur_block",endBrick);
                        Fill(-7,-9,-7,7,0,7,endBrick);
                        Room(0,0,0,6,6,6,purpur,endBrick);
                        Room(0,7,0,5,5,5,purpur,endBrick);
                        Room(0,13,0,4,4,7,purpur,endBrick);
                        for (int y=1;y<=20;y++) Set(-4,y,-2,Registered("ladder",B.Air),3);

                        Fill(6,13,-2,22,13,2,endBrick);
                        Room(22,13,0,5,3,4,purpur,endBrick);
                        Fill(18,12,-3,26,12,3,endBrick);
                        Fill(19,11,-2,25,11,2,endBrick);
                        Fill(23,18,0,23,23,0,Registered("end_rod",purpur));
                        Fill(21,20,0,25,20,0,purpur);
                        Chest(2,14,2);
                        Chest(23,14,1);
                        Spawn(2,8,1,MobKind.Shulker);
                        Spawn(18,14,1,MobKind.Shulker);
                        break;
                    case LandmarkKind.OceanRuin:
                        Room(0,0,0,6,5,4,stone,Registered("mossy_stone_bricks",B.Cobblestone),wet:true);
                        Fill(-3,4,-2,3,4,3,B.Water);
                        Set(-2,0,-2,Registered("suspicious_gravel",B.Gravel));
                        Set(1,0,2,Registered("suspicious_sand",B.Sand));
                        Chest(3,1,2);
                        Spawn(0,1,0,MobKind.Drowned);
                        break;
                    case LandmarkKind.Monument:
                        for(int step=0;step<5;step++) Fill(-21+step*2,step*2,-20+step*2,21-step*2,step*2+2,20-step*2,prismarine);
                        Room(0,1,0,17,16,9,prismarine,prismarine,wet:true);
                        Room(0,2,8,6,6,6,Registered("dark_prismarine",prismarine),prismarine,wet:true);
                        Fill(-2,3,4,2,5,4,B.Water);
                        Fill(-1,3,10,1,4,12,Registered("gold_block",B.GoldOre));
                        for(int x=-14;x<=14;x+=7) { Set(x,4,-3,light); Set(x,4,9,light); }
                        Chest(-3,3,10);
                        Spawn(0,4,1,MobKind.ElderGuardian);
                        Spawn(-9,4,-4,MobKind.Guardian);
                        Spawn(11,4,3,MobKind.Guardian);
                        break;
                    case LandmarkKind.WitchHut:
                        Room(0,1,0,4,3,4,B.SprucePlanks,B.SpruceLog);
                        for(int x=-3;x<=3;x+=6)
                        for(int z=-2;z<=2;z+=4) Fill(x,-9,z,x,1,z,B.SpruceLog);
                        Steps(-1,-2,-7,4,1,B.SprucePlanks);
                        Set(2,2,2,Registered("cauldron",stone));
                        Set(-2,2,2,B.CraftingTable);
                        Chest(2,2,0);
                        Spawn(0,2,0,MobKind.Witch);
                        Spawn(-1,2,-1,MobKind.Cat);
                        break;
                    case LandmarkKind.Igloo:
                        Fill(-4,-2,-4,4,0,4,B.Snow);
                        Room(0,0,0,4,4,3,B.Snow,B.SprucePlanks);
                        Fill(-3,4,-3,3,4,3,B.Snow);
                        Set(2,1,1,Registered("white_bed",B.SprucePlanks));
                        Set(-2,1,1,B.Furnace);
                        Set(-2,1,-1,B.CraftingTable);
                        if (Hash.Rand(_site.X, 3, _site.Z, _seed) >= 0.5f) break;
                        Room(0,-10,2,4,4,4,stone,stone);
                        Fill(0,-8,-1,0,0,-1,B.Air);
                        Fill(0,-8,0,0,0,0,stone);
                        Fill(0,-8,-1,0,-1,-1,Registered("ladder",B.Air));
                        Set(0,0,-1,Registered("spruce_trapdoor",B.SprucePlanks));
                        Set(2,-9,3,Registered("brewing_stand",B.Furnace));
                        Chest(-2,-9,4);
                        Spawn(2,-9,2,MobKind.Villager);
                        Spawn(-2,-9,2,MobKind.ZombieVillager);
                        break;
                    case LandmarkKind.Dungeon:
                        Room(0,0,0,4,4,4,B.Cobblestone,Registered("mossy_cobblestone",B.Cobblestone));
                        Fill(-1,1,-7,1,2,-4,B.Air);
                        Chest(2,1,2);
                        Chest(-2,1,2);
                        float roll=Hash.Rand(_site.X,5,_site.Z,_seed);
                        Spawner(0,1,0,roll<.5f?MobKind.Zombie:roll<.75f?MobKind.Skeleton:MobKind.Spider);
                        break;
                    case LandmarkKind.TrialChambers:
                        ushort tuff=Registered("tuff_bricks",stone);
                        ushort copper=Registered("cut_copper",tuff);
                        Room(0,0,0,8,11,6,tuff,copper);
                        Room(-17,0,0,7,8,6,tuff,copper);
                        Room(17,0,0,7,8,6,tuff,copper);
                        Fill(-11,0,-1,-8,0,1,tuff); Fill(8,0,-1,11,0,1,tuff);
                        Fill(-11,1,-1,-8,3,1,B.Air); Fill(8,1,-1,11,3,1,B.Air);
                        Spawner(0,1,-2,MobKind.Breeze,true);
                        Spawner(-18,1,1,MobKind.Bogged,true);
                        Spawner(17,1,1,MobKind.Zombie,true);
                        Set(0,1,7,Registered("vault",stone));
                        Set(17,1,4,Registered("vault",stone),1);
                        Set(2,2,8,Registered("copper_bulb",light));
                        Chest(-20,1,3);
                        for(int x=-4;x<=4;x+=4) { Set(x,3,8,copper); Set(x,4,8,light); }
                        break;
                    case LandmarkKind.Mansion:
                        ushort wood=Registered("dark_oak_planks",B.SprucePlanks);
                        ushort beams=Registered("dark_oak_log",B.SpruceLog);
                        Fill(-24,-5,-18,24,0,18,B.Cobblestone);
                        Room(0,0,0,23,16,7,wood,stone);
                        Room(0,8,0,22,15,7,wood,beams);
                        Room(-13,1,7,6,5,5,beams,wood);
                        Room(13,1,7,6,5,5,beams,wood);
                        Room(-14,9,6,5,5,5,wood,beams);
                        Room(14,9,6,5,5,5,wood,beams);
                        Steps(-4,1,-13,8,1,wood);
                        Fill(-5,8,-9,-2,8,-4,B.Air);
                        for(int i=-19;i<=19;i+=4)
                        {
                            Set(i,4,-16,B.Glass); Set(i,12,-15,B.Glass);
                            Set(i,4,16,B.Glass); Set(i,12,15,B.Glass);
                        }
                        Chest(-15,2,9); Chest(15,10,9); Chest(-15,10,7);
                        Spawn(-12,2,5,MobKind.Vindicator); Spawn(12,2,5,MobKind.Vindicator);
                        Spawn(-11,10,8,MobKind.Evoker); Spawn(12,10,7,MobKind.Evoker);
                        Spawn(12,2,8,MobKind.Allay);
                        break;
                    case LandmarkKind.AncientCity:
                        Fill(-25,-1,-22,25,13,22,B.Air);
                        Fill(-25,-2,-22,25,-1,22,deepslate);
                        Fill(-23,0,-2,23,0,2,stone);
                        Fill(-2,0,-22,2,0,22,stone);
                        for(int x=-18;x<=18;x+=12)
                        {
                            Room(x,0,10,4,4,4,deepslate,deepslate);
                            Chest(x,1,11);
                            Set(x-2,1,6,Registered("sculk_sensor",deepslate));
                            Set(x+2,1,5,Registered("sculk_shrieker",deepslate), 1);
                            Fill(x-1,-1,-13,x+1,-1,-7,Registered("sculk",deepslate));
                        }
                        ushort reinforced=Registered("reinforced_deepslate",deepslate);
                        Fill(-7,0,-11,7,2,-9,reinforced);
                        Fill(-7,3,-11,-5,9,-9,reinforced);
                        Fill(5,3,-11,7,9,-9,reinforced);
                        Fill(-7,10,-11,7,10,-9,reinforced);
                        Chest(-6,1,-7);
                        Chest(6,1,-7);
                        break;
                }
            }
        }
    }
}
