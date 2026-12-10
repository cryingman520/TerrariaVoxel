using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public IReadOnlyDictionary<Point3, FurnaceState> Furnaces => _furnaces;
        public Point3? OpenFurnacePosition { get; private set; }
        public FurnaceState OpenedFurnace => OpenFurnacePosition is Point3 pos ? _furnaces.GetValueOrDefault(pos) : null;

        private bool OpenFurnace(Point3 pos, ushort block)
        {
            if (!FurnaceState.TryKind(Blocks.Get(block).Name, out var kind)) return false;
            if (!_furnaces.ContainsKey(pos)) _furnaces.Add(pos, new FurnaceState(kind));
            _eatingTicks = 0;
            OpenFurnacePosition = pos;
            Screen = Screen.Furnace;
            StartSwing();
            return true;
        }

        public void RestoreFurnace(Point3 pos, FurnaceState state)
        {
            if ((uint)pos.Y < VoxelWorld.Height) _furnaces[pos] = state;
        }

        private void TickFurnaces()
        {
            if (Recipes == null) return;
            foreach (var (pos, furnace) in _furnaces)
            {
                if (!World.IsFinal(pos.X >> 4, pos.Z >> 4)) continue;
                if (FurnaceState.TryKind(Blocks.Get(World.GetBlock(pos.X, pos.Y, pos.Z)).Name, out var kind) && kind == furnace.Kind)
                    furnace.Tick(Recipes);
            }
        }

        private void OnStationReplaced(Point3 pos)
        {
            if (!_furnaces.Remove(pos, out var furnace)) return;
            if (OpenFurnacePosition is Point3 at && at.Equals(pos)) CloseScreen();
            var center = new Vector3(pos.X + 0.5f, pos.Y + 0.5f, pos.Z + 0.5f);
            foreach (var stack in furnace.Slots)
                if (!stack.IsEmpty) Entities.SpawnItem(center, stack);
            ReleaseFurnaceExperience(furnace, center);
        }

        private void TakeFurnaceResult(bool toInventory)
        {
            var furnace = OpenedFurnace;
            if (furnace == null) return;
            ref var output = ref furnace.Slots[2];
            if (output.IsEmpty) return;
            int count = output.Count;
            if (!toInventory)
            {
                if (Inv.Cursor.IsEmpty || Inventory.Same(output, Inv.Cursor))
                    Inventory.MoveTo(ref output, ref Inv.Cursor, count);
            }
            else
            {
                int left = Inv.Add(output);
                output = output.WithCount(left);
            }
            if (output.Count < count && OpenFurnacePosition is Point3 position)
                ReleaseFurnaceExperience(furnace, position.ToVector3() + new Vector3(0.5f, 0.8f, 0.5f));
        }

        private void ReleaseFurnaceExperience(FurnaceState furnace, Vector3 position)
        {
            int whole = (int)MathF.Floor(furnace.StoredExperience);
            int points = whole + (_rng.NextDouble() < furnace.StoredExperience - whole ? 1 : 0);
            furnace.StoredExperience = 0f;
            SpawnExperience(position, points);
        }
    }
}
