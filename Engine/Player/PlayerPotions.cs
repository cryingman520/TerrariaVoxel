using System;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    public sealed partial class PlayerEntity
    {
        private readonly int[] _potionTime=new int[32], _potionRank=new int[32];
        public int PotionLevel(PotionKind kind) => _potionTime[(int)kind]>0?_potionRank[(int)kind]:0;

        public void ApplyPotion(int payload,float potency,int durationOverride=0)
        {
            PotionKind kind=Potions.Kind(payload);
            if(!Enum.IsDefined(kind)||kind<=PotionKind.Awkward||potency<=0) return;
            int level=Potions.Level(payload);
            if(kind==PotionKind.Healing) { Health=Math.Min(MaxHealth,Health+4*level*potency); return; }
            if(kind==PotionKind.Harming) { Damage(6*level*potency,"magic"); return; }
            int i=(int)kind, duration=durationOverride>0?durationOverride:(int)(Potions.Duration(payload)*potency);
            if(PotionLevel(kind)>level) return;
            _potionTime[i]=Math.Max(_potionTime[i],duration);
            _potionRank[i]=level;
        }

        private void TickPotions(VoxelWorld world)
        {
            for(int i=0;i<_potionTime.Length;i++) if(_potionTime[i]>0) _potionTime[i]--;
            int regen=PotionLevel(PotionKind.Regeneration);
            if(regen>0&&world.TickCount%(50>>(regen-1))==0) Health=Math.Min(MaxHealth,Health+1);
            int poison=PotionLevel(PotionKind.Poison);
            if(poison>0&&Health>1&&world.TickCount%(25>>(poison-1))==0) Damage(Math.Min(1,Health-1),"poison");
            if(PotionLevel(PotionKind.WaterBreathing)>0) WaterBreathingTicks=Math.Max(WaterBreathingTicks,2);
            if(PotionLevel(PotionKind.FireResistance)>0) FireTicks=0;
        }

        public void ClearPotions()
        {
            Array.Clear(_potionTime);
            Array.Clear(_potionRank);
            PoisonTicks = WitherTicks = SlownessTicks = LevitationTicks = 0;
            MiningFatigueTicks = DarknessTicks = WaterBreathingTicks = DolphinsGraceTicks = 0;
        }

        public int[] StorePotions()
        {
            int[] data=new int[_potionTime.Length*2];
            for(int i=0;i<_potionTime.Length;i++) { data[i*2]=_potionTime[i];data[i*2+1]=_potionRank[i]; }
            return data;
        }

        public void LoadPotions(int[] data)
        {
            for(int i=0;i<_potionTime.Length&&i*2+1<data.Length;i++)
            {
                _potionTime[i]=Math.Clamp(data[i*2],0,240000);
                _potionRank[i]=Math.Clamp(data[i*2+1],0,2);
            }
        }
    }
}
