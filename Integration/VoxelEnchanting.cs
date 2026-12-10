using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public readonly record struct EnchantOffer(Enchantment Effect,int Rank,int Required,int Cost);
    public sealed partial class VoxelGame
    {
        private Point3? _enchantPosition;
        public int EnchantSeed;
        private static bool TreasureOnly(Enchantment effect)
            => effect is Enchantment.FrostWalker or Enchantment.Mending or Enchantment.SwiftSneak;

        private bool OpenEnchanting(Point3 at,string tile)
        {
            if(tile is not ("enchanting_table" or "anvil" or "chipped_anvil" or "damaged_anvil")) return false;
            Screen=tile=="enchanting_table"?Screen.Enchanting:Screen.Anvil;
            _enchantPosition=at;
            _eatingTicks=0;
            return true;
        }

        private int Bookshelves(Point3 table)
        {
            int count=0;
            for(int dz=-2;dz<=2;dz++)
            for(int dx=-2;dx<=2;dx++)
            {
                if(Math.Max(Math.Abs(dx),Math.Abs(dz))!=2) continue;
                for(int dy=0;dy<2;dy++)
                {
                    if(World.GetBlock(table.X+dx/2,table.Y+dy,table.Z+dz/2)!=B.Air) continue;
                    string block=Blocks.Get(World.GetBlock(table.X+dx,table.Y+dy,table.Z+dz)).Name;
                    if(block=="bookshelf") count++;
                }
            }
            return Math.Min(15,count);
        }

        public EnchantOffer? EnchantmentChoice(int index)
        {
            ItemStack stack=Inv.Craft[0];
            if(index is <0 or >2 || _enchantPosition is not Point3 at || stack.IsEmpty || stack.Effects!=0) return null;
            ItemDef def=stack.Def;
            var choices=new List<Enchantment>();
            foreach(var effect in Enchantments.All)
                if(!TreasureOnly(effect)&&Enchantments.Fits(def,effect)) choices.Add(effect);
            if(choices.Count==0||def.Name=="enchanted_book") return null;
            int shelves=Bookshelves(at);
            var random = new Random(unchecked(EnchantSeed*7331+(int)World.Gen.Seed+stack.Id*419+index*77));
            var selected=choices[random.Next(choices.Count)];
            int required=index switch { 0=>Math.Max(1,2+shelves/4+random.Next(3)),1=>Math.Max(3,5+shelves/2+random.Next(3)),_=>Math.Max(6,shelves*2) };
            int rank=Math.Min(Enchantments.Limit(selected),1+required/9);
            return new EnchantOffer(selected,rank,required,index+1);
        }

        public bool CompleteEnchanting(int index)
        {
            if(Screen!=Screen.Enchanting||EnchantmentChoice(index) is not EnchantOffer offer) return false;
            ref ItemStack item=ref Inv.Craft[0]; ref ItemStack lapis=ref Inv.Craft[1];
            if(lapis.Def?.Name!="lapis_lazuli"||lapis.Count<offer.Cost||ExperienceLevel().Level<offer.Required) return false;
            if(item.Count>1 && Inv.SpaceFor(item)<item.Count-1) return false;
            if(!SpendExperienceLevels(offer.Cost)) return false;
            if(item.Count>1) Inv.Add(item.WithCount(item.Count-1));
            item=item.WithCount(1);
            if(item.Def?.Name=="book") item=new ItemStack(Items.IdOf("enchanted_book"),1);
            item.SetLevel(offer.Effect,offer.Rank);
            lapis=lapis.WithCount(lapis.Count-offer.Cost);
            EnchantSeed++;
            PlaySoundAt?.Invoke("block.enchantment_table.use",Player.Pos);
            return true;
        }

        public (ItemStack Result,int Cost) AnvilResult()
        {
            ItemStack item=Inv.Craft[0], addition=Inv.Craft[1];
            if(item.IsEmpty||addition.IsEmpty||!item.SameVariant(addition)&&addition.Def?.Name!="enchanted_book"&&
                !(item.Id==addition.Id && item.Def?.Durability>0)) return default;
            if(item.Def?.Durability<=0&&item.Def?.Name!="enchanted_book") return default;
            if(item.Payload!=0||addition.Payload!=0) return default;
            var result=item.WithCount(1);
            int cost=0;
            foreach(var effect in Enchantments.All)
            {
                int level=addition.Level(effect);
                if(level<=0||!Enchantments.Fits(item.Def,effect)) continue;
                bool blocked=false;
                foreach(var current in Enchantments.All)
                    if(result.Level(current)>0&&Enchantments.Conflicts(current,effect)) { blocked=true; break; }
                if(blocked) continue;
                int baseLevel=result.Level(effect);
                int rank=Math.Min(Enchantments.Limit(effect),level==baseLevel?level+1:Math.Max(level,baseLevel));
                if(rank==baseLevel) continue;
                result.SetLevel(effect,rank);
                cost+=rank;
            }
            if(item.Id==addition.Id&&item.Def.Durability>0&&item.Damage>0)
            {
                result.Damage=Math.Max(0,item.Damage+addition.Damage-item.Def.Durability-(int)(item.Def.Durability*.12f));
                if(result.Damage<item.Damage) cost+=2;
            }
            return cost>0?(result,cost):default;
        }

        private void TakeAnvilResult(bool toInventory)
        {
            var (result,cost)=AnvilResult();
            if(result.IsEmpty || ExperienceLevel().Level<cost) return;
            if(toInventory?Inv.SpaceFor(result)<result.Count:!Inv.Cursor.IsEmpty) return;
            if(!SpendExperienceLevels(cost)) return;
            Inv.Craft[0]=Inv.Craft[0].WithCount(Inv.Craft[0].Count-1);
            Inv.Craft[1]=Inv.Craft[1].WithCount(Inv.Craft[1].Count-1);
            if(toInventory) Inv.Add(result); else Inv.Cursor=result;
            PlaySoundAt?.Invoke("block.anvil.use",Player.Pos);
        }

        private void TickFrostWalker()
        {
            int level=Inv.Armor[3].Level(Enchantment.FrostWalker);
            if(level<=0||DimensionIndex!=0||!Player.OnGround||Player.InWater||World.TickCount%4!=0||
                !Blocks.TryGet("frosted_ice",out ushort ice)) return;
            int x=(int)MathF.Floor(Player.Pos.X),y=(int)MathF.Floor(Player.Pos.Y-.07f),z=(int)MathF.Floor(Player.Pos.Z);
            int radius=2+level;
            for(int dz=-radius;dz<=radius;dz++)
            for(int dx=-radius;dx<=radius;dx++)
            {
                if(dx*dx+dz*dz>radius*radius) continue;
                int tx=x+dx,tz=z+dz;
                if(World.GetBlock(tx,y,tz)==B.Water&&World.GetFluidLevel(tx,y,tz)==0&&World.GetBlock(tx,y+1,tz)==B.Air&&
                    World.SetBlock(tx,y,tz,ice))
                    World.Schedule(tx,y,tz,_rng.Next(60,121));
            }
        }

        private int MendEquipment(int points)
        {
            if(points<=0) return 0;
            int index=_rng.Next(5);
            for(int i=0;i<5;i++)
            {
                int slot=(index+i)%5;
                ref ItemStack item=ref(slot==4?ref Inv.Slots[Inv.Selected]:ref Inv.Armor[slot]);
                if(item.Damage<=0||item.Level(Enchantment.Mending)==0) continue;
                int repair=(int)Math.Min(item.Damage,(long)points*2);
                item.Damage-=repair;
                return points-repair/2;
            }
            return points;
        }
    }
}
