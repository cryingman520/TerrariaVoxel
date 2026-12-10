using System;

namespace TerrariaVoxel_Dev.Engine.World
{
    public enum Enchantment
    {
        Efficiency, Sharpness, Unbreaking, Protection, SilkTouch, Fortune, Looting, FrostWalker,
        QuickCharge, Multishot, Piercing, Power, Mending, SwiftSneak, Respiration,
        AquaAffinity, FeatherFalling, FireAspect, Knockback, Infinity, Loyalty
    }

    public static class Enchantments
    {
        public static readonly Enchantment[] All = Enum.GetValues<Enchantment>();
        public static string Name(Enchantment effect) => effect switch
        {
            Enchantment.SilkTouch=>"Silk Touch", Enchantment.FrostWalker=>"Frost Walker", Enchantment.QuickCharge=>"Quick Charge",
            Enchantment.SwiftSneak=>"Swift Sneak", Enchantment.AquaAffinity=>"Aqua Affinity",
            Enchantment.FeatherFalling=>"Feather Falling", Enchantment.FireAspect=>"Fire Aspect", _=>effect.ToString()
        };
        public static int Limit(Enchantment effect) => effect switch
        {
            Enchantment.Efficiency or Enchantment.Sharpness or Enchantment.Power=>5,
            Enchantment.Protection or Enchantment.Piercing or Enchantment.FeatherFalling=>4,
            Enchantment.FrostWalker or Enchantment.FireAspect or Enchantment.Knockback=>2,
            Enchantment.Unbreaking or Enchantment.Fortune or Enchantment.Looting or Enchantment.QuickCharge or
                Enchantment.SwiftSneak or Enchantment.Respiration or Enchantment.Loyalty=>3,
            _=>1
        };
        public static bool Conflicts(Enchantment first,Enchantment other) =>
            first is Enchantment.Fortune or Enchantment.SilkTouch &&
            other is Enchantment.Fortune or Enchantment.SilkTouch && first!=other ||
            first is Enchantment.Piercing or Enchantment.Multishot &&
            other is Enchantment.Piercing or Enchantment.Multishot && first!=other ||
            first is Enchantment.Infinity or Enchantment.Mending &&
            other is Enchantment.Infinity or Enchantment.Mending && first!=other;

        public static bool Fits(ItemDef item,Enchantment effect)
        {
            if(item==null) return false;
            string name=item.Name;
            if(name is "book" or "enchanted_book") return true;
            bool armor=name.EndsWith("_helmet",StringComparison.Ordinal)||name.EndsWith("_chestplate",StringComparison.Ordinal)
                ||name.EndsWith("_leggings",StringComparison.Ordinal)||name.EndsWith("_boots",StringComparison.Ordinal);
            return effect switch
            {
                Enchantment.Efficiency or Enchantment.Fortune or Enchantment.SilkTouch=>item.Tool is ToolType.Pickaxe or ToolType.Axe or ToolType.Shovel or ToolType.Hoe,
                Enchantment.Sharpness=>item.Tool is ToolType.Axe or ToolType.Sword,
                Enchantment.Unbreaking or Enchantment.Mending=>item.Durability>0,
                Enchantment.Protection=>armor,
                Enchantment.Looting=>item.Tool==ToolType.Sword,
                Enchantment.FrostWalker=>name.EndsWith("_boots",StringComparison.Ordinal),
                Enchantment.Multishot or Enchantment.Piercing or Enchantment.QuickCharge=>name=="crossbow",
                Enchantment.Power=>name=="bow",
                Enchantment.SwiftSneak=>name.EndsWith("_leggings",StringComparison.Ordinal),
                Enchantment.Respiration or Enchantment.AquaAffinity=>name.EndsWith("_helmet",StringComparison.Ordinal),
                Enchantment.FeatherFalling=>name.EndsWith("_boots",StringComparison.Ordinal),
                Enchantment.FireAspect or Enchantment.Knockback=>item.Tool==ToolType.Sword,
                Enchantment.Infinity=>name=="bow", Enchantment.Loyalty=>name=="trident",
                _=>false
            };
        }

        public static string LevelLabel(int level) => level switch { 1=>"I",2=>"II",3=>"III",4=>"IV",5=>"V",_=>level.ToString() };
    }
}
