using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class WorldGen
    {
        public const int EndPortalY = 69;
        internal static readonly (int X, int Z, int Top)[] EndPillars =
        {
            (30,0,96),(22,22,105),(0,30,93),(-22,22,101),(-30,0,109),(-22,-22,95),(0,-30,104),(22,-22,99)
        };

        private ColumnClimate EndClimate(int x, int z)
        {
            double radius = Math.Sqrt((double)x * x + (double)z * z);
            double rolling = _detail.Sample2(x / 32.0, z / 32.0);
            if (radius < 92)
            {
                int y = (int)(68 + rolling * 9 - Math.Max(0, radius - 45) * 0.24);
                return new ColumnClimate { Biome = radius < 66 ? Biome.EndHighlands : Biome.EndBarrens, Height = y };
            }
            if (radius < 156) return new ColumnClimate { Biome = Biome.EndBarrens, Height = 0 };
            double island = _continental.Sample2(x / 102.0, z / 102.0) + _detail.Sample2(x / 65.0, z / 65.0) * 0.78;
            island = Math.Max(island, (44 - Math.Sqrt((x - 198.0) * (x - 198.0) + z * (double)z)) / 61.0);
            if (island < -.03)
            {
                if(radius>200&&rolling>.18&&island>-.17)
                    return new ColumnClimate { Biome=Biome.SmallEndIslands, Height=42+(int)(rolling*11) };
                return new ColumnClimate { Biome = Biome.EndBarrens, Height = 0 };
            }
            return new ColumnClimate
            {
                Biome = island > 0.12 ? Biome.EndHighlands : Biome.EndMidlands,
                Height = Math.Clamp((int)(52 + island * 23 + rolling * 4), 43, 92)
            };
        }

        private ChunkColumn GenerateEnd(int cx, int cz, out Biome[] biomes)
        {
            var column = new ChunkColumn(cx,cz);
            biomes = column.Biomes;
            ushort stone = Registered("end_stone", B.Stone);
            ushort stem = Registered("chorus_plant", B.Air);
            ushort bud = Registered("chorus_flower", stem);
            int wx0 = cx * 16, wz0 = cz * 16;
            void Set(int x, int y, int z, ushort id)
            {
                if ((uint)(x - wx0) < 16 && (uint)(z - wz0) < 16) column.SetRaw(x - wx0, y, z - wz0, id);
            }
            void Spawn(int x,int y,int z,MobKind kind)
            {
                if ((uint)(x - wx0) < 16 && (uint)(z - wz0) < 16)
                    (column.LandmarkMobs ??= new()).Add((new Point3(x,y,z), kind, false));
            }
            for (int z=0;z<16;z++)
            for (int x=0;x<16;x++)
            {
                int wx = wx0 + x, wz = wz0 + z;
                var c = EndClimate(wx,wz);
                biomes[(z << 4) | x] = c.Biome;
                if (c.Height <= 0) continue;
                bool central = (long)wx * wx + (long)wz * wz < 92L * 92;
                int baseY = Math.Max(26, c.Height - (central ? 18 : 7) - (int)(Hash.Rand(wx,3,wz,Seed) * 7));
                for (int y=baseY;y<=c.Height;y++) column.SetRaw(x,y,z,stone);
                if (!central && c.Biome == Biome.EndHighlands && Hash.Rand(wx,19,wz,Seed) < 0.035f)
                {
                    int h = 2 + (int)(Hash.Rand(wx,5,wz,Seed) * 5);
                    for(int y=1;y<h;y++) column.SetRaw(x,c.Height+y,z,stem);
                    column.SetRaw(x,c.Height+h,z,bud);
                }
                if (Math.Abs(wx) <= 4 && Math.Abs(wz) <= 4)
                {
                    for(int y=EndPortalY-2;y<=EndPortalY+4;y++)
                        column.SetRaw(x,y,z,y <= EndPortalY-1 || y==EndPortalY && (Math.Abs(wx)==3 || Math.Abs(wz)==3) ? B.Bedrock : B.Air);
                }
            }
            foreach(var (px,pz,top) in EndPillars)
            {
                for(int j=-2;j<=2;j++)
                for(int i=-2;i<=2;i++)
                    for(int y=57;y<=top;y++) Set(px+i,y,pz+j,B.Obsidian);
                Set(px,top+1,pz,B.Bedrock);
                Spawn(px,top+2,pz,MobKind.EndCrystal);
            }
            Spawn(0,96,0,MobKind.EnderDragon);
            for(int x=34;x<=39;x++)
            for(int z=-8;z<=-3;z++)
            {
                Set(x,75,z,B.Obsidian);
                for(int y=76;y<=79;y++) Set(x,y,z,B.Air);
            }
            GenerateLandmarks(column);
            column.RecalcAll();
            return column;
        }
    }
}
