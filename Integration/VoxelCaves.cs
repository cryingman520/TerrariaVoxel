using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public int SculkWarnings, SculkCooldown, SculkForget;
        private void TickSculk()
        {
            if(SculkCooldown>0) SculkCooldown--;
            if(SculkForget>0&&--SculkForget==0) SculkWarnings=0;
            if(DimensionIndex!=0 || Player.Pos.Y>43 || Player.Sneaking || World.TickCount%8!=0) return;
            if(Player.Sprinting || !Player.OnGround || Vector3.DistanceSquared(Player.PrevPos,Player.Pos)>.008f)
                MakeSculkNoise(Player.Pos);
        }

        private void MakeSculkNoise(Vector3 pos)
        {
            if(DimensionIndex!=0 || pos.Y>47) return;
            Mobs.LastNoise=pos;
            Mobs.LastNoiseTime=Mobs.GameTime;
            if(SculkCooldown>0) return;
            int cx=(int)MathF.Floor(pos.X),cy=(int)MathF.Floor(pos.Y),cz=(int)MathF.Floor(pos.Z);
            for(int dy=-4;dy<=4;dy++)
            for(int dz=-8;dz<=8;dz++)
            for(int dx=-8;dx<=8;dx++)
            {
                if(dx*dx+dy*dy+dz*dz>81) continue;
                int x=cx+dx,y=cy+dy,z=cz+dz;
                if(Blocks.Get(World.GetBlock(x,y,z)).Name!="sculk_shrieker"||World.GetMeta(x,y,z)!=1) continue;
                if(!MobManager.LineOfSight(World,pos+Vector3.UnitY*.8f,new Vector3(x+.5f,y+1.11f,z+.5f))) continue;
                PlaySoundAt?.Invoke("block.sculk_shrieker.shriek",new Vector3(x+.5f,y+.2f,z+.5f));
                SculkCooldown=200; SculkForget=12000;
                ApplyAdventureStatus("darkness",230);
                if(++SculkWarnings<4||Mobs.Mobs.Exists(m=>m.Kind==MobKind.Warden&&!m.Dead&&!m.Removed
                    &&Vector3.DistanceSquared(pos,m.Pos)<48*48)) return;
                for(int attempt=0;attempt<12;attempt++)
                {
                    var at=pos+new Vector3(_rng.Next(-6,7),0,_rng.Next(-6,7));
                    if(BoxPhysics.IntersectsTerrain(World,at,.45f,2.9f)) continue;
                    Mobs.Mobs.Add(new Mob(MobKind.Warden,at,0f) { Persistent=true, WardenState=WardenActivity.Emerge });
                    PlaySoundAt?.Invoke("entity.warden.emerge",at);
                    return;
                }
                return;
            }
        }

        private void ApplyAdventureStatus(string status,int ticks)
        {
            switch(status)
            {
                case "poison": Player.PoisonTicks=Math.Max(Player.PoisonTicks,ticks); break;
                case "wither": case "dragon_breath": Player.WitherTicks=Math.Max(Player.WitherTicks,ticks); break;
                case "slowness": Player.SlownessTicks=Math.Max(Player.SlownessTicks,ticks); break;
                case "levitation": Player.LevitationTicks=Math.Max(Player.LevitationTicks,ticks); break;
                case "mining_fatigue": Player.MiningFatigueTicks=Math.Max(Player.MiningFatigueTicks,ticks); break;
                case "darkness": Player.DarknessTicks=Math.Max(Player.DarknessTicks,ticks); break;
                case "wind_burst": Player.Vel.Y=Math.Max(Player.Vel.Y,.45f);break;
                case "dolphins_grace": Player.DolphinsGraceTicks=Math.Max(Player.DolphinsGraceTicks,ticks); break;
            }
        }
    }
}
