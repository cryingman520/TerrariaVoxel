using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class VoxelWorld
    {
        private static readonly Point3[] CircuitDirections =
        {
            new(0,0,-1),new(1,0,0),new(0,0,1),new(-1,0,0),new(0,1,0),new(0,-1,0)
        };
        private readonly Dictionary<Point3,(ushort Id,byte State,long Until)> _observerSignal=new();
        public static Point3 CircuitOffset(Point3 start,int direction)
        {
            Point3 delta=CircuitDirections[direction&3];
            return start.Offset(delta.X,delta.Y,delta.Z);
        }

        private int DirectSignal(Point3 source,Point3 target,bool includeWire)
        {
            string name=Blocks.Get(GetBlock(source.X,source.Y,source.Z)).Name;
            int meta=GetMeta(source.X,source.Y,source.Z);
            if(name=="redstone_block") return 15;
            if(name=="redstone_wire") return includeWire?meta&15:0;
            if(name=="lever"||name.EndsWith("_button",StringComparison.Ordinal)||name.EndsWith("_pressure_plate",StringComparison.Ordinal))
                return (meta&8)!=0?15:0;
            if(name is "redstone_torch" or "redstone_wall_torch") return (meta&8)==0?15:0;
            if(name is "repeater" or "comparator" or "observer")
            {
                if(!CircuitOffset(source,meta).Equals(target)) return 0;
                return name=="comparator"?(meta>>4)&15:(meta&16)!=0?15:0;
            }
            return 0;
        }

        public int SignalLevel(Point3 cell,bool wires=true,Point3? ignore=null)
        {
            int signal=0;
            foreach(Point3 side in CircuitDirections)
            {
                var source=cell.Offset(side.X,side.Y,side.Z);
                if(ignore is Point3 excluded&&source.Equals(excluded)) continue;
                signal=Math.Max(signal,DirectSignal(source,cell,wires));
            }
            return signal;
        }

        private int FindWirePower(Point3 origin)
        {
            var pending=new Queue<(Point3 Cell,int Loss)>();
            var visited=new HashSet<Point3>{origin};
            pending.Enqueue((origin,0));
            int power=0;
            while(pending.Count>0)
            {
                var (wire,loss)=pending.Dequeue();
                if(15-loss<=power) continue;
                power=Math.Max(power,SignalLevel(wire,false)-loss);
                for(int i=0;i<4;i++)
                {
                    var next=CircuitOffset(wire,i);
                    string name=Blocks.Get(GetBlock(next.X,next.Y,next.Z)).Name;
                    if(name!="redstone_wire")
                    {
                        int step=Blocks.IsSolid(GetBlock(next.X,next.Y,next.Z))?1:-1;
                        next=next.Offset(0,step,0);
                        name=Blocks.Get(GetBlock(next.X,next.Y,next.Z)).Name;
                    }
                    if(name=="redstone_wire"&&visited.Add(next)) pending.Enqueue((next,loss+1));
                }
            }
            return power;
        }

        private bool UpdateCircuit(Point3 cell,ushort id,string block)
        {
            int x=cell.X,y=cell.Y,z=cell.Z;
            byte meta=GetMeta(x,y,z);
            switch(block)
            {
                case "redstone_wire":
                    SetBlock(x,y,z,id,(byte)FindWirePower(cell));return true;
                case "redstone_lamp":
                case "redstone_lamp_lit":
                    string wanted=SignalLevel(cell)>0?"redstone_lamp_lit":"redstone_lamp";
                    if(wanted!=block&&Blocks.TryGet(wanted,out ushort lamp)) SetBlock(x,y,z,lamp);
                    return true;
                case "redstone_torch":
                case "redstone_wall_torch":
                    var support=cell.Offset(0,-1,0);
                    SetBlock(x,y,z,id,(byte)((meta&7)|(SignalLevel(support,true,cell)>0?8:0)));
                    return true;
                case "repeater":
                case "comparator":
                    int facing=meta&3;
                    var behind=CircuitOffset(cell,(facing+2)&3);
                    int input=DirectSignal(behind,cell,true);
                    if(block=="repeater")
                    {
                        SetBlock(x,y,z,id,(byte)((meta&15)|(input>0?16:0)));
                        return true;
                    }
                    input=Math.Max(input,ContainerSignal?.Invoke(behind)??0);
                    int s=Math.Max(DirectSignal(CircuitOffset(cell,(facing+1)&3),cell,true),
                        DirectSignal(CircuitOffset(cell,(facing+3)&3),cell,true));
                    int output=(meta&4)!=0 ? Math.Max(0,input-s) : input>=s?input:0;
                    SetBlock(x,y,z,id,(byte)((meta&7)|(Math.Clamp(output,0,15)<<4)));
                    return true;
                case "piston":
                case "sticky_piston":
                    MovePiston(cell,id,meta,block=="sticky_piston");
                    return true;
                case "observer":
                    var watched=CircuitOffset(cell,((meta&3)+2)&3);
                    ushort observed=GetBlock(watched.X,watched.Y,watched.Z);
                    byte state=GetMeta(watched.X,watched.Y,watched.Z);
                    bool known=_observerSignal.TryGetValue(cell,out var last);
                    long until=known&&(last.Id!=observed||last.State!=state)?TickCount+2:last.Until;
                    _observerSignal[cell]=(observed,state,until);
                    SetBlock(x,y,z,id,(byte)((meta&3)|(TickCount<until?16:0)));
                    if(TickCount<until) Schedule(x,y,z,2);
                    return true;
            }
            if(block.EndsWith("_door",StringComparison.Ordinal)||block.EndsWith("_trapdoor",StringComparison.Ordinal))
            {
                bool power=SignalLevel(cell)>0, was=(meta&16)!=0;
                if(power!=was)
                    SetBlock(x,y,z,id,(byte)((meta&7)|(power?24:0)));
            }
            return false;
        }

        private void MovePiston(Point3 cell,ushort piston,byte state,bool sticky)
        {
            bool want=SignalLevel(cell)>0, extended=(state&8)!=0;
            if(want==extended || !Blocks.TryGet("piston_head",out ushort head)) return;
            int direction=state&3;
            Point3 step=CircuitDirections[direction];
            Point3 At(int offset)=>cell.Offset(step.X*offset,0,step.Z*offset);
            ushort Block(Point3 p)=>GetBlock(p.X,p.Y,p.Z);
            void Set(Point3 p,ushort id,byte meta=0)=>SetBlock(p.X,p.Y,p.Z,id,meta);
            if(want)
            {
                int count=1;
                for(;count<=13;count++)
                {
                    var at=At(count);
                    if(!HasColumn(at.X>>4,at.Z>>4)) return;
                    ushort id=Block(at);
                    if(id==B.Air) break;
                    if(count==13||!PistonMovable(id)) return;
                }
                for(int i=count;i>1;i--)
                {
                    var from=At(i-1);
                    Set(At(i),Block(from),GetMeta(from.X,from.Y,from.Z));
                }
                Set(At(1),head,(byte)direction);
            }
            else if(Block(At(1))==head)
            {
                Set(At(1),B.Air);
                if(sticky&&PistonMovable(Block(At(2))))
                {
                    Point3 at=At(2);
                    Set(At(1),Block(at),GetMeta(at.X,at.Y,at.Z));
                    Set(at,B.Air);
                }
            }
            Set(cell,piston,(byte)(direction|(want?8:0)));
        }

        private static bool PistonMovable(ushort id)
        {
            BlockDef def=Blocks.Get(id);
            return id!=B.Air&&def.Solid&&!def.IsFluid&&!def.StorageBox&&!def.RuntimeDevice&&def.Hardness>=0&&
                def.Name is not ("furnace" or "blast_furnace" or "smoker" or "brewing_stand");
        }
    }
}
