using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    internal readonly record struct MobVisualState(float Age, float WalkCycle, float Stride, float Look, float Pitch,
        float Open, float ActionProgress, string Action, string Locomotion)
    {
        public float Swim { get; init; }
        public float TailAngle { get; init; }
        public bool TailWags { get; init; }
        public DragonFlight Flight { get; init; }
        public float Partial { get; init; }
        public MobKind Kind { get; init; }
        public bool Sheared { get; init; }
        public bool Targeting { get; init; }
        public bool Resting { get; init; }
        public bool Holding { get; init; }
        public bool CarryingChest { get; init; }
        public bool ShowingBase { get; init; }
        public bool EggBelly { get; init; }
        public bool ArmadilloClosed => Action=="unroll" ? ActionProgress<.48f :
            Resting && (Action!="roll_up" || ActionProgress>.45f);
        public bool WalkingOnLand { get; init; }
        public float Squish { get; init; }

        private static string GestureName(MobGesture gesture) => gesture switch
        {
            MobGesture.Tongue=>"tongue", MobGesture.Croak=>"croak", MobGesture.Jump=>"long_jump",
            MobGesture.Inhale=>"inhale", MobGesture.Shoot=>"shoot", MobGesture.Sort=>"sort",
            MobGesture.RollUp=>"roll_up", MobGesture.Unroll=>"unroll", MobGesture.Beam=>"beam", MobGesture.Pounce=>"pounce", MobGesture.SitDown=>"sit_down",
            MobGesture.StandUp=>"stand_up", MobGesture.Eat=>"eat", MobGesture.Roll=>"roll", _=>null
        };

        internal static float WolfTailAngle(Mob mob)
            => mob.Aggressive ? .49f*MathHelper.Pi : mob.Tamed
                ? MathHelper.Pi*(.15f+.40f*Math.Clamp(mob.Health/40f,0f,1f)) : .2f*MathHelper.Pi;

        public static MobVisualState Sample(Mob mob, float partial)
        {
            float walk = MathHelper.Lerp(mob.PrevWalkSpeed, mob.WalkSpeed, partial);
            float yaw = mob.PrevYaw + MobManager.WrapAngle(mob.Yaw-mob.PrevYaw)*partial;
            float head = mob.PrevHeadYaw + MobManager.WrapAngle(mob.HeadYaw-mob.PrevHeadYaw)*partial;
            float look = Math.Clamp(MobManager.WrapAngle(head-yaw),-MathHelper.PiOver2,MathHelper.PiOver2);
            float pitch = MathHelper.Lerp(mob.PrevPitch, mob.Pitch, partial);
            float cycle = (mob.WalkPos-(1f-partial)*mob.WalkSpeed)*.6662f;
            float open = MathHelper.Lerp(mob.PreviousVisualOpen, mob.VisualOpen, partial);
            float swim=MathHelper.Lerp(mob.PreviousSwimPose,mob.SwimPose,partial);
            bool mounted=mob.Mount is { Dead:false, Removed:false };
            bool inSwim=mob.Kind==MobKind.Drowned ? swim>.01f : mob.InWater;
            bool airborne = !mob.OnGround && mob.Age>0;
            string movement = mob.Resting ? (mob.Kind==MobKind.Fox ? "sleep" : "rest") :
                mob.Kind==MobKind.CopperGolem && mob.Oxidation>=3 ? "statue" :
                mounted ? "ride" : mob.Sitting ? "sit" : inSwim ? "swim" :
                mob.Info.Aquatic && mob.Kind is not (MobKind.Drowned or MobKind.Turtle or MobKind.Axolotl) ? "flop" :
                airborne && IsFlying(mob.Kind) ? "fly" : airborne && mob.Jumping ? "jump" :
                walk>.025f ? "walk" : "idle";

            (string action,float progress) = mob.DeathTime>0 ? ("death",(mob.DeathTime+partial)/20f) :
                mob.WardenState!=WardenActivity.Idle ? (mob.WardenState switch
                {
                    WardenActivity.Emerge=>"emerge", WardenActivity.Dig=>"dig", WardenActivity.Roar=>"roar",
                    WardenActivity.Sniff=>"sniff", WardenActivity.SonicBoom=>"sonic_boom", _=>null
                },(mob.Age-mob.WardenStateSince+partial)/Math.Max(1,MobManager.WardenDuration(mob.WardenState))) :
                mob.Gesture!=MobGesture.None && mob.GestureDuration>0 ?
                    (GestureName(mob.Gesture),1f-(mob.GestureTicks-partial)/mob.GestureDuration) :
                mob.CureTicks>0 ? ("cure",(mob.Age+partial)%10f/10f) :
                mob.SpellTicks>0 ? ("cast",1f-(mob.SpellTicks-partial)/20f) :
                mob.BowPullTicks>=0 ? ("aim",(mob.BowPullTicks+partial)/MobManager.RangedDrawTicks(mob.Kind)) :
                mob.AttackAnim>=0 ? ("attack",(mob.AttackAnim+partial)/MobManager.MobAttackAnimationTicks(mob.Kind)) :
                mob.HurtTime>0 ? ("hurt",1f-(mob.HurtTime-partial)/10f) :
                (null,0f);
            if (mob.Dead || mob.WardenState!=WardenActivity.Idle) { walk=0; movement="idle"; }
            return new MobVisualState(mob.Age+partial,cycle,walk,look,pitch,open,Math.Clamp(progress,0f,1f),action,movement)
            {
                Swim=swim, TailAngle=mob.Kind==MobKind.Wolf ? WolfTailAngle(mob) : 0f,
                TailWags=mob.Kind==MobKind.Wolf && !mob.Aggressive, Flight=mob.Flight, Partial=partial,
                Kind=mob.Kind, Sheared=mob.Sheared, Targeting=mob.Targeting, Resting=mob.Resting,
                Holding=mob.HeldCollectionId!=0 || !mob.Weapon.IsEmpty || mob.CarriedBlock!=B.Air,
                CarryingChest=mob.Variant=="chest", ShowingBase=mob.Variant!="no_base",
                EggBelly=mob.Kind==MobKind.Turtle && mob.Variant=="gravid",
                WalkingOnLand=mob.OnGround && !mob.InWater, Squish=Math.Clamp(mob.Vel.Y,-.35f,.45f)
            };
        }

        internal static float SitAmount(MobVisualState state)
        {
            float t=state.ActionProgress;
            float eased=t*t*(3f-2f*t);
            if (state.Action=="sit_down") return eased;
            if (state.Action=="stand_up") return 1f-eased;
            return state.Locomotion=="sit" || state.Action=="eat" ? 1f : 0f;
        }

        private static bool IsFlying(MobKind kind) => kind is MobKind.Blaze or MobKind.Ghast or MobKind.HappyGhast
            or MobKind.Ghastling or MobKind.Vex or MobKind.Allay or MobKind.EnderDragon or MobKind.Wither
            or MobKind.Phantom or MobKind.Bat or MobKind.Parrot or MobKind.Bee;
    }
}
