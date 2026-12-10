using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private VillagerTrades _trades;
        public Mob TradingVillager;
        public List<VillagerOffer> TradeOffers()
        {
            if (TradingVillager == null) return new();
            var offers=_trades.For(TradingVillager);
            float hero=HeroTicks>0?.3f:0f;
            for(int i=0;i<offers.Count;i++)
            {
                var offer=offers[i];
                int credit=TradingVillager.Reputation;
                int adjustment=(int)MathF.Floor(offer.BuyCount*hero)+credit/10;
                offers[i]=offer with { BuyCount=Math.Clamp(offer.BuyCount-adjustment,1,64) };
            }
            return offers;
        }

        public bool Trade(VillagerOffer offer)
        {
            var villager = TradingVillager;
            if (villager == null || villager.Dead || Vector3.DistanceSquared(Player.Pos, villager.Pos) > 36f ||
                villager.TradeUses.GetValueOrDefault(offer.Name) >= offer.MaxUses ||
                Inv.SpaceFor(offer.SellId) < offer.SellCount) return false;
            int Count(int id)
            {
                int count = 0;
                foreach (var slot in Inv.Slots) if (slot.Id == id && slot.Damage == 0) count += slot.Count;
                return count;
            }
            int firstCount = offer.BuyCount + (offer.SecondId == offer.BuyId ? offer.SecondCount : 0);
            if (Count(offer.BuyId) < firstCount ||
                offer.SecondId != 0 && offer.SecondId != offer.BuyId && Count(offer.SecondId) < offer.SecondCount) return false;
            void Consume(int id, int count)
            {
                for (int i = 0; i < Inv.Slots.Length && count > 0; i++)
                {
                    ref var slot = ref Inv.Slots[i];
                    if (slot.Id != id || slot.Damage != 0) continue;
                    int take = Math.Min(slot.Count, count);
                    slot.Count -= take; count -= take;
                    if (slot.Count == 0) slot = ItemStack.Empty;
                }
            }
            Consume(offer.BuyId, offer.BuyCount);
            Consume(offer.SecondId, offer.SecondCount);
            Inv.Add(offer.SellId, offer.SellCount);
            villager.TradeUses[offer.Name] = villager.TradeUses.GetValueOrDefault(offer.Name) + 1;
            villager.VillagerXp += offer.Experience;
            villager.Reputation=Math.Min(100,villager.Reputation+2);
            PlaySoundAt?.Invoke("entity.villager.yes", villager.Pos);
            return true;
        }

        private void TickVillager(Mob villager, VoxelWorld world)
        {
            if (string.IsNullOrEmpty(villager.Variant))
                villager.Variant=world.BiomeAt((int)MathF.Floor(villager.Pos.X),(int)MathF.Floor(villager.Pos.Z)) switch
                {
                    Biome.Desert=>"desert", Biome.Savanna=>"savanna", Biome.SnowyPlains or Biome.SnowyPeaks=>"snowy",
                    Biome.Taiga or Biome.SnowyTaiga=>"taiga", _=>"plains"
                };
            if (villager.JobSite is Point3 old && Profession(Blocks.Get(world.GetBlock(old.X, old.Y, old.Z)).Name) == "none")
            {
                villager.JobSite = null;
                if (villager.VillagerXp == 0) villager.Profession = "none";
            }
            if (villager.JobSite == null && villager.Age % 100 == 1)
                for (int y = -2; y <= 2 && villager.JobSite == null; y++)
                for (int z = -10; z <= 10 && villager.JobSite == null; z++)
                for (int x = -10; x <= 10; x++)
                {
                    var cell = new Point3((int)MathF.Floor(villager.Pos.X) + x, (int)MathF.Floor(villager.Pos.Y) + y, (int)MathF.Floor(villager.Pos.Z) + z);
                    string profession = Profession(Blocks.Get(world.GetBlock(cell.X, cell.Y, cell.Z)).Name);
                    if (profession == "none" || Mobs.Mobs.Exists(other => other != villager && !other.Dead && other.JobSite is Point3 site && site.Equals(cell))) continue;
                    if (villager.VillagerXp > 0 && villager.Profession != profession) continue;
                    villager.Profession = profession;
                    villager.JobSite = cell;
                    break;
                }
            if(RaidActive && villager.Home is Point3 shelter &&
                Vector3.DistanceSquared(villager.Pos,RaidCenter.ToVector3())<45*45)
            {
                Mobs.Navigate(world,villager,shelter.ToVector3()+new Vector3(.5f,0,.5f));
                return;
            }
            float time = ((Mobs.DayTime % 24000) + 24000) % 24000;
            bool resting = time >= 12000;
            var destination = resting ? villager.Home : villager.JobSite;
            if (destination is Point3 target && Vector3.DistanceSquared(villager.Pos, target.ToVector3()) > 3f)
                Mobs.Navigate(world, villager, target.ToVector3() + new Vector3(0.5f, 0, 0.5f));
            else
            {
                villager.MoveTarget = null;
                villager.MoveSpeed = 0;
            }
            int day = (int)(world.TickCount / 24000);
            if (villager.LastRestockDay != day) { villager.LastRestockDay = day; villager.Restocks = 0; }
            if (!resting && time >= 2000 && time <= 9000 && villager.JobSite is Point3 work &&
                Vector3.DistanceSquared(villager.Pos, work.ToVector3()) < 9f && villager.Restocks < 2 &&
                villager.TradeUses.Count > 0 && ++villager.RestockTicks >= 200)
            {
                villager.TradeUses.Clear(); villager.Restocks++; villager.RestockTicks = 0;
                PlaySoundAt?.Invoke("entity.villager.work_" + villager.Profession, villager.Pos);
            }
        }

        private static string Profession(string block) => block switch
        {
            "composter" => "farmer", "lectern" => "librarian", "blast_furnace" => "armorer",
            "smoker" => "butcher", "cartography_table" => "cartographer", "brewing_stand" => "cleric",
            "fletching_table" => "fletcher", "cauldron" => "leatherworker", "stonecutter" => "mason",
            "loom" => "shepherd", "smithing_table" => "toolsmith", "grindstone" => "weaponsmith",
            "barrel" => "fisherman", _ => "none"
        };
    }
}
