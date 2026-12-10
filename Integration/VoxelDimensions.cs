using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private sealed class DimensionState
        {
            internal VoxelWorld World;
            internal readonly EntityManager Entities = new();
            internal readonly MobManager Mobs = new();
            internal readonly Dictionary<Point3, FurnaceState> Furnaces = new();
            internal readonly Dictionary<Point3, BrewingStand> Brewing = new();
            internal readonly Dictionary<Point3,SpawnerProgress> Spawners = new();
            internal readonly HashSet<Point3> OpenVaults = new();
            internal readonly Dictionary<Point3,string> Commands = new();
            internal readonly HashSet<Point3> ActiveCommands = new();
            internal readonly Dictionary<Point3,long> Buttons = new();
            internal readonly Dictionary<Point3,int> Hydration = new();
            internal readonly Dictionary<Point3, ItemStack[]> Storage = new();
            internal readonly HashSet<long> LandmarkColumns = new();
        }

        private readonly DimensionState[] _dimensions = { new(), new(), new() };
        private string _dataRoot;
        public int DimensionIndex { get; private set; }
        public bool InNether => DimensionIndex == 1;
        public bool InEnd => DimensionIndex == 2;
        private DimensionState State => _dimensions[DimensionIndex];
        public VoxelWorld World => State.World;
        public MobManager Mobs => State.Mobs;
        public EntityManager Entities => State.Entities;
        private Dictionary<Point3, FurnaceState> _furnaces => State.Furnaces;
        public IEnumerable<(int index, VoxelWorld world, MobManager mobs, EntityManager entities,
            IReadOnlyDictionary<Point3, FurnaceState> furnaces, IReadOnlyDictionary<Point3, ItemStack[]> storage, HashSet<long> landmarks)> Dimensions()
        {
            for (int i = 0; i < _dimensions.Length; i++)
            {
                var state = _dimensions[i];
                yield return (i, state.World, state.Mobs, state.Entities, state.Furnaces, state.Storage, state.LandmarkColumns);
            }
        }

        public int PortalTicks { get; private set; }
        public bool PortalArrival { get; private set; }
        private int _portalCooldown;

        private void EnsureDimension(int index)
        {
            var state = _dimensions[index];
            if (state.World != null) return;
            string path = _dimensions[0].World.SaveDir;
            string folder = index == 1 ? "nether" : "end";
            state.World = new VoxelWorld(_dimensions[0].World.Gen.Seed, path == null ? null : Path.Combine(path, folder),
                _dataRoot, nether: index == 1, end: index == 2);
            InitializeDimension(state, _dataRoot);
        }

        public void RestoreDimension(int index, bool pending)
        {
            if (index is < 0 or > 2) return;
            EnsureDimension(index);
            DimensionIndex = index;
            PortalArrival = index != 2 && pending;
            _portalCooldown = 40;
        }

        private void SwitchDimension(int next, Vector3 target, bool portal)
        {
            Chips.Clear();
            _riddenGhast=null;
            if(_previousPlate is Point3 previous) ReleasePlate(previous);
            _previousPlate=null;
            CloseScreen();
            StopMining();
            _eatingTicks = 0;
            EnsureDimension(next);
            _dimensions[next].World.ViewRadius = World.ViewRadius;
            DimensionIndex = next;
            Player.Pos = Player.PrevPos = target;
            Player.Vel = Vector3.Zero;
            Player.FallDistance = 0;
            Player.InWater = Player.HeadInWater = Player.InLava = false;
            Target = null;
            TargetMob = null;
            PortalTicks = 0;
            _portalCooldown = 100;
            PortalArrival = portal;
        }

        private bool TouchesPortal()
        {
            int x = (int)MathF.Floor(Player.Pos.X), y = (int)MathF.Floor(Player.Pos.Y + 0.1f), z = (int)MathF.Floor(Player.Pos.Z);
            return Blocks.Get(World.GetBlock(x, y, z)).Name == "nether_portal";
        }

        private bool TickPortal()
        {
            if (TickEndTravel()) return true;
            if (InEnd) return false;
            if (PortalArrival)
            {
                PlaceArrivalPortal();
                PortalArrival = false;
                return false;
            }
            bool inside = TouchesPortal();
            if (_portalCooldown > 0)
            {
                if (!inside) _portalCooldown--;
                return false;
            }
            PortalTicks = inside ? PortalTicks + 1 : Math.Max(0, PortalTicks - 4);
            if (PortalTicks < 80) return false;
            int next = InNether ? 0 : 1;
            float scale = next == 1 ? 0.125f : 8f;
            var destination = new Vector3(Player.Pos.X * scale, Player.Pos.Y, Player.Pos.Z * scale);
            SwitchDimension(next, destination, true);
            return true;
        }

        private void PlaceArrivalPortal()
        {
            int ox = (int)MathF.Floor(Player.Pos.X), oz = (int)MathF.Floor(Player.Pos.Z);
            if (!Blocks.TryGet("nether_portal", out ushort portal)) return;
            for (int x = ox - 12; x <= ox + 12; x++)
            for (int z = oz - 12; z <= oz + 12; z++)
            for (int y = 2; y < VoxelWorld.Height - 3; y++)
                if (World.GetBlock(x, y, z) == portal && World.GetBlock(x, y - 1, z) == B.Obsidian)
                {
                    Player.Pos = Player.PrevPos = new Vector3(x + 0.5f, y, z + 0.5f);
                    return;
                }
            int floor = World.Gen.Climate(ox, oz).Height;
            int py = Math.Clamp(InNether ? Math.Max(35, floor + 1) : Math.Max(VoxelWorld.SeaLevel + 1, floor + 1), 4, 118);
            bool clear = false;
            for (int offset = 0; offset < 12 && !clear; offset++, py++)
            {
                clear = true;
                for (int x = -1; x <= 2; x++)
                for (int y = 0; y <= 3; y++)
                    if (World.GetBlock(ox + x, py + y, oz) != B.Air) clear = false;
                if (clear) break;
            }
            if (!clear)
            {
                Player.Pos = Player.PrevPos = new Vector3(ox + 0.5f, Math.Min(py, 119), oz + 0.5f);
                return;
            }
            for (int x = -1; x <= 2; x++)
            for (int y = -1; y <= 3; y++)
                World.SetBlock(ox + x, py + y, oz, x is -1 or 2 || y is -1 or 3 ? B.Obsidian : portal);
            if (World.GetBlock(ox, py - 1, oz + 1) == B.Air || Blocks.IsFluid(World.GetBlock(ox, py - 1, oz + 1)))
                World.SetBlock(ox, py - 1, oz + 1, B.Obsidian);
            Player.Pos = Player.PrevPos = new Vector3(ox + 0.5f, py, oz + 0.5f);
        }

        private bool TryLightPortal(Point3 point)
        {
            if (!Blocks.TryGet("nether_portal", out ushort portal) || World.GetBlock(point.X, point.Y, point.Z) != B.Air) return false;
            for (int axis = 0; axis < 2; axis++)
            {
                int dx = 1 - axis, dz = axis;
                Point3 at = point;
                int below = 0;
                while (below < 21 && World.GetBlock(at.X, at.Y - 1, at.Z) == B.Air) { at = at.Offset(0,-1,0); below++; }
                if (World.GetBlock(at.X, at.Y - 1, at.Z) != B.Obsidian) continue;
                int left = 0;
                while (left < 21 && World.GetBlock(at.X - dx, at.Y, at.Z - dz) == B.Air &&
                    World.GetBlock(at.X - dx, at.Y - 1, at.Z - dz) == B.Obsidian) { at = at.Offset(-dx,0,-dz); left++; }
                if (World.GetBlock(at.X - dx,at.Y,at.Z - dz) != B.Obsidian) continue;
                int width = 0;
                while (width <= 21 && World.GetBlock(at.X + dx * width, at.Y, at.Z + dz * width) == B.Air &&
                    World.GetBlock(at.X + dx * width, at.Y - 1, at.Z + dz * width) == B.Obsidian) width++;
                if (width is < 2 or > 21) continue;
                int height = 0;
                while (height <= 21 && World.GetBlock(at.X - dx, at.Y + height, at.Z - dz) == B.Obsidian &&
                    World.GetBlock(at.X + dx * width, at.Y + height, at.Z + dz * width) == B.Obsidian)
                {
                    bool open = true;
                    for (int i = 0; i < width; i++) if (World.GetBlock(at.X+dx*i,at.Y+height,at.Z+dz*i) != B.Air) { open = false; break; }
                    if (!open) break;
                    height++;
                }
                if (height is < 3 or > 21) continue;
                bool roof = true;
                for (int i = 0; i < width; i++) if (World.GetBlock(at.X+dx*i,at.Y+height,at.Z+dz*i) != B.Obsidian) roof = false;
                if (!roof) continue;
                for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) World.SetBlock(at.X+dx*x,at.Y+y,at.Z+dz*x,portal,(byte)axis);
                PlaySoundAt?.Invoke("block.portal.trigger", Player.Pos);
                return true;
            }
            return false;
        }
    }
}
