using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public int BadOmenTicks, RaidWarningTicks, RaidWave, RaidCooldown, HeroTicks, RaidAge;
        public Point3 RaidCenter;
        public bool RaidActive => RaidWave>0 || RaidWarningTicks>0;
        public const int RaidWaves = 5;
        public int RaidWaveLimit => Difficulty switch { VoxelDifficulty.Easy=>3,VoxelDifficulty.Hard=>7,_=>RaidWaves };

        private bool TryDrinkOmen()
        {
            if (Inv.Held.Def?.Name != "ominous_bottle")
                return false;
            Inv.ConsumeHeld();
            BadOmenTicks = 120000;
            PlaySound?.Invoke("eat");
            AddChat("Bad Omen. Entering a village can start a raid.");
            return true;
        }

        private void TickRaids()
        {
            if (HeroTicks > 0) HeroTicks--;
            if (BadOmenTicks > 0) BadOmenTicks--;
            if (DimensionIndex != 0) return;
            if(Difficulty==VoxelDifficulty.Peaceful)
            {
                if(RaidActive) EndRaid(false);
                return;
            }
            if (!RaidActive)
            {
                if (BadOmenTicks > 0 && World.TickCount % 15 == 0)
                {
                    var villager = Mobs.Mobs.Find(m => m.Kind == MobKind.Villager && !m.Dead && m.Home.HasValue &&
                        Vector3.DistanceSquared(m.Pos, Player.Pos) < 24f * 24f);
                    if (villager != null)
                    {
                        RaidCenter = new Point3((int)villager.Pos.X, (int)villager.Pos.Y, (int)villager.Pos.Z);
                        RaidWarningTicks = 600;
                        BadOmenTicks = 0;
                        AddChat("Raid Omen. The first wave is gathering.");
                    }
                }
                if (World.TickCount > 90000 && World.TickCount % 12000 == 440 && _rng.Next(5) == 0 && Daylight > .55f)
                    SpawnPatrol();
                return;
            }

            if (RaidWarningTicks > 0)
            {
                if (--RaidWarningTicks > 0) return;
                if (SpawnRaidWave(1)) { RaidWave=1; RaidAge=0; }
                else RaidWarningTicks=20;
                return;
            }
            if (++RaidAge > 48000)
            {
                EndRaid(false);
                return;
            }
            if (Mobs.Mobs.Exists(m => m.Kind == MobKind.Villager && !m.Dead &&
                Vector3.DistanceSquared(m.Pos, RaidCenter.ToVector3()) < 42f * 42f) == false)
            {
                EndRaid(false);
                return;
            }
            if (Mobs.Mobs.Exists(m=>m.RaidMember && !m.Dead && !m.Removed))
            {
                RaidCooldown=80;
                return;
            }
            if (RaidWave >= RaidWaveLimit) { EndRaid(true); return; }
            if (RaidCooldown > 0) { RaidCooldown--; return; }
            if (SpawnRaidWave(RaidWave+1)) RaidWave++;
            else RaidCooldown=20;
        }

        private bool SpawnRaidWave(int wave)
        {
            if (!TryRaidPosition(RaidCenter,30,44,out Vector3 start) && !TryRaidPosition(RaidCenter,16,30,out start)) return false;
            MobKind[][] waves =
            {
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Pillager, MobKind.Vindicator },
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Pillager, MobKind.Vindicator, MobKind.Vindicator },
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Witch, MobKind.Vindicator, MobKind.Ravager },
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Vindicator, MobKind.Vindicator, MobKind.Witch, MobKind.Evoker },
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Vindicator, MobKind.Vindicator, MobKind.Evoker, MobKind.Witch, MobKind.Ravager },
                new[] { MobKind.Pillager, MobKind.Vindicator, MobKind.Vindicator, MobKind.Evoker, MobKind.Witch, MobKind.Ravager },
                new[] { MobKind.Pillager, MobKind.Pillager, MobKind.Vindicator, MobKind.Vindicator, MobKind.Evoker, MobKind.Evoker, MobKind.Ravager, MobKind.Ravager },
            };
            int count=0;
            foreach (MobKind kind in waves[wave-1])
            {
                Vector3 point=start+new Vector3(_rng.Next(-4,5),0,_rng.Next(-4,5));
                int px=(int)MathF.Floor(point.X), pz=(int)MathF.Floor(point.Z);
                int py=World.HeightAt(px,pz);
                point=new Vector3(px+.5f,py+.01f,pz+.5f);
                if(py<62||!SafeRaidFeet(point,kind)) point=start;
                if(!SafeRaidFeet(point,kind)) continue;
                Mobs.Mobs.Add(new Mob(kind,point,_rng.NextSingle()*MathHelper.TwoPi)
                { Persistent=true, Captain=count++==0, RaidMember=true, Aggressive=true, Targeting=true });
            }
            if(count==0) return false;
            PlaySoundAt?.Invoke("event.raid.horn",start);
            AddChat($"Raid wave {wave}/{RaidWaveLimit}");
            RaidCooldown=80;
            return true;
        }

        private void SpawnPatrol()
        {
            int x=(int)MathF.Floor(Player.Pos.X),z=(int)MathF.Floor(Player.Pos.Z);
            foreach(var village in World.Gen.VillagesNear(x,z))
                if(Math.Abs(x-village.X)<54&&Math.Abs(z-village.Z)<54) return;
            if(!TryRaidPosition(new Point3(x,(int)Player.Pos.Y,z),24,45,out Vector3 point)) return;
            for(int i=0;i<3;i++)
                Mobs.Mobs.Add(new Mob(MobKind.Pillager,point+new Vector3(i*.65f,0,0),0) { Captain=i==0 });
        }

        private bool TryRaidPosition(Point3 center,int min,int max,out Vector3 at)
        {
            for(int attempts=0;attempts<24;attempts++)
            {
                float angle=_rng.NextSingle()*MathHelper.TwoPi;
                int radius=_rng.Next(min,max+1);
                int x=center.X+(int)(radius*MathF.Cos(angle)),z=center.Z+(int)(radius*MathF.Sin(angle));
                if(!World.IsFinal(x>>4,z>>4)) continue;
                int y=World.HeightAt(x,z);
                at=new Vector3(x+.5f,y+.01f,z+.5f);
                if(y is >= 62 and < 120 && SafeRaidFeet(at,MobKind.Pillager)) return true;
            }
            at=default;
            return false;
        }

        private bool SafeRaidFeet(Vector3 at,MobKind kind)
        {
            var info=MobInfo.Of(kind);
            return World.GetFluid((int)MathF.Floor(at.X),(int)at.Y,(int)MathF.Floor(at.Z))==B.Air &&
                !BoxPhysics.IntersectsTerrain(World,at,info.Width*.5f,info.Height);
        }

        private void EndRaid(bool won)
        {
            RaidWarningTicks=RaidWave=RaidCooldown=RaidAge=0;
            foreach(var mob in Mobs.Mobs)
            {
                if(!mob.RaidMember) continue;
                mob.RaidMember=false; mob.Persistent=false;
            }
            if(won)
            {
                HeroTicks=48000;
                SpawnExperience(Player.Pos+Vector3.UnitY,24);
                AddChat("Raid defeated. Hero of the Village.");
            }
            else AddChat("The village lost the raid.");
        }
    }
}
