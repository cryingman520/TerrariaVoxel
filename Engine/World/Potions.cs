using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum PotionKind : byte
    {
        Water, Awkward, Swiftness, Slowness, Strength, Weakness, Healing, Harming, Poison, Regeneration,
        FireResistance, WaterBreathing, NightVision, Invisibility, Leaping, SlowFalling, Resistance, Haste
    }

    public static class Potions
    {
        public const int Extended=32, Strong=64;
        public static PotionKind Kind(int payload) => (PotionKind)(payload&31);
        public static bool IsBottle(string name) => name is "potion" or "splash_potion" or "lingering_potion";
        public static int Level(int payload) => (payload&Strong)!=0?2:1;
        public static string DisplayName(int payload) => Kind(payload) + ((payload&Strong)!=0?" II":(payload&Extended)!=0?" (extended)":"");

        public static int Duration(int payload)
        {
            int basic=Kind(payload) switch
            {
                PotionKind.Poison or PotionKind.Regeneration=>900,
                PotionKind.Weakness or PotionKind.Slowness or PotionKind.SlowFalling=>1800,
                _=>3600
            };
            return (payload&Extended)!=0 ? (int)(basic*2.6667f) :
                (payload&Strong)!=0 ? basic/2 : basic;
        }

        public static ItemStack Brew(ItemStack bottle,string ingredient)
        {
            string name=bottle.Def?.Name;
            if(!IsBottle(name)||string.IsNullOrEmpty(ingredient)) return default;
            if(name=="potion"&&ingredient=="gunpowder") return new ItemStack(Items.IdOf("splash_potion"),1,payload:bottle.Payload);
            if(name=="splash_potion"&&ingredient=="dragon_breath") return new ItemStack(Items.IdOf("lingering_potion"),1,payload:bottle.Payload);
            int payload=bottle.Payload;
            PotionKind kind=Kind(payload);
            int result=-1;
            if(kind==PotionKind.Water)
                result=ingredient switch {"nether_wart"=>(int)PotionKind.Awkward,"fermented_spider_eye"=>(int)PotionKind.Weakness,_=>-1};
            else if(kind==PotionKind.Awkward)
                result=ingredient switch
                {
                    "sugar"=>(int)PotionKind.Swiftness, "blaze_powder"=>(int)PotionKind.Strength,
                    "glistering_melon_slice"=>(int)PotionKind.Healing,"spider_eye"=>(int)PotionKind.Poison,
                    "ghast_tear"=>(int)PotionKind.Regeneration,"magma_cream"=>(int)PotionKind.FireResistance,
                    "pufferfish"=>(int)PotionKind.WaterBreathing,"golden_carrot"=>(int)PotionKind.NightVision,
                    "rabbit_foot"=>(int)PotionKind.Leaping,"phantom_membrane"=>(int)PotionKind.SlowFalling, _=>-1
                };
            else if(ingredient=="fermented_spider_eye")
                result=(kind switch
                {
                    PotionKind.Swiftness or PotionKind.Leaping=>PotionKind.Slowness,
                    PotionKind.Healing or PotionKind.Poison=>PotionKind.Harming,
                    PotionKind.NightVision=>PotionKind.Invisibility,_=>PotionKind.Water
                }) is PotionKind changed && changed!=PotionKind.Water ? (int)changed|(payload&Strong) : -1;
            else if(ingredient=="redstone"&&(payload&(Strong|Extended))==0&&kind is not (PotionKind.Healing or PotionKind.Harming))
                result=payload|Extended;
            else if(ingredient=="glowstone_dust"&&(payload&(Strong|Extended))==0&&kind is
                (PotionKind.Swiftness or PotionKind.Slowness or PotionKind.Strength or PotionKind.Poison or PotionKind.Regeneration or PotionKind.Leaping or PotionKind.Healing or PotionKind.Harming))
                result=payload|Strong;
            return result<0 ? default : new ItemStack(bottle.Id,1,payload:result);
        }
    }

    public sealed class BrewingStand
    {
        public readonly ItemStack[] Slots=new ItemStack[5];
        public int Fuel, Remaining, IngredientId;

        public bool Tick()
        {
            var ingredient=Slots[3];
            bool valid=false;
            for(int i=0;i<3;i++) valid|=!Potions.Brew(Slots[i],ingredient.Def?.Name).IsEmpty;
            if(Remaining>0)
            {
                if(!valid||IngredientId!=ingredient.Id) { Remaining=0; return false; }
                if(--Remaining>0) return false;
                for(int i=0;i<3;i++)
                {
                    ItemStack result=Potions.Brew(Slots[i],ingredient.Def.Name);
                    if(!result.IsEmpty) Slots[i]=result;
                }
                Slots[3]=ingredient.WithCount(ingredient.Count-1);
                return true;
            }
            if(!valid) return false;
            if(Fuel<=0 && Slots[4].Def?.Name=="blaze_powder")
            {
                Slots[4]=Slots[4].WithCount(Slots[4].Count-1);
                Fuel=20;
            }
            if(Fuel<=0) return false;
            Fuel--;
            IngredientId=ingredient.Id;
            Remaining=400;
            return false;
        }
    }
}
