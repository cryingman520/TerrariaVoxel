using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed class SpawnerProgress
    {
        public int Delay=20, Total;
        public bool Ominous;
    }

    public sealed partial class VoxelGame
    {
        public IReadOnlyDictionary<Point3,SpawnerProgress> SpawnersIn(int dim)=>_dimensions[dim].Spawners;
        public IReadOnlyCollection<Point3> OpenVaultsIn(int dim)=>_dimensions[dim].OpenVaults;
        public void RestoreSpawner(Point3 cell,SpawnerProgress state)=>State.Spawners[cell]=state;
        public void RestoreVault(Point3 cell)=>State.OpenVaults.Add(cell);

        private void TickSpawners()
        {
            if(World.TickCount%5!=0||Difficulty==VoxelDifficulty.Peaceful||Mode!=VoxelMode.Survival&&Mode!=VoxelMode.Adventure) return;
            Vector3 player=Player.Pos+Vector3.UnitY;
            int cx=(int)MathF.Floor(player.X)>>4,cz=(int)MathF.Floor(player.Z)>>4;
            for(int z=cz-2;z<=cz+2;z++)
            for(int x=cx-2;x<=cx+2;x++)
            {
                var col=World.GetColumn(x,z);
                if(col==null) continue;
                foreach(var cell in col.Devices())
                {
                    if(Vector3.DistanceSquared(cell.ToVector3()+new Vector3(.5f),player)>16f*16f) continue;
                    string tile=Blocks.Get(World.GetBlock(cell.X,cell.Y,cell.Z)).Name;
                    if(tile is "spawner" or "trial_spawner") TickSpawner(cell,tile=="trial_spawner");
                }
            }
        }

        private void TickSpawner(Point3 cell,bool trial)
        {
            if(!State.Spawners.TryGetValue(cell,out var state)) State.Spawners[cell]=state=new SpawnerProgress();
            if(state.Delay>0) { state.Delay=Math.Max(0,state.Delay-5); return; }
            var tag=World.GetMeta(cell.X,cell.Y,cell.Z);
            MobKind kind=tag<MobInfo.All.Length?(MobKind)tag:MobKind.Zombie;
            Vector3 center=cell.ToVector3()+new Vector3(.5f);
            if(trial)
            {
                if(state.Total==0&&BadOmenTicks>0)
                {
                    state.Ominous=true; BadOmenTicks=0;
                    AddChat("The trial spawner became ominous.");
                }
                int alive=Mobs.Mobs.FindAll(m=>m.SpawnAnchor is Point3 anchor&&anchor.Equals(cell)&&!m.Dead&&!m.Removed).Count;
                int goal=state.Ominous?8:6;
                if(state.Total>=goal)
                {
                    if(alive>0) return;
                    int key=Items.IdOf(state.Ominous?"ominous_trial_key":"trial_key");
                    Entities.SpawnItem(center+Vector3.UnitY,new ItemStack(key,1));
                    SpawnExperience(center,8);
                    state.Total=0;state.Ominous=false;state.Delay=36000;
                    return;
                }
                if(alive>=2) return;
                if(SpawnFromCage(cell,kind,true,state.Ominous)) { state.Total++;state.Delay=40; }
                else state.Delay=20;
                return;
            }
            int nearby=Mobs.Mobs.FindAll(m=>m.Kind==kind&&!m.Dead&&!m.Removed&&Vector3.DistanceSquared(m.Pos,center)<81f).Count;
            if(nearby<6)
                for(int i=0;i<Math.Min(4,6-nearby);i++) SpawnFromCage(cell,kind,false,false);
            state.Delay=_rng.Next(200,800);
        }

        private bool SpawnFromCage(Point3 cell,MobKind kind,bool trial,bool ominous)
        {
            MobInfo info=MobInfo.Of(kind);
            for(int attempt=0;attempt<10;attempt++)
            {
                int x=cell.X+_rng.Next(-4,5),y=cell.Y+_rng.Next(-1,2),z=cell.Z+_rng.Next(-4,5);
                Vector3 pos=new(x+.5f,y+.015f,z+.5f);
                if(Vector3.DistanceSquared(pos,Player.Pos)<1.5f||!World.HasColumn(x>>4,z>>4)||
                    BoxPhysics.IntersectsTerrain(World,pos,info.Width*.5f,info.Height)) continue;
                if(Blocks.IsFluid(World.GetBlock(x,y,z))&&!info.Aquatic) continue;
                if(kind!=MobKind.Blaze && !info.Aquatic && !Blocks.IsSolid(World.GetBlock(x,y-1,z))) continue;
                var mob=new Mob(kind,pos,_rng.NextSingle()*MathHelper.TwoPi){Persistent=trial,SpawnAnchor=trial?cell:null};
                if(ominous&&kind is MobKind.Zombie or MobKind.Skeleton or MobKind.Bogged)
                    mob.Armor[1]=new ItemStack(Items.IdOf("iron_chestplate"),1);
                Mobs.Mobs.Add(mob);
                return true;
            }
            return false;
        }

        private bool TryUseSpawnerOrVault(Point3 at,ushort block)
        {
            string name=Blocks.Get(block).Name;
            string item=Inv.Held.Def?.Name;
            if(name=="spawner" && Mode==VoxelMode.Creative && item?.EndsWith("_spawn_egg",StringComparison.Ordinal)==true)
            {
                string type=item[..^10].Replace("_","",StringComparison.Ordinal);
                if(Enum.TryParse(type,true,out MobKind kind)&&Enum.IsDefined(kind))
                    World.SetBlock(at.X,at.Y,at.Z,block,(byte)kind);
                return true;
            }
            if(name!="vault") return false;
            bool ominous=(World.GetMeta(at.X,at.Y,at.Z)&1)!=0;
            if(item!=(ominous?"ominous_trial_key":"trial_key")||!State.OpenVaults.Add(at)) return true;
            if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            var rewards=new ItemStack[27];
            AdventureLoot.FillChest(LandmarkKind.TrialChambers,World.Gen.Seed,at,rewards);
            foreach(var stack in rewards)
                if(!stack.IsEmpty) Entities.SpawnItem(at.ToVector3()+new Vector3(.5f,1.1f,.5f),stack);
            return true;
        }
    }
}
