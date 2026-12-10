using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    public struct MoveInput
    {
        public float Forward, Strafe;   // -1..1 (Strafe +1 = right)
        public bool Jump, Sink, Sneak, Sprint;
    }

    /// <summary>
    /// Player movement using Java Edition's per-tick (20 Hz) physics:
    /// LivingEntity.travel / Entity.move with step height 0.6, slipperiness 0.6, gravity 0.08, drag 0.98, jump 0.42.
    /// </summary>
    public sealed partial class PlayerEntity
    {
        public const float Width = 0.6f, StandHeight = 1.8f, SneakHeight = 1.5f;
        public const float StandEye = 1.62f, SneakEye = 1.27f;

        public Vector3 Pos, PrevPos;      // feet (bottom centre)
        public Vector3 Vel;               // blocks per tick
        public float Yaw, Pitch = -0.2f;  // radians; yaw 0 = looking -Z
        public bool OnGround, InWater, InLava, HeadInWater, Sneaking, Sprinting, HorizontalCollision;
        public float FallDistance;
        public float Health = 20f, MaxHealth = 20f;
        public const int MaxAir = 300;
        public int HurtTime, InvulnerableTicks, Air = MaxAir;
        public int HungerTicks, SlownessTicks;
        public int PoisonTicks, WitherTicks, LevitationTicks, MiningFatigueTicks, DarknessTicks, DolphinsGraceTicks;
        public int WaterBreathingTicks, ProtectionLevel, RespirationLevel, SwiftSneakLevel, FeatherFallingLevel;
        public readonly FoodData Food = new FoodData();
        public float WalkDist, PrevWalkDist, Bob, PrevBob;
        public bool AutoJump = true;
        public int FireTicks, FreezeTicks;
        public bool LeatherProtected, LeatherBoots;
        private int _autoJumpTime, _noJumpDelay;
        public float CamEye = StandEye, CamEyeO = StandEye;   // Camera.eyeHeight smoothing (0.5 per tick)
        public float FovMod = 1f, FovModO = 1f;               // GameRenderer fov modifier smoothing
        public bool Flying, CanGlide, Gliding, Creative;
        public ArmorStats Equipment;
        private bool _jumpWasHeld;
        public Action<float, string> OnDamage;
        public Action<ushort, bool, bool> OnFootSound; // supporting block, landing, quiet step
        private float _movementSoundDistance;

        public bool Swimming { get; private set; }
        private bool _lowPose;
        public float Height => _lowPose ? .6f : Sneaking ? SneakHeight : StandHeight;
        public float EyeHeight => _lowPose ? .4f : Sneaking ? SneakEye : StandEye;
        public Vector3 EyePos(float partial) => Vector3.Lerp(PrevPos, Pos, partial) + new Vector3(0, MathHelper.Lerp(CamEyeO, CamEye, partial), 0);
        public float CamEyeAt(float partial) => MathHelper.Lerp(CamEyeO, CamEye, partial);
        public float FovAt(float partial) => MathHelper.Lerp(FovModO, FovMod, partial);

        public Vector3 Look
        {
            get
            {
                float cp = MathF.Cos(Pitch);
                return new Vector3(MathF.Sin(Yaw) * cp, MathF.Sin(Pitch), -MathF.Cos(Yaw) * cp);
            }
        }

        public void Tick(VoxelWorld w, MoveInput input)
        {
            PrevPos = Pos;
            PrevWalkDist = WalkDist;
            PrevBob = Bob;
            bool groundedBefore = OnGround;
            float fallBefore = FallDistance;
            TickPotions(w);
            if (HurtTime > 0) HurtTime--;
            if (InvulnerableTicks > 0) InvulnerableTicks--;
            if (HungerTicks > 0)
            {
                HungerTicks--;
                if (!Flying) Food.Exhaust(0.005f);
            }
            float speedEffect = (SlownessTicks > 0 ? .85f : 1f) *
                (1f+.2f*PotionLevel(PotionKind.Swiftness))*(1f-.15f*PotionLevel(PotionKind.Slowness));
            if (SlownessTicks > 0) SlownessTicks--;
            if (PoisonTicks > 0 && PoisonTicks-- % 25 == 0 && Health > 1) Damage(1,"poison");
            if (WitherTicks > 0 && WitherTicks-- % 40 == 0) Damage(1,"wither");
            if (LevitationTicks > 0) { LevitationTicks--; Vel.Y += (.23f - Vel.Y) * .27f; FallDistance=0; }
            if (MiningFatigueTicks > 0) MiningFatigueTicks--;
            if (DarknessTicks > 0) DarknessTicks--;
            if (DolphinsGraceTicks > 0) DolphinsGraceTicks--;
            if (WaterBreathingTicks > 0) WaterBreathingTicks--;

            InLava = TouchesFluid(w, B.Lava, 0.4f);
            Vector3 eye = Pos + new Vector3(0, EyeHeight, 0);
            HeadInWater = w.IsSubmerged(eye, B.Water);
            if (HeadInWater && !Flying && WaterBreathingTicks == 0)
            {
                if (w.TickCount % (RespirationLevel + 1) == 0 && --Air <= -20)
                {
                    Air = 0;
                    Damage(2f, "drown");
                }
            }
            else Air = Math.Min(MaxAir, Air + 4);
            // Swimming must engage when the camera/head is submerged even if the feet probe is still above water.
            InWater = TouchesFluid(w, B.Water, 0.4f) || HeadInWater;
            string inside = Blocks.Get(w.GetBlock((int)MathF.Floor(Pos.X), (int)MathF.Floor(Pos.Y + 0.1f), (int)MathF.Floor(Pos.Z))).Name;
            bool powder = inside == "powder_snow";
            FreezeTicks = powder && !LeatherProtected ? Math.Min(140, FreezeTicks + 1) : Math.Max(0, FreezeTicks - 2);
            if (FreezeTicks >= 140 && w.TickCount % 40 == 0) Damage(1f, "freeze");
            if (InLava) FireTicks = Math.Max(FireTicks, 300);
            else if (inside is "fire" or "soul_fire") FireTicks = Math.Max(FireTicks, 160);
            if (InWater || powder) FireTicks = 0;
            if (FireTicks > 0)
            {
                FireTicks--;
                if (w.TickCount % 20 == 0) Damage(1f, "fire");
            }

            Sneaking = input.Sneak && !Flying && !InWater;
            if (_noJumpDelay > 0) _noJumpDelay--;
            if (!input.Jump) _noJumpDelay = 0;
            if (_autoJumpTime > 0) { _autoJumpTime--; input.Jump = true; }
            if (input.Forward <= 0f || Sneaking || HorizontalCollision || (!Flying && Food.Level <= 6)) Sprinting = false;
            else if (input.Sprint) Sprinting = true;

            Swimming = !Flying && Sprinting && HeadInWater && InWater;
            _lowPose = Swimming || (_lowPose && BoxPhysics.IntersectsTerrain(w,Pos,Width/2f,StandHeight));
            float fwd = input.Forward * 0.98f, str = input.Strafe * 0.98f;
            if (powder) { fwd *= 0.9f; str *= 0.9f; Vel.Y *= 0.25f; }
            if (Sneaking) { float sneak=.3f+.15f*SwiftSneakLevel; fwd*=sneak; str*=sneak; }

            if (Flying)
            {
                FlyTick(w, input, fwd, str);
                return;
            }

            bool wantsGlide=input.Jump&&!_jumpWasHeld&&!OnGround&&Vel.Y<-.08f&&CanGlide;
            _jumpWasHeld=input.Jump;
            if(wantsGlide) Gliding=true;
            if(!CanGlide||OnGround||InWater||InLava) Gliding=false;
            if(Gliding)
            {
                Vector3 look=Look;
                Vel.X=Vel.X*.968f+look.X*.045f;
                Vel.Z=Vel.Z*.968f+look.Z*.045f;
                Vel.Y=MathHelper.Lerp(Vel.Y,Math.Min(.18f,look.Y*.38f-.065f),.14f);
                FallDistance=0;
                MoveCollide(w);
                if(OnGround) Gliding=false;
            }
            else if (inside=="ladder" || Blocks.Get(w.GetBlock((int)MathF.Floor(Pos.X),(int)Pos.Y+1,(int)MathF.Floor(Pos.Z))).Name=="ladder")
            {
                MoveRelative(fwd,str,.03f);
                Vel.Y=input.Jump||input.Forward>.05f?.16f:input.Sneak?0f:-.13f;
                FallDistance=0;
                MoveCollide(w);
                Vel.X*=.6f; Vel.Z*=.6f;
            }
            else if (InWater || InLava)
            {
                Vel += w.FluidCurrent(InWater ? B.Water : B.Lava, Pos + Vector3.UnitY * 0.12f) * (InWater ? 0.014f : 0.006f);
                float accel = 0.02f;
                MoveRelative(fwd, str, accel);
                if (Swimming)
                {
                    float vertical = Look.Y;
                    Vel.Y += (vertical < -.2f ? .085f : .06f) * (vertical - Vel.Y);
                }
                if (input.Jump) Vel.Y += 0.04f;
                if (InWater && (input.Sink || input.Sneak)) Vel.Y -= 0.04f;
                MoveCollide(w);
                float drag = InWater ? DolphinsGraceTicks > 0 ? .96f : Swimming ? .9f : .8f : .5f;
                Vel.X *= drag; Vel.Z *= drag;
                Vel.Y = Vel.Y * (InWater ? .8f : drag) - (Swimming ? 0f : InWater ? .005f : .02f);
                if (!Swimming && HorizontalCollision && input.Jump && CanStepUp(w, 0.6f)) Vel.Y = 0.3f; // climb out of water
                FallDistance = 0f;
            }
            else
            {
                string underfoot = Blocks.Get(w.GetBlock((int)MathF.Floor(Pos.X), (int)MathF.Floor(Pos.Y - 0.12f),
                    (int)MathF.Floor(Pos.Z))).Name;
                float slip = underfoot switch { "blue_ice" => 0.989f, "ice" or "packed_ice" or "frosted_ice" => 0.98f, _ => 0.6f };
                float speed = 0.1f * (Sprinting ? 1.3f : 1f) * speedEffect;
                // Java evaluates ground friction/acceleration from onGround at the start of travel, so the
                // jump tick still uses ground values (jumpFromGround doesn't clear onGround).
                bool groundAtStart = OnGround;
                float accel = groundAtStart ? speed * (0.21600002f / (slip * slip * slip)) : (Sprinting ? 0.026f : 0.02f);

                if (input.Jump && OnGround && _noJumpDelay == 0) { Jump(); _noJumpDelay = 10; }
                MoveRelative(fwd, str, accel);

                Vector3 before = Pos;
                MoveCollide(w);
                if (AutoJump) UpdateAutoJump(w, Pos.X - before.X, Pos.Z - before.Z, fwd, str, speed);

                bool slowFall=Vel.Y<0&&PotionLevel(PotionKind.SlowFalling)>0;
                Vel.Y -= slowFall?.01f:.08f;
                if(slowFall) FallDistance=0f;
                Vel.Y *= 0.98f;
                float f = groundAtStart ? slip * 0.91f : 0.91f;
                Vel.X *= f;
                Vel.Z *= f;
            }

            if (InLava && InvulnerableTicks == 0) Damage(4f, "lava");

            // LivingEntity.aiStep: tiny velocities snap to zero.
            if (Math.Abs(Vel.X) < 0.003f) Vel.X = 0;
            if (Math.Abs(Vel.Z) < 0.003f) Vel.Z = 0;

            float moved = new Vector2(Pos.X - PrevPos.X, Pos.Z - PrevPos.Z).Length();
            if (OnGround && !InWater && !InLava)
            {
                ushort supporting = w.GetBlock((int)MathF.Floor(Pos.X), (int)MathF.Floor(Pos.Y - 0.20f), (int)MathF.Floor(Pos.Z));
                if (supporting != B.Air)
                {
                    if (!groundedBefore && fallBefore > 0.12f)
                    {
                        _movementSoundDistance = 0;
                        OnFootSound?.Invoke(supporting, true, fallBefore < 3f);
                    }
                    else if (moved > 0.005f && (_movementSoundDistance += moved * 0.6f) >= 1f)
                    {
                        _movementSoundDistance %= 1f;
                        OnFootSound?.Invoke(supporting, false, Sneaking);
                    }
                }
            }
            if (InWater)
                Food.Exhaust(0.0001f * MathF.Round((HeadInWater ? (Pos - PrevPos).Length() : moved) * 100f));
            else if (OnGround && Sprinting)
                Food.Exhaust(0.001f * MathF.Round(moved * 100f));
            WalkDist += moved * 0.6f;
            // Player.aiStep: bob follows the horizontal delta movement, only on the ground.
            float tBob = OnGround && Health > 0 && !InWater ? Math.Min(0.1f, new Vector2(Vel.X, Vel.Z).Length()) : 0f;
            Bob += (tBob - Bob) * 0.4f;

            // Camera.tick eye height and GameRenderer.tickFov (sprint raises speed to 0.13 -> modifier (1.3 + 1) / 2).
            CamEyeO = CamEye;
            CamEye += (EyeHeight - CamEye) * 0.5f;
            FovModO = FovMod;
            float fovTarget = (Sprinting ? 1.15f : 1f) * (Flying ? 1.1f : 1f);
            FovMod += (fovTarget - FovMod) * 0.5f;
        }

        private void FlyTick(VoxelWorld w, MoveInput input, float fwd, float str)
        {
            MoveRelative(fwd, str, Sprinting ? 0.1f : 0.05f);
            if (input.Jump) Vel.Y += 0.15f;
            if (input.Sneak) Vel.Y -= 0.15f;
            MoveCollide(w);
            Vel *= new Vector3(0.91f, 0.6f, 0.91f);
            FallDistance = 0f;
        }

        public void Jump()
        {
            if (!Flying) Food.Exhaust(Sprinting ? 0.2f : 0.05f);
            Vel.Y = 0.42f;
            if (Sprinting)
            {
                Vel.X += MathF.Sin(Yaw) * 0.2f;
                Vel.Z -= MathF.Cos(Yaw) * 0.2f;
            }
            OnGround = false;
        }

        private void MoveRelative(float forward, float strafe, float accel)
        {
            float len = forward * forward + strafe * strafe;
            if (len < 1e-7f) return;
            len = MathF.Sqrt(len);
            if (len < 1f) len = 1f;
            forward = forward / len * accel;
            strafe = strafe / len * accel;
            float s = MathF.Sin(Yaw), c = MathF.Cos(Yaw);
            // forward = (sin, -cos), right = (cos, sin)
            Vel.X += forward * s + strafe * c;
            Vel.Z += -forward * c + strafe * s;
        }

        // ------------------------------------------------------------- collision (Entity.move)

        private struct Box
        {
            public Vector3 Min, Max;
            public Box(Vector3 min, Vector3 max) { Min = min; Max = max; }
            public Box Offset(Vector3 d) => new Box(Min + d, Max + d);
        }

        private Box Bounds(Vector3 feet) => new Box(feet - new Vector3(Width / 2, 0, Width / 2), feet + new Vector3(Width / 2, Height, Width / 2));

        private Vector3 Collide(VoxelWorld world, Vector3 feet, Vector3 movement)
            => BoxPhysics.Collide(world, feet, Width / 2f, Height, movement, LeatherBoots && !Sneaking);
        private void MoveCollide(VoxelWorld w)
        {
            Vector3 want = Vel;

            // Sneaking keeps you from walking off ledges (Player.maybeBackOffFromEdge).
            if (Sneaking && OnGround)
            {
                const float step = 0.05f;
                while (want.X != 0 && Collide(w, Pos + new Vector3(want.X, 0, 0), new Vector3(0, -1.0f, 0)).Y <= -1.0f + 1e-3f)
                    want.X = Math.Abs(want.X) < step ? 0 : want.X - Math.Sign(want.X) * step;
                while (want.Z != 0 && Collide(w, Pos + new Vector3(want.X, 0, want.Z), new Vector3(0, -1.0f, 0)).Y <= -1.0f + 1e-3f)
                    want.Z = Math.Abs(want.Z) < step ? 0 : want.Z - Math.Sign(want.Z) * step;
            }

            Vector3 moved = Collide(w, Pos, want);

            // Step up 0.6 blocks (Java maxUpStep) when blocked horizontally while on the ground.
            bool blockedH = Math.Abs(moved.X - want.X) > 1e-5f || Math.Abs(moved.Z - want.Z) > 1e-5f;
            if (blockedH && (OnGround || (want.Y < 0 && moved.Y != want.Y)))
            {
                Vector3 up = Collide(w, Pos, new Vector3(0, 0.6f, 0));
                Vector3 across = Collide(w, Pos + up, new Vector3(want.X, 0, want.Z));
                Vector3 down = Collide(w, Pos + up + across, new Vector3(0, -up.Y + Math.Min(0, want.Y), 0));
                Vector3 stepped = up + across + down;
                if (across.X * across.X + across.Z * across.Z > moved.X * moved.X + moved.Z * moved.Z + 1e-6f)
                    moved = stepped;
            }

            Pos += moved;
            HorizontalCollision = Math.Abs(moved.X - want.X) > 1e-5f || Math.Abs(moved.Z - want.Z) > 1e-5f;
            bool verticalCollision = Math.Abs(moved.Y - want.Y) > 1e-5f;
            bool landed = verticalCollision && want.Y < 0;

            if (landed)
            {
                if (!OnGround && FallDistance > 3f && !InWater && !Flying)
                    Damage(MathF.Ceiling(FallDistance - 3f), "fall");
                FallDistance = 0f;
            }
            else if (moved.Y < 0) FallDistance -= moved.Y;

            OnGround = landed;
            if (Math.Abs(moved.X - want.X) > 1e-5f) Vel.X = 0;
            if (Math.Abs(moved.Z - want.Z) > 1e-5f) Vel.Z = 0;
            if (verticalCollision) Vel.Y = 0;
        }

        /// <summary>LocalPlayer.updateAutoJump: looks ahead along the movement and jumps before hitting a 1-block step.</summary>
        private void UpdateAutoJump(VoxelWorld w, float xa, float za, float fwd, float str, float speed)
        {
            if (_autoJumpTime > 0 || !OnGround || Sneaking || (fwd == 0 && str == 0)) return;
            Vector2 move = new Vector2(xa, za);
            if (move.LengthSquared() <= 0.001f)
            {
                float s = MathF.Sin(Yaw), c = MathF.Cos(Yaw);
                move = new Vector2(fwd * s + str * c, -fwd * c + str * s) * speed;
                if (move.LengthSquared() <= 0.001f) return;
            }
            float moveDist = move.Length();
            Vector2 dir = move / moveDist;
            Vector2 facing = new Vector2(MathF.Sin(Yaw), -MathF.Cos(Yaw));
            if (Vector2.Dot(facing, dir) < -0.15f) return;
            // Two blocks of headroom above the head.
            int hx = (int)MathF.Floor(Pos.X), hz = (int)MathF.Floor(Pos.Z), hy = (int)MathF.Floor(Pos.Y + Height);
            if (w.IsSolidForCollision(hx, hy, hz) || w.IsSolidForCollision(hx, hy + 1, hz)) return;

            float look = Math.Max(speed * 7f, moveDist);
            Vector2 right = new Vector2(-dir.Y, dir.X) * (Width * 0.5f);
            float obstacle = float.MinValue;
            int fy = (int)MathF.Floor(Pos.Y + .001f);
            Span<BoundingBox> boxes = stackalloc BoundingBox[2];
            for (float t = .05f; t <= look + .001f && obstacle == float.MinValue; t += .05f)
            {
                for (int edge = -1; edge <= 1; edge++)
                {
                    Vector2 q = new Vector2(Pos.X,Pos.Z) + edge * right + dir * (t + Width * .5f);
                    int bx = (int)MathF.Floor(q.X), bz = (int)MathF.Floor(q.Y);
                    for (int y = fy; y <= fy + 1; y++)
                    {
                        int count = w.BlockBoxes(bx,y,bz,boxes);
                        for (int n = 0; n < count; n++)
                        {
                            var box = boxes[n];
                            if (q.X < box.Min.X || q.X >= box.Max.X || q.Y < box.Min.Z || q.Y >= box.Max.Z
                                || box.Max.Y <= Pos.Y + .001f) continue;
                            obstacle = Math.Max(obstacle, box.Max.Y);
                        }
                    }
                }
            }
            if (obstacle == float.MinValue) return;
            float yd = obstacle - Pos.Y;
            if (yd > 0.6001f && yd <= 1.2f) _autoJumpTime = 1;
        }

        private bool CanStepUp(VoxelWorld w, float h)
        {
            Vector3 up = Collide(w, Pos, new Vector3(0, h, 0));
            if (up.Y < h - 1e-3f) return false;
            Vector3 dir = new Vector3(MathF.Sin(Yaw), 0, -MathF.Cos(Yaw)) * 0.3f;
            Vector3 across = Collide(w, Pos + up, dir);
            return across.LengthSquared() > 0.01f;
        }

        private bool TouchesFluid(VoxelWorld w, ushort fluid, float height)
        {
            int x0 = (int)MathF.Floor(Pos.X - Width / 2), x1 = (int)MathF.Floor(Pos.X + Width / 2);
            int z0 = (int)MathF.Floor(Pos.Z - Width / 2), z1 = (int)MathF.Floor(Pos.Z + Width / 2);
            int y0 = (int)MathF.Floor(Pos.Y + 0.01f), y1 = (int)MathF.Floor(Pos.Y + height);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (w.GetFluid(x, y, z) == fluid) return true;
            return false;
        }

        public void Damage(float amount, string cause)
        {
            if (InvulnerableTicks > 0 || amount <= 0 || Creative && cause!="void") return;
            if (cause.StartsWith("mob:",StringComparison.Ordinal) || cause.StartsWith("arrow:",StringComparison.Ordinal) ||
                cause.StartsWith("fireball:",StringComparison.Ordinal) || cause is "explosion" or "end_crystal" or "fire" or "lava")
                amount=Equipment.Absorb(amount);
            if (cause is "fire" or "lava" && PotionLevel(PotionKind.FireResistance)>0) return;
            if(cause is not ("void" or "starve")) amount*=1f-.2f*PotionLevel(PotionKind.Resistance);
            if(cause is not ("void" or "starve"))
            {
                int protection=ProtectionLevel+(cause=="fall"?FeatherFallingLevel*3:0);
                amount*=1f-Math.Min(20,protection)*.04f;
            }
            Health -= amount;
            HurtTime = 10;
            InvulnerableTicks = 10;
            OnDamage?.Invoke(amount, cause);
        }

        public bool Intersects(Point3 p)
        {
            Box b = Bounds(Pos);
            return b.Max.X > p.X && b.Min.X < p.X + 1 && b.Max.Y > p.Y && b.Min.Y < p.Y + 1 && b.Max.Z > p.Z && b.Min.Z < p.Z + 1;
        }
    }
}
