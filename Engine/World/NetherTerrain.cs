using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class WorldGen
    {
        private void NetherVeins(ChunkColumn col,ushort rock,ushort quartz,ushort gold,ushort debris)
        {
            var random=new JavaRandom(JavaRandom.ChunkSeed(Seed,col.CX,col.CZ,0x61A));
            void Veins(ushort ore,int tries,int size,int low,int high,bool triangle=false,bool buried=false)
            {
                for(int attempt=0;attempt<tries;attempt++)
                {
                    int x=random.NextInt(16),z=random.NextInt(16),range=high-low+1;
                    int y=low+(triangle?(random.NextInt(range)+random.NextInt(range))/2:random.NextInt(range));
                    for(int index=0;index<size;index++)
                    {
                        if((uint)x<16&&(uint)z<16&&y>0&&y<127&&col.Get(x,y,z)==rock&&
                            (!buried||col.Get(x,y-1,z)!=B.Air&&col.Get(x,y+1,z)!=B.Air&&
                            (x==0||col.Get(x-1,y,z)!=B.Air)&&(x==15||col.Get(x+1,y,z)!=B.Air)&&
                            (z==0||col.Get(x,y,z-1)!=B.Air)&&(z==15||col.Get(x,y,z+1)!=B.Air)))
                            col.SetRaw(x,y,z,ore);
                        int axis=random.NextInt(6);
                        x+=axis==0?-1:axis==1?1:0; y+=axis==2?-1:axis==3?1:0; z+=axis==4?-1:axis==5?1:0;
                    }
                }
            }
            Veins(quartz,16,14,10,116);
            Veins(gold,10,9,10,116);
            Veins(debris,1,3,8,24,true,true);
            Veins(debris,1,2,8,119,false,true);
        }

        private void NetherFungi(ChunkColumn col)
        {
            int bx=col.CX*16,bz=col.CZ*16;
            void Place(int x,int y,int z,ushort block)
            {
                int a=x-bx,b=z-bz;
                if((uint)a>=16||(uint)b>=16||(uint)y>=128) return;
                ushort old=col.Get(a,y,b);
                if(old==B.Air||Blocks.Get(old).Layer==RenderLayer.Cross) col.SetRaw(a,y,b,block);
            }
            for(int z=bz-3;z<bz+19;z++)
            for(int x=bx-3;x<bx+19;x++)
            {
                float roll=Hash.Rand(x,7,z,Seed^0xDD35);
                if(roll>.035f) continue;
                var climate=Climate(x,z);
                if(climate.Biome is not (Biome.CrimsonForest or Biome.WarpedForest)||climate.Height<34) continue;
                string name=climate.Biome==Biome.CrimsonForest?"crimson":"warped";
                ushort stem=Registered(name+"_stem",B.SpruceLog);
                ushort top=Registered(name=="crimson"?"nether_wart_block":"warped_wart_block",B.SpruceLeaves);
                ushort lamp=Registered("shroomlight",B.Torch);
                int foot=climate.Height+1, height=4+(int)(Hash.Rand(x,9,z,Seed)*8f);
                for(int i=0;i<height;i++) Place(x,foot+i,z,stem);
                for(int dy=-1;dy<=2;dy++)
                for(int dz=-3;dz<=3;dz++)
                for(int dx=-3;dx<=3;dx++)
                {
                    if(dx*dx+dz*dz>(dy==2?4:10)) continue;
                    Place(x+dx,foot+height+dy,z+dz,Hash.Rand(x+dx,dy,z+dz,Seed)>.96f?lamp:top);
                }
                string vine=name=="crimson"?"weeping_vines":"twisting_vines";
                Place(x+2,foot+(name=="crimson"?height-2:0),z,Registered(vine,B.Air));
            }
        }

        private int NetherFloor(int x, int z)
            => Math.Clamp((int)(46 + 46 * _detail.Sample2(x / 47.0, z / 47.0) +
                18 * _erosion.Sample2(x / 91.0, z / 91.0)), 15, 76);

        private ChunkColumn GenerateNether(int cx, int cz, out Biome[] biomes)
        {
            var column = new ChunkColumn(cx, cz);
            biomes = column.Biomes;
            ushort rock = Registered("netherrack", B.Stone);
            ushort quartz = Registered("nether_quartz_ore", rock);
            ushort gold = Registered("nether_gold_ore", rock);
            ushort glow = Registered("glowstone", rock);
            ushort debris = Registered("ancient_debris", rock);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                int wx = cx * 16 + x, wz = cz * 16 + z;
                var climate = Climate(wx, wz);
                biomes[z * 16 + x] = climate.Biome;
                int roof = (int)(99 + _weird.Sample2(wx / 27.0, wz / 27.0) * 28);
                int floor = climate.Height;
                ushort surface = climate.Biome switch
                {
                    Biome.BasaltDeltas => Registered("basalt", rock),
                    Biome.SoulSandValley => Registered("soul_sand", rock),
                    Biome.CrimsonForest => Registered("crimson_nylium", rock),
                    Biome.WarpedForest => Registered("warped_nylium", rock),
                    _ => rock
                };
                for (int y = 0; y < ChunkColumn.Height; y++)
                {
                    ushort block = B.Air;
                    if (y == 0 || y == 127 || (y < 5 || y > 122) && Hash.Rand(wx, y, wz, Seed) < 0.45f) block = B.Bedrock;
                    else if (y <= floor || y >= roof)
                    {
                        block = y == floor ? surface : rock;
                        if (y > 5 && y < floor - 2 && _cheese.Sample(wx / 21.0, y / 14.0, wz / 21.0) > 0.34) block = B.Air;

                    }
                    else if (y <= 31) block = B.Lava;
                    else if (y == roof - 1 && Hash.Rand(wx, 6, wz, Seed) > 0.97f) block = glow;
                    if (block != B.Air) column.SetRaw(x, y, z, block);
                }
                if (floor > 32 && Hash.Rand(wx, 3, wz, Seed) > 0.90f)
                {
                    string cover = climate.Biome switch
                    {
                        Biome.CrimsonForest => "crimson_roots", Biome.WarpedForest => "warped_roots",
                        Biome.SoulSandValley => "soul_fire", _ => "fire"
                    };
                    column.SetRaw(x, floor + 1, z, Registered(cover, B.Air));
                }
            }
            NetherVeins(column,rock,quartz,gold,debris);
            NetherFungi(column);
            GenerateLandmarks(column);
            column.RecalcAll();
            return column;
        }
    }
}
