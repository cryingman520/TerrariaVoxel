using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        public readonly HashSet<long> VillageResidents = new();

        private void SpawnVillageResidents(VoxelWorld world, PlayerEntity player)
        {
            if (GameTime % 20 != 1) return;
            int x = (int)MathF.Floor(player.Pos.X), z = (int)MathF.Floor(player.Pos.Z);
            foreach (var village in world.Gen.VillagesNear(x, z))
            {
                long key = VoxelWorld.Key(village.X, village.Z);
                if (VillageResidents.Contains(key) || Math.Abs(village.X - x) > 65 || Math.Abs(village.Z - z) > 65 ||
                    !world.IsFinal(village.X >> 4, village.Z >> 4)) continue;
                var residents = new List<Mob>();
                bool ready = true;
                for (int i = 0; i < 6; i++)
                {
                    var (hx, hz) = Villages.House(village, i);
                    if (!world.IsFinal(hx >> 4, hz >> 4)) { ready = false; break; }
                    int y = world.Gen.Climate(hx, hz).Height + 1;
                    var bed = new Point3(hx - 2, y, hz);
                    if (!Blocks.Get(world.GetBlock(bed.X, bed.Y, bed.Z)).Name.EndsWith("_bed", StringComparison.Ordinal)) continue;
                    residents.Add(new Mob(MobKind.Villager, new Vector3(hx + 0.5f, y, hz + 0.5f), i)
                        { Home = bed, Persistent = true, Variant=village.Style });
                }
                if (!ready) continue;
                VillageResidents.Add(key);
                if (residents.Count == 0) continue;
                Mobs.AddRange(residents);
                int golemX = village.X + 4;
                int golemY = world.Gen.Climate(golemX, village.Z).Height + 1;
                Mobs.Add(new Mob(MobKind.IronGolem, new Vector3(golemX + 0.5f, golemY, village.Z + 0.5f), 0)
                    { Persistent = true, Home = new Point3(village.X, village.Y, village.Z) });
                var first = residents[0];
                Mobs.Add(new Mob(MobKind.Cat, first.Pos + new Vector3(1, 0, 1), 0) { Persistent = true });
            }
        }

        private void NetherSpawns(VoxelWorld world, PlayerEntity player)
        {
            if (GameTime % 20 != 0 || Mobs.Count >= 36) return;
            for (int i = 0; i < 6; i++)
            {
                var pos = player.Pos + new Vector3(R.Next(-52, 53), 0, R.Next(-52, 53));
                if (Vector3.DistanceSquared(player.Pos, pos) < 24 * 24) continue;
                int x = (int)MathF.Floor(pos.X), z = (int)MathF.Floor(pos.Z);
                if (!world.IsFinal(x >> 4, z >> 4)) continue;
                var climate = world.Gen.Climate(x, z);
                int roll = R.Next(100);
                MobKind kind = climate.Biome == Biome.WarpedForest ? MobKind.Enderman : climate.Biome == Biome.SoulSandValley && roll < 60 ? MobKind.Skeleton :
                    roll < 12 ? MobKind.Ghast : climate.Biome == Biome.BasaltDeltas && roll < 40
                    ? MobKind.Blaze : climate.Biome==Biome.CrimsonForest&&roll>=55?MobKind.Hoglin:
                    climate.Biome==Biome.BasaltDeltas&&roll>=42?MobKind.MagmaCube:roll < 52 ? MobKind.Piglin : MobKind.ZombifiedPiglin;
                pos.Y = Math.Max(33, climate.Height + 1) + (kind is MobKind.Blaze or MobKind.Ghast ? R.Next(5, 16) : 0);
                if (!SpaceFree(world, pos, MobInfo.Of(kind))) continue;
                if (kind is not (MobKind.Blaze or MobKind.Ghast) && !ValidGround(world.GetBlock(x, (int)pos.Y - 1, z))) continue;
                Mobs.Add(new Mob(kind, pos, 0));
                return;
            }
        }

        private void FlyingAttack(VoxelWorld world, PlayerEntity player, Mob mob)
        {
            var origin = mob.Pos + new Vector3(0, mob.Info.EyeHeight, 0);
            var delta = player.Pos + new Vector3(0, player.EyeHeight, 0) - origin;
            float range = mob.Info.FollowRange;
            if (player.Health <= 0 || delta.LengthSquared() > range * range)
            {
                mob.Targeting = false;
                mob.ShootCooldown=0;
                if (mob.Age % 40 == 0) mob.Vel += new Vector3(R.Next(-5,6), R.Next(-3,4), R.Next(-5,6)) * 0.01f;
                return;
            }
            mob.Targeting = true;
            mob.Yaw = MathF.Atan2(delta.X, -delta.Z);
            if (Math.Abs(delta.Y) > 3f) mob.Vel.Y += Math.Sign(delta.Y) * 0.018f;
            if (delta.LengthSquared() > 196f) mob.Vel += Vector3.Normalize(delta) * 0.013f;
            if (!LineOfSight(world, origin, origin + delta) || delta.LengthSquared() < 1f)
            {
                mob.ShootCooldown = 0;
                return;
            }
            mob.ShootCooldown++;
            int charge = mob.Kind == MobKind.Ghast ? 20 : 60;
            if (mob.ShootCooldown < charge) return;
            mob.ShootCooldown = mob.Kind == MobKind.Ghast ? -40 : -30;
            mob.AttackAnim=0;
            var direction = Vector3.Normalize(delta);
            Entities?.Entities.Add(new FireOrb(origin + direction * (mob.HalfW + 0.2f), direction,
                player, mob.Kind, (at, from) =>
                {
                    HurtPlayer?.Invoke(mob.Kind == MobKind.Ghast ? 6 : 5, from, "fireball:" + mob.Kind);
                    player.FireTicks = Math.Max(player.FireTicks, 100);
                }));
            Sound?.Invoke("entity." + mob.Kind.ToString().ToLowerInvariant() + ".shoot", origin);
        }
    }

    internal sealed class FireOrb : Entity
    {
        private readonly PlayerEntity _target;
        private readonly Action<Vector3, Vector3> _impact;
        private readonly MobKind _kind;

        internal FireOrb(Vector3 origin, Vector3 direction, PlayerEntity target, MobKind kind, Action<Vector3, Vector3> impact)
        {
            Pos = PrevPos = origin;
            Vel = direction * 0.48f;
            _target = target;
            _impact = impact;
            _kind = kind;
        }

        public float Radius => _kind == MobKind.Ghast ? 0.32f : 0.16f;
        public override void Tick(VoxelWorld world, EntityManager manager)
        {
            PrevPos = Pos;
            if (++Age >= 120) { Removed = true; return; }
            for (int i = 0; i < 3; i++)
            {
                Pos += Vel / 3f;
                if (world.IsSolidForCollision((int)MathF.Floor(Pos.X), (int)MathF.Floor(Pos.Y), (int)MathF.Floor(Pos.Z)))
                { Removed = true; return; }
                Vector3 distance = Pos - _target.Pos;
                if (_target.Health > 0 && Math.Abs(distance.X) < 0.3f + Radius && Math.Abs(distance.Z) < 0.3f + Radius &&
                    distance.Y > -Radius && distance.Y < _target.Height + Radius)
                {
                    _impact(Pos, PrevPos);
                    Removed = true;
                    return;
                }
            }
        }
    }
}
