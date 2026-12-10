using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    public struct WaterParticle
    {
        public Vector3 Previous, Position, Velocity;
        public int Age, Life;
        public float Size;
        public bool Bubble;
    }

    internal struct WaterMotion
    {
        public float SwimDistance;
        public int WakeCooldown, StrokeCooldown, SplashCooldown;
    }

    public sealed class WaterParticles
    {
        private const int Limit = 320;
        private readonly List<WaterParticle> _particles = new(Limit);
        private readonly Random _random = new();
        public IReadOnlyList<WaterParticle> Particles => _particles;

        public void Tick(VoxelWorld world)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var particle = _particles[i];
                particle.Previous = particle.Position;
                particle.Velocity.Y += particle.Bubble ? 0.002f : -0.045f;
                particle.Position += particle.Velocity;
                particle.Velocity *= particle.Bubble ? 0.85f : 0.96f;
                particle.Age++;
                if (particle.Age >= particle.Life ||
                    (particle.Bubble && !world.IsSubmerged(particle.Position, B.Water)) ||
                    (!particle.Bubble && world.IsSubmerged(particle.Position, B.Water)))
                    _particles.RemoveAt(i);
                else
                    _particles[i] = particle;
            }
        }

        public void Burst(Vector3 position, Vector3 movement, float width, int count, bool bubble)
        {
            for (int i = 0; i < count && _particles.Count < Limit; i++)
            {
                var spread = new Vector3(Next() - 0.5f, 0f, Next() - 0.5f) * width;
                var origin = position + spread;
                _particles.Add(new WaterParticle
                {
                    Position = origin, Previous = origin, Bubble = bubble,
                    Velocity = new Vector3(movement.X * 0.35f + spread.X * 0.25f,
                        bubble ? 0.015f + Next() * 0.025f : 0.08f + Next() * 0.11f,
                        movement.Z * 0.35f + spread.Z * 0.25f),
                    Size = (bubble ? 0.055f : 0.13f) + Next() * 0.08f,
                    Life = bubble ? 9 + _random.Next(13) : 5 + _random.Next(7)
                });
            }
        }

        private float Next() => (float)_random.NextDouble();
    }
}
