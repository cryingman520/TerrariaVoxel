using System;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private bool InteractWithMob(Mob mob)
        {
            if (mob.Dead || Player.Sneaking) return false;
            if (TryCureVillager(mob) || TryAnimalUse(mob) || TryAdventureMobInteraction(mob)) return true;
            if (mob.Kind == MobKind.Villager)
            {
                TradingVillager = mob;
                Screen = Screen.Trading;
                return true;
            }
            string held = Inv.Held.Def?.Name;
            if (mob.Kind is not (MobKind.Wolf or MobKind.Cat)) return false;
            bool tameItem = mob.Kind == MobKind.Wolf ? held == "bone" : held is "cod" or "salmon";
            if (!mob.Tamed && tameItem)
            {
                Inv.ConsumeHeld();
                if (_rng.Next(3) == 0)
                {
                    mob.Tamed = mob.Persistent = true;
                    mob.Owner = PlayerName;
                    mob.Health = mob.Kind == MobKind.Wolf ? 40f : 10f;
                    mob.Sitting = true;
                    Toast = mob.Kind + " tamed";
                    PlaySoundAt?.Invoke("entity." + mob.Kind.ToString().ToLowerInvariant() + ".ambient", mob.Pos);
                }
                else Toast = "Taming failed";
                ToastTicks = 35;
                return true;
            }
            if (!mob.Tamed || mob.Owner != PlayerName) return false;
            float maxHealth = mob.Kind == MobKind.Wolf ? 40f : 10f;
            bool food = mob.Kind == MobKind.Cat ? held is "cod" or "salmon" :
                held is "beef" or "cooked_beef" or "chicken" or "cooked_chicken" or "mutton" or "cooked_mutton" or
                    "porkchop" or "cooked_porkchop" or "rabbit" or "cooked_rabbit" or "rotten_flesh";
            if (food && mob.Health < maxHealth)
            {
                mob.Health = Math.Min(maxHealth, mob.Health + Math.Max(1, Inv.Held.Def.Nutrition));
                Inv.ConsumeHeld();
                PlaySoundAt?.Invoke("entity.generic.eat", mob.Pos);
                return true;
            }
            mob.Sitting = !mob.Sitting;
            mob.MoveTarget = null;
            mob.CombatTarget = null;
            return true;
        }
    }
}
