using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public readonly WaterParticles WaterParticles = new();
        public Action<string, Vector3, float, float> PlayWaterSound;
        private WaterMotion _playerWater;
        private bool _earsSubmerged;
        private readonly Random _waterAudio = new();

        private void PlayerWaterFeedback(bool wasInWater, Vector3 entryVelocity)
        {
            if (Player.HeadInWater != _earsSubmerged)
            {
                _earsSubmerged = Player.HeadInWater;
                PlayWaterSound?.Invoke(_earsSubmerged ? "ambient.underwater.enter" : "ambient.underwater.exit",
                    Player.Pos,_earsSubmerged ? .5f : .3f,0);
            }
            if (_earsSubmerged)
            {
                float roll = _waterAudio.NextSingle();
                string suffix = roll < .0001f ? ".ultra_rare" : roll < .001f ? ".rare" : roll < .01f ? "" : null;
                if (suffix!=null) PlayWaterSound?.Invoke("ambient.underwater.loop.additions"+suffix,Player.Pos,1f,0f);
            }
            WaterFeedback(ref _playerWater, Player.Pos, Player.Pos - Player.PrevPos, entryVelocity,
                PlayerEntity.Width, Player.EyeHeight, Player.InWater, wasInWater, true);
        }

        private void MobWaterFeedback(Mob mob, bool wasInWater, Vector3 entryVelocity)
        {
            WaterFeedback(ref mob.WaterMotion, mob.Pos, mob.Pos - mob.PrevPos, entryVelocity,
                mob.Info.Width, mob.Info.EyeHeight, mob.InWater, wasInWater, false);
        }

        private void WaterFeedback(ref WaterMotion state, Vector3 feet, Vector3 movement, Vector3 velocity,
            float width, float eyeHeight, bool inWater, bool wasInWater, bool player)
        {
            if (state.SplashCooldown > 0) state.SplashCooldown--;
            if (state.StrokeCooldown > 0) state.StrokeCooldown--;
            if (!inWater || (player && Player.Flying))
            {
                state.SwimDistance = 0;
                return;
            }

            string voice = player ? "entity.player." : "entity.generic.";
            var surface = WaterSurface(feet, eyeHeight + 0.35f);
            bool atSurface = surface.HasValue;
            bool entered = !wasInWater;
            float swimSpeed = MathF.Sqrt(0.2f * (velocity.X * velocity.X + velocity.Z * velocity.Z) + velocity.Y * velocity.Y);
            if (entered && state.SplashCooldown == 0)
            {
                float volume = Math.Min(1f, swimSpeed * 0.2f);
                PlayWaterSound?.Invoke(voice + (player && volume >= 0.25f ? "splash.high_speed" : "splash"), feet,
                    Math.Max(0.12f, volume), WaterPitch());
                int count = (int)MathF.Ceiling(1f + width * 20f);
                if (atSurface)
                    WaterParticles.Burst(surface.Value + Vector3.UnitY * 0.015f, movement, width * 2f, count, bubble: false);
                WaterParticles.Burst(atSurface ? surface.Value - Vector3.UnitY * 0.23f : feet + Vector3.UnitY * 0.16f,
                    movement, width, count, bubble: true);
                state.WakeCooldown = 5;
                state.StrokeCooldown = 7;
                state.SplashCooldown = 12;
            }

            // Passive vertical bobbing at the surface does not count as a stroke.
            float vertical = !player || Player.Swimming || _held.Jump || _held.Sink || _held.Sneak ? movement.Y : 0f;
            state.SwimDistance += new Vector3(movement.X, vertical, movement.Z).Length() * .6f;
            if (state.StrokeCooldown == 0 && state.SwimDistance >= 1f)
            {
                state.SwimDistance %= 1f;
                float volume = Math.Min(1f, swimSpeed * .35f);
                PlayWaterSound?.Invoke(voice + "swim", feet, volume, WaterPitch());
                if (!atSurface)
                    WaterParticles.Burst(feet + Vector3.UnitY * eyeHeight * 0.8f, movement, width * 0.5f, 2, bubble: true);
            }

            if (state.WakeCooldown > 0) state.WakeCooldown--;
            if (atSurface && state.WakeCooldown == 0 && movement.LengthSquared() > 0.0012f)
            {
                WaterParticles.Burst(surface.Value + Vector3.UnitY * 0.025f, movement, width * 1.5f, player ? 4 : 3, bubble: false);
                state.WakeCooldown = 5;
            }
        }

        private Vector3? WaterSurface(Vector3 feet, float reach)
        {
            int x = (int)MathF.Floor(feet.X), z = (int)MathF.Floor(feet.Z);
            int top = (int)MathF.Floor(feet.Y + reach);
            for (int y = (int)MathF.Floor(feet.Y - 0.1f); y <= top; y++)
                if (World.GetFluid(x, y, z) == B.Water && World.GetFluid(x, y + 1, z) != B.Water)
                {
                    float level = y + World.FluidSurface(B.Water, x, y, z, World.GetFluidLevel(x, y, z));
                    if (level >= feet.Y - 0.1f && level <= feet.Y + reach)
                        return new Vector3(feet.X, level, feet.Z);
                }
            return null;
        }

        private float WaterPitch() => ((float)_waterAudio.NextDouble() - (float)_waterAudio.NextDouble()) * 0.4f;
    }
}
