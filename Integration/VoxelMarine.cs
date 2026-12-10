using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private bool TryHingedBlock(Point3 cell,ushort block)
        {
            string name=Blocks.Get(block).Name;
            if(!name.EndsWith("_trapdoor",StringComparison.Ordinal)||name is "iron_trapdoor" or "copper_trapdoor")
                return false;
            if(World.SetBlock(cell.X,cell.Y,cell.Z,block,(byte)(World.GetMeta(cell.X,cell.Y,cell.Z)^8)))
                PlaySoundAt?.Invoke("block.wooden_trapdoor.open",cell.ToVector3());
            return true;
        }

        private static MobKind? BucketMob(string name) => name switch
        {
            "cod_bucket"=>MobKind.Cod, "salmon_bucket"=>MobKind.Salmon, "tropical_fish_bucket"=>MobKind.TropicalFish,
            "pufferfish_bucket"=>MobKind.Pufferfish, "axolotl_bucket"=>MobKind.Axolotl, _=>null
        };

        private bool TryAdventureMobInteraction(Mob mob)
        {
            string item=Inv.Held.Def?.Name;
            if(item=="water_bucket" && Items.TryGet(mob.Kind switch
            {
                MobKind.Cod=>"cod_bucket", MobKind.Salmon=>"salmon_bucket", MobKind.TropicalFish=>"tropical_fish_bucket",
                MobKind.Pufferfish=>"pufferfish_bucket", MobKind.Axolotl=>"axolotl_bucket", _=>""
            },out int bucket))
            {
                Inv.Slots[Inv.Selected]=new ItemStack(bucket,1);
                mob.Removed=true;
                PlaySoundAt?.Invoke("item.bucket.fill_fish",mob.Pos);
                return true;
            }
            if(mob.Kind==MobKind.Dolphin && item is ("cod" or "salmon"))
            {
                if(World.Gen.FindLandmark(LandmarkKind.OceanRuin,(int)mob.Pos.X,(int)mob.Pos.Z,4) is not Landmark site)
                    return true;
                Inv.ConsumeHeld();
                mob.MoveTarget=new Vector3(site.X+.5f,site.Y+2,site.Z+.5f);
                AddChat($"Dolphin points toward a ruin at {site.X}, {site.Z}.");
                return true;
            }
            if(mob.Kind==MobKind.Piglin&&item=="gold_ingot")
            {
                if(mob.AttackCooldown>0) return true;
                Inv.ConsumeHeld(); mob.AttackCooldown=120;
                string[] rewards={"quartz","gravel","blackstone","ender_pearl","crying_obsidian","soul_sand","fire_charge","obsidian"};
                int id=Items.IdOf(rewards[_rng.Next(rewards.Length)]);
                Entities.SpawnItem(mob.Pos+new Vector3(0,.6f,0),new ItemStack(id,_rng.Next(1,5)));
                PlaySoundAt?.Invoke("entity.piglin.admiring_item",mob.Pos);
                return true;
            }
            if(mob.Kind==MobKind.Allay&&!Inv.Held.IsEmpty)
            {
                mob.Tamed=true; mob.Persistent=true; mob.Owner=PlayerName; mob.HeldCollectionId=Inv.Held.Id;
                Toast="Allay follows and collects " + Inv.Held.Def.DisplayName; ToastTicks=50;
                return true;
            }
            return false;
        }

        private bool TryUseMarineItem(Point3 target,ushort tile)
        {
            ItemStack held=Inv.Held;
            if(!InNether&&BucketMob(held.Def?.Name) is MobKind animal)
            {
                Point3 cell=Blocks.IsReplaceable(tile)?target:PlaceCell;
                ushort there=World.GetBlock(cell.X,cell.Y,cell.Z);
                if(there!=B.Water&&!Blocks.IsReplaceable(there)) return true;
                if(there==B.Water||World.SetBlock(cell.X,cell.Y,cell.Z,B.Water))
                {
                    Mobs.Mobs.Add(new Mob(animal,cell.ToVector3()+new Vector3(.5f,.18f,.5f),0f){ Persistent=true });
                    ReplaceHeldBucket("bucket");
                    PlaySoundAt?.Invoke("item.bucket.empty_fish",cell.ToVector3());
                }
                return true;
            }
            return false;
        }

        private Point3? _brushCell;
        private int _brushTicks;
        private void TickArchaeology()
        {
            if(Screen!=Screen.None||!_held.UseHeld||Inv.Held.Def?.Name!="brush"||Target is not Point3 cell)
            { _brushCell=null; _brushTicks=0; return; }
            ushort tile=World.GetBlock(cell.X,cell.Y,cell.Z);
            string state=Blocks.Get(tile).Name;
            if(state is not ("suspicious_sand" or "suspicious_gravel")) { _brushCell=null; _brushTicks=0; return; }
            if(_brushCell is not Point3 previous || !previous.Equals(cell)) { _brushCell=cell; _brushTicks=0; }
            if(_brushTicks++%4==0) Chips.Hit(World,cell,PlaceCell,_targetPosition,tile);
            if(_brushTicks<24) return;
            ushort normal=state=="suspicious_sand"?B.Sand:B.Gravel;
            if(!World.SetBlock(cell.X,cell.Y,cell.Z,normal)) return;
            string[] finds = state=="suspicious_sand"
                ? new[]{"sniffer_egg","angler_pottery_sherd","wheat","emerald","coal"}
                : new[]{"blade_pottery_sherd","explorer_pottery_sherd","iron_axe","emerald","coal"};
            int index=Math.Min(finds.Length-1,(int)(Hash.Rand(cell.X,cell.Y,cell.Z,World.Gen.Seed)*finds.Length));
            int id=Items.IdOf(finds[index]);
            if(id>0) Entities.SpawnItem(cell.ToVector3()+new Vector3(.5f,1,.5f),new ItemStack(id,1));
            Inv.DamageHeld();
            _brushCell=null; _brushTicks=0;
        }

        private void TickConduit()
        {
            if(!Player.InWater||World.TickCount%35!=0) return;
            int px=(int)MathF.Floor(Player.Pos.X),py=(int)MathF.Floor(Player.Pos.Y),pz=(int)MathF.Floor(Player.Pos.Z);
            for(int y=py-5;y<=py+5;y++)
            for(int z=pz-7;z<=pz+7;z++)
            for(int x=px-7;x<=px+7;x++)
            {
                if(Blocks.Get(World.GetBlock(x,y,z)).Name!="conduit"||World.GetFluid(x,y+1,z)!=B.Water) continue;
                int count=0;
                for(int dx=-2;dx<=2;dx++)
                for(int dy=-2;dy<=2;dy++)
                for(int dz=-2;dz<=2;dz++)
                {
                    if(Math.Max(Math.Abs(dx),Math.Max(Math.Abs(dy),Math.Abs(dz)))!=2||
                        dx!=0&&dy!=0&&dz!=0) continue;
                    string block=Blocks.Get(World.GetBlock(x+dx,y+dy,z+dz)).Name;
                    if(block is "prismarine" or "prismarine_bricks" or "dark_prismarine" or "sea_lantern") count++;
                }
                if(count<16) continue;
                Player.WaterBreathingTicks=100;
                return;
            }
        }
    }
}
