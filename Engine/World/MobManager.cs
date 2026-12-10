using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    /// <summary>
    /// Mob AI, combat and natural spawning, following Java Edition 26.2:
    /// NaturalSpawner (caps 70 monsters / 10 creatures per 289 chunks, 24..128 block ring, groups of up to 4),
    /// Monster.isDarkEnoughToSpawn, Animal.checkAnimalSpawnRules, MeleeAttackGoal, SwellGoal, LeapAtTargetGoal,
    /// RangedBowAttackGoal, PanicGoal, WaterAvoidingRandomStrollGoal, LookAtPlayerGoal.
    /// </summary>
    public sealed partial class MobManager
    {
        public readonly List<Mob> Mobs = new List<Mob>();
        public readonly HashSet<long> GenSpawned = new HashSet<long>();
        private readonly Random R = new Random();
        private readonly Random AudioRandom = new Random();
        private readonly MobNavigation _navigation = new MobNavigation();
        internal BiomeSpawnRules SpawnRules;
        public int HeldItem;
        public bool Raining, PlayerWearsPumpkin;
        private const int AmbientSoundInterval = 80;
        public int SkyDarken;          // Java Level.getSkyDarken (0 day .. 11 night)
        public long GameTime;
        public Action<Vector3, ItemStack> Drop;
        public Action<Mob> Defeated;
        public Action<string,int> ApplyStatus;
        public bool PlayerWearsGold;
        public Action<string, Vector3> Sound;
        internal Action<Mob, bool, Vector3> WaterFeedback;
        public EntityManager Entities;
        public Action<float, Vector3, string> HurtPlayer;   // amount, attacker position, damage source
        public Action<Vector3, float> OnExplosion;  // centre, power (for effects)
        public int Difficulty = 2;
        public bool MobGriefing = true;

        private const float Deg = MathF.PI / 180f;

        // ------------------------------------------------------------- tick

        public void Tick(VoxelWorld w, PlayerEntity p)
        {
            GameTime++;
            _mobWorld=w;
            if (p.Health > 0f)
            {
                if (w.Gen.End) EndSpawns(w,p);
                else if (w.Gen.Nether) NetherSpawns(w, p);
                else
                {
                    SpawnVillageResidents(w, p);
                    GenerationSpawns(w, p);
                    NaturalSpawns(w, p);
                    SpawnWaterLife(w, p);
                    SpawnExtraWildlife(w,p);
                }
            }

            for (int i = 0; i < Mobs.Count; i++)
            {
                var m = Mobs[i];
                if (w.GetColumn((int)MathF.Floor(m.Pos.X) >> 4, (int)MathF.Floor(m.Pos.Z) >> 4) == null) continue;
                if(Difficulty==0&&m.Info.Hostile&&m.Kind is not (MobKind.EnderDragon or MobKind.Wither))
                {m.Removed=true;continue;}
                TickMob(w, p, m);
            }
            PushEntities(w, p);
            Mobs.RemoveAll(m => m.Removed);
        }

        private void TickMob(VoxelWorld w, PlayerEntity p, Mob m)
        {
            m.PrevPos = m.Pos;
            m.PrevYaw = m.Yaw; m.PrevHeadYaw = m.HeadYaw; m.PrevPitch = m.Pitch;
            m.PrevWalkSpeed = m.WalkSpeed; m.PrevSwell = m.Swell;
            m.PrevFlap = m.Flap; m.PrevFlapSpeed = m.FlapSpeed;
            m.Age++;
            m.PreviousVisualOpen = m.VisualOpen;
            m.PreviousSwimPose = m.SwimPose;
            if (m.SpellTicks>0) m.SpellTicks--;
            if (m.GestureTicks>0 && --m.GestureTicks==0) m.Gesture=MobGesture.None;
            if(m.Age==1)
            {
                EquipNewMob(w,m);
                AssignAppearance(w.BiomeAt((int)MathF.Floor(m.Pos.X),(int)MathF.Floor(m.Pos.Z)),m);
            }
            if(m.Mount is { Dead:false, Removed:false } mount)
            {
                m.Pos=mount.Pos+Vector3.UnitY*(mount.Info.Height*.82f);
                m.Vel=Vector3.Zero;
            }
            if (m.PlayerCredit > 0) m.PlayerCredit--;
            if (m.WeaknessTicks > 0) m.WeaknessTicks--;
            if (m.SlowedTicks > 0) m.SlowedTicks--;
            if (m.PoisonedTicks > 0 && m.PoisonedTicks-- % 25 == 0 && m.Health>1f)
                Hurt(m,Math.Min(1f,m.Health-1f),null,0f);
            if (m.CureTicks>0 && --m.CureTicks==0)
            {
                m.Removed=true;
                Mobs.Add(new Mob(MobKind.Villager,m.Pos,m.Yaw)
                { Persistent=true, Home=m.Home, Variant=m.Variant, Reputation=40 });
                Sound?.Invoke("entity.zombie_villager.converted",m.Pos);
                return;
            }
            if (m.Kind == MobKind.Endermite && !m.Persistent && m.Age >= 2400) { m.Removed = true; return; }
            if (m.HurtTime > 0) m.HurtTime--;
            if (m.TeleportTicks > 0) m.TeleportTicks--;
            if (m.TeleportCooldown > 0) m.TeleportCooldown--;
            if (m.InvulTime > 0) m.InvulTime--;
            if (m.AttackCooldown > 0) m.AttackCooldown--;
            if (m.NoJumpDelay > 0) m.NoJumpDelay--;
            if (m.AttackAnim>=0 && ++m.AttackAnim>=MobAttackAnimationTicks(m.Kind)) m.AttackAnim=-1;

            if (m.Dead)
            {
                if (++m.DeathTime >= 20) m.Removed = true;
                m.Zza = m.Xxa = 0; m.Jumping = false;
                Physics(w, m);
                return;
            }

            int bx = (int)MathF.Floor(m.Pos.X), by = (int)MathF.Floor(m.Pos.Y), bz = (int)MathF.Floor(m.Pos.Z);
            bool wasInWater = m.InWater;
            var entryVelocity = m.Vel;
            m.InWater = w.IsSubmerged(m.Pos, B.Water) || w.IsSubmerged(m.Pos + Vector3.UnitY * (m.Info.Height * 0.5f), B.Water);
            bool inLava = w.GetBlock(bx, by, bz) == B.Lava;
            if (inLava && !FireImmune(m)) { Hurt(m, 4f, null, 0f); m.FireTicks = 300; }
            else if ((Blocks.Get(w.GetBlock(bx, by, bz)).Name is "fire" or "soul_fire") && !FireImmune(m))
                m.FireTicks = Math.Max(m.FireTicks, 160);

            // Undead burn in sunlight (Mob.isSunBurnTick).
            if (m.Info.BurnsInDay && SkyDarken < 4 && !m.InWater)
            {
                int ey = (int)MathF.Floor(m.Pos.Y + m.Info.EyeHeight);
                float br = Brightness(WorldLight.Raw(w, bx, ey, bz, SkyDarken));
                if (br > 0.5f && R.NextDouble() * 30.0 < (br - 0.4f) * 2f && ey >= w.HeightAt(bx, bz)) m.FireTicks = Math.Max(m.FireTicks, 160);
            }
            if (m.InWater) m.FireTicks = 0;
            if (m.FireTicks > 0)
            {
                m.FireTicks--;
                if (m.Age % 20 == 0 && !FireImmune(m)) Hurt(m, 1f, null, 0f);
            }
            if (m.Dead) return;

            if (m.Kind != MobKind.Creeper && AudioRandom.Next(1000) < m.AmbientSoundTime++)
            {
                m.AmbientSoundTime = -AmbientSoundInterval;
                MobSound(m, "ambient");
            }
            m.Zza = m.Xxa = 0; m.MoveSpeed = 0; m.Jumping = false;
            if (!TickSpecialAi(w, p, m))
            {
                if (m.Info.Hostile) AiHostile(w, p, m); else AiPassive(w, p, m);
            }
            if(m.SlowedTicks>0) m.MoveSpeed*=.72f;
            if (m.Kind is MobKind.Shulker or MobKind.Pufferfish)
                m.VisualOpen = Math.Clamp(m.VisualOpen+(m.ShellOpen ? .12f : -.09f),0f,1f);
            MoveControl(w, m);
            LookControl(m, p);

            // FloatGoal: mobs bob up in water.
            if (m.InWater && !m.Info.Aquatic && R.NextDouble() < 0.8) m.Jumping = true;

            if(m.Mount is not {Dead:false, Removed:false}) Physics(w, m);
            if (m.Kind==MobKind.Drowned)
            {
                bool swim=m.InWater && !m.OnGround && m.Mount==null;
                m.SwimPose=Math.Clamp(m.SwimPose+(swim ? .09f : -.09f),0f,1f);
            }
            WaterFeedback?.Invoke(m, wasInWater, entryVelocity);
            if (m.OnGround && !m.InWater && !m.Dead && m.Kind != MobKind.Creeper)
            {
                Vector3 displacement = m.Pos - m.PrevPos;
                m.StepDistance += new Vector2(displacement.X, displacement.Z).Length() * 0.6f;
                if (m.StepDistance >= 1f)
                {
                    m.StepDistance %= 1f;
                    MobSound(m, "step");
                }
            }

            if (m.Kind == MobKind.Chicken)
            {
                m.FlapSpeed = MathHelper.Clamp(m.FlapSpeed + (m.OnGround ? -1f : 4f) * 0.3f, 0f, 1f);
                if (!m.OnGround && m.FlapDir < 1f) m.FlapDir = 1f;
                m.FlapDir *= 0.9f;
                m.Flap += m.FlapDir * 2f;
            }

            Despawn(m, p);
        }

        internal static int MobAttackAnimationTicks(MobKind kind) => kind switch
        {
            MobKind.IronGolem or MobKind.Ravager or MobKind.Hoglin or MobKind.Zoglin=>10,
            _=>6
        };

        private static float Brightness(int raw) => raw / 15f;
        private void MobSound(Mob mob, string sound)
        {
            MobKind voice = mob.Kind switch { MobKind.Husk => MobKind.Zombie, MobKind.Stray => MobKind.Skeleton, _ => mob.Kind };
            Sound?.Invoke("entity." + voice.ToString().ToLowerInvariant() + "." + sound, mob.Pos);
        }

        // ------------------------------------------------------------- physics (LivingEntity.travel)

        private void Physics(VoxelWorld w, Mob m)
        {
            if (m.Kind is MobKind.EndCrystal or MobKind.Shulker) { m.Vel = Vector3.Zero; return; }
            if (m.Kind == MobKind.EnderDragon)
            {
                m.Pos+=m.Vel;
                (m.Flight??=new DragonFlight()).Record(m.Pos.Y,m.Yaw,m.Vel,m.Sitting);
                return;
            }
            if (m.Kind==MobKind.Bat && m.Resting) return;
            if(CanFly(m.Kind)) { Move(w,m); m.Vel*=.89f;return; }
            if (m.Kind is MobKind.Vex or MobKind.Allay) { Move(w,m); m.Vel *= .9f; return; }
            if (m.Info.Aquatic && m.InWater)
            {
                m.Vel += w.FluidCurrent(B.Water,m.Pos+Vector3.UnitY*.1f)*.012f;
                Move(w,m); m.Vel *= .82f; m.FallDistance=0; return;
            }
            if (m.Kind is MobKind.Blaze or MobKind.Ghast)
            {
                Move(w, m);
                m.Vel *= 0.91f;
                return;
            }
            float s = MathF.Sin(m.Yaw), c = MathF.Cos(m.Yaw);
            if (m.InWater)
            {
                m.Vel += w.FluidCurrent(B.Water, m.Pos + Vector3.UnitY * 0.12f) * 0.014f;
                m.Vel.X += (s * m.Zza + c * m.Xxa) * 0.02f;
                m.Vel.Z += (-c * m.Zza + s * m.Xxa) * 0.02f;
                if (m.Jumping) m.Vel.Y += 0.04f;
                Move(w, m);
                m.Vel *= 0.8f;
                m.Vel.Y -= 0.02f;
                if (m.HorizontalCollision && m.Jumping) m.Vel.Y = 0.3f;
                m.FallDistance = 0;
            }
            else
            {
                if (m.Jumping && m.OnGround && m.NoJumpDelay == 0)
                {
                    m.Vel.Y = 0.42f;
                    m.NoJumpDelay = 10;
                }
                float accel = m.OnGround ? m.MoveSpeed : 0.02f;
                m.Vel.X += (s * m.Zza + c * m.Xxa) * accel;
                m.Vel.Z += (-c * m.Zza + s * m.Xxa) * accel;
                Move(w, m);
                if (m.Kind == MobKind.Spider && m.HorizontalCollision && !m.Dead) m.Vel.Y = 0.2f;   // climbs walls
                if (m.Kind == MobKind.Chicken && !m.OnGround && m.Vel.Y < 0) m.Vel.Y *= 0.6f;
                m.Vel.Y -= 0.08f;
                m.Vel.Y *= 0.98f;
                float f = m.OnGround ? 0.6f * 0.91f : 0.91f;
                m.Vel.X *= f; m.Vel.Z *= f;
            }
            if (Math.Abs(m.Vel.X) < 0.003f) m.Vel.X = 0;
            if (Math.Abs(m.Vel.Z) < 0.003f) m.Vel.Z = 0;

            float dist = new Vector2(m.Pos.X - m.PrevPos.X, m.Pos.Z - m.PrevPos.Z).Length();
            m.WalkSpeed += (Math.Min(dist * 4f, 1f) - m.WalkSpeed) * 0.4f;
            m.WalkPos += m.WalkSpeed;
            if (m.Pos.Y < -40) m.Removed = true;
        }

        private void Move(VoxelWorld w, Mob m)
        {
            var r = BoxPhysics.Move(w, ref m.Pos, m.Vel, m.HalfW, m.Info.Height, 0.6f, m.OnGround);
            m.HorizontalCollision = r.HorizontalCollision;
            if (r.OnGround)
            {
                if (!m.OnGround && m.FallDistance > 3f && m.Kind != MobKind.Chicken && !m.InWater) Hurt(m, MathF.Ceiling(m.FallDistance - 3f), null, 0f);
                m.FallDistance = 0f;
            }
            else if (r.Moved.Y < 0) m.FallDistance -= r.Moved.Y;
            m.OnGround = r.OnGround;
            if (Math.Abs(r.Moved.X - m.Vel.X) > 1e-5f) m.Vel.X = 0;
            if (Math.Abs(r.Moved.Z - m.Vel.Z) > 1e-5f) m.Vel.Z = 0;
            if (r.VerticalCollision) m.Vel.Y = 0;
        }

        // ------------------------------------------------------------- controls

        private void MoveControl(VoxelWorld w, Mob m)
        {
            if (m.MoveTarget is not Vector3 t) return;
            Vector3 d = t - m.Pos;
            float h = MathF.Sqrt(d.X * d.X + d.Z * d.Z);
            float reach = m.Info.Width > 0.75f ? m.Info.Width / 2f : 0.75f - m.Info.Width / 2f;
            if (h < reach && Math.Abs(d.Y) < 1.5f) { m.MoveTarget = null; return; }

            float want = MathF.Atan2(d.X, -d.Z);
            m.Yaw = RotLerp(m.Yaw, want, 90f * Deg);
            m.Zza = m.MoveSpeed;

            // Don't walk off drops taller than 3 blocks, or into lava (WalkNodeEvaluator); passive mobs also avoid water.
            Vector3 ahead = m.Pos + new Vector3(MathF.Sin(m.Yaw), 0, -MathF.Cos(m.Yaw)) * (m.HalfW + 0.4f);
            int ax = (int)MathF.Floor(ahead.X), az = (int)MathF.Floor(ahead.Z), ay = (int)MathF.Floor(m.Pos.Y + 0.01f);
            if (m.OnGround && !w.IsSolidForCollision(ax, ay, az))
            {
                int drop = 0;
                while (drop < 5 && !w.IsSolidForCollision(ax, ay - 1 - drop, az) && !Blocks.IsFluid(w.GetBlock(ax, ay - 1 - drop, az))) drop++;
                ushort under = w.GetBlock(ax, ay - 1 - drop, az);
                bool bad = drop > 3 || under == B.Lava || w.GetBlock(ax, ay, az) == B.Lava || (!m.Info.Hostile && m.PanicTime == 0 && Blocks.ContainsWater(under) && !m.InWater);
                if (bad) { m.Zza = 0; m.MoveTarget = null; m.Vel.X *= 0.5f; m.Vel.Z *= 0.5f; return; }
            }

            // Jump up a block when the next node is higher or something is in the way.
            if (m.OnGround && (m.HorizontalCollision || (d.Y > 0.6f && h < Math.Max(1f, m.Info.Width))))
            {
                int hx = (int)MathF.Floor(ahead.X), hz = (int)MathF.Floor(ahead.Z);
                if (!w.IsSolidForCollision(hx, ay + 1, hz) && !w.IsSolidForCollision(hx, ay + (int)MathF.Ceiling(m.Info.Height), hz))
                    m.Jumping = true;
                else if (m.HorizontalCollision && m.Kind != MobKind.Spider && !m.Targeting) m.MoveTarget = null;
            }
        }

        private void LookControl(Mob m, PlayerEntity p)
        {
            float targetHead = m.Yaw;
            float targetPitch = 0f;
            if (m.LookTime > 0 || m.Targeting)
            {
                if (m.LookTime > 0) m.LookTime--;
                if (m.LookYaw == float.MaxValue || m.Targeting)
                {
                    Vector3 eye = m.Pos + new Vector3(0, m.Info.EyeHeight, 0);
                    Vector3 d = p.Pos + new Vector3(0, p.EyeHeight, 0) - eye;
                    targetHead = MathF.Atan2(d.X, -d.Z);
                    targetPitch = -MathF.Atan2(d.Y, MathF.Sqrt(d.X * d.X + d.Z * d.Z));
                }
                else { targetHead = m.LookYaw; targetPitch = m.LookPitch; }
            }
            m.HeadYaw = RotLerp(m.HeadYaw, targetHead, 10f * Deg);
            m.Pitch = RotLerp(m.Pitch, targetPitch, 40f * Deg);
            // BodyRotationControl: the body follows when the head turns too far.
            float diff = WrapAngle(m.HeadYaw - m.Yaw);
            if (Math.Abs(diff) > 75f * Deg) m.Yaw = m.HeadYaw - Math.Sign(diff) * 75f * Deg;
        }

        public static float WrapAngle(float a)
        {
            a %= MathF.PI * 2f;
            if (a >= MathF.PI) a -= MathF.PI * 2f;
            if (a < -MathF.PI) a += MathF.PI * 2f;
            return a;
        }

        private static float RotLerp(float from, float to, float max)
        {
            float d = WrapAngle(to - from);
            return from + MathHelper.Clamp(d, -max, max);
        }

        // ------------------------------------------------------------- AI

        private void AiPassive(VoxelWorld w, PlayerEntity p, Mob m)
        {
            if (m.TemptCooldown > 0) m.TemptCooldown--;
            if (m.PanicTime > 0)
            {
                m.PanicTime--;
                if (m.MoveTarget == null)
                {
                    m.MoveTarget = RandomPos(w, m, 5, 4, true);
                    if (m.PanicFrom is Vector3 threat)
                        for (int i = 0; i < 3; i++)
                        {
                            var other = RandomPos(w, m, 5, 4, true);
                            if (other is Vector3 pos && (m.MoveTarget == null ||
                                Vector3.DistanceSquared(pos, threat) > Vector3.DistanceSquared(m.MoveTarget.Value, threat)))
                                m.MoveTarget = other;
                        }
                }
                m.MoveSpeed = m.Info.Speed * m.Info.PanicSpeed;
                return;
            }

            // TemptGoal: these four types follow the corresponding vanilla food tag.
            float distance = Vector3.DistanceSquared(m.Pos, p.Pos);
            if (p.Health > 0 && m.TemptCooldown == 0 && distance <= 100f && SpawnRules?.Tempts(m.Kind, HeldItem) == true)
            {
                if (!m.Tempted)
                {
                    m.Tempted = true;
                    m.RepathAt = 0;
                }
                m.LookTime = 2;
                m.LookYaw = float.MaxValue;
                if (distance < 6.25f) m.MoveTarget = null;
                else Chase(w, m, p);
                return;
            }
            if (m.Tempted)
            {
                m.Tempted = false;
                m.TemptCooldown = 100;
                m.Route = null;
                m.MoveTarget = null;
            }

            // LookAtPlayerGoal (range 6, probability 0.02) and RandomLookAroundGoal.
            if (m.LookTime <= 0)
            {
                float d2 = Vector3.DistanceSquared(m.Pos, p.Pos);
                if (d2 < 36f && R.NextDouble() < 0.02) { m.LookTime = 40 + R.Next(40); m.LookYaw = float.MaxValue; }
                else if (R.NextDouble() < 0.02) { m.LookTime = 20 + R.Next(20); m.LookYaw = m.Yaw + (float)(R.NextDouble() * 2 - 1) * MathF.PI; m.LookPitch = 0; }
            }

            // WaterAvoidingRandomStrollGoal: interval 120.
            if (m.MoveTarget == null)
            {
                if (R.Next(120) == 0) m.MoveTarget = RandomPos(w, m, 10, 7, false);
            }
            if (m.MoveTarget != null) m.MoveSpeed = m.Info.Speed;
        }

        private void AiHostile(VoxelWorld w, PlayerEntity p, Mob m)
        {
            Vector3 eye = m.Pos + new Vector3(0, m.Info.EyeHeight, 0);
            Vector3 pe = p.Pos + new Vector3(0, p.EyeHeight, 0);
            float d2 = Vector3.DistanceSquared(m.Pos, p.Pos);
            bool alive = p.Health > 0f;

            // NearestAttackableTargetGoal (must see), spiders only in the dark unless provoked.
            if (!m.Targeting && alive && d2 < m.Info.FollowRange * m.Info.FollowRange && R.Next(10) == 0)
            {
                bool may = true;
                if (m.Kind == MobKind.Spider && !m.Aggressive)
                    may = Brightness(WorldLight.Raw(w, (int)MathF.Floor(m.Pos.X), (int)MathF.Floor(eye.Y), (int)MathF.Floor(m.Pos.Z), SkyDarken)) < 0.5f;
                if (may && LineOfSight(w, eye, pe)) m.Targeting = true;
            }
            if (m.Targeting && (!alive || d2 > m.Info.FollowRange * m.Info.FollowRange)) m.Targeting = false;
            if (m.Targeting && m.SeeTime <= -60 && !LineOfSight(w, eye, pe)) m.Targeting = false;
            if (m.Kind == MobKind.Spider && m.Targeting && !m.Aggressive && R.Next(100) == 0
                && Brightness(WorldLight.Raw(w, (int)MathF.Floor(m.Pos.X), (int)MathF.Floor(eye.Y), (int)MathF.Floor(m.Pos.Z), SkyDarken)) >= 0.5f)
                m.Targeting = false;

            if (!m.Targeting)
            {
                if (m.Aggressive) m.MoveTarget = null;
                m.Route = null;
                m.RepathAt = 0;
                m.Aggressive = false;
                m.BowPullTicks = -1;
                m.SeeTime = 0;
                m.StrafingTime = -1;
                m.ShootCooldown = 0;
                m.Swell = Math.Max(0, m.Swell - 1);
                AiPassiveStroll(w, p, m);
                return;
            }

            bool see = LineOfSight(w, eye, pe);
            if (see != (m.SeeTime > 0)) m.SeeTime = 0;
            m.SeeTime = Math.Clamp(m.SeeTime + (see ? 1 : -1), -120, 120);
            m.LookYaw = float.MaxValue;

            switch (m.Kind)
            {
                case MobKind.Creeper:
                {
                    // SwellGoal: start under 3 blocks, give up beyond 7 or without line of sight.
                    int dir = d2 < 9f && see ? 1 : (d2 > 49f || !see ? -1 : (m.Swell > 0 ? 1 : -1));
                    if (m.Swell == 0 && dir > 0) MobSound(m, "primed");
                    m.Swell = Math.Clamp(m.Swell + dir, 0, 30);
                    if (m.Swell > 0 && dir > 0) { m.MoveTarget = null; }
                    else Chase(w, m, p);
                    if (m.Swell >= 30)
                    {
                        Explode(w, p, m.Pos + new Vector3(0, 0.5f, 0), 3f, m);
                        m.Health = 0; m.Removed = true;
                    }
                    break;
                }
                case MobKind.Skeleton:
                case MobKind.Stray:
                case MobKind.Bogged:
                case MobKind.Pillager:
                {
                    UpdateBow(w, m, p, d2, see);
                    m.Aggressive = true;
                    break;
                }
                default:
                {
                    if (see && InMeleeRange(m, p)) m.MoveTarget = null;
                    else Chase(w, m, p);
                    if (m.Kind == MobKind.Spider && m.OnGround && d2 >= 4f && d2 <= 16f && R.Next(5) == 0)
                    {
                        // LeapAtTargetGoal(0.4)
                        Vector3 dd = p.Pos - m.Pos; dd.Y = 0;
                        if (dd.LengthSquared() > 1e-7f) dd = Vector3.Normalize(dd) * 0.4f + new Vector3(m.Vel.X, 0, m.Vel.Z) * 0.2f;
                        m.Vel = new Vector3(dd.X, 0.4f, dd.Z);
                    }
                    if (m.AttackCooldown == 0 && see && InMeleeRange(m, p))
                    {
                        float dmg=m.Info.AttackDamage+(m.Weapon.Def?.AttackDamage??1f)-1f;
                        if(m.WeaknessTicks>0) dmg=Math.Max(0,dmg-4f);
                        HurtPlayer?.Invoke(dmg, m.Pos, "mob:" + m.Kind);
                        m.AttackCooldown = 20;
                        m.AttackAnim = 0;
                    }
                    m.Aggressive = true;
                    break;
                }
            }
        }

        private void AiPassiveStroll(VoxelWorld w, PlayerEntity p, Mob m)
        {
            if (m.MoveTarget == null && R.Next(120) == 0) m.MoveTarget = RandomPos(w, m, 10, 7, false);
            if (m.MoveTarget != null) m.MoveSpeed = m.Info.Speed;
            if (m.LookTime <= 0 && Vector3.DistanceSquared(m.Pos, p.Pos) < 64f && R.NextDouble() < 0.02) { m.LookTime = 40 + R.Next(40); m.LookYaw = float.MaxValue; }
        }

        private void Chase(VoxelWorld world, Mob m, PlayerEntity p)
        {
            m.MoveSpeed = m.Info.Speed;
            if (m.InWater) { m.MoveTarget = p.Pos; return; }
            if (m.OnGround && m.Age >= m.RepathAt)
            {
                m.Route = _navigation.Find(world, m, p.Pos);
                m.RouteStep = 0;
                m.RepathAt = m.Age + 12 + R.Next(9);
            }
            m.MoveTarget = null;
            if (m.Route == null) return;
            while (m.RouteStep < m.Route.Count)
            {
                Vector3 feet = MobNavigation.Feet(m.Route[m.RouteStep]);
                Vector3 offset = feet - m.Pos;
                if (MathF.Abs(offset.Y) > 0.65f || offset.X * offset.X + offset.Z * offset.Z > 0.2f)
                {
                    m.MoveTarget = feet;
                    return;
                }
                m.RouteStep++;
            }
            if (Vector3.DistanceSquared(m.Pos, p.Pos) < 4f) m.MoveTarget = p.Pos;
        }

        internal static int RangedDrawTicks(MobKind kind) => kind==MobKind.Pillager ? 25 : 20;

        private void UpdateBow(VoxelWorld world, Mob m, PlayerEntity player, float distanceSquared, bool seesTarget)
        {
            const float rangeSquared = 15f * 15f;
            if (distanceSquared > rangeSquared || m.SeeTime < 20)
            {
                Chase(world, m, player);
                m.StrafingTime = -1;
            }
            else
            {
                m.MoveTarget = null;
                if (++m.StrafingTime >= 20)
                {
                    if (R.NextSingle() < 0.3f) m.StrafeRight = !m.StrafeRight;
                    if (R.NextSingle() < 0.3f) m.StrafeBack = !m.StrafeBack;
                    m.StrafingTime = 0;
                }
                if (distanceSquared > rangeSquared * 0.75f) m.StrafeBack = false;
                else if (distanceSquared < rangeSquared * 0.25f) m.StrafeBack = true;
                Vector3 to = player.Pos - m.Pos;
                m.Yaw = RotLerp(m.Yaw, MathF.Atan2(to.X, -to.Z), 30f * Deg);
                float forward = m.StrafeBack ? -0.5f : 0.5f;
                float side = m.StrafeRight ? 0.5f : -0.5f;
                float s = MathF.Sin(m.Yaw), c = MathF.Cos(m.Yaw);
                var next = m.Pos + new Vector3(s * forward + c * side, 0, -c * forward + s * side);
                if (MobNavigation.Grounded(world, m, MobNavigation.Cell(next)))
                {
                    m.MoveSpeed = m.Info.Speed;
                    m.Zza = forward * m.MoveSpeed;
                    m.Xxa = side * m.MoveSpeed;
                }
            }

            if (m.BowPullTicks >= 0)
            {
                if (!seesTarget && m.SeeTime < -60) m.BowPullTicks = -1;
                else if (++m.BowPullTicks >= RangedDrawTicks(m.Kind) && seesTarget)
                {
                    Shoot(world, m, player);
                    m.BowPullTicks = -1;
                    m.ShootCooldown = 40;
                }
            }
            else if (--m.ShootCooldown <= 0 && m.SeeTime >= -60) m.BowPullTicks = 0;
        }

        private static bool InMeleeRange(Mob m, PlayerEntity p)
        {
            // Mob.getAttackBoundingBox: own box inflated horizontally by sqrt(2.04) - 0.6.
            float reach = MathF.Sqrt(2.04f) - 0.6f;
            float hw = m.HalfW + reach;
            return p.Pos.X + 0.3f > m.Pos.X - hw && p.Pos.X - 0.3f < m.Pos.X + hw
                && p.Pos.Z + 0.3f > m.Pos.Z - hw && p.Pos.Z - 0.3f < m.Pos.Z + hw
                && p.Pos.Y + 1.8f > m.Pos.Y && p.Pos.Y < m.Pos.Y + m.Info.Height;
        }

        public static bool LineOfSight(VoxelWorld w, Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float len = d.Length();
            if (len < 1e-3f) return true;
            int steps = (int)(len / 0.25f);
            Vector3 s = d / Math.Max(1, steps);
            Vector3 q = a;
            for (int i = 0; i < steps; i++)
            {
                q += s;
                ushort id = w.GetBlock((int)MathF.Floor(q.X), (int)MathF.Floor(q.Y), (int)MathF.Floor(q.Z));
                if (id != 0 && Blocks.IsSolid(id) && !Blocks.Get(id).Layer.Equals(RenderLayer.Cutout) && Blocks.BlocksSkyLight(id)) return false;
            }
            return true;
        }

        private Vector3? RandomPos(VoxelWorld w, Mob m, int hr, int vr, bool panic)
        {
            for (int tries = 0; tries < 10; tries++)
            {
                int x = (int)MathF.Floor(m.Pos.X) + R.Next(-hr, hr + 1);
                int z = (int)MathF.Floor(m.Pos.Z) + R.Next(-hr, hr + 1);
                int y = (int)MathF.Floor(m.Pos.Y) + R.Next(-vr, vr + 1);
                if (w.GetColumn(x >> 4, z >> 4) == null) continue;
                // settle onto ground
                int g = y;
                while (g > y - vr && !w.IsSolidForCollision(x, g - 1, z)) g--;
                while (g < y + vr && w.IsSolidForCollision(x, g, z)) g++;
                if (!w.IsSolidForCollision(x, g - 1, z)) continue;
                ushort at = w.GetBlock(x, g, z), below = w.GetBlock(x, g - 1, z);
                if (at == B.Lava || below == B.Lava) continue;
                if (!panic && (Blocks.ContainsWater(at) || Blocks.ContainsWater(below))) continue;
                return new Vector3(x + 0.5f, g, z + 0.5f);
            }
            return null;
        }

        // ------------------------------------------------------------- combat

        /// <summary>Damage a mob (LivingEntity.hurt + knockback 0.4). Returns true if damage applied.</summary>
        public bool Hurt(Mob m, float amount, Vector3? from, float knockback)
        {
            if (m.WardenBurrowing) return false;
            if (m.Dead || m.InvulTime > 10 || amount <= 0 || m.Kind==MobKind.Wither&&m.Age<220) return false;
            ArmorStats gear = ArmorStats.From(m.Armor);
            amount=gear.Absorb(amount)*(1f-Math.Min(20,gear.Protection)*.04f);
            knockback*=1f-Math.Max(gear.KnockbackResistance,m.Kind switch
            {
                MobKind.Warden or MobKind.EnderDragon or MobKind.IronGolem=>1f, MobKind.Ravager=>.75f, _=>0f
            });
            if (m.Kind==MobKind.Shulker && !m.ShellOpen) amount *= .45f;
            m.Health -= amount;
            m.HurtTime = 10;
            m.InvulTime = 20;
            if (from is Vector3 f && knockback > 0)
            {
                Vector3 d = m.Pos - f; d.Y = 0;
                if (d.LengthSquared() < 1e-6f) d = new Vector3((float)R.NextDouble() - 0.5f, 0, (float)R.NextDouble() - 0.5f);
                d = Vector3.Normalize(d);
                m.Vel.X = m.Vel.X / 2f + d.X * knockback * 0.75f;
                m.Vel.Z = m.Vel.Z / 2f + d.Z * knockback * 0.75f;
                if (m.OnGround) m.Vel.Y = Math.Min(0.4f, m.Vel.Y / 2f + knockback * 0.75f);
            }
            if (from != null)
            {
                if (m.PlayerCredit>0) TryZombieReinforcement(m);
                if (m.Kind == MobKind.ZombifiedPiglin)
                {
                    foreach (var other in Mobs)
                        if (other.Kind == MobKind.ZombifiedPiglin && Vector3.DistanceSquared(other.Pos, m.Pos) < 35f * 35f)
                            other.Targeting = other.Aggressive = true;
                }
                if (m.Info.Hostile) { m.Targeting = true; m.Aggressive = true; }
                else { m.PanicTime = 100; m.MoveTarget = null; m.PanicFrom = from; m.Tempted = false; }
            }
            m.AmbientSoundTime = -AmbientSoundInterval;
            if (m.Dead)
            {
                m.DeathTime = 1;
                DropLoot(m);
                Defeated?.Invoke(m);
                MobSound(m, "death");
            }
            else MobSound(m, "hurt");
            return true;
        }

        private void DropLoot(Mob m)
        {
            Vector3 at = m.Pos + new Vector3(0, m.Info.Height * 0.5f, 0);
            void D(string name, int min, int max)
            {
                int n = min + R.Next(max - min + 1) + (m.PlayerCredit>0 && min!=max ? R.Next(m.Looting+1) : 0);
                int id = Items.IdOf(name);
                if (n > 0 && id != 0) Drop?.Invoke(at, new ItemStack(id, n));
            }
            if(m.PlayerCredit>0)
            {
                foreach(var item in m.Armor)
                    if(!item.IsEmpty&&R.NextSingle()<.085f+m.Looting*.01f) Drop?.Invoke(at,item);
                if(!m.Weapon.IsEmpty&&R.NextSingle()<.085f+m.Looting*.01f) Drop?.Invoke(at,m.Weapon);
            }
            if (AdventureLoot.MobDrops(m, R, stack => Drop?.Invoke(at, stack))) return;
            switch (m.Kind)
            {
                case MobKind.Pig: D("porkchop", 1, 3); break;
                case MobKind.Cow: D("beef", 1, 3); D("leather", 0, 2); break;
                case MobKind.Sheep: if (!m.Sheared) D("white_wool", 1, 1); D("mutton", 1, 2); break;
                case MobKind.Chicken: D("feather", 0, 2); D("chicken", 1, 1); break;
                case MobKind.Zombie: case MobKind.Husk: D("rotten_flesh", 0, 2); break;
                case MobKind.Skeleton: case MobKind.Stray: D("bone", 0, 2); D("arrow", 0, 2); break;
                case MobKind.Creeper: D("gunpowder", 0, 2); break;
                case MobKind.Spider: D("string", 0, 2); break;
                case MobKind.Blaze: D("blaze_rod", 0, 1); break;
                case MobKind.Ghast: D("ghast_tear", 0, 1); D("gunpowder", 0, 2); break;
                case MobKind.Enderman:
                    D("ender_pearl", 0, 1);
                    if (m.CarriedBlock != B.Air) D(Blocks.Get(m.CarriedBlock).Name, 1, 1);
                    break;
                case MobKind.ZombifiedPiglin: D("gold_nugget", 0, 1); D("rotten_flesh", 0, 1); break;
                case MobKind.IronGolem: D("iron_ingot", 3, 5); D("poppy", 0, 2); break;
            }
        }

        private void Shoot(VoxelWorld w, Mob m, PlayerEntity p)
        {
            Vector3 from = m.Pos + new Vector3(0, m.Info.EyeHeight - 0.1f, 0);
            float dx = p.Pos.X - m.Pos.X, dz = p.Pos.Z - m.Pos.Z;
            float dy = p.Pos.Y + 1.8f / 3f - from.Y;
            float dist = MathF.Sqrt(dx * dx + dz * dz);
            Vector3 dir = Vector3.Normalize(new Vector3(dx, dy + dist * 0.2f, dz));
            float inacc = 14 - Difficulty * 4;
            dir += new Vector3(Gauss(), Gauss(), Gauss()) * 0.0075f * inacc;
            var arrow = new ArrowEntity(from, Vector3.Normalize(dir) * 1.6f);
            arrow.OnImpact = at => Sound?.Invoke("entity.arrow.hit", at);
            arrow.HitTest = a =>
            {
                foreach (var other in Mobs)
                {
                    if (other.Kind != MobKind.Enderman || other.Dead ||
                        !other.Intersects(a.Pos - new Vector3(0.04f), a.Pos + new Vector3(0.04f))) continue;
                    TryEnderTeleport(w, other, other.Pos);
                    return false;
                }
                if (a.Pos.X > p.Pos.X - 0.3f && a.Pos.X < p.Pos.X + 0.3f && a.Pos.Z > p.Pos.Z - 0.3f && a.Pos.Z < p.Pos.Z + 0.3f
                    && a.Pos.Y > p.Pos.Y && a.Pos.Y < p.Pos.Y + p.Height && p.Health > 0)
                {
                    HurtPlayer?.Invoke(MathF.Ceiling(a.Vel.Length() * 2f), a.Pos - a.Vel, "arrow:" + m.Kind);
                    arrow.OnImpact?.Invoke(a.Pos);
                    return true;
                }
                return false;
            };
            Entities?.Entities.Add(arrow);
            Sound?.Invoke("entity.arrow.shoot", from);
            m.AttackAnim = 0;
        }

        public bool DodgeEnderProjectile(VoxelWorld world, Mob mob)
        {
            if (mob.Kind != MobKind.Enderman) return false;
            TryEnderTeleport(world, mob, mob.Pos);
            return true;
        }

        private float Gauss()
        {
            double u1 = 1.0 - R.NextDouble(), u2 = R.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }

        // ------------------------------------------------------------- explosion (ServerExplosion)

        private static float Resistance(ushort id)
        {
            var d = Blocks.Get(id);
            if (d.Hardness < 0 && !d.IsFluid) return 3600000f;
            if (d.IsFluid) return 100f;
            if (id == B.Obsidian) return 1200f;
            if (d.Tool == ToolType.Pickaxe && d.Hardness >= 1.5f && d.Hardness <= 2f) return 6f;  // stone, cobblestone
            if (id == B.Furnace) return 3.5f;
            return d.Hardness;
        }

        public void Explode(VoxelWorld w, PlayerEntity p, Vector3 c, float power, Mob source)
        {
            var hit = new HashSet<Point3>();
            for (int i = 0; i < 16; i++)
            for (int j = 0; j < 16; j++)
            for (int k = 0; k < 16; k++)
            {
                if (i != 0 && i != 15 && j != 0 && j != 15 && k != 0 && k != 15) continue;
                Vector3 d = Vector3.Normalize(new Vector3(i / 15f * 2f - 1f, j / 15f * 2f - 1f, k / 15f * 2f - 1f));
                float intensity = power * (0.7f + (float)R.NextDouble() * 0.6f);
                Vector3 q = c;
                while (intensity > 0f)
                {
                    int x = (int)MathF.Floor(q.X), y = (int)MathF.Floor(q.Y), z = (int)MathF.Floor(q.Z);
                    if ((uint)y >= VoxelWorld.Height) break;
                    ushort id = w.GetBlock(x, y, z);
                    if (id != 0) intensity -= (Resistance(id) + 0.3f) * 0.3f;
                    if (intensity > 0f && id != 0 && !Blocks.IsFluid(id)) hit.Add(new Point3(x, y, z));
                    q += d * 0.3f;
                    intensity -= 0.22500001f;
                }
            }
            if(MobGriefing) foreach (var b in hit)
            {
                ushort id = w.GetBlock(b.X, b.Y, b.Z);
                w.SetBlock(b.X, b.Y, b.Z, 0);
                if (R.NextDouble() < 1.0 / power) BlockDropped?.Invoke(b.X, b.Y, b.Z, id);
            }

            float diameter = power * 2f;
            void Push(Vector3 pos, float eyeH, float hw, float h, Action<float, Vector3> apply)
            {
                float dist = Vector3.Distance(pos, c) / diameter;
                if (dist > 1f) return;
                Vector3 dir = pos + new Vector3(0, eyeH, 0) - c;
                if (dir.LengthSquared() < 1e-6f) return;
                dir = Vector3.Normalize(dir);
                float exposure = Exposure(w, c, pos, hw, h);
                float impact = (1f - dist) * exposure;
                float dmg = (impact * impact + impact) / 2f * 7f * diameter + 1f;
                apply(dmg, dir * impact);
            }
            if (p.Health > 0)
                Push(p.Pos, p.EyeHeight, 0.3f, p.Height, (dmg, kb) => { ExplodePlayer?.Invoke(dmg, kb); });
            foreach (var m in Mobs)
                if (m != source && !m.Dead)
                    Push(m.Pos, m.Info.EyeHeight, m.HalfW, m.Info.Height, (dmg, kb) => { Hurt(m, dmg, null, 0f); m.Vel += kb; });
            OnExplosion?.Invoke(c, power);
            Sound?.Invoke("entity.generic.explode", c);
        }

        public Action<int, int, int, ushort> BlockDropped;
        public Action<float, Vector3> ExplodePlayer;

        private static float Exposure(VoxelWorld w, Vector3 c, Vector3 feet, float hw, float h)
        {
            int seen = 0, total = 0;
            for (float fx = 0; fx <= 1f; fx += 0.5f)
            for (float fy = 0; fy <= 1f; fy += 0.5f)
            for (float fz = 0; fz <= 1f; fz += 0.5f)
            {
                Vector3 q = feet + new Vector3(-hw + fx * 2 * hw, fy * h, -hw + fz * 2 * hw);
                if (LineOfSight(w, q, c)) seen++;
                total++;
            }
            return seen / (float)total;
        }

        // ------------------------------------------------------------- despawning (Mob.checkDespawn)

        private void Despawn(Mob m, PlayerEntity p)
        {
            if (m.Persistent) return;
            float d2 = Vector3.DistanceSquared(m.Pos, p.Pos);
            if (d2 > 128f * 128f) { m.Removed = true; return; }
            if (d2 > 32f * 32f) { if (++m.NoActionTime > 600 && R.Next(800) == 0) m.Removed = true; }
            else m.NoActionTime = 0;
        }

        // ------------------------------------------------------------- spawning

        private static readonly (MobKind kind, int weight)[] MonsterWeights =
        {
            (MobKind.Zombie, 95), (MobKind.Skeleton, 100), (MobKind.Creeper, 100), (MobKind.Spider, 100),
            (MobKind.Enderman, 10), ((MobKind)(-1), 110)
        };
        private static readonly (MobKind kind, int weight)[] FarmWeights =
        {
            (MobKind.Sheep, 12), (MobKind.Pig, 10), (MobKind.Chicken, 10), (MobKind.Cow, 8)
        };

        private SpawnRule? PickSpawn(Biome biome, bool monsters, Func<int, int> roll)
        {
            if (SpawnRules != null && (SpawnRules.TryGet(biome, monsters, out var rules) ||
                SpawnRules.TryGet(BiomeInfo.Profile(biome),monsters,out rules)))
            {
                int weight = 0;
                foreach (var rule in rules) weight += rule.Weight;
                if (weight <= 0) return null;
                int selected = roll(weight);
                foreach (var rule in rules)
                {
                    selected -= rule.Weight;
                    if (selected < 0) return rule;
                }
                return null;
            }
            if (!monsters && biome is not (Biome.Plains or Biome.Forest or Biome.BirchForest or Biome.Taiga or Biome.Mountains))
                return null;
            var table = monsters ? MonsterWeights : FarmWeights;
            int total = 0;
            foreach (var t in table) total += t.weight;
            int r = roll(total);
            foreach (var t in table)
            {
                r -= t.weight;
                if (r < 0) return (int)t.kind < 0 ? null : new SpawnRule(t.kind, t.weight, 4, 4);
            }
            return null;
        }

        private bool SpaceFree(VoxelWorld w, Vector3 feet, MobInfo info)
        {
            float hw = info.Width / 2f;
            Vector3 min = feet - new Vector3(hw, 0, hw), max = feet + new Vector3(hw, info.Height, hw);
            if (Mobs.Exists(mob => !mob.Dead && !mob.Removed && mob.Intersects(min, max))) return false;
            int x0 = (int)MathF.Floor(feet.X - hw), x1 = (int)MathF.Floor(feet.X + hw);
            int z0 = (int)MathF.Floor(feet.Z - hw), z1 = (int)MathF.Floor(feet.Z + hw);
            int y0 = (int)MathF.Floor(feet.Y), y1 = (int)MathF.Floor(feet.Y + info.Height - 0.01f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
            {
                ushort id = w.GetBlock(x, y, z);
                if (w.IsSolidForCollision(x, y, z) || Blocks.ContainsWater(id) || id == B.Lava) return false;
            }
            return true;
        }

        private static bool ValidGround(ushort below)
            => below != 0 && Blocks.IsSolid(below) && !Blocks.IsFluid(below) && below != B.Ice
               && !Blocks.Get(below).Name.EndsWith("_leaves", StringComparison.Ordinal) && below != B.Bedrock && below != B.Cactus;

        public int Count(bool hostile)
        {
            int n = 0;
            foreach (var m in Mobs) if (m.Info.Hostile == hostile && !m.Dead) n++;
            return n;
        }

        private void NaturalSpawns(VoxelWorld w, PlayerEntity p)
        {
            int pcx = (int)MathF.Floor(p.Pos.X) >> 4, pcz = (int)MathF.Floor(p.Pos.Z) >> 4;
            int spawnable = 0;
            for (int dx = -8; dx <= 8; dx++)
            for (int dz = -8; dz <= 8; dz++)
                if (w.IsFinal(pcx + dx, pcz + dz)) spawnable++;
            if (spawnable == 0) return;

            // Monsters every tick, creatures every 400 ticks (spawnPersistent), caps scaled by spawnable chunks / 17^2.
            int monsterCap = 70 * spawnable / 289;
            if (Difficulty>0 && Count(true) < monsterCap)
                for (int i = 0; i < 24 && Count(true) < monsterCap; i++)
                {
                    int cx = pcx + R.Next(-8, 9), cz = pcz + R.Next(-8, 9);
                    if (w.IsFinal(cx, cz)) SpawnAttempt(w, p, cx, cz, true, monsterCap - Count(true));
                }
            if (GameTime % 400 == 0)
            {
                int creatureCap = 10 * spawnable / 289;
                for (int dx = -8; dx <= 8 && Count(false) < creatureCap; dx++)
                for (int dz = -8; dz <= 8 && Count(false) < creatureCap; dz++)
                    if (w.IsFinal(pcx + dx, pcz + dz)) SpawnAttempt(w, p, pcx + dx, pcz + dz, false, creatureCap - Count(false));
            }
        }

        private void SpawnAttempt(VoxelWorld w, PlayerEntity p, int cx, int cz, bool monster, int remaining)
        {
            int sx = cx * 16 + R.Next(16), sz = cz * 16 + R.Next(16);
            int top = w.HeightAt(sx, sz) + 1;
            int sy = R.Next(1, Math.Max(2, top + 1));
            if (w.IsSolidForCollision(sx, sy, sz)) return;

            int cluster = 0;
            for (int group = 0; group < 3; group++)
            {
                int x = sx, z = sz;
                int max = (int)MathF.Ceiling((float)R.NextDouble() * 4f);
                MobKind? kind = null;
                for (int l = 0; l < max; l++)
                {
                    x += R.Next(6) - R.Next(6);
                    z += R.Next(6) - R.Next(6);
                    var feet = new Vector3(x + 0.5f, sy, z + 0.5f);
                    float d2 = Vector3.DistanceSquared(feet, p.Pos);
                    if (d2 <= 576f || d2 > 128f * 128f) continue;
                    if (w.GetColumn(x >> 4, z >> 4) == null) continue;
                    Biome biome = w.BiomeAt(x, z);
                    if (kind == null)
                    {
                        var rule = PickSpawn(biome, monster, R.Next);
                        if (rule == null) break;
                        kind = rule.Value.Kind;
                        max = R.Next(rule.Value.Min, rule.Value.Max + 1);
                    }
                    MobKind chosen=kind.Value;
                    Biome profile=BiomeInfo.Profile(biome);
                    if(chosen==MobKind.Zombie)
                    {
                        if(R.Next(20)==0) chosen=MobKind.BabyZombie;
                        else if(profile==Biome.Desert&&R.Next(5)!=0) chosen=MobKind.Husk;
                        else if(R.Next(20)==0) chosen=MobKind.ZombieVillager;
                    }
                    if(chosen==MobKind.Skeleton)
                    {
                        if(profile is Biome.SnowyPlains or Biome.SnowyTaiga or Biome.SnowyPeaks && R.Next(5)!=0) chosen=MobKind.Stray;
                        if(profile==Biome.Swamp&&R.Next(3)==0) chosen=MobKind.Bogged;
                    }
                    var info = MobInfo.Of(chosen);
                    ushort below = w.GetBlock(x, sy - 1, z);
                    if (!ValidGround(below) || !SpaceFree(w, feet, info)) continue;
                    if (monster)
                    {
                        if (WorldLight.Sky(w, x, sy, z) > R.Next(32)) continue;
                        if (WorldLight.Block(w, x, sy, z) > 0) continue;
                        if (WorldLight.Raw(w, x, sy, z, SkyDarken) > R.Next(8)) continue;
                    }
                    else
                    {
                        if (below != B.Grass && below != B.SnowyGrass && !(kind == MobKind.Wolf && Blocks.Get(below).Name is "podzol" or "coarse_dirt")) continue;
                        if (WorldLight.Raw(w, x, sy, z, 0) <= 8) continue;
                    }
                    var mob = new Mob(chosen, feet, (float)R.NextDouble() * MathF.PI * 2f) { Persistent = !monster };
                    Mobs.Add(mob);
                    if (++cluster >= Math.Min(remaining, max)) return;
                }
            }
        }

        /// <summary>NaturalSpawner.spawnMobsForChunkGeneration: 10% chance per chunk (repeated) of a herd of 4.</summary>
        private void GenerationSpawns(VoxelWorld w, PlayerEntity p)
        {
            int pcx = (int)MathF.Floor(p.Pos.X) >> 4, pcz = (int)MathF.Floor(p.Pos.Z) >> 4;
            int budget = 4;
            for (int dx = -6; dx <= 6 && budget > 0; dx++)
            for (int dz = -6; dz <= 6 && budget > 0; dz++)
            {
                int cx = pcx + dx, cz = pcz + dz;
                long key = VoxelWorld.Key(cx, cz);
                if (GenSpawned.Contains(key)) continue;
                var col = w.GetColumn(cx, cz);
                if (col == null || !w.IsFinal(cx, cz) || !w.IsFinal(cx + 1, cz + 1)) continue;
                GenSpawned.Add(key);
                budget--;
                if (col.FromDisk) continue;   // saved columns keep the animals that were saved with the world
                Biome b = col.BiomeAt(8, 8);
                var random = new JavaRandom(JavaRandom.ChunkSeed(w.Gen.Seed, cx, cz, 0xFABC));
                while (random.NextDouble() < 0.1)
                {
                    var rule = PickSpawn(b, false, random.NextInt);
                    if (rule == null) break;
                    MobKind kind = rule.Value.Kind;
                    var info = MobInfo.Of(kind);
                    int x = cx * 16 + random.NextInt(16), z = cz * 16 + random.NextInt(16), startX = x, startZ = z;
                    int size = rule.Value.Min + random.NextInt(rule.Value.Max - rule.Value.Min + 1);
                    for (int i = 0; i < size; i++)
                    {
                        for (int a = 0; a < 4; a++)
                        {
                            int y = TopGround(w, x, z);
                            if (y > 0)
                            {
                                var feet = new Vector3(Math.Clamp(x + 0.5f, cx * 16 + info.Width, cx * 16 + 16 - info.Width), y,
                                                       Math.Clamp(z + 0.5f, cz * 16 + info.Width, cz * 16 + 16 - info.Width));
                                ushort below = w.GetBlock(x, y - 1, z);
                                if ((below == B.Grass || below == B.SnowyGrass) && SpaceFree(w, feet, info))
                                {
                                    Mobs.Add(new Mob(kind, feet, (float)random.NextDouble() * MathF.PI * 2f) { Persistent = true });
                                    break;
                                }
                            }
                            x += random.NextInt(5) - random.NextInt(5);
                            z += random.NextInt(5) - random.NextInt(5);
                            while (x < cx * 16 || x >= cx * 16 + 16 || z < cz * 16 || z >= cz * 16 + 16)
                            { x = startX + random.NextInt(5) - random.NextInt(5); z = startZ + random.NextInt(5) - random.NextInt(5); }
                        }
                    }
                }
            }
        }

        /// <summary>Heightmap MOTION_BLOCKING_NO_LEAVES: first air above the top solid non-leaf block.</summary>
        private static int TopGround(VoxelWorld w, int x, int z)
        {
            for (int y = VoxelWorld.Height - 2; y > 0; y--)
            {
                ushort id = w.GetBlock(x, y, z);
                if (id == 0 || Blocks.Get(id).Name.EndsWith("_leaves", StringComparison.Ordinal)) continue;
                if (Blocks.IsFluid(id)) return -1;
                if (!Blocks.IsSolid(id)) continue;
                return y + 1;
            }
            return -1;
        }
    }
}
