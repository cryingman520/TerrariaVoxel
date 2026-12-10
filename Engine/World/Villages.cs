using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public readonly record struct VillageSite(int X, int Y, int Z, string Style);

    internal sealed class Villages
    {
        private readonly WorldGen _terrain;
        private readonly long _seed;

        public Villages(WorldGen terrain)
        {
            _terrain = terrain;
            _seed = terrain.Seed;
        }

        private VillageSite? Site(int regionX, int regionZ)
        {
            var random = new JavaRandom(unchecked(_seed + regionX * 341873128712L + regionZ * 132897987541L + 10387312));
            int x = (regionX * 34 + random.NextInt(26)) * 16 + 8;
            int z = (regionZ * 34 + random.NextInt(26)) * 16 + 8;
            var climate = _terrain.Climate(x, z);
            string style = BiomeInfo.Profile(climate.Biome) switch
            {
                Biome.Plains or Biome.Meadow => "plains", Biome.Desert => "desert", Biome.Savanna => "savanna",
                Biome.SnowyPlains => "snowy", Biome.Taiga or Biome.SnowyTaiga => "taiga", _ => null
            };
            if (style == null || climate.Height is < 65 or > 94 ||
                Math.Abs(_terrain.Climate(x + 22, z + 22).Height - climate.Height) > 7) return null;
            return new VillageSite(x, climate.Height + 1, z, style);
        }

        public IEnumerable<VillageSite> Nearby(int x, int z)
        {
            if (_terrain.Nether || _terrain.End) yield break;
            int rx = (int)Math.Floor(x / 544.0), rz = (int)Math.Floor(z / 544.0);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (Site(rx + dx, rz + dz) is VillageSite site) yield return site;
        }

        internal static (int x, int z) House(VillageSite site, int index)
            => (site.X + new[] {-19, -6, 8, 19, 8, -8}[index], site.Z + (index < 3 ? -14 : 12));

        public void Generate(ChunkColumn column)
        {
            int minX = column.CX * 16, minZ = column.CZ * 16;
            bool InColumn(int x, int z) => (uint)(x - minX) < 16 && (uint)(z - minZ) < 16;
            void Set(int x, int y, int z, ushort block)
            {
                if (InColumn(x,z) && (uint)y < ChunkColumn.Height) column.SetRaw(x-minX, y, z-minZ, block);
            }
            static ushort Block(string name, ushort fallback) => Blocks.TryGet(name, out ushort id) ? id : fallback;
            foreach (var site in Nearby(minX, minZ))
            {
                if (minX > site.X + 29 || minX + 16 < site.X - 29 || minZ > site.Z + 22 || minZ + 16 < site.Z - 22) continue;
                ushort path = Block(site.Style == "desert" ? "smooth_sandstone" : "dirt_path", B.Cobblestone);
                ushort wall = site.Style switch
                {
                    "desert" => B.Sandstone, "savanna" => Block("acacia_planks", B.OakPlanks),
                    "taiga" or "snowy" => B.SprucePlanks, _ => B.OakPlanks
                };
                ushort trim = site.Style == "desert" ? Block("cut_sandstone", B.Sandstone)
                    : site.Style=="taiga"?Block("mossy_cobblestone",B.Cobblestone):B.Cobblestone;
                string[] stations=site.Style switch
                {
                    "desert"=>new[]{"composter","stonecutter","cartography_table","brewing_stand","blast_furnace","loom"},
                    "savanna"=>new[]{"composter","smithing_table","fletching_table","lectern","smoker","loom"},
                    "snowy" or "taiga"=>new[]{"smoker","smithing_table","barrel","lectern","composter","loom"},
                    _=>new[]{"composter","smithing_table","stonecutter","lectern","smoker","loom"}
                };
                for (int z = minZ; z < minZ + 16; z++)
                for (int x = minX; x < minX + 16; x++)
                {
                    int dx = Math.Abs(x - site.X), dz = Math.Abs(z - site.Z);
                    if (!(dx <= 22 && dz <= 1 || dx <= 1 && dz <= 15 || dx <= 4 && dz <= 4)) continue;
                    int y = _terrain.Climate(x,z).Height;
                    Set(x,y,z,path);
                    Set(x,y+1,z,B.Air);
                    Set(x,y+2,z,B.Air);
                }

                for (int i = 0; i < 6; i++)
                {
                    var (x,z) = House(site,i);
                    if (x + 5 < minX || x - 5 >= minX + 16 || z + 5 < minZ || z - 5 >= minZ + 16) continue;
                    int y = _terrain.Climate(x,z).Height;
                    for (int dz = -3; dz <= 3; dz++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        for (int foundation = -3; foundation <= 0; foundation++) Set(x+dx,y+foundation,z+dz,trim);
                        bool edge = Math.Abs(dx) == 4 || Math.Abs(dz) == 3;
                        bool entry = dx == 0 && dz == (i < 3 ? 3 : -3);
                        for (int h = 1; h <= 3; h++)
                        {
                            ushort block = !edge || entry && h < 3 ? B.Air : wall;
                            if (h == 2 && Math.Abs(dx) == 2 && Math.Abs(dz) == 3) block = B.Glass;
                            Set(x+dx,y+h,z+dz,block);
                        }
                    }
                    int roofHeight=site.Style is "desert" or "savanna"?1:site.Style=="taiga"?4:3;
                    for (int roof = 0; roof < roofHeight; roof++)
                    for (int dz = -4; dz <= 4; dz++)
                    for (int dx = -4 + roof; dx <= 4 - roof; dx++)
                    {
                        Set(x+dx,y+4+roof,z+dz,roof == 0 ? trim : wall);
                        if(roof==roofHeight-1&&site.Style=="snowy"&&Math.Abs(dz)<4)
                            Set(x+dx,y+5+roof,z+dz,Block("snow",B.Snow));
                    }
                    Set(x-2,y+1,z,Block(i % 2 == 0 ? "white_bed" : "brown_bed", wall));
                    string station = stations[i];
                    Set(x+2,y+1,z,Block(station, B.CraftingTable));
                    Set(x+2,y+2,z,B.Torch);

                    int direction = i < 3 ? 1 : -1;
                    for (int step = 4; step <= 10; step++)
                    {
                        int wz = z + step * direction;
                        int ground = _terrain.Climate(x,wz).Height;
                        Set(x,ground,wz,path);
                    }
                }
                ushort bell = Block("bell", B.Torch);
                for (int h = 0; h <= 2; h++) Set(site.X,site.Y+h,site.Z,trim);
                Set(site.X,site.Y+3,site.Z,bell);
            }
        }
    }
}
