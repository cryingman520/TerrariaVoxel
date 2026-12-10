using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public static class AdventureLoot
    {
        private readonly record struct Entry(string Item, int Weight=1, int Min=1, int Max=1);
        private static readonly Dictionary<LandmarkKind,Entry[]> Chests = new()
        {
            [LandmarkKind.Outpost] = new Entry[] { new("wheat",7,2,5),new("arrow",8,3,12),new("dark_oak_log",5,2,7),new("iron_ingot",4,1,3),new("crossbow",2),new("goat_horn"),new("sentry_armor_trim_smithing_template") },
            [LandmarkKind.Fortress] = new Entry[] { new("nether_wart",7,2,6),new("gold_ingot",6,1,5),new("iron_ingot",4,1,4),new("obsidian",4,2,4),new("flint_and_steel",3),new("diamond",2,1,3),new("saddle",2) },
            [LandmarkKind.Bastion] = new Entry[] { new("gold_ingot",8,3,10),new("spectral_arrow",6,4,12),new("gilded_blackstone",5,2,7),new("crying_obsidian",4,1,5),new("ancient_debris",2),new("music_disc_pigstep"),new("netherite_upgrade_smithing_template",2),new("snout_armor_trim_smithing_template") },
            [LandmarkKind.Stronghold] = new Entry[] { new("bread",7,1,4),new("apple",6,1,3),new("iron_ingot",5,1,3),new("ender_pearl",4,1,2),new("book",4,2,6),new("diamond",2),new("enchanted_book",2),new("eye_armor_trim_smithing_template") },
            [LandmarkKind.EndCity] = new Entry[] { new("iron_ingot",6,3,8),new("gold_ingot",6,2,7),new("emerald",4,2,6),new("diamond",4,1,4),new("enchanted_book",4),new("chorus_fruit",6,4,12),new("diamond_pickaxe",3),new("elytra"),new("spire_armor_trim_smithing_template") },
            [LandmarkKind.OceanRuin] = new Entry[] { new("coal",8,1,4),new("wheat",7,2,5),new("prismarine_shard",4,1,3),new("emerald",2),new("gold_nugget",3,2,6),new("fishing_rod",2),new("heart_of_the_sea") },
            [LandmarkKind.Monument] = new Entry[] { new("prismarine_shard",10,3,10),new("prismarine_crystals",8,2,5),new("gold_ingot",4,3,7),new("sponge",4,1,3),new("nautilus_shell",3),new("tide_armor_trim_smithing_template") },
            [LandmarkKind.WitchHut] = new Entry[] { new("glass_bottle",7,1,4),new("sugar",6,1,5),new("redstone",5,1,4),new("glowstone_dust",5,1,3),new("spider_eye",3,1,2),new("gunpowder",3,1,3) },
            [LandmarkKind.Igloo] = new Entry[] { new("coal",7,1,4),new("apple",6,1,3),new("wheat",5,2,5),new("gold_nugget",5,2,7),new("golden_apple",2) },
            [LandmarkKind.Dungeon] = new Entry[] { new("iron_ingot",6,1,4),new("bread",7,1,4),new("string",7,2,5),new("redstone",4,1,4),new("golden_apple",2),new("saddle",2),new("name_tag",3),new("enchanted_book",3) },
            [LandmarkKind.TrialChambers] = new Entry[] { new("wind_charge",8,3,12),new("breeze_rod",5,1,3),new("iron_ingot",7,1,4),new("golden_apple",4),new("enchanted_book",2),new("diamond",3),new("heavy_core",1) },
            [LandmarkKind.Mansion] = new Entry[] { new("bone",7,2,6),new("gunpowder",7,1,6),new("emerald",6,2,6),new("enchanted_book",3),new("golden_apple",2),new("allay_spawn_egg",1),new("vex_armor_trim_smithing_template",1) },
            [LandmarkKind.AncientCity] = new Entry[] { new("sculk",8,4,12),new("book",6,2,8),new("echo_shard",5,1,3),new("amethyst_shard",4,2,6),new("disc_fragment_5",4,1,3),new("enchanted_book",4),new("diamond_leggings",2),new("enchanted_golden_apple"),new("silence_armor_trim_smithing_template"),new("ward_armor_trim_smithing_template") },
        };

        public static void FillChest(LandmarkKind kind, long seed, Point3 cell, ItemStack[] contents)
        {
            var table = Chests[kind];
            var random = new Random(unchecked((int)(seed ^ (seed >> 32) ^ (cell.X * 73428767L) ^ (cell.Y * 891179L) ^ cell.Z * 3476189L)));
            int weight=0;
            foreach(var entry in table) if (Items.IdOf(entry.Item)>0) weight+=entry.Weight;
            if (weight==0 || contents.Length==0) return;
            int rolls=random.Next(3,7);
            for (int i=0;i<rolls;i++)
            {
                int choice=random.Next(weight);
                foreach(var item in table)
                {
                    int id=Items.IdOf(item.Item);
                    if (id==0 || (choice-=item.Weight)>=0) continue;
                    Place(id,random.Next(item.Min,item.Max+1));
                    break;
                }
            }
            if (kind==LandmarkKind.Igloo) Place(Items.IdOf("golden_apple"),1);
            if (kind==LandmarkKind.EndCity && (cell.X & 15)==15) Place(Items.IdOf("elytra"),1);

            void Place(int id,int count)
            {
                if (id<=0) return;
                int start=random.Next(contents.Length);
                for(int i=0;i<contents.Length;i++)
                {
                    int slot=(start+i)%contents.Length;
                    if (!contents[slot].IsEmpty) continue;
                    var stack=new ItemStack(id,Math.Min(count,Items.Get(id).MaxStack));
                    if(stack.Def.Name=="enchanted_book")
                    {
                        Enchantment effect=kind switch
                        {
                            LandmarkKind.AncientCity=>Enchantment.SwiftSneak,
                            LandmarkKind.Stronghold=>random.Next(2)==0?Enchantment.FrostWalker:Enchantment.Sharpness,
                            LandmarkKind.EndCity=>random.Next(2)==0?Enchantment.Mending:Enchantment.Unbreaking,
                            _=>Enchantment.Unbreaking
                        };
                        stack.SetLevel(effect,random.Next(1,Enchantments.Limit(effect)+1));
                    }
                    contents[slot]=stack;
                    return;
                }
            }
        }

        public static bool MobDrops(Mob mob, Random random, Action<ItemStack> drop)
        {
            int bonus=mob.Looting;
            bool player=mob.PlayerCredit>0;
            void Add(string item,int min=1,int max=1,float chance=1f,bool looting=false)
            {
                int id=Items.IdOf(item);
                if (id==0 || random.NextDouble()>=Math.Min(1f, chance+(player && looting ? bonus*.01f : 0f))) return;
                int count=random.Next(min,max+1)+(player && looting ? random.Next(bonus+1) : 0);
                if(count>0) drop(new ItemStack(id,Math.Min(count,Items.Get(id).MaxStack)));
            }
            switch(mob.Kind)
            {
                case MobKind.Breeze: if(player) Add("breeze_rod",1,2,looting:true); return true;
                case MobKind.Bogged: Add("bone",0,2,looting:true); Add("arrow",0,2); return true;
                case MobKind.Wither: Add("nether_star"); return true;
                case MobKind.Phantom: if(player) Add("phantom_membrane",0,1,looting:true); return true;
                case MobKind.SnowGolem: Add("snowball",0,15); return true;
                case MobKind.CopperGolem: Add("copper_ingot",1,3); return true;
                case MobKind.Pillager:
                    Add("crossbow",chance:player ? .085f : 0f,looting:true);
                    if(mob.Captain) { Add("white_banner"); if(player&&!mob.RaidMember) Add("ominous_bottle"); }
                    if(mob.RaidMember && player) Add("emerald",0,2);
                    return true;
                case MobKind.Vindicator: Add("emerald",0,1,looting:true); Add("iron_axe",chance:player ? .085f : 0f); return true;
                case MobKind.Evoker: Add("totem_of_undying"); Add("emerald",0,1,looting:true); return true;
                case MobKind.Ravager: Add("saddle"); return true;
                case MobKind.Witch:
                    string[] reagents={ "glass_bottle","glowstone_dust","gunpowder","redstone","spider_eye","sugar","stick" };
                    for(int i=0;i<random.Next(1,4);i++) Add(reagents[random.Next(reagents.Length)],0,2,looting:true);
                    return true;
                case MobKind.Piglin: case MobKind.PiglinBrute: Add("golden_sword",chance:player ? .085f : 0f); return true;
                case MobKind.WitherSkeleton:
                    Add("bone",0,2,looting:true); Add("coal",0,1,looting:true); if(player) Add("wither_skeleton_skull",chance:.025f,looting:true);
                    return true;
                case MobKind.Shulker: Add("shulker_shell",chance:.5f,looting:true); return true;
                case MobKind.Drowned: Add("rotten_flesh",0,2,looting:true); if(player) { Add("copper_ingot",chance:.11f); Add("trident",chance:.055f,looting:true); } return true;
                case MobKind.Cod: Add("cod"); Add("bone_meal",chance:.05f); return true;
                case MobKind.Salmon: Add("salmon"); Add("bone_meal",chance:.05f); return true;
                case MobKind.TropicalFish: Add("tropical_fish"); return true;
                case MobKind.Pufferfish: Add("pufferfish"); return true;
                case MobKind.Squid: Add("ink_sac",1,3,looting:true); return true;
                case MobKind.GlowSquid: Add("glow_ink_sac",1,3,looting:true); return true;
                case MobKind.Dolphin: Add("cod",0,1,looting:true); return true;
                case MobKind.Turtle: Add("seagrass",0,2); return true;
                case MobKind.Guardian: case MobKind.ElderGuardian:
                    Add("prismarine_shard",0,2,looting:true); Add("prismarine_crystals",0,2,looting:true);
                    if(mob.Kind==MobKind.ElderGuardian) { Add("wet_sponge"); if(player) Add("tide_armor_trim_smithing_template", chance:.2f); }
                    return true;
                case MobKind.Warden: Add("sculk_catalyst"); return true;
                case MobKind.ZombieVillager: Add("rotten_flesh",0,2,looting:true); return true;
                default: return false;
            }
        }
    }
}
