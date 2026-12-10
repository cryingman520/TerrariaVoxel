using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private Point3? _previousPlate;
        private static bool CommandTile(string block) => block is "command_block" or "repeating_command_block" or "chain_command_block";
        public IReadOnlyDictionary<Point3,string> CommandsIn(int dimension)=>_dimensions[dimension].Commands;
        public void RestoreCommand(Point3 pos,string text)
        { if(text.Length is >0 and <=512) State.Commands[pos]=text; }

        private string ConfigureCommandBlock(string[] args,Vector3 origin)
        {
            if(Mode!=VoxelMode.Creative) return "Command blocks require Creative.";
            if(args.Length<5||!Coordinate(args[1],origin.X,out int x)||!Coordinate(args[2],origin.Y,out int y)||
                !Coordinate(args[3],origin.Z,out int z)) return "/commandblock <x> <y> <z> <command>";
            if(!CommandTile(Blocks.Get(World.GetBlock(x,y,z)).Name)) return "No command block at that position.";
            var cell=new Point3(x,y,z);
            string command=string.Join(" ",args,4,args.Length-4);
            if(command.Length>512) return "Command is too long.";
            State.Commands[cell]=command;
            State.ActiveCommands.Remove(cell);
            return "Command block saved. Give it a redstone signal.";
        }

        private void TickCommandBlocks()
        {
            if(!CheatsEnabled||World.TickCount%2!=0||State.Commands.Count==0) return;
            var cells=new List<Point3>(State.Commands.Keys);
            foreach(var cell in cells)
            {
                if(!World.HasColumn(cell.X>>4,cell.Z>>4)) continue;
                string tile=Blocks.Get(World.GetBlock(cell.X,cell.Y,cell.Z)).Name;
                if(!CommandTile(tile)||tile=="chain_command_block") continue;
                if(World.SignalLevel(cell)==0) { State.ActiveCommands.Remove(cell); continue; }
                bool first=State.ActiveCommands.Add(cell);
                if(!first && (tile!="repeating_command_block"||World.TickCount%4!=0)) continue;
                if(!State.Commands.TryGetValue(cell,out string action)) continue;
                string result=ExecuteWorldCommand(action,cell.ToVector3(),true);
                if(first) AddChat("[Command Block] "+result);
                var next=cell;
                for(int depth=0;depth<12;depth++)
                {
                    next=VoxelWorld.CircuitOffset(next,World.GetMeta(next.X,next.Y,next.Z));
                    if(Blocks.Get(World.GetBlock(next.X,next.Y,next.Z)).Name!="chain_command_block"||
                        !State.Commands.TryGetValue(next,out action)) break;
                    ExecuteWorldCommand(action,next.ToVector3(),true);
                }
            }
        }

        private bool TryCircuitUse(Point3 at,ushort block)
        {
            string name=Blocks.Get(block).Name;
            byte meta=World.GetMeta(at.X,at.Y,at.Z);
            if(CommandTile(name))
            {
                if(Mode==VoxelMode.Creative&&CheatsEnabled)
                    AddChat($"Use /commandblock {at.X} {at.Y} {at.Z} <command>");
                return true;
            }
            if(name=="repeater"||name=="comparator"||name=="lever"||name.EndsWith("_button",StringComparison.Ordinal))
            {
                byte value=name switch
                {
                    "repeater"=>(byte)((meta&19)|(((meta>>2)+1)&3)<<2),
                    "comparator"=>(byte)(meta^4),
                    "lever"=>(byte)(meta^8),_=>(byte)(meta|8)
                };
                World.SetBlock(at.X,at.Y,at.Z,block,value);
                if(name.EndsWith("_button",StringComparison.Ordinal))
                    State.Buttons[at]=World.TickCount+(name=="stone_button"?20:30);
                PlaySoundAt?.Invoke("block.lever.click",at.ToVector3());
                return true;
            }
            return false;
        }

        private void TickSwitches()
        {
            Point3 feet=new((int)MathF.Floor(Player.Pos.X),(int)MathF.Floor(Player.Pos.Y-.04f),(int)MathF.Floor(Player.Pos.Z));
            foreach(var cell in new[]{feet,feet.Offset(0,1,0)})
            {
                ushort id=World.GetBlock(cell.X,cell.Y,cell.Z);
                if(!Blocks.Get(id).Name.EndsWith("_pressure_plate",StringComparison.Ordinal)) continue;
                if(_previousPlate is Point3 old&&!old.Equals(cell)) ReleasePlate(old);
                _previousPlate=cell;
                World.SetBlock(cell.X,cell.Y,cell.Z,id,8);
                return;
            }
            if(_previousPlate is Point3 previous)
            {
                ReleasePlate(previous);
                _previousPlate=null;
            }
        }

        private void ReleasePlate(Point3 pos)
        {
            ushort id=World.GetBlock(pos.X,pos.Y,pos.Z);
            if(Blocks.Get(id).Name.EndsWith("_pressure_plate",StringComparison.Ordinal))
                World.SetBlock(pos.X,pos.Y,pos.Z,id,0);
        }

        private void ReleaseButtons()
        {
            if(State.Buttons.Count==0) return;
            List<Point3> due=new();
            foreach(var (cell,time) in State.Buttons) if(time<=World.TickCount) due.Add(cell);
            foreach(var cell in due)
            {
                State.Buttons.Remove(cell);
                ushort id=World.GetBlock(cell.X,cell.Y,cell.Z);
                if(Blocks.Get(id).Name.EndsWith("_button",StringComparison.Ordinal)) World.SetBlock(cell.X,cell.Y,cell.Z,id,0);
            }
        }

        private static int ChestSignal(ItemStack[] items)
        {
            float total=0f;
            foreach(var stack in items)
                if(!stack.IsEmpty) total+=stack.Count/(float)Math.Max(1,stack.Def.MaxStack);
            return total<=0?0:1+(int)MathF.Floor(14f*total/items.Length);
        }
    }
}
