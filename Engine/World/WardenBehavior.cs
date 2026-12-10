using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        internal const int SonicReleaseTick=34;
        private const int RoarSoundTick=25;

        internal static int WardenDuration(WardenActivity activity) => activity switch
        {
            WardenActivity.Emerge=>134, WardenActivity.Sniff=>84, WardenActivity.Roar=>84,
            WardenActivity.SonicBoom=>60, WardenActivity.Dig=>100, _=>0
        };

        private void StartWardenActivity(Mob mob,WardenActivity activity)
        {
            mob.WardenState=activity;
            if (activity==WardenActivity.SonicBoom) mob.SonicVector=Vector3.Zero;
            mob.WardenStateSince=mob.Age;
            mob.MoveTarget=null;
            mob.Vel=new Vector3(0,mob.Vel.Y,0);
            string sound=activity switch
            {
                WardenActivity.Sniff=>"entity.warden.sniff",
                WardenActivity.Dig=>"entity.warden.dig",
                WardenActivity.SonicBoom=>"entity.warden.sonic_charge",
                _=>null
            };
            if (sound!=null) Sound?.Invoke(sound,mob.Pos);
        }

        private static bool SonicRange(Vector3 delta)
            => MathF.Abs(delta.Y)<20f && delta.X*delta.X+delta.Z*delta.Z<15f*15f;

        private void TickWarden(VoxelWorld world,PlayerEntity player,Mob mob)
        {
            Vector3 offset=player.Pos-mob.Pos;
            float distanceSquared=offset.LengthSquared();
            bool alive=player.Health>0;
            bool heard=LastNoise is Vector3 noise && GameTime-LastNoiseTime<=100 &&
                Vector3.DistanceSquared(mob.Pos,noise)<=32*32;
            bool nearby=alive && distanceSquared<7*7 && !player.Sneaking;
            if (heard||nearby||mob.Targeting&&alive&&distanceSquared<26*26) mob.WardenLastAlert=mob.Age;
            mob.SeeTime=Math.Clamp(mob.SeeTime+(heard||nearby ? 3 : -1),0,150);
            if (mob.SeeTime==0 || !alive || distanceSquared>=26*26) mob.Targeting=false;

            if (alive && distanceSquared<20*20 && mob.Age%80==0) ApplyStatus?.Invoke("darkness",230);

            if (mob.WardenState!=WardenActivity.Idle)
            {
                var activity=mob.WardenState;
                int elapsed=mob.Age-mob.WardenStateSince;
                if (elapsed<WardenDuration(activity))
                {
                    if (activity is WardenActivity.Roar or WardenActivity.SonicBoom && alive)
                    {
                        mob.LookYaw=MathF.Atan2(offset.X,-offset.Z);
                        mob.LookTime=2;
                        mob.Yaw=RotLerp(mob.Yaw,mob.LookYaw,.21f);
                    }
                    if (activity==WardenActivity.Roar && elapsed==RoarSoundTick)
                        Sound?.Invoke("entity.warden.roar",mob.Pos);
                    if (activity==WardenActivity.SonicBoom && elapsed==SonicReleaseTick && alive && SonicRange(offset))
                    {
                        mob.SonicOrigin=mob.Pos+Vector3.UnitY*1.6f;
                        mob.SonicVector=player.Pos+Vector3.UnitY*player.EyeHeight-mob.SonicOrigin;
                        Sound?.Invoke("entity.warden.sonic_boom",mob.Pos);
                        HurtPlayer?.Invoke(10f,mob.Pos,"mob:Warden");
                    }
                    return;
                }

                mob.WardenState=WardenActivity.Idle;
                if (activity==WardenActivity.Dig) { mob.Removed=true; return; }
                if (activity==WardenActivity.Roar) mob.Targeting=alive && distanceSquared<26*26;
                if (activity==WardenActivity.SonicBoom) mob.WardenNextSonic=mob.Age+40;
            }

            if (!mob.Targeting && alive && mob.SeeTime>=40)
            {
                StartWardenActivity(mob,WardenActivity.Roar);
                return;
            }
            if (mob.Targeting && alive && distanceSquared<26*26)
            {
                if (distanceSquared<9f && mob.AttackCooldown==0 &&
                    LineOfSight(world,mob.Pos+Vector3.UnitY*mob.Info.EyeHeight,player.Pos+Vector3.UnitY*player.EyeHeight))
                {
                    HurtPlayer?.Invoke(30f,mob.Pos,"mob:Warden");
                    mob.AttackCooldown=28;
                    mob.AttackAnim=0;
                    mob.WardenNextSonic=mob.Age+40;
                }
                else if (mob.SeeTime>=90 && mob.AttackCooldown==0 && mob.Age>=mob.WardenNextSonic && SonicRange(offset))
                    StartWardenActivity(mob,WardenActivity.SonicBoom);
                else Navigate(world,mob,player.Pos);
                return;
            }
            if (mob.Age-mob.WardenLastAlert>=1200)
            {
                if (mob.InWater || world.IsSubmerged(mob.Pos,B.Lava)) mob.Removed=true;
                else if (mob.OnGround) StartWardenActivity(mob,WardenActivity.Dig);
                return;
            }
            if (heard && LastNoise is Vector3 source)
                Navigate(world,mob,source);
            else if (alive && distanceSquared<16*16 && mob.Age>=mob.WardenNextSniff && mob.OnGround)
            {
                mob.WardenNextSniff=mob.Age+180;
                StartWardenActivity(mob,WardenActivity.Sniff);
            }
            else AiPassiveStroll(world,player,mob);
        }
    }
}
