using System;
using System.Collections.Generic;

namespace TerrariaVoxel_Dev.Engine.World
{
    /// <summary>Maintains separate direct sky, propagated sky, and emissive light on the world thread.</summary>
    internal sealed class LightEngine
    {
        private static readonly Point3[] Neighbors =
        {
            new Point3(-1, 0, 0), new Point3(1, 0, 0),
            new Point3(0, -1, 0), new Point3(0, 1, 0),
            new Point3(0, 0, -1), new Point3(0, 0, 1)
        };

        private readonly VoxelWorld _world;
        private readonly Queue<Point3> _queue = new Queue<Point3>();
        private readonly HashSet<Point3> _pending = new HashSet<Point3>();
        private readonly Queue<Point3> _skyQueue = new Queue<Point3>();
        private readonly HashSet<Point3> _skyPending = new HashSet<Point3>();

        public LightEngine(VoxelWorld world) => _world = world;

        private int Level(Point3 p) => _world.GetColumn(p.X >> 4, p.Z >> 4)?.GetBlockLight(p.X & 15, p.Y, p.Z & 15) ?? 0;
        private int Sky(Point3 p) => _world.GetColumn(p.X >> 4, p.Z >> 4)?.GetSkyLight(p.X & 15, p.Y, p.Z & 15) ?? 0;

        private void Queue(Point3 p)
        {
            if ((uint)p.Y < VoxelWorld.Height && _world.HasColumn(p.X >> 4, p.Z >> 4) && _pending.Add(p))
                _queue.Enqueue(p);
        }

        private void QueueSky(Point3 p)
        {
            if ((uint)p.Y < VoxelWorld.Height && _world.HasColumn(p.X >> 4, p.Z >> 4) && _skyPending.Add(p))
                _skyQueue.Enqueue(p);
        }

        public void SkyColumnChanged(int x, int z)
            => _world.GetColumn(x >> 4, z >> 4)?.RefreshSkyRay(x & 15, z & 15, QueueSky);

        public void BlockChanged(Point3 p, ushort oldId, ushort newId)
        {
            if (oldId == newId) return;
            if (Blocks.Get(oldId).LightOpacity != Blocks.Get(newId).LightOpacity) QueueSky(p);
            if (Blocks.Get(newId).LightEmission != 0 || Level(p) > 0)
            {
                Queue(p);
                return;
            }
            foreach (Point3 offset in Neighbors)
            {
                if (Level(p.Offset(offset.X, offset.Y, offset.Z)) <= 1) continue;
                Queue(p);
                return;
            }
        }

        public void ColumnLoaded(ChunkColumn col)
        {
            col.InitializeSky();
            for (int x = 0; x < ChunkColumn.Size; x++)
            for (int z = 0; z < ChunkColumn.Size; z++)
            {
                if (x < 15) CheckSkyEdge(col, x, z, col, x + 1, z);
                if (z < 15) CheckSkyEdge(col, x, z, col, x, z + 1);
            }
            foreach (Point3 p in col.Emitters()) Queue(p);
            RecheckEdges(col, loading: true);
        }

        public void ColumnUnloaded(ChunkColumn col)
        {
            RecheckEdges(col, loading: false);
        }

        private void CheckSkyEdge(ChunkColumn a, int ax, int az, ChunkColumn b, int bx, int bz)
        {
            int height = Math.Max(a.HeightAt(ax, az), b.HeightAt(bx, bz));
            for (int y = 0; y < height; y++)
            {
                int first = a.GetSkyLight(ax, y, az), second = b.GetSkyLight(bx, y, bz);
                if (first > second + 1 && Blocks.Get(b.Get(bx, y, bz)).LightOpacity < 15)
                    QueueSky(new Point3(b.CX * 16 + bx, y, b.CZ * 16 + bz));
                else if (second > first + 1 && Blocks.Get(a.Get(ax, y, az)).LightOpacity < 15)
                    QueueSky(new Point3(a.CX * 16 + ax, y, a.CZ * 16 + az));
            }
        }

        private void RecheckEdges(ChunkColumn col, bool loading)
        {
            for (int i = 0; i < Neighbors.Length; i++)
            {
                Point3 d = Neighbors[i];
                if (d.Y != 0) continue;
                var other = _world.GetColumn(col.CX + d.X, col.CZ + d.Z);
                if (other == null) continue;
                for (int n = 0; n < ChunkColumn.Size; n++)
                {
                    int x = d.X < 0 ? 15 : d.X > 0 ? 0 : n;
                    int z = d.Z < 0 ? 15 : d.Z > 0 ? 0 : n;
                    if (loading)
                        CheckSkyEdge(col, d.X == 0 ? n : 15 - x, d.Z == 0 ? n : 15 - z, other, x, z);
                    else
                        for (int y = 0; y < other.HeightAt(x, z); y++)
                            if (other.GetSkyLight(x, y, z) > 0) QueueSky(new Point3(other.CX * 16 + x, y, other.CZ * 16 + z));
                    if (!other.HasBlockLight) continue;
                    for (int y = 0; y < ChunkColumn.Height; y++)
                    {
                        if (other.GetBlockLight(x, y, z) == 0) continue;
                        var p = new Point3(other.CX * 16 + x, y, other.CZ * 16 + z);
                        Queue(loading ? p.Offset(-d.X, 0, -d.Z) : p);
                    }
                }
            }
        }

        public void Process(int budget)
        {
            Propagate(_queue, _pending, daylight: false, budget);
            Propagate(_skyQueue, _skyPending, daylight: true, budget);
        }

        private void Propagate(Queue<Point3> queue, HashSet<Point3> pending, bool daylight, int budget)
        {
            while (budget-- > 0 && queue.TryDequeue(out Point3 p))
            {
                pending.Remove(p);
                var col = _world.GetColumn(p.X >> 4, p.Z >> 4);
                if (col == null) continue;

                ushort id = col.Get(p.X & 15, p.Y, p.Z & 15);
                BlockDef block = Blocks.Get(id);
                int value = daylight ? col.DirectSky(p.X & 15, p.Y, p.Z & 15) : block.LightEmission;
                if (block.LightOpacity < 15 && value < 15)
                {
                    int loss = Math.Max(1, (int)block.LightOpacity);
                    foreach (Point3 d in Neighbors)
                    {
                        Point3 other = p.Offset(d.X, d.Y, d.Z);
                        value = Math.Max(value, (daylight ? Sky(other) : Level(other)) - loss);
                    }
                }
                bool changed = daylight ? col.SetSkyLight(p.X & 15, p.Y, p.Z & 15, value) :
                    col.SetBlockLight(p.X & 15, p.Y, p.Z & 15, value);
                if (!changed) continue;

                col.SectionVersion[p.Y >> 4]++;
                foreach (Point3 d in Neighbors)
                {
                    Point3 neighbor = p.Offset(d.X, d.Y, d.Z);
                    if (daylight) QueueSky(neighbor);
                    else Queue(neighbor);
                    if ((uint)neighbor.Y >= VoxelWorld.Height) continue;
                    if ((neighbor.X >> 4) == col.CX && (neighbor.Z >> 4) == col.CZ &&
                        (neighbor.Y >> 4) == (p.Y >> 4)) continue;
                    var other = _world.GetColumn(neighbor.X >> 4, neighbor.Z >> 4);
                    if (other != null) other.SectionVersion[neighbor.Y >> 4]++;
                }
            }
        }
    }
}
