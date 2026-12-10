using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public int InsomniaTicks;
        public IReadOnlyDictionary<Point3,int> HydrationIn(int dimension)=>_dimensions[dimension].Hydration;
        public void RestoreHydration(Point3 cell,int ticks)
        { if((uint)cell.Y<VoxelWorld.Height) State.Hydration[cell]=Math.Clamp(ticks,0,23999); }
        private Mob _riddenGhast;
        private static readonly PotionKind[] BeaconPowers={PotionKind.Haste,PotionKind.Swiftness,
            PotionKind.Resistance,PotionKind.Leaping,PotionKind.Strength,PotionKind.Regeneration};

        private bool TryConstruct(Point3 top,ushort placed)
        {
            string name=Blocks.Get(placed).Name;
            if(name is "carved_pumpkin" or "jack_o_lantern")
            {
                Point3 middle=top.Offset(0,-1,0), bottom=top.Offset(0,-2,0);
                ushort stem=World.GetBlock(middle.X,middle.Y,middle.Z);
                MobKind? kind=null;
                if(stem==B.Snow && World.GetBlock(bottom.X,bottom.Y,bottom.Z)==B.Snow) kind=MobKind.SnowGolem;
                else if(Blocks.Get(stem).Name is "copper_block" or "exposed_copper" or "weathered_copper" or "oxidized_copper")
                    kind=MobKind.CopperGolem;
                if(kind==null) return false;
                World.SetBlock(top.X,top.Y,top.Z,B.Air);
                if(kind==MobKind.SnowGolem)
                {
                    World.SetBlock(middle.X,middle.Y,middle.Z,B.Air);
                    World.SetBlock(bottom.X,bottom.Y,bottom.Z,B.Air);
                }
                else if(Blocks.TryGet("copper_chest",out ushort chest)) World.SetBlock(middle.X,middle.Y,middle.Z,chest);
                var at=(kind==MobKind.SnowGolem?bottom:top).ToVector3()+new Vector3(.5f,0,.5f);
                Mobs.Mobs.Add(new Mob(kind.Value,at,Player.Yaw){Persistent=true,Oxidation=Blocks.Get(stem).Name switch
                    {"exposed_copper"=>1,"weathered_copper"=>2,"oxidized_copper"=>3,_=>0}});
                return true;
            }
            if(name!="wither_skeleton_skull"||Difficulty==VoxelDifficulty.Peaceful) return false;
            for(int axis=0;axis<2;axis++)
            for(int shift=-1;shift<=1;shift++)
            {
                Point3 center=top.Offset(axis==0?shift:0,0,axis==1?shift:0);
                bool valid=Soul(World.GetBlock(center.X,center.Y-2,center.Z));
                for(int i=-1;i<=1&&valid;i++)
                {
                    var at=center.Offset(axis==0?i:0,0,axis==1?i:0);
                    valid=Blocks.Get(World.GetBlock(at.X,at.Y,at.Z)).Name=="wither_skeleton_skull"&&
                        Soul(World.GetBlock(at.X,at.Y-1,at.Z));
                }
                if(!valid) continue;
                for(int i=-1;i<=1;i++)
                {
                    var at=center.Offset(axis==0?i:0,0,axis==1?i:0);
                    World.SetBlock(at.X,at.Y,at.Z,B.Air);
                    World.SetBlock(at.X,at.Y-1,at.Z,B.Air);
                }
                World.SetBlock(center.X,center.Y-2,center.Z,B.Air);
                Mobs.Mobs.Add(new Mob(MobKind.Wither,center.ToVector3()+new Vector3(.5f,-1,.5f),0){Persistent=true});
                AddChat("The Wither is forming.");return true;
            }
            return false;

            static bool Soul(ushort tile)=>Blocks.Get(tile).Name is "soul_sand" or "soul_soil";
        }

        private void SortCopperChest(Mob mob,VoxelWorld world)
        {
            if(mob.Age%20!=0)return;
            foreach(var (cell,contents) in State.Storage)
            {
                if(Vector3.DistanceSquared(cell.ToVector3(),mob.Pos)>49f||
                    !Blocks.Get(world.GetBlock(cell.X,cell.Y,cell.Z)).Name.Contains("copper_chest",StringComparison.Ordinal)) continue;
                for(int source=0;source<contents.Length;source++)
                {
                    if(contents[source].IsEmpty) continue;
                    foreach(var (dest,inventory) in State.Storage)
                    {
                        if(dest.Equals(cell)||Vector3.DistanceSquared(dest.ToVector3(),mob.Pos)>81f||
                            !Blocks.Get(world.GetBlock(dest.X,dest.Y,dest.Z)).StorageBox) continue;
                        bool same=Array.Exists(inventory,item=>global::TerrariaVoxel_Dev.Engine.Player.Inventory.Same(item,contents[source]));
                        if(!same&&!Array.TrueForAll(inventory,item=>item.IsEmpty)) continue;
                        for(int slot=0;slot<inventory.Length;slot++)
                        {
                            if(!inventory[slot].IsEmpty&&!inventory[slot].SameVariant(contents[source])) continue;
                            if(inventory[slot].Count>=contents[source].Def.MaxStack) continue;
                            global::TerrariaVoxel_Dev.Engine.Player.Inventory.MoveTo(ref contents[source],ref inventory[slot],Math.Min(16,contents[source].Count));
                            mob.StartGesture(MobGesture.Sort,16);
                            Mobs.Navigate(world,mob,dest.ToVector3()+new Vector3(.5f,0,.5f));
                            return;
                        }
                    }
                }
            }
        }

        private int BeaconLevels(Point3 cell)
        {
            if(World.HeightAt(cell.X,cell.Z)>cell.Y+1)return 0;
            int top=0;
            for(int layer=1;layer<=4;layer++)
            {
                for(int dz=-layer;dz<=layer;dz++)
                for(int dx=-layer;dx<=layer;dx++)
                {
                    string block=Blocks.Get(World.GetBlock(cell.X+dx,cell.Y-layer,cell.Z+dz)).Name;
                    if(block is not ("iron_block" or "gold_block" or "emerald_block" or "diamond_block" or "netherite_block")) return top;
                }
                top=layer;
            }
            return top;
        }

        private bool TryBeacon(Point3 cell,ushort block)
        {
            if(Blocks.Get(block).Name!="beacon")return false;
            int level=BeaconLevels(cell);
            if(level==0){AddChat("A beacon needs a clear sky and a metal pyramid.");return true;}
            if(Inv.Held.Def?.Name is not ("iron_ingot" or "gold_ingot" or "emerald" or "diamond" or "netherite_ingot"))
            {AddChat("Use an ingot or gem to select a beacon effect.");return true;}
            int unlocked=level==1?2:level==2?4:level==3?5:6;
            int choice=(World.GetMeta(cell.X,cell.Y,cell.Z)+1)%(unlocked+1);
            if(choice==0)choice=1;
            World.SetBlock(cell.X,cell.Y,cell.Z,block,(byte)choice);
            if(Mode!=VoxelMode.Creative)Inv.ConsumeHeld();
            AddChat("Beacon effect: "+BeaconPowers[choice-1]);
            return true;
        }

        private void TickConstructs()
        {
            if(Mode!=VoxelMode.Creative&&DimensionIndex==0) InsomniaTicks=Math.Min(240000,InsomniaTicks+1);
            Mobs.PhantomsAllowed=InsomniaTicks>=72000&&!Player.Creative;
            if(World.TickCount%20!=0)return;
            int cx=(int)MathF.Floor(Player.Pos.X)>>4,cz=(int)MathF.Floor(Player.Pos.Z)>>4;
            List<Point3> ready=new();
            for(int dz=-3;dz<=3;dz++)
            for(int dx=-3;dx<=3;dx++)
            {
                var col=World.GetColumn(cx+dx,cz+dz);
                if(col==null)continue;
                foreach(var pos in col.Devices())
                {
                    string tile=Blocks.Get(World.GetBlock(pos.X,pos.Y,pos.Z)).Name;
                    if(tile=="beacon"&&World.TickCount%80==0)
                    {
                        int power=World.GetMeta(pos.X,pos.Y,pos.Z);
                        if(power<1||power>BeaconPowers.Length)continue;
                        int levels=BeaconLevels(pos);
                        int distance=levels*10+10;
                        if(levels>0&&Vector3.DistanceSquared(pos.ToVector3(),Player.Pos)<distance*distance)
                            Player.ApplyPotion((int)BeaconPowers[power-1],1f,180+levels*40);
                    }
                    if(tile=="dried_ghast"&&Vector3.DistanceSquared(Player.Pos,pos.ToVector3())<32*32)
                    {
                        bool wet=World.GetFluid(pos.X,pos.Y+1,pos.Z)==B.Water||World.GetFluid(pos.X+1,pos.Y,pos.Z)==B.Water;
                        if(!wet) { State.Hydration.Remove(pos);continue; }
                        State.Hydration[pos]=State.Hydration.GetValueOrDefault(pos)+20;
                        if(State.Hydration[pos]>=24000)ready.Add(pos);
                    }
                }
            }
            foreach(var pos in ready)
            {
                State.Hydration.Remove(pos);
                World.SetBlock(pos.X,pos.Y,pos.Z,B.Water);
                Mobs.Mobs.Add(new Mob(MobKind.Ghastling,pos.ToVector3()+new Vector3(.5f,1,.5f),0){Persistent=true});
            }
        }

        private bool TryAnimalUse(Mob mob)
        {
            string item=Inv.Held.Def?.Name;
            if(mob.Kind==MobKind.Ghastling&&item=="snowball")
            {if(Mode!=VoxelMode.Creative)Inv.ConsumeHeld();mob.Age+=2400;return true;}
            if(mob.Kind==MobKind.HappyGhast&&item?.EndsWith("_harness",StringComparison.Ordinal)==true)
            {
                if (mob.Variant=="harness") return true;
                if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
                mob.HarnessColor=item[..^8]; mob.Variant="harness";
                return true;
            }
            if(mob.Kind==MobKind.HappyGhast&&mob.Variant=="harness")
            {_riddenGhast=mob;return true;}
            if (item=="shears" && mob.Kind is MobKind.SnowGolem or MobKind.Bogged && !mob.Sheared)
            {
                mob.Sheared=true;
                if (Mode!=VoxelMode.Creative) Inv.DamageHeld(1);
                int drop=Items.IdOf(mob.Kind==MobKind.SnowGolem ? "carved_pumpkin" : "brown_mushroom");
                if (drop!=0) Entities.Entities.Add(new ItemEntity(mob.Pos+Vector3.UnitY,new ItemStack(drop,1),_rng));
                return true;
            }
            if(mob.Kind==MobKind.CopperGolem&&item=="honeycomb")
            {if(Mode!=VoxelMode.Creative)Inv.ConsumeHeld();mob.Variant="waxed";return true;}
            if(mob.Kind==MobKind.CopperGolem&&Inv.Held.Def?.Tool==ToolType.Axe)
            {if(mob.Variant=="waxed")mob.Variant=null;else mob.Oxidation=Math.Max(0,mob.Oxidation-1);return true;}
            if(mob.Kind==MobKind.Frog&&item=="slime_ball")
            {
                if(Mode!=VoxelMode.Creative)Inv.ConsumeHeld();
                mob.LoveTicks=600;
                var partner=Mobs.Mobs.Find(m=>m!=mob&&m.Kind==MobKind.Frog&&m.LoveTicks>0&&Vector3.DistanceSquared(m.Pos,mob.Pos)<36);
                if(partner!=null)
                {
                    for(int z=-2;z<=2;z++)
                    for(int x=-2;x<=2;x++)
                    {
                        var p=mob.Pos+new Vector3(x,0,z);
                        if(!World.IsSubmerged(p,B.Water))continue;
                        Mobs.Mobs.Add(new Mob(MobKind.Tadpole,p,0){Persistent=true,Variant=mob.Variant});
                        mob.LoveTicks=partner.LoveTicks=0;return true;
                    }
                }
                return true;
            }
            return false;
        }

        private void TickRiddenGhast()
        {
            if(_riddenGhast is not {Dead:false, Removed:false} ghast||_held.Sneak)
            {_riddenGhast=null;return;}
            Vector3 forward=new(MathF.Sin(Player.Yaw),0,-MathF.Cos(Player.Yaw));
            Vector3 right=new(forward.Z,0,-forward.X);
            Vector3 motion=(forward*_held.Forward-right*_held.Strafe)*.24f;
            motion.Y=_held.Jump ? .20f : _held.Sink?-.16f:0f;
            Vector3 moved=BoxPhysics.Collide(World,ghast.Pos,ghast.HalfW,ghast.Info.Height,motion);
            ghast.Pos+=moved;ghast.Vel=Vector3.Zero;
            Player.Pos=ghast.Pos+Vector3.UnitY*(ghast.Info.Height+.04f);
            Player.Vel=Vector3.Zero;Player.FallDistance=0;
        }

        private bool UseWindCharge()
        {
            if(Inv.Held.Def?.Name!="wind_charge") return false;
            if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            Vector3 origin=Player.Pos+Vector3.UnitY*Player.EyeHeight+Player.Look*.25f;
            Entities.Entities.Add(new ThrowingPotion(origin,Player.Look*.88f,-1,point=>
            {
                Vector3 player=Player.Pos+Vector3.UnitY*.6f-point;
                if(player.LengthSquared()<64f)
                {
                    Vector3 horizontal=new(player.X,0,player.Z);
                    if(horizontal.LengthSquared()>.01f) Player.Vel+=Vector3.Normalize(horizontal)*.28f;
                    Player.Vel.Y=Math.Max(Player.Vel.Y,.49f);
                }
                foreach(var mob in Mobs.Mobs)
                {
                    Vector3 away=mob.Pos-point; float distance=away.Length();
                    if(distance is >.05f and <4f && !mob.Dead)
                        mob.Vel+=Vector3.Normalize(away)*(.45f-distance*.08f)+Vector3.UnitY*.2f;
                }
                PlaySoundAt?.Invoke("entity.wind_charge.wind_burst",point);
            },point=>Mobs.Mobs.Exists(m=>!m.Dead&&m.Intersects(point-new Vector3(.12f),point+new Vector3(.12f)))));
            StartSwing();
            return true;
        }

        private bool TryUseHive(Point3 pos,ushort block)
        {
            string tile=Blocks.Get(block).Name;
            string item=Inv.Held.Def?.Name;
            if(tile is not ("bee_nest" or "beehive")||World.GetMeta(pos.X,pos.Y,pos.Z)<5||item is not ("glass_bottle" or "shears"))
                return false;
            if(item=="glass_bottle")SwapConsumable(new ItemStack(Items.IdOf("honey_bottle"),1));
            else
            {
                if(Mode!=VoxelMode.Creative)Inv.DamageHeld();
                Entities.SpawnItem(pos.ToVector3()+Vector3.One*.5f,new ItemStack(Items.IdOf("honeycomb"),3));
            }
            World.SetBlock(pos.X,pos.Y,pos.Z,block,0);
            bool smoked=false;
            for(int i=1;i<=5;i++)
                if(Blocks.Get(World.GetBlock(pos.X,pos.Y-i,pos.Z)).Name is "campfire" or "soul_campfire"){smoked=true;break;}
            if(!smoked)
                foreach(var bee in Mobs.Mobs)
                    if(bee.Kind==MobKind.Bee&&Vector3.DistanceSquared(bee.Pos,pos.ToVector3())<100)bee.Aggressive=true;
            return true;
        }
    }
}
