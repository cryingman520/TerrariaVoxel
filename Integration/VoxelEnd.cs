using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public bool EndDefeated, DragonDefeatedOnce;
        public byte DragonCrystalMask;
        public int DragonRespawnTicks;
        private int _gatewayCooldown;

        private bool TryEndPortalItem(Point3 at, ushort id)
        {
            if (DimensionIndex != 0 || Blocks.Get(id).Name != "end_portal_frame" || Inv.Held.Def?.Name != "ender_eye")
                return false;
            byte meta = World.GetMeta(at.X, at.Y, at.Z);
            if ((meta & 4) != 0) return true;
            if (!World.SetBlock(at.X, at.Y, at.Z, id, (byte)(meta | 4))) return true;
            Inv.ConsumeHeld();
            StartSwing();
            if (!Blocks.TryGet("end_portal", out ushort portal)) return true;
            for (int cx=at.X-2;cx<=at.X+2;cx++)
            for (int cz=at.Z-2;cz<=at.Z+2;cz++)
            {
                if (Math.Abs(cx-at.X)!=2 && Math.Abs(cz-at.Z)!=2) continue;
                bool HasEye(int x,int z) => World.GetBlock(x,at.Y,z)==id && (World.GetMeta(x,at.Y,z)&4)!=0;
                bool full = true;
                for (int i=-1;i<=1;i++)
                    full &= HasEye(cx+i,cz-2)&&HasEye(cx+i,cz+2)&&HasEye(cx-2,cz+i)&&HasEye(cx+2,cz+i);
                if (!full) continue;
                for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++) World.SetBlock(cx+i,at.Y,cz+j,portal);
                PlaySoundAt?.Invoke("block.end_portal.spawn", at.ToVector3());
                return true;
            }
            return true;
        }

        private bool PointToStronghold()
        {
            if (DimensionIndex != 0 || Inv.Held.Def?.Name != "ender_eye") return false;
            int x=(int)MathF.Floor(Player.Pos.X), z=(int)MathF.Floor(Player.Pos.Z);
            if (World.Gen.FindLandmark(LandmarkKind.Stronghold,x,z,3) is Landmark found)
            {
                AddChat($"Eye of Ender points toward {found.X}, {found.Z}.");
                StartSwing();
                PlaySoundAt?.Invoke("entity.ender_eye.launch",Player.Pos);
                if (_rng.Next(5)==0) Inv.ConsumeHeld();
            }
            return true;
        }

        private bool TickEndTravel()
        {
            if(InEnd) TickDragonRespawn();
            if (_gatewayCooldown>0) _gatewayCooldown--;
            int x=(int)MathF.Floor(Player.Pos.X), z=(int)MathF.Floor(Player.Pos.Z);
            int y=(int)MathF.Floor(Player.Pos.Y + 0.18f);
            string tile=Blocks.Get(World.GetBlock(x,y,z)).Name;
            if (tile=="end_portal" && _gatewayCooldown==0 && (DimensionIndex==0 || InEnd))
            {
                _gatewayCooldown=60;
                if (InEnd)
                {
                    SwitchDimension(0, Spawn+new Vector3(0,1,0), false);
                }
                else
                {
                    SwitchDimension(2, new Vector3(36.5f,76.04f,-5.5f), false);
                    AddChat("Entered the End");
                }
                return true;
            }
            if (!InEnd) return false;
            if (EndDefeated) EnsureEndExit();
            if (tile!="end_gateway" || _gatewayCooldown>0) return false;
            _gatewayCooldown=60;
            int toX=Math.Abs(x)>110 ? -12 : 201;
            int toZ=0;
            int toY=World.Gen.Climate(toX,toZ).Height+2;
            Player.Pos=Player.PrevPos=new Vector3(toX+0.5f,toY,toZ+0.5f);
            Player.Vel=Vector3.Zero;
            Player.FallDistance=0;
            return true;
        }

        private void EnsureEndExit()
        {
            if (!Blocks.TryGet("end_portal",out var portal) || !Blocks.TryGet("end_gateway",out var gateway)) return;
            int y=WorldGen.EndPortalY;
            for(int x=-1;x<=1;x++)
            for(int z=-1;z<=1;z++)
                if (World.HasColumn(x>>4,z>>4) && World.GetBlock(x,y,z)!=portal)
                    World.SetBlock(x,y,z,portal);
            EnsureGateway(-15,0,gateway);
            EnsureGateway(198,0,gateway);
        }

        private void EnsureGateway(int x,int z,ushort gate)
        {
            if (!World.HasColumn(x>>4,z>>4)) return;
            int y=World.Gen.Climate(x,z).Height+1;
            if (World.GetBlock(x,y,z)==gate) return;
            World.SetBlock(x,y-1,z,B.Bedrock);
            World.SetBlock(x,y,z,gate);
        }

        private bool TryEndCrystal(Point3 cell,ushort block)
        {
            if(Inv.Held.Def?.Name!="end_crystal"||block!=B.Bedrock&&block!=B.Obsidian) return false;
            var pos=cell.Offset(0,1,0);
            if(World.GetBlock(pos.X,pos.Y,pos.Z)!=B.Air||World.GetBlock(pos.X,pos.Y+1,pos.Z)!=B.Air) return true;
            Vector3 feet=pos.ToVector3()+new Vector3(.5f,.02f,.5f);
            if(Mobs.Mobs.Exists(m=>!m.Dead&&!m.Removed&&Vector3.DistanceSquared(m.Pos,feet)<1f)) return true;
            int index=Array.FindIndex(DragonAltar, site=>site.Equals(cell));
            if(InEnd&&EndDefeated&&index>=0)
            {
                if((DragonCrystalMask&(1<<index))!=0) return true;
                DragonCrystalMask|=(byte)(1<<index);
                if(DragonCrystalMask==15) { DragonRespawnTicks=200; AddChat("The End crystals are rebuilding the dragon."); }
            }
            Mobs.Mobs.Add(new Mob(MobKind.EndCrystal,feet,0){Persistent=true});
            if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            return true;
        }

        private static readonly Point3[] DragonAltar={new(-3,WorldGen.EndPortalY,0),new(3,WorldGen.EndPortalY,0),
            new(0,WorldGen.EndPortalY,-3),new(0,WorldGen.EndPortalY,3)};

        private void TickDragonRespawn()
        {
            if(!EndDefeated||DragonCrystalMask==0) return;
            for(int i=0;i<DragonAltar.Length;i++)
            {
                Point3 socket=DragonAltar[i];
                if(!World.HasColumn(socket.X>>4,socket.Z>>4)) return;
                Vector3 at=socket.ToVector3()+new Vector3(.5f,1.02f,.5f);
                if((DragonCrystalMask&(1<<i))!=0&&!Mobs.Mobs.Exists(m=>m.Kind==MobKind.EndCrystal&&!m.Dead&&
                    !m.Removed&&Vector3.DistanceSquared(m.Pos,at)<1f)) DragonCrystalMask&=(byte)~(1<<i);
            }
            if(DragonCrystalMask!=15){ DragonRespawnTicks=0; return; }
            if(DragonRespawnTicks>1){ DragonRespawnTicks--; return; }
            foreach(var (x,z,_) in WorldGen.EndPillars) if(!World.HasColumn(x>>4,z>>4)) return;
            foreach(var mob in Mobs.Mobs)
                if(mob.Kind==MobKind.EndCrystal&&!mob.Dead)
                    foreach(var socket in DragonAltar)
                        if(Vector3.DistanceSquared(mob.Pos,socket.ToVector3()+new Vector3(.5f,1f,.5f))<1f) mob.Removed=true;
            foreach(var (x,z,top) in WorldGen.EndPillars)
            {
                World.SetBlock(x,top+1,z,B.Bedrock);
                World.SetBlock(x,top+2,z,B.Air);
                if(!Mobs.Mobs.Exists(m=>m.Kind==MobKind.EndCrystal&&!m.Dead&&!m.Removed&&
                    Vector3.DistanceSquared(m.Pos,new Vector3(x+.5f,top+2,z+.5f))<1f))
                    Mobs.Mobs.Add(new Mob(MobKind.EndCrystal,new Vector3(x+.5f,top+2.02f,z+.5f),0){Persistent=true});
            }
            for(int x=-1;x<=1;x++)
            for(int z=-1;z<=1;z++) World.SetBlock(x,WorldGen.EndPortalY,z,B.Air);
            EndDefeated=false;DragonCrystalMask=0;DragonRespawnTicks=0;
            Mobs.Mobs.Add(new Mob(MobKind.EnderDragon,new Vector3(.5f,96,.5f),0){Persistent=true});
            AddChat("The Ender Dragon has returned.");
        }

        internal void DefeatEndDragon(Vector3 position)
        {
            if (!InEnd || EndDefeated) return;
            EndDefeated=true;
            EnsureEndExit();
            bool first=!DragonDefeatedOnce;
            DragonDefeatedOnce=true;
            if (first && Blocks.TryGet("dragon_egg",out ushort egg) && World.HasColumn(0,0))
                World.SetBlock(0,WorldGen.EndPortalY+1,0,egg);
            SpawnExperience(position,first?12000:500);
            AddChat("The Ender Dragon has fallen. The exit and gateway have opened.");
        }
    }
}
