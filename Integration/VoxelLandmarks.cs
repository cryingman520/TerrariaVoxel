using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private void IntegrateLandmarks(DimensionState state, ChunkColumn column)
        {
            if (column.LandmarkChests==null && column.LandmarkMobs==null) return;
            if (!state.LandmarkColumns.Add(VoxelWorld.Key(column.CX,column.CZ))) return;
            if (column.LandmarkChests!=null)
                foreach (var (cell, kind) in column.LandmarkChests)
                {
                    if (state.Storage.ContainsKey(cell) || !Blocks.Get(state.World.GetBlock(cell.X,cell.Y,cell.Z)).StorageBox) continue;
                    var contents=new ItemStack[StorageSize];
                    AdventureLoot.FillChest(kind,state.World.Gen.Seed,cell,contents);
                    state.Storage.Add(cell,contents);
                }
            if (column.LandmarkMobs!=null)
                foreach (var (cell,kind,captain) in column.LandmarkMobs)
                {
                    if (EndDefeated && kind is MobKind.EnderDragon or MobKind.EndCrystal) continue;
                    state.Mobs.Mobs.Add(new Mob(kind,cell.ToVector3()+new Vector3(.5f,.02f,.5f),0f)
                    {
                        Persistent=true, Captain=captain
                    });
                }
        }

        public bool HandleTravelCommand(string message)
        {
            if (!message.StartsWith("/locate ", System.StringComparison.OrdinalIgnoreCase)) return false;
            string name = message.Substring(8).Trim().Replace('_',' ').ToLowerInvariant();
            int x=(int)System.MathF.Floor(Player.Pos.X), z=(int)System.MathF.Floor(Player.Pos.Z);
            if (name=="village")
            {
                VillageSite? near=null;
                long distance=long.MaxValue;
                foreach(var village in World.Gen.VillagesNear(x,z))
                {
                    long dx=village.X-(long)x,dz=village.Z-(long)z, d=dx*dx+dz*dz;
                    if(d<distance) { distance=d; near=village; }
                }
                AddChat(near is VillageSite site ? $"Village near {site.X}, {site.Y}, {site.Z}." : "No nearby village found.");
                return true;
            }
            LandmarkKind? kind=name switch
            {
                "outpost" or "pillager outpost"=>LandmarkKind.Outpost, "fortress" or "nether fortress"=>LandmarkKind.Fortress,
                "bastion" or "bastion remnant"=>LandmarkKind.Bastion, "stronghold"=>LandmarkKind.Stronghold,
                "end city"=>LandmarkKind.EndCity, "ocean ruin"=>LandmarkKind.OceanRuin, "monument" or "ocean monument"=>LandmarkKind.Monument,
                "hut" or "witch hut" or "swamp hut"=>LandmarkKind.WitchHut, "igloo"=>LandmarkKind.Igloo,
                "ancient city"=>LandmarkKind.AncientCity, "trial chambers" or "trial chamber"=>LandmarkKind.TrialChambers,
                "dungeon" or "monster room"=>LandmarkKind.Dungeon, "mansion" or "woodland mansion"=>LandmarkKind.Mansion, _=>null
            };
            if(kind is not LandmarkKind landmark) { AddChat("Unknown landmark."); return true; }
            if(World.Gen.FindLandmark(landmark,x,z) is Landmark result)
                AddChat($"{name} near {result.X}, {result.Y}, {result.Z}. New structures generate in fresh chunks.");
            else AddChat($"No nearby {name} in this dimension.");
            return true;
        }

        public void RestoreLandmarkColumn(int cx,int cz) => State.LandmarkColumns.Add(VoxelWorld.Key(cx,cz));
    }
}
