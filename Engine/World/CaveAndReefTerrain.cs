using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class WorldGen
    {
        public Biome? CaveBiome(int x,int y,int z)
        {
            if(Nether||End||y<10||y>46) return null;
            double climate=_humidity.Sample2((x+381)/88.0,(z-154)/88.0);
            double form=_weird.Sample2((x-248)/115.0,(z+452)/115.0);
            if(y<=29&&form<-.16&&climate<.13) return Biome.DeepDark;
            if(climate>.11) return Biome.LushCaves;
            if(form>.13&&climate<.15) return Biome.DripstoneCaves;
            return null;
        }

        private void DecorateCaveBiomesAndReefs(ChunkColumn chunk,int[] heights,Biome[] surface)
        {
            ushort moss=Registered("moss_block",B.Grass), sculk=Registered("sculk",B.Stone);
            ushort dripstone=Registered("dripstone_block",B.Stone), point=Registered("pointed_dripstone",B.Air);
            ushort sensor=Registered("sculk_sensor",sculk), shrieker=Registered("sculk_shrieker",sculk);
            ushort vines=Registered("cave_vines",B.Air), bloom=Registered("spore_blossom",B.Air);
            ushort leaf=Registered("small_dripleaf",B.ShortGrass);
            string[] corals={"tube","brain","bubble","fire","horn"};
            for(int z=0;z<16;z++)
            for(int x=0;x<16;x++)
            {
                int wx=chunk.CX*16+x,wz=chunk.CZ*16+z;
                if(surface[z*16+x]==Biome.WarmOcean)
                {
                    int y=heights[z*16+x];
                    float hue=Hash.Rand(wx,3,wz,Seed^0x196F);
                    double density=_detail.Sample2((wx-56)/13.0,(wz+51)/13.0);
                    if(y>=27&&y<=60&&density>.06&&hue>.25f&&chunk.Get(x,y+1,z)==B.Water)
                    {
                        string coral=corals[Math.Min(corals.Length-1,(int)(Hash.Rand(wx,9,wz,Seed)*corals.Length))];
                        chunk.SetRaw(x,y,z,Registered(coral+"_coral_block",B.Stone));
                        if(hue>.62f) chunk.SetRaw(x,y+1,z,Registered(coral+"_coral",B.Water));
                        else if(hue>.49f) chunk.SetRaw(x,y+1,z,Registered(coral+"_coral_fan",B.Water));
                    }
                }
                Biome? baseCave=CaveBiome(wx,27,wz);
                if(baseCave==null) continue;
                for(int y=12;y<Math.Min(45,heights[z*16+x]-6);y++)
                {
                    if(chunk.Get(x,y,z)!=B.Air) continue;
                    ushort below=chunk.Get(x,y-1,z), above=chunk.Get(x,y+1,z);
                    float roll=Hash.Rand(wx,y,wz,Seed^0xC8E);
                    bool floor=below!=B.Bedrock&&Blocks.IsOpaque(below);
                    bool ceiling=above!=B.Bedrock&&Blocks.IsOpaque(above);
                    if(baseCave==Biome.DeepDark && y<29 && floor&&roll>.21)
                    {
                        chunk.SetRaw(x,y-1,z,sculk);
                        if(roll>.983f) chunk.SetRaw(x,y,z,shrieker,1);
                        else if(roll>.94f) chunk.SetRaw(x,y,z,sensor);
                    }
                    else if(baseCave==Biome.LushCaves)
                    {
                        if(floor&&roll>.32f)
                        {
                            chunk.SetRaw(x,y-1,z,roll>.91f?B.Clay:moss);
                            if(roll>.95f) chunk.SetRaw(x,y,z,B.Water);
                            else if(roll>.86f) chunk.SetRaw(x,y,z,leaf);
                        }
                        if(ceiling&&roll<.18f)
                        {
                            chunk.SetRaw(x,y,z,roll<.027f?bloom:vines,1);
                            if(y>13&&roll>.09f&&chunk.Get(x,y-1,z)==B.Air) chunk.SetRaw(x,y-1,z,vines);
                        }
                    }
                    else if(baseCave==Biome.DripstoneCaves)
                    {
                        if(floor&&roll>.60f)
                        {
                            chunk.SetRaw(x,y-1,z,dripstone);
                            if(roll>.82f) chunk.SetRaw(x,y,z,point);
                        }
                        if(ceiling&&roll<.25f)
                        {
                            chunk.SetRaw(x,y+1,z,dripstone);
                            if(roll<.12f) chunk.SetRaw(x,y,z,point,1);
                        }
                    }
                }
            }
        }
    }
}
