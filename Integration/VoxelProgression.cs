using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public enum VoxelWeather : byte { Clear, Rain, Thunder }
    public readonly record struct ExperienceMote(Vector3 Position, Vector3 Velocity, int Points, int Life, int Dimension);

    public sealed partial class VoxelGame
    {
        public readonly BlockChips Chips = new();
        private readonly List<ExperienceMote> _experience = new();
        public IReadOnlyList<ExperienceMote> ExperienceMotes => _experience;
        public int ExperiencePoints { get; private set; }
        public VoxelWeather Weather { get; private set; }
        public int WeatherTicks { get; private set; } = 14000;
        public float Precipitation { get; private set; }
        public int LightningFlash { get; private set; }

        public static int ExperienceForNextLevel(int level)
            => level < 15 ? 7 + 2 * level : level < 30 ? 37 + 5 * (level - 15) : 112 + 9 * (level - 30);

        public (int Level, float Progress) ExperienceLevel()
        {
            int level = 0, points = ExperiencePoints;
            while (points >= ExperienceForNextLevel(level)) points -= ExperienceForNextLevel(level++);
            return (level, points / (float)ExperienceForNextLevel(level));
        }

        private bool SpendExperienceLevels(int cost)
        {
            var (level, progress)=ExperienceLevel();
            if(cost<=0||level<cost) return false;
            level-=cost;
            int points=0;
            for(int i=0;i<level;i++) points+=ExperienceForNextLevel(i);
            ExperiencePoints=points+(int)(progress*ExperienceForNextLevel(level));
            return true;
        }

        public void RestoreProgression(int points, int weather, int ticks)
        {
            ExperiencePoints = Math.Max(0, points);
            Weather = weather is >= 0 and <= 2 ? (VoxelWeather)weather : VoxelWeather.Clear;
            WeatherTicks = Math.Max(1, ticks);
            Precipitation = Weather == VoxelWeather.Clear ? 0f : 1f;
        }

        public void RestoreExperienceMote(ExperienceMote mote)
        {
            if (mote.Points > 0 && mote.Life is > 0 and <= 6000 && mote.Dimension is >= 0 and <= 2) _experience.Add(mote);
        }

        private void GrantMiningExperience(BlockDef block, ItemDef tool, Point3 cell)
        {
            if (!Items.CanHarvest(block, tool)) return;
            var range = block.Name.Replace("deepslate_", "", StringComparison.Ordinal) switch
            {
                "coal_ore" => (0, 2), "diamond_ore" or "emerald_ore" => (3, 7),
                "redstone_ore" => (1, 5), "lapis_ore" or "nether_quartz_ore" => (2, 5),
                "nether_gold_ore" => (0, 1), _ => (0, 0)
            };
            int points = _rng.Next(range.Item1, range.Item2 + 1);
            SpawnExperience(cell.ToVector3() + new Vector3(0.5f), points);
        }

        private void SpawnExperience(Vector3 position, int points)
        {
            if (points <= 0) return;
            var motion = new Vector3((float)_rng.NextDouble() * 0.1f - 0.05f, 0.11f,
                                     (float)_rng.NextDouble() * 0.1f - 0.05f);
            _experience.Add(new ExperienceMote(position, motion, points, 6000, DimensionIndex));
        }

        internal static int PrecipitationType(Biome biome, int y)
        {
            if (biome is Biome.Desert or Biome.Badlands || biome is >= Biome.NetherWastes and <= Biome.EndMidlands) return 0;
            if(biome is Biome.FrozenOcean or Biome.DeepFrozenOcean) return 2;
            biome=BiomeInfo.Profile(biome);
            return biome is Biome.SnowyPlains or Biome.SnowyTaiga or Biome.SnowyPeaks or Biome.FrozenRiver
                || biome is Biome.Mountains && y > 96 ? 2 : 1;
        }

        private void TickProgression()
        {
            int dimension = DimensionIndex;
            for (int i = _experience.Count - 1; i >= 0; i--)
            {
                var mote = _experience[i];
                if (mote.Dimension != dimension) continue;
                if (mote.Life <= 1) { _experience.RemoveAt(i); continue; }
                Vector3 pos = mote.Position;
                Vector3 delta = Player.Pos + Vector3.UnitY * 0.75f - pos;
                float distance = delta.Length();
                if (distance < 0.65f)
                {
                    ExperiencePoints = (int)Math.Min(int.MaxValue, (long)ExperiencePoints + MendEquipment(mote.Points));
                    _experience.RemoveAt(i);
                    PlaySoundAt?.Invoke("entity.experience_orb.pickup", pos);
                    continue;
                }

                Vector3 velocity = mote.Velocity * 0.95f - Vector3.UnitY * 0.018f;
                if (distance < 6f && !World.Raycast(pos, delta / distance, distance, out _, out _))
                    velocity += delta / distance * (0.09f * MathF.Pow(1f - distance / 6f, 2));
                Vector3 next = pos + velocity;
                int x = (int)MathF.Floor(next.X), y = (int)MathF.Floor(next.Y), z = (int)MathF.Floor(next.Z);
                float floor = World.CollisionHeight(x, y, z);
                if (floor > 0f && velocity.Y < 0f && pos.Y >= y + floor && next.Y <= y + floor)
                {
                    next.Y = y + floor + 0.04f;
                    velocity = new Vector3(velocity.X * 0.55f, -velocity.Y * 0.32f, velocity.Z * 0.55f);
                }
                _experience[i] = mote with { Position = next, Velocity = velocity, Life = mote.Life - 1 };
            }

            if (DimensionIndex != 0) { Mobs.Raining = false; LightningFlash = 0; return; }
            if (--WeatherTicks <= 0)
            {
                Weather = Weather == VoxelWeather.Clear ? (_rng.Next(5) == 0 ? VoxelWeather.Thunder : VoxelWeather.Rain) : VoxelWeather.Clear;
                WeatherTicks = Weather == VoxelWeather.Clear ? _rng.Next(12000, 180001) : _rng.Next(3600, 12001);
            }
            Precipitation = Math.Clamp(Precipitation + (Weather == VoxelWeather.Clear ? -0.0125f : 0.0125f), 0f, 1f);
            Mobs.Raining = Precipitation > 0.15f;
            int px = (int)MathF.Floor(Player.Pos.X), py = (int)MathF.Floor(Player.Pos.Y + Player.EyeHeight),
                pz = (int)MathF.Floor(Player.Pos.Z);
            if (Mobs.Raining && !Player.HeadInWater && World.TickCount % 18 == 0 && py >= World.HeightAt(px, pz)
                && PrecipitationType(World.BiomeAt(px, pz), py) == 1)
                PlayWaterSound?.Invoke("weather.rain", Player.Pos, Precipitation * 0.43f, 0f);
            if (LightningFlash > 0) LightningFlash--;
            if (Weather != VoxelWeather.Thunder || Precipitation < 0.7f || _rng.Next(1000) != 0) return;
            int sx = (int)MathF.Floor(Player.Pos.X) + _rng.Next(-36, 37);
            int sz = (int)MathF.Floor(Player.Pos.Z) + _rng.Next(-36, 37);
            int sy = World.HeightAt(sx, sz);
            if (sy <= 0 || PrecipitationType(World.BiomeAt(sx, sz), sy) != 1) return;
            LightningFlash = 4;
            Vector3 strike = new(sx + 0.5f, sy, sz + 0.5f);
            PlaySoundAt?.Invoke("entity.lightning_bolt.thunder", strike);
            if (Vector3.DistanceSquared(strike, Player.Pos) < 9f && World.HeightAt(px, pz) <= py)
            {
                Player.Damage(5f, "lightning");
                Player.FireTicks = Math.Max(Player.FireTicks, 100);
            }
            foreach (var mob in Mobs.Mobs)
                if (!mob.Dead && Vector3.DistanceSquared(strike, mob.Pos) < 9f)
                {
                    Mobs.Hurt(mob, 5f, null, 0f);
                    mob.FireTicks = Math.Max(mob.FireTicks, 100);
                }
        }
    }
}
