using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public readonly record struct ArmorStats(float Armor, float Toughness, float KnockbackResistance, int Protection)
    {
        public float Absorb(float damage)
        {
            if (damage <= 0f || Armor <= 0f) return damage;
            float effectiveness = Math.Clamp(Armor - damage / (2f + Toughness * .25f), Armor * .2f, 20f);
            return damage * (1f - effectiveness / 25f);
        }

        public static ArmorStats From(ItemStack[] slots)
        {
            float armor = 0, toughness = 0, resistance = 0;
            int protection = 0;
            for (int i = 0; i < Math.Min(4, slots.Length); i++)
            {
                ItemStack item = slots[i];
                string name = item.Def?.Name;
                if (string.IsNullOrEmpty(name)) continue;
                int delimiter = name.IndexOf('_');
                if (delimiter < 0) continue;
                string key = name[..delimiter];
                int values = key switch
                {
                    "leather" => 0x1321, "golden" => 0x2531, "chainmail" => 0x2541,
                    "iron" => 0x2652, "diamond" or "netherite" => 0x3863, "copper" => 0x2431, _ => 0
                };
                armor += (values >> (12 - i * 4)) & 15;
                toughness += key == "netherite" ? 3f : key == "diamond" ? 2f : 0f;
                resistance += key == "netherite" ? .1f : 0f;
                protection += item.Level(Enchantment.Protection);
            }
            return new ArmorStats(armor, toughness, resistance, protection);
        }
    }

    public enum VoxelMode : byte { Survival, Creative, Adventure }
    public enum VoxelDifficulty : byte { Peaceful, Easy, Normal, Hard }
}
