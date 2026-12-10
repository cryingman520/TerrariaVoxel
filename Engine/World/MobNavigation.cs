using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    // Walking nodes on the mod's full-block collision grid. Limit each search and retain partial routes.
    internal sealed class MobNavigation
    {
        private static readonly Point[] Directions = { new Point(1, 0), new Point(-1, 0), new Point(0, 1), new Point(0, -1) };
        private readonly PriorityQueue<Point3, float> _open = new PriorityQueue<Point3, float>();
        private readonly Dictionary<Point3, (float cost, Point3 previous)> _nodes = new();
        private readonly HashSet<Point3> _visited = new();

        internal static Point3 Cell(Vector3 p) => new((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y + 0.05f), (int)MathF.Floor(p.Z));
        internal static Vector3 Feet(Point3 p) => new(p.X + 0.5f, p.Y, p.Z + 0.5f);

        internal List<Point3> Find(VoxelWorld world, Mob mob, Vector3 target)
        {
            var start = Cell(mob.Pos);
            var goal = Cell(target);
            var closest = start;
            float best = Estimate(start, goal);
            _nodes.Clear(); _visited.Clear(); _open.Clear();
            _nodes[start] = (0f, start);
            _open.Enqueue(start, best);
            while (_visited.Count < 224 && _open.TryDequeue(out var current, out _))
            {
                if (!_visited.Add(current)) continue;
                float remaining = Estimate(current, goal);
                if (remaining < best) { closest = current; best = remaining; }
                if (remaining < 0.5f) break;
                foreach (Point dir in Directions)
                {
                    if (!TryStep(world, mob, current, dir.X, dir.Y, out Point3 next) || _visited.Contains(next)) continue;
                    if (Math.Abs(next.X - start.X) > 32 || Math.Abs(next.Z - start.Z) > 32) continue;
                    float cost = _nodes[current].cost + 1f + Math.Abs(next.Y - current.Y) * 0.45f;
                    if (_nodes.TryGetValue(next, out var old) && old.cost <= cost) continue;
                    _nodes[next] = (cost, current);
                    _open.Enqueue(next, cost + Estimate(next, goal));
                }
            }
            if (closest.Equals(start)) return null;
            var route = new List<Point3>();
            for (var p = closest; !p.Equals(start); p = _nodes[p].previous) route.Add(p);
            route.Reverse();
            return route;
        }

        private static float Estimate(Point3 a, Point3 b)
            => Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z) + Math.Abs(a.Y - b.Y) * 0.65f;

        private static bool TryStep(VoxelWorld world, Mob mob, Point3 from, int dx, int dz, out Point3 next)
        {
            var same = from.Offset(dx, 0, dz);
            if (!Clear(world, mob, same))
            {
                next = same.Offset(0, 1, 0);
                return Clear(world, mob, from.Offset(0, 1, 0)) && Grounded(world, mob, next);
            }
            for (int drop = 0; drop <= 3; drop++)
            {
                var p = same.Offset(0, -drop, 0);
                if (Grounded(world, mob, p)) { next = p; return true; }
                if (!Clear(world, mob, p)) break;
            }
            next = default;
            return false;
        }

        internal static bool Grounded(VoxelWorld world, Mob mob, Point3 p)
        {
            if (p.Y <= 0 || !world.IsSolidForCollision(p.X, p.Y - 1, p.Z)) return false;
            return Clear(world, mob, p);
        }

        private static bool Clear(VoxelWorld world, Mob mob, Point3 p)
        {
            int reach = mob.HalfW > 0.5f ? 1 : 0;
            int height = (int)MathF.Ceiling(mob.Info.Height);
            for (int x = p.X - reach; x <= p.X + reach; x++)
            for (int z = p.Z - reach; z <= p.Z + reach; z++)
            for (int y = p.Y; y < p.Y + height; y++)
            {
                if (world.IsSolidForCollision(x, y, z)) return false;
                var block = world.GetBlock(x, y, z);
                if (block == B.Lava || Blocks.ContainsWater(block) && !mob.InWater) return false;
            }
            return true;
        }
    }
}
