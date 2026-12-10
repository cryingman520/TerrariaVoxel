using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum MobKind { Pig, Cow, Sheep, Chicken, Zombie, Skeleton, Creeper, Spider, Husk, Stray,
        Wolf, Cat, Villager, IronGolem, ZombifiedPiglin, Blaze, Ghast, Enderman, Endermite, Pillager, Vindicator, Evoker, Vex, Ravager, Witch, Piglin, PiglinBrute,
        WitherSkeleton, Shulker, EnderDragon, EndCrystal, Drowned, Cod, Salmon, TropicalFish, Pufferfish, Squid, Dolphin,
        Turtle, Guardian, ElderGuardian, Warden, Silverfish, ZombieVillager, Axolotl, GlowSquid, Allay,
        Breeze, Bogged, Wither, Phantom, HappyGhast, Ghastling, SnowGolem, CopperGolem, Bee, Frog, Tadpole,
        Slime, MagmaCube, BabyZombie, Camel, ZombieHorse, SkeletonHorse, Fox, Rabbit, Goat, PolarBear, Panda,
        Parrot, Llama, Bat, Hoglin, Zoglin, Ocelot, Horse, Donkey, Armadillo }

    internal enum MobGesture : byte { None, Tongue, Croak, Jump, Inhale, Shoot, Sort, RollUp, Unroll, Beam, Pounce, SitDown, StandUp, Eat, Roll }

    /// <summary>Per-type constants taken from Java Edition 26.2 (EntityType sizes, createAttributes, renderers).</summary>
    public sealed class MobInfo
    {
        public MobKind Kind;
        public float Width, Height, EyeHeight;
        public float MaxHealth, Speed, AttackDamage, FollowRange = 16f;
        public bool Hostile, BurnsInDay, Aquatic;
        public float PanicSpeed = 1.25f;
        public string Texture;

        public static readonly MobInfo[] All =
        {
            new MobInfo { Kind = MobKind.Pig, Width = 0.9f, Height = 0.9f, EyeHeight = 0.765f, MaxHealth = 10, Speed = 0.25f, Texture = "entity/pig/pig_temperate" },
            new MobInfo { Kind = MobKind.Cow, Width = 0.9f, Height = 1.4f, EyeHeight = 1.3f, MaxHealth = 10, Speed = 0.2f, PanicSpeed = 2.0f, Texture = "entity/cow/cow_temperate" },
            new MobInfo { Kind = MobKind.Sheep, Width = 0.9f, Height = 1.3f, EyeHeight = 1.235f, MaxHealth = 8, Speed = 0.23f, Texture = "entity/sheep/sheep" },
            new MobInfo { Kind = MobKind.Chicken, Width = 0.4f, Height = 0.7f, EyeHeight = 0.644f, MaxHealth = 4, Speed = 0.25f, PanicSpeed = 1.4f, Texture = "entity/chicken/chicken_temperate" },
            new MobInfo { Kind = MobKind.Zombie, Width = 0.6f, Height = 1.95f, EyeHeight = 1.74f, MaxHealth = 20, Speed = 0.23f, AttackDamage = 3, FollowRange = 35f, Hostile = true, BurnsInDay = true, Texture = "entity/zombie/zombie" },
            new MobInfo { Kind = MobKind.Skeleton, Width = 0.6f, Height = 1.99f, EyeHeight = 1.74f, MaxHealth = 20, Speed = 0.25f, AttackDamage = 2, Hostile = true, BurnsInDay = true, Texture = "entity/skeleton/skeleton" },
            new MobInfo { Kind = MobKind.Creeper, Width = 0.6f, Height = 1.7f, EyeHeight = 1.445f, MaxHealth = 20, Speed = 0.25f, Hostile = true, Texture = "entity/creeper/creeper" },
            new MobInfo { Kind = MobKind.Spider, Width = 1.4f, Height = 0.9f, EyeHeight = 0.65f, MaxHealth = 16, Speed = 0.3f, AttackDamage = 2, Hostile = true, Texture = "entity/spider/spider" },
            new MobInfo { Kind = MobKind.Husk, Width = 0.6f, Height = 1.95f, EyeHeight = 1.74f, MaxHealth = 20, Speed = 0.23f, AttackDamage = 3, FollowRange = 35f, Hostile = true, Texture = "entity/zombie/husk" },
            new MobInfo { Kind = MobKind.Stray, Width = 0.6f, Height = 1.99f, EyeHeight = 1.74f, MaxHealth = 20, Speed = 0.25f, AttackDamage = 2, Hostile = true, BurnsInDay = true, Texture = "entity/skeleton/stray" },
            new MobInfo { Kind = MobKind.Wolf, Width = 0.6f, Height = 0.85f, EyeHeight = 0.68f, MaxHealth = 8, Speed = 0.3f, AttackDamage = 4, Texture = "entity/wolf/wolf" },
            new MobInfo { Kind = MobKind.Cat, Width = 0.6f, Height = 0.7f, EyeHeight = 0.35f, MaxHealth = 10, Speed = 0.3f, Texture = "entity/cat/tabby" },
            new MobInfo { Kind = MobKind.Villager, Width = 0.6f, Height = 1.95f, EyeHeight = 1.62f, MaxHealth = 20, Speed = 0.5f, Texture = "entity/villager/villager" },
            new MobInfo { Kind = MobKind.IronGolem, Width = 1.4f, Height = 2.7f, EyeHeight = 2.295f, MaxHealth = 100, Speed = 0.25f, AttackDamage = 15, FollowRange = 32f, Texture = "entity/iron_golem/iron_golem" },
            new MobInfo { Kind = MobKind.ZombifiedPiglin, Width = 0.6f, Height = 1.95f, EyeHeight = 1.79f, MaxHealth = 20, Speed = 0.23f, AttackDamage = 5, Texture = "entity/piglin/zombified_piglin" },
            new MobInfo { Kind = MobKind.Blaze, Width = 0.6f, Height = 1.8f, EyeHeight = 1.53f, MaxHealth = 20, Speed = 0.23f, AttackDamage = 6, Hostile = true, FollowRange = 48f, Texture = "entity/blaze" },
            new MobInfo { Kind = MobKind.Ghast, Width = 4f, Height = 4f, EyeHeight = 2.6f, MaxHealth = 10, Speed = 0.1f, AttackDamage = 6, Hostile = true, FollowRange = 64f, Texture = "entity/ghast/ghast" },
            new MobInfo { Kind = MobKind.Enderman, Width = 0.6f, Height = 2.9f, EyeHeight = 2.55f, MaxHealth = 40,
                Speed = 0.3f, AttackDamage = 7, FollowRange = 64f, Hostile = true },
            new MobInfo { Kind = MobKind.Endermite, Width = 0.4f, Height = 0.3f, EyeHeight = 0.13f, MaxHealth = 8,
                Speed = 0.25f, AttackDamage = 2, FollowRange = 16f, Hostile = true },
            Extra(MobKind.Pillager, .6f, 1.95f, 1.6f, 24, .25f, 4, true, 34),
            Extra(MobKind.Vindicator, .6f, 1.95f, 1.62f, 24, .32f, 8, true, 30),
            Extra(MobKind.Evoker, .6f, 1.95f, 1.62f, 24, .32f, 6, true, 24),
            Extra(MobKind.Vex, .4f, .8f, .53f, 14, .28f, 5, true, 18),
            Extra(MobKind.Ravager, 1.9f, 2.2f, 1.95f, 100, .28f, 12, true, 32),
            Extra(MobKind.Witch, .6f, 1.95f, 1.62f, 26, .24f, 5, true, 20),
            Extra(MobKind.Piglin, .6f, 1.95f, 1.7f, 16, .32f, 5, true, 18),
            Extra(MobKind.PiglinBrute, .6f, 1.95f, 1.7f, 50, .35f, 13, true, 20),
            Extra(MobKind.WitherSkeleton, .7f, 2.4f, 2.1f, 20, .25f, 8, true, 24),
            Extra(MobKind.Shulker, 1, 1, .5f, 30, 0, 4, true, 16),
            Extra(MobKind.EnderDragon, 4.5f, 2.7f, 1.9f, 200, .65f, 10, true, 160),
            Extra(MobKind.EndCrystal, 1.4f, 1.5f, .8f, 1, 0, 0, false, 0),
            Extra(MobKind.Drowned, .6f, 1.95f, 1.69f, 20, .23f, 3, true, 32, true),
            Extra(MobKind.Cod, .5f, .3f, .14f, 3, .19f, 0, aquatic:true),
            Extra(MobKind.Salmon, .65f, .45f, .19f, 3, .22f, 0, aquatic:true),
            Extra(MobKind.TropicalFish, .5f, .4f, .21f, 3, .2f, 0, aquatic:true),
            Extra(MobKind.Pufferfish, .5f, .5f, .27f, 3, .14f, 2, aquatic:true),
            Extra(MobKind.Squid, .8f, .8f, .41f, 10, .15f, 0, aquatic:true),
            Extra(MobKind.Dolphin, .9f, .6f, .38f, 10, .32f, 0, aquatic:true),
            Extra(MobKind.Turtle, 1.2f, .4f, .22f, 30, .15f, 0, aquatic:true),
            Extra(MobKind.Guardian, .85f, .85f, .43f, 30, .22f, 6, true, 18, true),
            Extra(MobKind.ElderGuardian, 1.8f, 1.8f, .9f, 80, .18f, 8, true, 23, true),
            Extra(MobKind.Warden, .9f, 2.9f, 2.4f, 500, .3f, 30, true, 32),
            Extra(MobKind.Silverfish, .4f, .3f, .12f, 8, .25f, 1, true, 12),
            Extra(MobKind.ZombieVillager, .6f, 1.95f, 1.73f, 20, .23f, 3, true, 25, burns:true),
            Extra(MobKind.Axolotl, .75f, .42f, .23f, 14, .18f, 2, aquatic:true),
            Extra(MobKind.GlowSquid, .8f, .8f, .41f, 10, .15f, 0, aquatic:true),
            Extra(MobKind.Allay, .45f, .65f, .4f, 20, .21f, 0),
            Extra(MobKind.Breeze,.6f,1.77f,1.45f,30,.31f,3,true,21),
            Extra(MobKind.Bogged,.6f,1.99f,1.7f,16,.23f,3,true,24,burns:true),
            Extra(MobKind.Wither,.9f,3.5f,2.9f,300,.4f,9,true,45),
            Extra(MobKind.Phantom,.9f,.55f,.32f,20,.35f,6,true,58,burns:true),
            Extra(MobKind.HappyGhast,4f,4f,2.6f,20,.15f,0),
            Extra(MobKind.Ghastling,1.4f,1.4f,.95f,20,.16f,0),
            Extra(MobKind.SnowGolem,.7f,1.9f,1.65f,4,.2f,0),
            Extra(MobKind.CopperGolem,.6f,1.1f,.8f,12,.20f,0),
            Extra(MobKind.Bee,.7f,.6f,.38f,10,.24f,2),
            Extra(MobKind.Frog,.5f,.5f,.33f,10,.22f,0),
            Extra(MobKind.Tadpole,.4f,.3f,.19f,6,.17f,0,aquatic:true),
            Extra(MobKind.Slime,1.03f,1.03f,.64f,4,.22f,2,true,16),
            Extra(MobKind.MagmaCube,1.03f,1.03f,.64f,4,.22f,3,true,16),
            Extra(MobKind.BabyZombie,.35f,.97f,.86f,20,.34f,3,true,29,burns:true),
            Extra(MobKind.Camel,1.7f,2.35f,1.95f,32,.22f,0),
            Extra(MobKind.ZombieHorse,1.4f,1.6f,1.34f,15,.23f,0),
            Extra(MobKind.SkeletonHorse,1.4f,1.6f,1.34f,15,.24f,0),
            Extra(MobKind.Fox,.6f,.7f,.50f,10,.31f,2),
            Extra(MobKind.Rabbit,.4f,.5f,.32f,3,.25f,0),
            Extra(MobKind.Goat,.9f,1.3f,1.13f,10,.26f,2),
            Extra(MobKind.PolarBear,1.4f,1.4f,1.18f,30,.25f,6),
            Extra(MobKind.Panda,1.3f,1.25f,1.06f,20,.21f,6),
            Extra(MobKind.Parrot,.5f,.8f,.56f,6,.21f,0),
            Extra(MobKind.Llama,.9f,1.87f,1.68f,20,.24f,0),
            Extra(MobKind.Bat,.5f,.9f,.45f,6,.2f,0),
            Extra(MobKind.Hoglin,1.4f,1.4f,1.12f,40,.30f,6,true,20),
            Extra(MobKind.Zoglin,1.4f,1.4f,1.12f,40,.30f,7,true,26),
            Extra(MobKind.Ocelot,.6f,.7f,.46f,10,.30f,2),
            Extra(MobKind.Horse,1.4f,1.6f,1.4f,24,.28f,0),
            Extra(MobKind.Donkey,1.4f,1.5f,1.36f,20,.24f,0),
            Extra(MobKind.Armadillo,.7f,.65f,.39f,12,.16f,0),
        };

        private static MobInfo Extra(MobKind kind,float width,float height,float eye,float hp,float speed,float damage,
            bool hostile=false,float range=16,bool aquatic=false,bool burns=false) => new()
        {
            Kind=kind, Width=width, Height=height, EyeHeight=eye, MaxHealth=hp, Speed=speed, AttackDamage=damage,
            Hostile=hostile, FollowRange=range, Aquatic=aquatic, BurnsInDay=burns
        };

        public static MobInfo Of(MobKind k) => All[(int)k];
    }

    /// <summary>Axis-separated AABB vs voxel collision with step-up (Java Entity.move, simplified to full blocks).</summary>
    public static class BoxPhysics
    {
        public struct Result { public Vector3 Moved; public bool OnGround, HorizontalCollision, VerticalCollision; }

        private static float Clip(VoxelWorld world, Vector3 min, Vector3 max, int axis, float distance, bool leatherBoots)
        {
            if (distance == 0f) return 0f;
            Vector3 delta = axis == 0 ? new Vector3(distance, 0, 0)
                : axis == 1 ? new Vector3(0, distance, 0) : new Vector3(0, 0, distance);
            var sweepMin = Vector3.Min(min, min + delta);
            var sweepMax = Vector3.Max(max, max + delta);
            int a = (axis + 1) % 3, b = (axis + 2) % 3;
            Span<BoundingBox> boxes = stackalloc BoundingBox[2];
            for (int y = (int)MathF.Floor(sweepMin.Y); y <= (int)MathF.Floor(sweepMax.Y); y++)
            for (int z = (int)MathF.Floor(sweepMin.Z); z <= (int)MathF.Floor(sweepMax.Z); z++)
            for (int x = (int)MathF.Floor(sweepMin.X); x <= (int)MathF.Floor(sweepMax.X); x++)
            {
                int count = world.BlockBoxes(x,y,z,boxes);
                if (leatherBoots && min.Y >= y + .99f && Blocks.Get(world.GetBlock(x,y,z)).Name == "powder_snow")
                {
                    boxes[0] = new BoundingBox(new Vector3(x,y,z),new Vector3(x+1,y+1,z+1));
                    count = 1;
                }
                for (int part = 0; part < count; part++)
                {
                    var low = boxes[part].Min;
                    var high = boxes[part].Max;
                    if (Get(max, a) <= Get(low, a) + 0.00001f || Get(min, a) >= Get(high, a) - 0.00001f ||
                        Get(max, b) <= Get(low, b) + 0.00001f || Get(min, b) >= Get(high, b) - 0.00001f) continue;
                    if (distance > 0f && Get(max, axis) <= Get(low, axis) + 0.00001f)
                        distance = Math.Min(distance, Math.Max(0f, Get(low, axis) - Get(max, axis)));
                    else if (distance < 0f && Get(min, axis) >= Get(high, axis) - 0.00001f)
                        distance = Math.Max(distance, Math.Min(0f, Get(high, axis) - Get(min, axis)));
                }
            }
            return distance;
        }

        public static bool IntersectsTerrain(VoxelWorld world, Vector3 feet, float halfWidth, float height)
        {
            var min = feet - new Vector3(halfWidth, 0f, halfWidth);
            var max = feet + new Vector3(halfWidth, height, halfWidth);
            Span<BoundingBox> boxes = stackalloc BoundingBox[2];
            for (int y = (int)MathF.Floor(min.Y); y <= (int)MathF.Floor(max.Y - 0.001f); y++)
            for (int z = (int)MathF.Floor(min.Z); z <= (int)MathF.Floor(max.Z - 0.001f); z++)
            for (int x = (int)MathF.Floor(min.X); x <= (int)MathF.Floor(max.X - 0.001f); x++)
            {
                int count = world.BlockBoxes(x,y,z,boxes);
                for (int part = 0; part < count; part++)
                {
                    var box = boxes[part];
                    if (min.X < box.Max.X && max.X > box.Min.X && min.Z < box.Max.Z && max.Z > box.Min.Z
                        && min.Y < box.Max.Y - .001f && max.Y > box.Min.Y + .001f) return true;
                }
            }
            return false;
        }

        private static float Get(Vector3 vector, int axis) => axis == 0 ? vector.X : axis == 1 ? vector.Y : vector.Z;
        public static Vector3 Collide(VoxelWorld w, Vector3 feet, float hw, float h, Vector3 d, bool leatherBoots = false)
        {
            Vector3 min = feet - new Vector3(hw, 0, hw), max = feet + new Vector3(hw, h, hw);
            float dy = Clip(w, min, max, 1, d.Y, leatherBoots); min.Y += dy; max.Y += dy;
            float dx = Clip(w, min, max, 0, d.X, leatherBoots); min.X += dx; max.X += dx;
            float dz = Clip(w, min, max, 2, d.Z, leatherBoots);
            return new Vector3(dx, dy, dz);
        }

        public static Result Move(VoxelWorld w, ref Vector3 pos, Vector3 want, float hw, float h, float step, bool wasOnGround)
        {
            Vector3 moved = Collide(w, pos, hw, h, want);
            bool blockedH = Math.Abs(moved.X - want.X) > 1e-5f || Math.Abs(moved.Z - want.Z) > 1e-5f;
            if (step > 0 && blockedH && (wasOnGround || (want.Y < 0 && moved.Y != want.Y)))
            {
                Vector3 up = Collide(w, pos, hw, h, new Vector3(0, step, 0));
                Vector3 across = Collide(w, pos + up, hw, h, new Vector3(want.X, 0, want.Z));
                Vector3 down = Collide(w, pos + up + across, hw, h, new Vector3(0, -up.Y + Math.Min(0, want.Y), 0));
                if (across.X * across.X + across.Z * across.Z > moved.X * moved.X + moved.Z * moved.Z + 1e-6f)
                    moved = up + across + down;
            }
            pos += moved;
            var r = new Result { Moved = moved };
            r.HorizontalCollision = Math.Abs(moved.X - want.X) > 1e-5f || Math.Abs(moved.Z - want.Z) > 1e-5f;
            r.VerticalCollision = Math.Abs(moved.Y - want.Y) > 1e-5f;
            r.OnGround = r.VerticalCollision && want.Y < 0;
            return r;
        }
    }

    /// <summary>World light values used by both spawning and rendering.</summary>
    public static class WorldLight
    {
        public static int Sky(VoxelWorld w, int x, int y, int z)
            => w.GetColumn(x >> 4, z >> 4)?.GetSkyLight(x & 15, y, z & 15) ?? 0;

        public static int Block(VoxelWorld w, int x, int y, int z)
            => w.GetColumn(x >> 4, z >> 4)?.GetBlockLight(x & 15, y, z & 15) ?? 0;

        /// <summary>Java getMaxLocalRawBrightness: max(sky - skyDarken, block).</summary>
        public static int Raw(VoxelWorld w, int x, int y, int z, int skyDarken)
            => Math.Max(Sky(w, x, y, z) - skyDarken, Block(w, x, y, z));
    }

    public sealed class Mob : Entity
    {
        public readonly MobKind Kind;
        public readonly MobInfo Info;
        public float Health;
        public float Yaw, PrevYaw, HeadYaw, PrevHeadYaw, Pitch, PrevPitch;   // radians, yaw 0 = facing -Z
        public float WalkPos, WalkSpeed, PrevWalkSpeed;                       // Java WalkAnimationState
        public int HurtTime, DeathTime, InvulTime, FireTicks;
        public int AmbientSoundTime;
        public float StepDistance;
        internal WaterMotion WaterMotion;
        public bool Persistent, HorizontalCollision, InWater;
        public bool Tamed, Sitting;
        public string Owner = "";
        public Mob CombatTarget;
        public int FreezeTicks, LoveTicks, BreedCooldown;
        public Point3? Home, JobSite;
        public string Profession = "none";
        public int VillagerXp, Restocks, LastRestockDay = -1, RestockTicks;
        public readonly Dictionary<string, int> TradeUses = new();
        public bool Aggressive, Captain, RaidMember;
        public string Variant;
        public int HeldCollectionId;
        public int WeaknessTicks, SlowedTicks, PoisonedTicks, CureTicks, Reputation;
        public readonly ItemStack[] Armor = new ItemStack[4];
        public ItemStack Weapon;
        public Point3? SpawnAnchor;
        public bool GearRolled;
        public int ReinforcementCount, StateTicks, Oxidation, Identity, PendingMountIdentity;
        public Mob Mount, Rider;
        public int PlayerCredit, Looting, SpellTicks, BreathTicks;
        public bool ShellOpen;
        internal float VisualOpen, PreviousVisualOpen;
        internal float SwimPose, PreviousSwimPose;
        internal MobGesture Gesture;
        internal int GestureTicks, GestureDuration;
        internal Vector3 GestureTarget;
        internal bool Resting;
        internal int PostureUntil;
        internal string HarnessColor;
        internal void StartGesture(MobGesture gesture,int ticks)
        {
            Gesture=gesture;
            GestureTicks=GestureDuration=ticks;
        }
        internal DragonFlight Flight;
        internal WardenActivity WardenState;
        internal int WardenStateSince, WardenLastAlert, WardenNextSniff, WardenNextSonic;
        internal Vector3 SonicOrigin, SonicVector;
        internal bool WardenBurrowing => WardenState is WardenActivity.Emerge or WardenActivity.Dig;
        public ushort CarriedBlock;
        public Vector3 LastTeleport;
        public int TeleportTicks;
        internal int StareTicks, TeleportCooldown;
        public int Swell, PrevSwell;            // creeper fuse 0..30
        public int AttackAnim = -1;             // zombie arm swing ticks (0..5)
        public int BowPullTicks = -1;
        public bool Sheared;
        public float Flap, PrevFlap, FlapSpeed, PrevFlapSpeed, FlapDir = 1f;   // chicken wings
        public float FallDistance;
        public int NoActionTime;

        internal float Zza, Xxa, MoveSpeed;
        internal bool Jumping;
        internal int NoJumpDelay, AttackCooldown, LookTime, PanicTime, StrollCooldown = 0, SeeTime, ShootCooldown;
        internal Vector3? MoveTarget;
        internal bool Tempted;
        internal int TemptCooldown;
        internal Vector3? PanicFrom;
        internal List<Point3> Route;
        internal int RouteStep, RepathAt, StrafingTime = -1;
        internal bool StrafeRight, StrafeBack;
        internal float LookYaw, LookPitch;
        internal bool Targeting;

        public float HalfW => Info.Width / 2f;
        public bool Dead => Health <= 0f;

        public Mob(MobKind kind, Vector3 pos, float yaw)
        {
            Kind = kind;
            Info = MobInfo.Of(kind);
            Pos = PrevPos = pos;
            Yaw = PrevYaw = HeadYaw = PrevHeadYaw = yaw;
            Health = Info.MaxHealth;
            HalfWidth = Info.Width / 2f;
            Height = Info.Height;
        }

        public override void Tick(VoxelWorld w, EntityManager m) { }   // driven by MobManager

        public bool Intersects(Vector3 min, Vector3 max)
            => Pos.X + HalfW > min.X && Pos.X - HalfW < max.X && Pos.Y + Info.Height > min.Y && Pos.Y < max.Y && Pos.Z + HalfW > min.Z && Pos.Z - HalfW < max.Z;

        /// <summary>Ray vs AABB; returns distance or -1.</summary>
        public float RayHit(Vector3 o, Vector3 d, float maxDist)
        {
            Vector3 min = Pos - new Vector3(HalfW, 0, HalfW), max = Pos + new Vector3(HalfW, Info.Height, HalfW);
            float t0 = 0, t1 = maxDist;
            for (int a = 0; a < 3; a++)
            {
                float oa = a == 0 ? o.X : a == 1 ? o.Y : o.Z, da = a == 0 ? d.X : a == 1 ? d.Y : d.Z;
                float lo = a == 0 ? min.X : a == 1 ? min.Y : min.Z, hi = a == 0 ? max.X : a == 1 ? max.Y : max.Z;
                if (Math.Abs(da) < 1e-8f) { if (oa < lo || oa > hi) return -1; continue; }
                float ta = (lo - oa) / da, tb = (hi - oa) / da;
                if (ta > tb) (ta, tb) = (tb, ta);
                t0 = Math.Max(t0, ta); t1 = Math.Min(t1, tb);
                if (t0 > t1) return -1;
            }
            return t0;
        }
    }

    /// <summary>Arrow fired by skeletons (Java AbstractArrow: gravity 0.05, drag 0.99, damage ceil(speed * 2)).</summary>
    public sealed class ArrowEntity : Entity
    {
        public float Yaw, Pitch;
        public bool Stuck;
        public int RecoverableItem, ProjectileItem;
        public int ShakeTicks { get; private set; }
        private Point3 _hitBlock;
        public ArrowEntity(Vector3 pos, Vector3 vel)
        {
            Pos = PrevPos = pos; Vel = vel;
            HalfWidth = 0.25f; Height = 0.5f;
            UpdateRot();
        }
        private void UpdateRot()
        {
            float h = MathF.Sqrt(Vel.X * Vel.X + Vel.Z * Vel.Z);
            if (h > 1e-4f || Math.Abs(Vel.Y) > 1e-4f) { Yaw = MathF.Atan2(Vel.X, -Vel.Z); Pitch = MathF.Atan2(Vel.Y, h); }
        }
        public override void Tick(VoxelWorld w, EntityManager m)
        {
            PrevPos = Pos;
            Age++;
            if (ShakeTicks > 0) ShakeTicks--;
            if (Stuck)
            {
                if (w.IsSolidForCollision(_hitBlock.X, _hitBlock.Y, _hitBlock.Z))
                {
                    if (Age >= 1200) Removed = true;
                    return;
                }
                Stuck = false;
                Vel *= 0.1f;
            }
            // Step along the velocity so fast arrows don't tunnel.
            int steps = (int)MathF.Ceiling(Vel.Length() / 0.25f);
            Vector3 d = Vel / Math.Max(1, steps);
            for (int i = 0; i < steps; i++)
            {
                Vector3 p = Pos + d;
                var cell = new Point3((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
                if (w.IsSolidForCollision(cell.X, cell.Y, cell.Z))
                {
                    // Find the impact face along the final substep so the shaft reaches the block.
                    Vector3 outside = Pos, inside = p;
                    for (int split = 0; split < 5; split++)
                    {
                        Vector3 mid = (outside + inside) * 0.5f;
                        if (w.IsSolidForCollision((int)MathF.Floor(mid.X), (int)MathF.Floor(mid.Y), (int)MathF.Floor(mid.Z)))
                            inside = mid;
                        else outside = mid;
                    }
                    Pos = outside;
                    _hitBlock = cell;
                    Stuck = true;
                    ShakeTicks = 7;
                    Age = 0;
                    OnImpact?.Invoke(Pos);
                    return;
                }
                Pos = p;
                if (HitTest?.Invoke(this) == true) { Removed = true; return; }
            }
            bool water = w.IsSubmerged(Pos, B.Water);
            Vel *= water ? 0.6f : 0.99f;
            Vel.Y -= 0.05f;
            UpdateRot();
            if (Age > 1200 || Pos.Y < -16) Removed = true;
        }
        public Func<ArrowEntity, bool> HitTest;
        public Action<Vector3> OnImpact;
    }
}
