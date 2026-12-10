using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        public int EndDragonHealth => (int)(Mobs.Find(m=>m.Kind==MobKind.EnderDragon&&!m.Dead)?.Health ?? 0f);
        public Vector3? LastNoise;
        public long LastNoiseTime;
        public bool EndWon;

        private bool ContentMobBehavior(VoxelWorld world, PlayerEntity player, Mob mob)
        {
            if(mob.Kind<MobKind.Pillager) return false;
            if(mob.Kind==MobKind.EndCrystal) return true;
            Vector3 eye=mob.Pos+Vector3.UnitY*mob.Info.EyeHeight;
            Vector3 target=player.Pos+Vector3.UnitY*player.EyeHeight;
            Vector3 delta=target-eye;
            float distance=delta.Length();
            bool alive=player.Health>0f;
            bool CanSee() => alive&&distance<Math.Max(18,mob.Info.FollowRange)&&LineOfSight(world,eye,target);
            if(mob.Kind==MobKind.EnderDragon)
            {
                double angle=mob.Age*.021;
                bool dive=mob.Age%420>=305;
                Vector3 waypoint=new((float)Math.Cos(angle)*41f,88f+(float)Math.Sin(angle*2.2)*8f,(float)Math.Sin(angle)*41f);
                if(dive&&alive) waypoint=player.Pos+new Vector3(0,3.3f,0);
                Vector3 motion=waypoint-mob.Pos;
                if(motion.LengthSquared()>.5f) mob.Vel=Vector3.Lerp(mob.Vel,Vector3.Normalize(motion)*(dive ? .78f : .57f),.075f);
                else mob.Vel*=.93f;
                mob.Yaw=MathF.Atan2(mob.Vel.X,-mob.Vel.Z);
                mob.LookYaw=mob.Yaw;
                if(mob.Age%10==0&&mob.Health<mob.Info.MaxHealth &&
                    Mobs.Exists(crystal=>crystal.Kind==MobKind.EndCrystal&&!crystal.Dead&&Vector3.DistanceSquared(crystal.Pos,mob.Pos)<65*65))
                    mob.Health=Math.Min(mob.Info.MaxHealth,mob.Health+1);
                if(dive&&alive&&distance<6f&&mob.AttackCooldown==0)
                {
                    HurtPlayer?.Invoke(10,mob.Pos,"mob:Ender Dragon"); mob.AttackCooldown=20;
                }
                else if(distance>10&&mob.Age%100==0&&CanSee())
                    FireAdventureBolt(mob,player,eye,delta,6,"dragon_breath",80,.48f);
                return true;
            }
            if(mob.Kind==MobKind.Allay)
            {
                if(mob.Tamed&&mob.HeldCollectionId>0&&mob.Age%12==0&&Entities!=null)
                {
                    ItemEntity found=null;
                    float best=80f;
                    foreach(var entity in Entities.Entities)
                    {
                        if(entity is not ItemEntity item || item.Removed || item.PickupDelay>0 || item.Stack.Id!=mob.HeldCollectionId) continue;
                        float dist=Vector3.DistanceSquared(mob.Pos,item.Pos);
                        if(dist<best) { best=dist; found=item; }
                    }
                    if(found!=null)
                    {
                        if(best<1.5f&&distance<14f)
                        {
                            found.Pos=player.Pos+Vector3.UnitY*.85f;
                            found.Vel=Vector3.Zero;
                        }
                        else if(best>.01f) mob.Vel+=Vector3.Normalize(found.Pos-mob.Pos)*.07f;
                    }
                }
                if(mob.Tamed&&alive&&distance>3f)
                    mob.Vel+=Vector3.Normalize(delta)*.035f;
                else mob.Vel+=new Vector3(MathF.Cos(mob.Age*.12f)*.016f,MathF.Sin(mob.Age*.18f)*.011f,MathF.Sin(mob.Age*.12f)*.016f);
                return true;
            }
            if(mob.Kind==MobKind.Vex)
            {
                if(mob.Age>660) { mob.Removed=true; return true; }
                mob.Targeting=alive&&distance<24f&&distance>.01f;
                if (mob.Targeting) mob.Vel+=Vector3.Normalize(delta)*.058f;
                if(distance<1.3f&&alive&&mob.AttackCooldown==0)
                { HurtPlayer?.Invoke(5,mob.Pos,"mob:Vex"); mob.AttackCooldown=18;mob.AttackAnim=0; }
                return true;
            }
            if(mob.RaidMember && distance>12f && mob.Kind is not (MobKind.Witch or MobKind.Evoker))
            {
                var resident=Mobs.Find(m=>m.Kind==MobKind.Villager&&!m.Dead&&Vector3.DistanceSquared(m.Pos,mob.Pos)<45*45);
                if(resident!=null)
                {
                    Navigate(world,mob,resident.Pos);
                    if(mob.AttackCooldown==0&&Vector3.DistanceSquared(mob.Pos,resident.Pos)<4.5f)
                    {
                        Hurt(resident,mob.Info.AttackDamage,mob.Pos,.4f);
                        mob.AttackCooldown=22;
                    }
                    return true;
                }
            }
            if(mob.Kind==MobKind.Piglin && PlayerWearsGold && !mob.Aggressive)
            {
                AiPassiveStroll(world,player,mob);
                return true;
            }
            if(mob.Info.Aquatic && (mob.InWater||mob.Kind!=MobKind.Drowned))
            {
                TickAquatic(world,player,mob,delta,distance,mob.Info.Hostile&&CanSee());
                return true;
            }
            if(mob.Kind==MobKind.Shulker)
            {
                mob.ShellOpen=distance<16&&CanSee();
                if(mob.HurtTime==9&&mob.Health<15&&R.Next(4)==0) RelocateShulker(world,mob);
                if(mob.ShellOpen&&mob.AttackCooldown==0)
                {
                    FireAdventureBolt(mob,player,eye,delta,4,"levitation",200,.31f);
                    mob.AttackCooldown=50+R.Next(30);
                }
                return true;
            }
            if (mob.Kind==MobKind.Warden)
            {
                TickWarden(world,player,mob);
                return true;
            }
            if(mob.Kind is MobKind.Evoker or MobKind.Witch)
            {
                if(!CanSee()) { AiPassiveStroll(world,player,mob); return true; }
                if(distance>11) Navigate(world,mob,player.Pos);
                else mob.MoveTarget=null;
                if(mob.AttackCooldown>0) return true;
                mob.AttackCooldown=mob.Kind==MobKind.Evoker?55:42;
                if (mob.Kind==MobKind.Evoker) mob.SpellTicks=20;
                else mob.AttackAnim=0;
                if(mob.Kind==MobKind.Witch&&mob.Health<12&&R.Next(3)==0)
                { mob.Health=Math.Min(26,mob.Health+4); mob.SpellTicks=20; Sound?.Invoke("entity.witch.drink",mob.Pos); return true; }
                if(mob.Kind==MobKind.Evoker&&R.Next(3)==0&&Mobs.Count<65)
                {
                    for(int i=-1;i<=1;i+=2) Mobs.Add(new Mob(MobKind.Vex,mob.Pos+new Vector3(i,2,0),mob.Yaw));
                    return true;
                }
                string effect=mob.Kind==MobKind.Witch?(R.Next(2)==0?"poison":"slowness"):"evoker_fangs";
                FireAdventureBolt(mob,player,eye,delta,mob.Kind==MobKind.Witch?3:6,effect,140,.50f);
                return true;
            }
            if(mob.Kind==MobKind.WitherSkeleton&&distance<2.2f&&mob.AttackCooldown==0&&CanSee())
            {
                HurtPlayer?.Invoke(mob.Info.AttackDamage,mob.Pos,"mob:Wither Skeleton");
                ApplyStatus?.Invoke("wither",200);
                mob.AttackCooldown=20;
                mob.AttackAnim=0;
                return true;
            }
            return false;
        }

        private void FireAdventureBolt(Mob source,PlayerEntity target,Vector3 start,Vector3 direction,float damage,
            string effect,int duration,float speed)
        {
            if(direction.LengthSquared()<.001f) return;
            source.AttackAnim=0;
            Vector3 unit=Vector3.Normalize(direction);
            Entities?.Entities.Add(new AdventureBolt(start+unit*(source.HalfW+.08f),unit*speed,target,effect,(at)=>
            {
                HurtPlayer?.Invoke(damage,start,"mob:"+source.Kind);
                if(duration>0) ApplyStatus?.Invoke(effect,duration);
            }));
            Sound?.Invoke(effect switch
            {
                "wind_burst"=>"entity.breeze.shoot","wither"=>"entity.wither.shoot","levitation"=>"entity.shulker.shoot","dragon_breath"=>"entity.ender_dragon.shoot",
                "evoker_fangs"=>"entity.evoker.cast_spell",_=>"entity.witch.throw"
            },start);
        }

        private void RelocateShulker(VoxelWorld world,Mob mob)
        {
            for(int i=0;i<10;i++)
            {
                Vector3 candidate=mob.Pos+new Vector3(R.Next(-7,8),R.Next(-3,4),R.Next(-7,8));
                int x=(int)MathF.Floor(candidate.X),y=(int)MathF.Floor(candidate.Y),z=(int)MathF.Floor(candidate.Z);
                if(!world.HasColumn(x>>4,z>>4)||!Blocks.IsSolid(world.GetBlock(x,y-1,z))||!SpaceFree(world,candidate,mob.Info)) continue;
                mob.Pos=mob.PrevPos=candidate;
                Sound?.Invoke("entity.shulker.teleport",candidate);
                return;
            }
        }

        private void TickGuardian(Mob mob, PlayerEntity player, float distance, bool hasSight)
        {
            mob.Targeting=hasSight;
            bool canBeam=hasSight && distance<14f && (mob.Kind==MobKind.ElderGuardian || distance>3f);
            if (mob.Gesture==MobGesture.Beam)
            {
                if (!canBeam)
                {
                    mob.Gesture=MobGesture.None;
                    mob.GestureTicks=0;
                    return;
                }
                mob.GestureTarget=player.Pos+Vector3.UnitY*(player.Height*.5f);
                mob.Vel*=.75f;
                if (mob.GestureTicks==1)
                {
                    HurtPlayer?.Invoke(mob.Info.AttackDamage,mob.Pos,"mob:Guardian");
                    mob.AttackCooldown=20;
                }
                return;
            }
            if (!canBeam || mob.AttackCooldown!=0) return;
            mob.StartGesture(MobGesture.Beam,mob.Kind==MobKind.ElderGuardian ? 61 : 81);
            mob.GestureTarget=player.Pos+Vector3.UnitY*(player.Height*.5f);
            Sound?.Invoke("entity.guardian.attack",mob.Pos);
        }

        private void TickAquatic(VoxelWorld world,PlayerEntity player,Mob mob,Vector3 delta,float distance,bool see)
        {
            if (!mob.InWater)
            {
                if (mob.Kind==MobKind.Pufferfish) mob.ShellOpen=false;
                if (mob.Kind is MobKind.Guardian or MobKind.ElderGuardian)
                    TickGuardian(mob,player,distance,false);
                if(mob.Kind!=MobKind.Turtle&&++mob.BreathTicks>100&&mob.Age%20==0) Hurt(mob,1f,null,0);
                if(mob.Age%12==0&&mob.OnGround) { mob.Vel.Y=.18f; mob.Vel.X=(float)R.NextDouble()*.15f-.075f; }
                return;
            }
            mob.BreathTicks=0;
            bool guardian=mob.Kind is MobKind.Guardian or MobKind.ElderGuardian;
            bool drowned=mob.Kind==MobKind.Drowned;
            if (guardian && mob.Kind==MobKind.ElderGuardian && distance<40f && mob.Age%600==1)
                ApplyStatus?.Invoke("mining_fatigue",6000);
            if (guardian)
            {
                TickGuardian(mob,player,distance,see);
                if (see) return;
            }
            if (drowned && see)
            {
                mob.Targeting=true;
                mob.Yaw=RotLerp(mob.Yaw,MathF.Atan2(delta.X,-delta.Z),.30f);
                if (distance>2.4f && distance>.01f) mob.Vel+=Vector3.Normalize(delta)*.029f;
                if (mob.AttackCooldown==0 && distance<1.8f)
                {
                    HurtPlayer?.Invoke(mob.Info.AttackDamage,mob.Pos,"mob:Drowned");
                    mob.AttackCooldown=26;
                    mob.AttackAnim=0;
                }
                if (mob.Weapon.Def?.Name=="trident" && mob.AttackCooldown==0 && distance is >3f and <14f &&
                    (mob.Age+mob.Pos.GetHashCode())%38==0)
                {
                    FireAdventureBolt(mob,player,mob.Pos+Vector3.UnitY*1.45f,delta,6,"trident",0,.78f);
                    mob.AttackCooldown=60;
                }
                return;
            }
            if (mob.Kind==MobKind.Pufferfish)
            {
                mob.ShellOpen=player.Health>0f && distance<2.5f;
                if (mob.ShellOpen && mob.VisualOpen>.2f && distance<1.3f && mob.AttackCooldown==0)
                {
                    HurtPlayer?.Invoke(2,mob.Pos,"mob:Pufferfish");
                    ApplyStatus?.Invoke("poison",110);
                    mob.AttackCooldown=45;
                }
            }
            if(mob.Kind==MobKind.Dolphin&&player.InWater&&distance<8)
            {
                ApplyStatus?.Invoke("dolphins_grace",100);
                if(distance>2f) mob.Vel+=Vector3.Normalize(delta)*.033f;
            }
            if(mob.Kind==MobKind.Axolotl && mob.Age%25==0)
            {
                var prey=Mobs.Find(other=>!other.Dead&&(other.Kind is MobKind.Cod or MobKind.Salmon or MobKind.Drowned)
                    &&Vector3.DistanceSquared(other.Pos,mob.Pos)<16f);
                if(prey!=null)
                {
                    Vector3 approach=prey.Pos-mob.Pos;
                    if(approach.LengthSquared()<1.5f) Hurt(prey,2,mob.Pos,.1f);
                    else mob.Vel+=Vector3.Normalize(approach)*.13f;
                }
            }

            if(mob.MoveTarget==null||mob.Age%40==0||Vector3.DistanceSquared(mob.MoveTarget.Value,mob.Pos)<.5f)
            {
                mob.MoveTarget=null;
                for(int i=0;i<6;i++)
                {
                    Vector3 at=mob.Pos+new Vector3(R.Next(-7,8),R.Next(-3,4),R.Next(-7,8));
                    if(world.IsSubmerged(at,B.Water)) { mob.MoveTarget=at; break; }
                }
            }
            if (mob.MoveTarget is Vector3 goal)
            {
                Vector3 d=goal-mob.Pos;
                if (d.LengthSquared()>.05f) mob.Vel+=Vector3.Normalize(d)*mob.Info.Speed*.29f;
            }
            if (!world.IsSubmerged(mob.Pos+mob.Vel*4f,B.Water)) mob.Vel*=.4f;
            if(mob.Vel.LengthSquared()>.001f) mob.Yaw=MathF.Atan2(mob.Vel.X,-mob.Vel.Z);
        }

        private void SpawnWaterLife(VoxelWorld world,PlayerEntity player)
        {
            if(GameTime%24!=3||Mobs.FindAll(m=>m.Info.Aquatic&&!m.Dead).Count>=28) return;
            for(int i=0;i<6;i++)
            {
                Vector3 pos=player.Pos+new Vector3(R.Next(-43,44),0,R.Next(-43,44));
                float dist=Vector3.DistanceSquared(pos,player.Pos);
                if(dist<14*14||dist>60*60) continue;
                int x=(int)MathF.Floor(pos.X), z=(int)MathF.Floor(pos.Z);
                if(!world.IsFinal(x>>4,z>>4)) continue;
                Biome biome=world.BiomeAt(x,z);
                int y=R.Next(44,64);
                if(player.Pos.Y<45 && R.Next(2)==0) y=Math.Max(12,(int)player.Pos.Y+R.Next(-12,13));
                if (world.GetFluid(x,y,z)!=B.Water||world.GetFluid(x,y+1,z)!=B.Water) continue;
                bool ocean=BiomeInfo.IsOcean(biome);
                int roll=R.Next(100);
                MobKind kind=y<38?(roll<56?MobKind.GlowSquid:MobKind.Axolotl):ocean?roll switch
                {
                    <12=>MobKind.Drowned,<22=>MobKind.Squid,<29=>MobKind.Dolphin,<35=>MobKind.Turtle,
                    <48 when biome==Biome.WarmOcean=>MobKind.Pufferfish,<75 when biome==Biome.WarmOcean=>MobKind.TropicalFish,
                    _=>biome==Biome.ColdOcean?MobKind.Salmon:MobKind.Cod
                }:roll<25?MobKind.Drowned:MobKind.Salmon;
                Mobs.Add(new Mob(kind,new Vector3(x+.5f,y+.2f,z+.5f),0));
                if(kind is MobKind.Cod or MobKind.Salmon or MobKind.TropicalFish)
                    for(int fish=1;fish<3;fish++)
                        if(world.GetFluid(x+fish,y,z)==B.Water)
                            Mobs.Add(new Mob(kind,new Vector3(x+fish+.5f,y+.25f,z+.5f),fish));
                return;
            }
        }

        private void EndSpawns(VoxelWorld world,PlayerEntity player)
        {
            if(GameTime%45!=0||Mobs.Count>=35) return;
            for(int i=0;i<6;i++)
            {
                float px=player.Pos.X+R.Next(-45,46),pz=player.Pos.Z+R.Next(-45,46);
                int x=(int)MathF.Floor(px), z=(int)MathF.Floor(pz);
                if(!world.IsFinal(x>>4,z>>4)) continue;
                int y=world.Gen.Climate(x,z).Height+1;
                var at=new Vector3(x+.5f,y,z+.5f);
                if(y<42||Vector3.DistanceSquared(at,player.Pos)<22*22||
                    Blocks.Get(world.GetBlock(x,y-1,z)).Name!="end_stone"||!SpaceFree(world,at,MobInfo.Of(MobKind.Enderman))) continue;
                Mobs.Add(new Mob(MobKind.Enderman,at,0)); return;
            }
        }
    }
}
