using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class WorldGen
    {
        private Biome SelectBiomeVariant(Biome common,in ColumnClimate c,int x,int z)
        {
            double patch=_detail.Sample2((x+93)/107.0,(z-127)/107.0);
            double region=_overhang.Sample(x/142.0,0,z/142.0);
            return common switch
            {
                Biome.Plains when patch>.15=>Biome.SunflowerPlains,
                Biome.Forest when patch>.11=>Biome.FlowerForest,
                Biome.BirchForest when patch>.08=>Biome.OldGrowthBirchForest,
                Biome.Taiga when patch>.08=>region>.04?Biome.OldGrowthSpruceTaiga:Biome.OldGrowthPineTaiga,
                Biome.Savanna when c.Mountain>.32f=>Biome.WindsweptSavanna,
                Biome.Mountains when c.Temperature>.48f&&c.Height>=93=>Biome.StonyPeaks,
                Biome.Mountains when patch<-.11=>Biome.WindsweptGravellyHills,
                Biome.Mountains when patch>.11=>Biome.WindsweptForest,
                Biome.Mountains=>Biome.WindsweptHills,
                Biome.SnowyPeaks when c.Height>=110=>c.Temperature<-.48f?Biome.FrozenPeaks:Biome.JaggedPeaks,
                Biome.SnowyPeaks when region<-.06=>Biome.Grove,
                Biome.SnowyPeaks=>Biome.SnowySlopes,
                Biome.SnowyPlains when c.Height<=64=>Biome.SnowyBeach,
                Biome.SnowyPlains when patch>.18=>Biome.IceSpikes,
                Biome.Meadow when patch>.065=>Biome.CherryGrove,
                Biome.Jungle when patch>.09=>Biome.BambooJungle,
                Biome.Jungle when patch<-.09=>Biome.SparseJungle,
                Biome.Swamp when c.Temperature>.36f=>Biome.MangroveSwamp,
                Biome.DarkForest when patch<-.14=>Biome.PaleGarden,
                Biome.Badlands when patch>.12=>Biome.ErodedBadlands,
                Biome.Badlands when patch<-.12=>Biome.WoodedBadlands,
                Biome.Ocean when c.Temperature>.145f=>Biome.LukewarmOcean,
                Biome.ColdOcean when c.Temperature<-.45f=>Biome.FrozenOcean,
                Biome.DeepOcean when c.Temperature<-.46f=>Biome.DeepFrozenOcean,
                Biome.DeepOcean when c.Temperature<-.18f=>Biome.DeepColdOcean,
                Biome.DeepOcean when c.Temperature>.26f=>Biome.DeepLukewarmOcean,
                Biome.Beach when c.Erosion<-.22f=>Biome.StonyShore,
                _=>common
            };
        }
    }
}
