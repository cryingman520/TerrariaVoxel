using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        public float DayTime;
        public Mob OwnerTarget;
        internal Action<Mob, VoxelWorld> VillagerTick;
        private static bool FireImmune(Mob mob) => mob.Kind is MobKind.Blaze or MobKind.Ghast or MobKind.ZombifiedPiglin or MobKind.WitherSkeleton or MobKind.EndCrystal or MobKind.EnderDragon or MobKind.MagmaCube or MobKind.Wither;

        public void Navigate(VoxelWorld world, Mob mob, Vector3 target)
        {
            mob.MoveSpeed = mob.Info.Speed;
            if (mob.InWater) { mob.MoveTarget = target; return; }
            if (mob.Age >= mob.RepathAt)
            {
                mob.Route = _navigation.Find(world, mob, target);
                mob.RouteStep = 0;
                mob.RepathAt = mob.Age + 15;
            }
            mob.MoveTarget = null;
            if (mob.Route == null) return;
            while (mob.RouteStep < mob.Route.Count)
            {
                var node = MobNavigation.Feet(mob.Route[mob.RouteStep]);
                if (Vector3.DistanceSquared(node, mob.Pos) > 0.3f) { mob.MoveTarget = node; return; }
                mob.RouteStep++;
            }
        }

        private bool TickSpecialAi(VoxelWorld world, PlayerEntity player, Mob mob)
        {
            if (mob.FreezeTicks > 0) mob.FreezeTicks = Math.Max(0, mob.FreezeTicks - 2);
            int x = (int)MathF.Floor(mob.Pos.X), y = (int)MathF.Floor(mob.Pos.Y), z = (int)MathF.Floor(mob.Pos.Z);
            if (Blocks.Get(world.GetBlock(x, y, z)).Name == "powder_snow" && !FireImmune(mob))
            {
                mob.FreezeTicks = Math.Min(140, mob.FreezeTicks + 3);
                mob.Vel *= new Vector3(0.9f, 0.25f, 0.9f);
                mob.FireTicks = 0;
                if (mob.FreezeTicks == 140 && mob.Age % 40 == 0) Hurt(mob, 1f, null, 0f);
            }
            if (mob.BreedCooldown > 0) mob.BreedCooldown--;
            if (mob.LoveTicks > 0) mob.LoveTicks--;
            if (mob.Kind == MobKind.Villager)
            {
                VillagerTick?.Invoke(mob, world);
                return mob.MoveTarget != null;
            }
            if(AdditionalBehavior(world,player,mob)) return true;
            if (ContentMobBehavior(world, player, mob)) return true;
            if (mob.Kind == MobKind.Enderman)
            {
                EndermanAi(world, player, mob);
                return true;
            }
            if (mob.Kind is MobKind.Blaze or MobKind.Ghast)
            {
                FlyingAttack(world, player, mob);
                return true;
            }
            if (mob.Kind == MobKind.IronGolem && (mob.CombatTarget == null || mob.CombatTarget.Dead) && mob.Age % 20 == 0)
                mob.CombatTarget = Mobs.Find(other => other != mob && !other.Dead && other.Info.Hostile &&
                    other.Kind != MobKind.Creeper && Vector3.DistanceSquared(mob.Pos, other.Pos) < 32 * 32);
            if (mob.Kind == MobKind.Wolf && mob.Tamed && !mob.Sitting && OwnerTarget is { Dead: false } target)
                if (target != mob && !target.Tamed && target.Kind != MobKind.Creeper) mob.CombatTarget = target;
            if (mob.CombatTarget is { Dead: false } enemy)
            {
                Navigate(world, mob, enemy.Pos);
                if (mob.AttackCooldown == 0 && Vector3.DistanceSquared(mob.Pos, enemy.Pos) < MathF.Pow(mob.HalfW + enemy.HalfW + 1.1f, 2))
                {
                    Hurt(enemy, mob.Kind == MobKind.IronGolem ? 7.5f + R.Next(15) : mob.Info.AttackDamage, mob.Pos, 0.4f);
                    if (mob.Kind == MobKind.IronGolem) enemy.Vel.Y += 0.4f;
                    mob.AttackCooldown = mob.Kind == MobKind.IronGolem ? 10 : 20;
                    mob.AttackAnim = 0;
                }
                return true;
            }
            if (mob.Tamed)
            {
                if (mob.InWater) mob.Sitting = false;
                if (mob.Sitting) { mob.MoveTarget = null; mob.Vel.X = mob.Vel.Z = 0; return true; }
                float distance = Vector3.DistanceSquared(mob.Pos, player.Pos);
                if (distance > 144f && player.OnGround)
                    for (int attempt = 0; attempt < 10; attempt++)
                    {
                        var pos = player.Pos + new Vector3(R.Next(-3, 4), R.Next(-1, 2), R.Next(-3, 4));
                        if (Vector2.Distance(new Vector2(pos.X, pos.Z), new Vector2(player.Pos.X, player.Pos.Z)) < 2f ||
                            !ValidGround(world.GetBlock((int)MathF.Floor(pos.X), (int)MathF.Floor(pos.Y) - 1, (int)MathF.Floor(pos.Z))) ||
                            !SpaceFree(world, pos, mob.Info)) continue;
                        mob.Pos = mob.PrevPos = pos;
                        mob.Route = null;
                        mob.Vel = Vector3.Zero;
                        break;
                    }
                if (distance > 100f) { Navigate(world, mob, player.Pos); return true; }
            }
            if (mob.Kind == MobKind.ZombifiedPiglin && mob.Aggressive)
            {
                AiHostile(world, player, mob);
                return true;
            }
            return false;
        }

        private void PushEntities(VoxelWorld world, PlayerEntity player)
        {
            for (int i = 0; i < Mobs.Count; i++)
            {
                var mob = Mobs[i];
                if (mob.Dead || mob.Removed || mob.WardenBurrowing || world.GetColumn((int)MathF.Floor(mob.Pos.X) >> 4, (int)MathF.Floor(mob.Pos.Z) >> 4) == null) continue;
                var playerMin = player.Pos - new Vector3(PlayerEntity.Width / 2, 0, PlayerEntity.Width / 2);
                var playerMax = player.Pos + new Vector3(PlayerEntity.Width / 2, player.Height, PlayerEntity.Width / 2);
                if (player.Health > 0 && mob.Intersects(playerMin, playerMax))
                    ApplyPush(mob.Pos, player.Pos, ref mob.Vel, ref player.Vel, mob.Kind == MobKind.IronGolem);
                int overlapping = 0;
                for (int j = i + 1; j < Mobs.Count; j++)
                {
                    var other = Mobs[j];
                    if (other.Dead || other.Removed || other.WardenBurrowing || !mob.Intersects(other.Pos - new Vector3(other.HalfW, 0, other.HalfW),
                        other.Pos + new Vector3(other.HalfW, other.Info.Height, other.HalfW))) continue;
                    overlapping++;
                    ApplyPush(mob.Pos, other.Pos, ref mob.Vel, ref other.Vel, mob.Kind == MobKind.IronGolem);
                }
                if (overlapping >= 24 && GameTime % 20 == 0) Hurt(mob, 6, null, 0);
            }
        }

        private static void ApplyPush(Vector3 from, Vector3 to, ref Vector3 first, ref Vector3 second, bool immovable)
        {
            var delta = to - from;
            float max = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Z));
            if (max < 0.01f) return;
            float length = MathF.Sqrt(max);
            var force = new Vector3(delta.X, 0, delta.Z) / length * Math.Min(1f, 1f / length) * 0.05f;
            if (!immovable) first -= force;
            second += force;
        }

        public bool IntersectsBlock(Point3 cell)
            => Mobs.Exists(mob => !mob.Dead && !mob.Removed &&
                mob.Intersects(cell.ToVector3(), cell.ToVector3() + Vector3.One));
    }
}
