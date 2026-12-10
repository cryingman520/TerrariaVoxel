using System;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    internal static class JavaSky
    {
        private const int Period = 24000;
        private static readonly Color DaySky = new Color(0x78, 0xa7, 0xff);
        private static readonly Color DayFog = new Color(0xc0, 0xd8, 0xff);
        private static readonly (int tick, float value)[] Stars =
        {
            (92, 0.037f), (627, 0f), (11373, 0f), (11732, 0.016f), (11959, 0.044f), (12399, 0.143f),
            (12729, 0.258f), (13228, 0.5f), (22772, 0.5f), (23032, 0.364f), (23356, 0.225f), (23758, 0.101f)
        };

        internal readonly struct Sample
        {
            public readonly Color Sky, Fog, Cloud;
            public readonly float Stars, SkyLight, Daylight;

            public Sample(Color sky, Color fog, Color cloud, float stars, float skyLight, float daylight)
            {
                Sky = sky;
                Fog = fog;
                Cloud = cloud;
                Stars = stars;
                SkyLight = skyLight;
                Daylight = daylight;
            }
        }

        // The cycle envelopes and star levels come from data/minecraft/timeline/day.json (26.2).
        public static Sample At(float tick)
        {
            tick -= MathF.Floor(tick / Period) * Period;
            float day = DayEnvelope(tick, 133, 11867, 13670, 22330);
            float skyLight = MathHelper.Lerp(0.24f, 1f, DayEnvelope(tick, 730, 11270, 13140, 22860));
            Color nightFog = tick < 12000f || tick >= 22330f ? new Color(0x16, 0x16, 0x16) :
                Color.Lerp(new Color(0x0c, 0x0c, 0x16), new Color(0x16, 0x16, 0x16),
                    MathHelper.Clamp((tick - 13670f) / (22330f - 13670f), 0f, 1f));
            return new Sample(Color.Lerp(Color.Black, DaySky, day),
                new Color(DayFog.ToVector3() * Color.Lerp(nightFog, Color.White, day).ToVector3()),
                Color.Lerp(new Color(0x19, 0x19, 0x26), Color.White, day),
                StarBrightness(tick), skyLight, day);
        }

        private static float DayEnvelope(float tick, int morning, int evening, int night, int lateNight)
        {
            if (tick >= morning && tick <= evening) return 1f;
            if (tick >= night && tick <= lateNight) return 0f;
            if (tick > evening && tick < night) return (night - tick) / (night - evening);
            if (tick < morning) tick += Period;
            return (tick - lateNight) / (Period + morning - lateNight);
        }

        private static float StarBrightness(float tick)
        {
            var previous = Stars[^1];
            if (tick < Stars[0].tick) previous.tick -= Period;
            else if (tick >= previous.tick) return MathHelper.Lerp(previous.value, Stars[0].value,
                (tick - previous.tick) / (Period + Stars[0].tick - previous.tick));
            foreach (var next in Stars)
            {
                if (tick <= next.tick)
                    return MathHelper.Lerp(previous.value, next.value, (tick - previous.tick) / (next.tick - previous.tick));
                previous = next;
            }
            return previous.value;
        }
    }
}
