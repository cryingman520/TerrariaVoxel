using System;
using System.Collections.Generic;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Player
{
    /// <summary>Survival food state at 20 Hz, using Java 26.2's normal difficulty rules.</summary>
    public sealed class FoodData
    {
        public const int MaxLevel = 20;
        public int Level { get; private set; } = MaxLevel;
        public float Saturation { get; private set; } = 5f;
        public float Exhaustion { get; private set; }
        public int Timer { get; private set; }
        public bool CanEat(ItemDef item) => item?.Nutrition > 0 && (Level < MaxLevel || item.AlwaysEdible);

        public void Eat(ItemDef item)
        {
            Level = Math.Min(MaxLevel, Level + item.Nutrition);
            Saturation = Math.Min(Level, Saturation + 2f * item.Nutrition * item.SaturationModifier);
        }

        public void Exhaust(float amount) => Exhaustion = Math.Min(40f, Exhaustion + amount);

        public void Tick(PlayerEntity player)
        {
            if (Exhaustion > 4f)
            {
                Exhaustion -= 4f;
                if (Saturation > 0f) Saturation = Math.Max(0f, Saturation - 1f);
                else Level = Math.Max(0, Level - 1);
            }

            if (Saturation > 0f && Level == MaxLevel && player.Health < player.MaxHealth)
            {
                if (++Timer < 10) return;
                float spent = Math.Min(Saturation, 6f);
                player.Health = Math.Min(player.MaxHealth, player.Health + spent / 6f);
                Exhaust(spent);
            }
            else if (Level >= 18 && player.Health < player.MaxHealth)
            {
                if (++Timer < 80) return;
                player.Health = Math.Min(player.MaxHealth, player.Health + 1f);
                Exhaust(6f);
            }
            else if (Level == 0)
            {
                if (++Timer < 80) return;
                if (player.Health > 1f) player.Damage(1f, "starve");
            }
            Timer = 0;
        }

        public void Restore(int level, float saturation, float exhaustion, int timer)
        {
            Level = Math.Clamp(level, 0, MaxLevel);
            Saturation = Math.Clamp(saturation, 0f, Level);
            Exhaustion = Math.Clamp(exhaustion, 0f, 40f);
            Timer = Math.Clamp(timer, 0, 79);
        }
    }

    internal static class FoodProperties
    {
        public static void Apply(IEnumerable<ItemDef> definitions)
        {
            foreach (ItemDef item in definitions)
            {
                (int nutrition, float saturation) = item.Name switch
                {
                    "pufferfish" or "tropical_fish" => (1, 0.1f),
                    "potato" or "dried_kelp" => (1, 0.3f),
                    "beetroot" => (1, 0.6f),
                    "cod" or "salmon" or "cookie" or "sweet_berries" or "glow_berries" => (2, 0.1f),
                    "chicken" or "mutton" or "melon_slice" or "poisonous_potato" => (2, 0.3f),
                    "spider_eye" => (2, 0.8f),
                    "beef" or "porkchop" or "rabbit" => (3, 0.3f),
                    "carrot" => (3, 0.6f),
                    "rotten_flesh" => (4, 0.1f),
                    "apple" or "chorus_fruit" => (4, 0.3f),
                    "golden_apple" or "enchanted_golden_apple" => (4, 1.2f),
                    "baked_potato" or "bread" or "cooked_cod" or "cooked_rabbit" => (5, 0.6f),
                    "honey_bottle" => (6, 0.1f),
                    "beetroot_soup" or "mushroom_stew" or "suspicious_stew" or "cooked_chicken" => (6, 0.6f),
                    "cooked_mutton" or "cooked_salmon" => (6, 0.8f),
                    "golden_carrot" => (6, 1.2f),
                    "pumpkin_pie" => (8, 0.3f),
                    "cooked_beef" or "cooked_porkchop" => (8, 0.8f),
                    "rabbit_stew" => (10, 0.6f),
                    _ => (0, 0f)
                };
                if (nutrition == 0) continue;
                item.Nutrition = nutrition;
                item.SaturationModifier = saturation;
                item.ConsumeTicks = item.Name switch { "dried_kelp" => 16, "honey_bottle" => 40, _ => 32 };
                item.AlwaysEdible = item.Name is "chorus_fruit" or "golden_apple" or "enchanted_golden_apple"
                    or "honey_bottle" or "suspicious_stew";
                item.ConsumeRemainder = item.Name switch
                {
                    "beetroot_soup" or "mushroom_stew" or "rabbit_stew" or "suspicious_stew" => "bowl",
                    "honey_bottle" => "glass_bottle",
                    _ => null
                };
                if (item.ConsumeRemainder == "bowl") item.MaxStack = 1;
            }
        }
    }
}
