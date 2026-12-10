using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        private static bool CanCarry(string name) => name is "dirt" or "coarse_dirt" or "rooted_dirt" or "grass_block"
            or "podzol" or "mycelium" or "sand" or "red_sand" or "gravel" or "clay" or "cactus"
            or "pumpkin" or "carved_pumpkin" or "melon" or "crimson_nylium" or "warped_nylium"
            or "netherrack" or "moss_block" or "mud" or "brown_mushroom" or "red_mushroom"
            or "dandelion" or "poppy" or "blue_orchid" or "allium" or "azure_bluet" or "oxeye_daisy"
            or "cornflower" or "lily_of_the_valley" or "red_tulip" or "white_tulip" or "orange_tulip" or "pink_tulip";

        private void EndermanAi(VoxelWorld world, PlayerEntity player, Mob mob)
        {
            Vector3 eye = mob.Pos + Vector3.UnitY * mob.Info.EyeHeight;
            Vector3 playerEye = player.Pos + Vector3.UnitY * player.EyeHeight;
            Vector3 toward = eye - playerEye;
            float distance = toward.Length();
            int x = (int)MathF.Floor(mob.Pos.X), y = (int)MathF.Floor(mob.Pos.Y), z = (int)MathF.Floor(mob.Pos.Z);
            bool underSky = world.HeightAt(x, z) <= y + (int)mob.Info.EyeHeight;
            bool wet = mob.InWater || Raining && underSky && !world.Gen.Nether &&
                global::TerrariaVoxel_Dev.Integration.VoxelGame.PrecipitationType(world.BiomeAt(x, z), y) == 1;
            if (wet)
            {
                if (mob.Age % 20 == 0) Hurt(mob, 1f, null, 0f);
                if (mob.TeleportCooldown == 0) TryEnderTeleport(world, mob, mob.Pos);
                if (mob.Dead) return;
            }
            if (mob.Aggressive && !world.Gen.Nether && !Raining && SkyDarken < 4 &&
                underSky && mob.SeeTime > 600 && R.Next(30) == 0)
            {
                mob.Aggressive = mob.Targeting = false;
                mob.SeeTime = 0;
                TryEnderTeleport(world, mob, mob.Pos);
                return;
            }

            if (!mob.Aggressive)
            {
                if (mob.Age % 16 == 0 && (mob.CombatTarget == null || mob.CombatTarget.Dead))
                    mob.CombatTarget = Mobs.Find(other => other.Kind == MobKind.Endermite && !other.Dead && !other.Removed
                        && Vector3.DistanceSquared(other.Pos, mob.Pos) < 64f * 64f
                        && LineOfSight(world, eye, other.Pos + Vector3.UnitY * other.Info.EyeHeight));
                if (mob.CombatTarget is { Dead: false, Removed: false } mite)
                {
                    Navigate(world, mob, mite.Pos);
                    if (mob.AttackCooldown == 0 && Vector3.DistanceSquared(mob.Pos, mite.Pos) < 2.4f)
                    {
                        Hurt(mite, mob.Info.AttackDamage, mob.Pos, 0.4f);
                        mob.AttackCooldown = 20;
                        mob.AttackAnim = 0;
                    }
                    return;
                }
            }
            bool see = distance > 0.001f && distance <= mob.Info.FollowRange && player.Health > 0f &&
                LineOfSight(world, eye, playerEye);
            bool stared = see && !PlayerWearsPumpkin && Vector3.Dot(player.Look, toward / distance) > 1f - 0.025f / distance;
            if (!mob.Aggressive)
            {
                mob.StareTicks = stared ? mob.StareTicks + 1 : 0;
                if (mob.StareTicks < 5)
                {
                    if (stared)
                    {
                        mob.MoveTarget = null;
                        mob.LookYaw = float.MaxValue;
                    }
                    else AiPassiveStroll(world, player, mob);
                    EnderBlocks(world, mob, x, y, z);
                    return;
                }
                mob.Aggressive = mob.Targeting = true;
                MobSound(mob, "stare");
            }

            if (player.Health <= 0 || distance > mob.Info.FollowRange)
            {
                mob.Aggressive = mob.Targeting = false;
                mob.StareTicks = mob.SeeTime = 0;
                mob.Route = null;
                mob.MoveTarget = null;
                return;
            }
            mob.LookYaw = float.MaxValue;
            mob.SeeTime++;
            if (mob.TeleportCooldown == 0 && ((stared && distance < 4f) || (distance > 16f && mob.SeeTime % 30 == 0) ||
                (mob.HurtTime == 9 && R.Next(3) == 0)))
                TryEnderTeleport(world, mob, stared ? mob.Pos : player.Pos);
            if (see && InMeleeRange(mob, player))
            {
                mob.MoveTarget = null;
                if (mob.AttackCooldown == 0)
                {
                    HurtPlayer?.Invoke(mob.Info.AttackDamage, mob.Pos, "mob:Enderman");
                    mob.AttackCooldown = 20;
                    mob.AttackAnim = 0;
                }
            }
            else if (!stared || distance > 12f)
            {
                Navigate(world, mob, player.Pos);
                mob.MoveSpeed *= 1.4f;
            }
            else mob.MoveTarget = null;
        }

        private bool TryEnderTeleport(VoxelWorld world, Mob mob, Vector3 around)
        {
            mob.TeleportCooldown = 8;
            for (int attempt = 0; attempt < 18; attempt++)
            {
                int x = (int)MathF.Floor(around.X) + R.Next(-32, 33), z = (int)MathF.Floor(around.Z) + R.Next(-32, 33);
                if (!world.HasColumn(x >> 4, z >> 4)) continue;
                int y = Math.Clamp((int)MathF.Floor(around.Y) + R.Next(-28, 29), 2, VoxelWorld.Height - 4);
                while (y > 1 && !Blocks.IsSolid(world.GetBlock(x, y - 1, z))) y--;
                if (!ValidGround(world.GetBlock(x, y - 1, z))) continue;
                Vector3 pos = new(x + 0.5f, y, z + 0.5f);
                if (Vector3.DistanceSquared(pos, mob.Pos) < 4f || !SpaceFree(world, pos, mob.Info)) continue;
                MobSound(mob, "teleport");
                mob.LastTeleport = mob.Pos;
                mob.TeleportTicks = 12;
                mob.Pos = mob.PrevPos = pos;
                mob.Vel = Vector3.Zero;
                mob.FallDistance = 0f;
                mob.Route = null;
                mob.MoveTarget = null;
                mob.RepathAt = 0;
                MobSound(mob, "teleport");
                return true;
            }
            return false;
        }

        private void EnderBlocks(VoxelWorld world, Mob mob, int x, int y, int z)
        {
            if (mob.CarriedBlock == B.Air)
            {
                if (R.Next(160) != 0) return;
                var cell = new Point3(x + R.Next(-2, 3), y + R.Next(-1, 3), z + R.Next(-2, 3));
                ushort tile = world.GetBlock(cell.X, cell.Y, cell.Z);
                if (!CanCarry(Blocks.Get(tile).Name)) return;
                Vector3 from = mob.Pos + Vector3.UnitY * mob.Info.EyeHeight;
                Vector3 diff = cell.ToVector3() + new Vector3(0.5f) - from;
                if (!world.Raycast(from, diff, diff.Length() + 0.05f, out Point3 hit, out _) || !hit.Equals(cell)) return;
                if (world.SetBlock(cell.X, cell.Y, cell.Z, B.Air)) mob.CarriedBlock = tile;
            }
            else
            {
                if (R.Next(400) != 0) return;
                int tx = x + R.Next(-1, 2), ty = y + R.Next(-1, 2), tz = z + R.Next(-1, 2);
                Vector3 at = new(tx, ty, tz);
                ushort support = world.GetBlock(tx, ty - 1, tz);
                if (world.GetBlock(tx, ty, tz) != B.Air || !Blocks.IsOpaque(support) || support == B.Bedrock ||
                    Mobs.Exists(other => !other.Dead && other.Intersects(at, at + Vector3.One))) return;
                if (world.SetBlock(tx, ty, tz, mob.CarriedBlock)) mob.CarriedBlock = B.Air;
            }
        }
    }
}
