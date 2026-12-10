using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    public readonly struct Point3 : IEquatable<Point3>
    {
        public readonly int X, Y, Z;
        public Point3(int x, int y, int z) { X = x; Y = y; Z = z; }
        public bool Equals(Point3 o) => X == o.X && Y == o.Y && Z == o.Z;
        public override bool Equals(object obj) => obj is Point3 p && Equals(p);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
        public Vector3 ToVector3() => new Vector3(X, Y, Z);
        public Point3 Offset(int dx, int dy, int dz) => new Point3(X + dx, Y + dy, Z + dz);
        public override string ToString() => $"{X}, {Y}, {Z}";
    }

    /// <summary>
    /// Infinite world of 16x16x128 columns streamed around the player. Terrain is generated on a worker thread,
    /// features are placed Java-style (population of the 2x2 column block offset by +8), player-modified columns
    /// are saved to disk. All public members except the worker are main-thread only.
    /// </summary>
    public sealed partial class VoxelWorld : IDisposable
    {
        private const int GeneratedLimit = 24;
        public const int Height = ChunkColumn.Height;
        public const int SeaLevel = WorldGen.SeaLevel;

        public WorldGen Gen { get; }
        public string SaveDir { get; }
        public long TickCount { get; private set; }
        public void RestoreClock(long ticks) => TickCount = Math.Max(0, ticks);

        private readonly Dictionary<long, ChunkColumn> _columns = new Dictionary<long, ChunkColumn>();
        private readonly LightEngine _light;
        private readonly HashSet<long> _requested = new HashSet<long>();
        private readonly ConcurrentQueue<ChunkColumn> _generated = new ConcurrentQueue<ChunkColumn>();
        private volatile long[] _wanted = Array.Empty<long>();
        // Keep a claim until a queued column is discarded or the loaded one is unloaded.
        private readonly ConcurrentDictionary<long, byte> _inFlight = new ConcurrentDictionary<long, byte>();
        private readonly Thread _worker;
        private volatile bool _stop;
        private readonly AutoResetEvent _wake = new AutoResetEvent(false);

        private readonly PriorityQueue<Point3, long> _ticks = new PriorityQueue<Point3, long>();
        private readonly HashSet<Point3> _scheduled = new HashSet<Point3>();

        public int ViewRadius = 5;
        public int LoadedCount => _columns.Count;
        public int PendingCount => _requested.Count;
        public IEnumerable<ChunkColumn> Columns => _columns.Values;
        public string LastError;

        /// <summary>Raised when a gravity block starts falling (block already removed).</summary>
        public Action<int, int, int, ushort> OnFallingBlock;
        /// <summary>Raised when a block is destroyed by the world (unsupported plant etc.) and should drop.</summary>
        public Action<int, int, int, ushort> OnBlockDropped;
        public Action<Point3> OnBlockReplaced;
        public Action<ChunkColumn> OnColumnIntegrated;
        public Func<Point3,int> ContainerSignal;

        public VoxelWorld(long seed, string saveDir, string dataRoot = null, bool nether = false, bool end = false)
        {
            Gen = new WorldGen(seed, dataRoot, nether, end);
            _light = new LightEngine(this);
            SaveDir = saveDir;
            if (saveDir != null) Directory.CreateDirectory(saveDir);
            _worker = new Thread(WorkerLoop) { IsBackground = true, Name = "TerrariaVoxel_Dev worldgen", Priority = ThreadPriority.BelowNormal };
            _worker.Start();
        }

        public static long Key(int cx, int cz) => ((long)cx << 32) | (uint)cz;
        private static int KeyX(long k) => (int)(k >> 32);
        private static int KeyZ(long k) => (int)(k & 0xFFFFFFFF);
        public static int FloorDiv16(int v) => v >> 4;

        public ChunkColumn GetColumn(int cx, int cz) => _columns.TryGetValue(Key(cx, cz), out var c) ? c : null;
        public bool HasColumn(int cx, int cz) => _columns.ContainsKey(Key(cx, cz));

        public ushort GetBlock(int x, int y, int z)
        {
            if ((uint)y >= Height) return 0;
            var c = GetColumn(x >> 4, z >> 4);
            return c == null ? (ushort)0 : c.Get(x & 15, y, z & 15);
        }

        /// <summary>Like GetBlock but unknown columns read as solid stone (used for collision so you can't fall out).</summary>
        public ushort GetBlockOrStone(int x, int y, int z)
        {
            if (y < 0) return B.Bedrock;
            if (y >= Height) return 0;
            var c = GetColumn(x >> 4, z >> 4);
            return c == null ? B.Stone : c.Get(x & 15, y, z & 15);
        }

        public byte GetMeta(int x, int y, int z)
        {
            var c = GetColumn(x >> 4, z >> 4);
            return c == null ? (byte)0 : c.GetMeta(x & 15, y, z & 15);
        }

        public static Point3 ShulkerDirection(byte orientation) => orientation switch
        {
            1 => new(0,-1,0), 2 => new(1,0,0), 3 => new(-1,0,0),
            4 => new(0,0,1), 5 => new(0,0,-1), _ => new(0,1,0)
        };

        public bool IsLeftChest(Point3 a, Point3 b)
        {
            int direction = GetMeta(a.X,a.Y,a.Z) & 3;
            return direction switch { 0 => a.X < b.X, 1 => a.Z < b.Z, 2 => a.X > b.X, _ => a.Z > b.Z };
        }

        public Point3? ChestPartner(Point3 p)
        {
            ushort id = GetBlock(p.X,p.Y,p.Z);
            var def = Blocks.Get(id);
            if (!def.StorageBox || def.ShulkerBox || def.Name == "ender_chest") return null;
            int direction = GetMeta(p.X,p.Y,p.Z) & 3;
            int dx = (direction & 1) == 0 ? 1 : 0, dz = 1-dx;
            bool Matches(int offset) => GetBlock(p.X+dx*offset,p.Y,p.Z+dz*offset)==id &&
                (GetMeta(p.X+dx*offset,p.Y,p.Z+dz*offset)&3)==direction;
            bool left=Matches(-1), right=Matches(1);
            if (left == right) return null;
            int step=left ? -1 : 1;
            return Matches(step*2) ? null : p.Offset(dx*step,0,dz*step);
        }

        public int BlockBoxes(int x, int y, int z, Span<BoundingBox> boxes, bool outline = false, ushort? sourceId = null, byte sourceMeta = 0)
        {
            BlockDef block = Blocks.Get(sourceId ?? GetBlock(x,y,z));
            var origin = new Vector3(x,y,z);
            byte meta = sourceId.HasValue ? sourceMeta : GetMeta(x,y,z);
            if (block.Slab || block.Stairs)
            {
                bool upper = (meta & 4) != 0;
                boxes[0] = new BoundingBox(origin + new Vector3(0, upper ? .5f : 0, 0),
                    origin + new Vector3(1, upper ? 1 : .5f, 1));
                if (block.Slab) return 1;
                Vector3 lo = new(0, upper ? 0 : .5f, 0), hi = new(1, upper ? .5f : 1, 1);
                switch (meta & 3)
                {
                    case 0: hi.Z = .5f; break;
                    case 1: lo.X = .5f; break;
                    case 2: lo.Z = .5f; break;
                    case 3: hi.X = .5f; break;
                }
                boxes[1] = new BoundingBox(origin + lo, origin + hi);
                return 2;
            }
            float h = sourceId.HasValue ? (block.Solid ? 1f : 0f) : CollisionHeight(x,y,z);
            if (outline && block.Name == "snow") h = ((meta & 7) + 1) / 8f;
            if (outline && h == 0 && block.Id != B.Air) h = block.Layer == RenderLayer.Cross ? .75f : 1f;
            if (h <= 0) return 0;
            float inset = block.StorageBox && !block.ShulkerBox ? .0625f : 0;
            boxes[0] = new BoundingBox(origin+new Vector3(inset,0,inset),origin + new Vector3(1-inset,h,1-inset));
            return 1;
        }

        public float CollisionHeight(int x, int y, int z)
        {
            var block = GetBlockOrStone(x, y, z);
            var def = Blocks.Get(block);
            if (def.StorageBox) return def.ShulkerBox ? 1f : .875f;
            if (def.Name.EndsWith("_trapdoor",StringComparison.Ordinal)) return (GetMeta(x,y,z)&8)!=0?0f:.1875f;
            if (def.Name=="end_portal_frame") return (GetMeta(x,y,z)&4)!=0?1f:.82f;
            if (def.Slab && (GetMeta(x,y,z) & 4) == 0) return .5f;
            if (def.Name == "snow") return Math.Min((int)GetMeta(x, y, z), 7) / 8f;
            if (def.Name.EndsWith("_door", StringComparison.Ordinal) && (GetMeta(x, y, z) & 8) != 0) return 0f;
            return def.Solid ? 1f : 0f;
        }

        public float FluidSurface(ushort id, int x, int y, int z, byte level)
        {
            if (GetFluid(x, y + 1, z) == id) return 1f;
            return Math.Max(1, 8 - (level & 7)) / 9f;
        }

        public ushort GetFluid(int x, int y, int z)
        {
            ushort block = GetBlock(x, y, z);
            return Blocks.ContainsWater(block) ? B.Water : block == B.Lava ? B.Lava : B.Air;
        }

        public byte GetFluidLevel(int x, int y, int z)
            => Blocks.IsFluid(GetBlock(x, y, z)) ? GetMeta(x, y, z) : (byte)0;

        public bool IsSubmerged(Vector3 position, ushort fluid)
        {
            int x = (int)MathF.Floor(position.X), y = (int)MathF.Floor(position.Y), z = (int)MathF.Floor(position.Z);
            return GetFluid(x, y, z) == fluid && position.Y < y + FluidSurface(fluid, x, y, z, GetFluidLevel(x, y, z));
        }

        public Biome BiomeAt(int x, int z)
        {
            var c = GetColumn(x >> 4, z >> 4);
            return c == null ? Gen.Climate(x, z).Biome : c.BiomeAt(x & 15, z & 15);
        }

        public int HeightAt(int x, int z)
        {
            var c = GetColumn(x >> 4, z >> 4);
            return c == null ? 0 : c.HeightAt(x & 15, z & 15);
        }

        /// <summary>Column is complete: generated and every population step that writes into it has run.</summary>
        public bool IsFinal(int cx, int cz)
        {
            for (int dx = -1; dx <= 0; dx++)
            for (int dz = -1; dz <= 0; dz++)
            {
                var c = GetColumn(cx + dx, cz + dz);
                if (c == null || !c.Decorated) return false;
            }
            return true;
        }

        public bool SetBlock(int x, int y, int z, ushort id, byte meta = 0, bool notify = true)
        {
            if ((uint)y >= Height) return false;
            var c = GetColumn(x >> 4, z >> 4);
            if (c == null) return false;
            int lx = x & 15, lz = z & 15;
            ushort oldId = c.Get(lx, y, lz);
            if (id == B.Air && Blocks.Get(oldId).AquaticPlant)
            {
                id = B.Water;
                meta = 0;
            }
            if(oldId==id && c.GetMeta(lx,y,lz)==meta) return true;
            c.SetRaw(lx, y, lz, id, meta);
            _light.BlockChanged(new Point3(x, y, z), oldId, id);
            if (Blocks.Get(oldId).LightOpacity != Blocks.Get(id).LightOpacity) _light.SkyColumnChanged(x, z);
            c.Modified = true;
            c.RecalcHeight(lx, lz);
            c.MarkSectionDirty(y);
            if ((y & 15) == 0) c.MarkSectionDirty(y - 1);
            if ((y & 15) == 15) c.MarkSectionDirty(y + 1);
            if (lx == 0) MarkDirty(x - 1, y, z);
            if (lx == 15) MarkDirty(x + 1, y, z);
            if (lz == 0) MarkDirty(x, y, z - 1);
            if (lz == 15) MarkDirty(x, y, z + 1);
            // Height changes alter skylight shading of the sections below.
            for (int s = 0; s < (y >> 4); s++) c.SectionVersion[s]++;
            if (notify) NotifyAround(x, y, z);
            if (oldId != id) OnBlockReplaced?.Invoke(new Point3(x, y, z));
            return true;
        }

        private void MarkDirty(int x, int y, int z)
        {
            var c = GetColumn(x >> 4, z >> 4);
            if (c == null) return;
            c.MarkSectionDirty(y);
        }

        // ------------------------------------------------------------- streaming

        public void UpdateStreaming(Vector3 player, int maxIntegrations = 6)
        {
            int pcx = (int)Math.Floor(player.X) >> 4, pcz = (int)Math.Floor(player.Z) >> 4;
            int load = ViewRadius + 2;
            _requested.Clear();

            // Desired set, nearest first.
            var wanted = new List<(long key, int d)>();
            for (int dx = -load; dx <= load; dx++)
            for (int dz = -load; dz <= load; dz++)
            {
                int d = dx * dx + dz * dz;
                if (d > load * load + 2) continue;
                long k = Key(pcx + dx, pcz + dz);
                if (_columns.ContainsKey(k)) continue;
                wanted.Add((k, d));
                _requested.Add(k);
            }
            wanted.Sort((a, b) => a.d.CompareTo(b.d));
            var arr = new long[wanted.Count];
            for (int i = 0; i < arr.Length; i++) arr[i] = wanted[i].key;
            _wanted = arr;
            if (arr.Length > 0) _wake.Set();

            // Integrate finished columns.
            int n = 0, drained = 0;
            while (n < maxIntegrations && drained++ < maxIntegrations + GeneratedLimit && _generated.TryDequeue(out var col))
            {
                long k = Key(col.CX, col.CZ);
                _requested.Remove(k);
                int dxp = col.CX - pcx, dzp = col.CZ - pcz;
                if (_columns.ContainsKey(k) || dxp * dxp + dzp * dzp > (load + 2) * (load + 2))
                {
                    _inFlight.TryRemove(k, out _);
                    continue;
                }
                _columns[k] = col;
                _light.ColumnLoaded(col);
                ResumeBorderFluids(col);
                OnColumnIntegrated?.Invoke(col);
                n++;
                // Population for every 2x2 block this column completes.
                for (int ox = -1; ox <= 0; ox++)
                for (int oz = -1; oz <= 0; oz++)
                    TryDecorate(col.CX + ox, col.CZ + oz);
            }

            // Unload far columns.
            int unload = load + 3;
            List<long> drop = null;
            foreach (var pair in _columns)
            {
                int dx = pair.Value.CX - pcx, dz = pair.Value.CZ - pcz;
                if (dx * dx + dz * dz > unload * unload) (drop ??= new List<long>()).Add(pair.Key);
            }
            if (drop != null)
                foreach (long k in drop)
                {
                    var c = _columns[k];
                    if (c.Modified && !SaveColumn(c)) continue;
                    _columns.Remove(k);
                    _inFlight.TryRemove(k, out _);
                    _light.ColumnUnloaded(c);
                }
            _light.Process(4096);
        }

        private void ResumeBorderFluids(ChunkColumn column)
        {
            int bx = column.CX * 16, bz = column.CZ * 16;
            foreach (Point side in FlowSides)
            {
                var neighbor = GetColumn(column.CX + side.X, column.CZ + side.Y);
                if (neighbor == null || !column.FromDisk && !neighbor.FromDisk && !neighbor.Modified) continue;
                for (int i = 0; i < 16; i++)
                {
                    int x = bx + (side.X == 0 ? i : side.X > 0 ? 15 : 0);
                    int z = bz + (side.Y == 0 ? i : side.Y > 0 ? 15 : 0);
                    for (int y = 1; y < Height; y++)
                    {
                        ushort a = GetFluid(x, y, z), b = GetFluid(x + side.X, y, z + side.Y);
                        if (a != B.Air && (a != b || GetFluidLevel(x, y, z) != 0)) ScheduleFor(x, y, z);
                        if (b != B.Air && (a != b || GetFluidLevel(x + side.X, y, z + side.Y) != 0))
                            ScheduleFor(x + side.X, y, z + side.Y);
                    }
                }
            }
        }

        private void TryDecorate(int cx, int cz)
        {
            var c00 = GetColumn(cx, cz);
            if (c00 == null || c00.Decorated) return;
            var c10 = GetColumn(cx + 1, cz);
            var c01 = GetColumn(cx, cz + 1);
            var c11 = GetColumn(cx + 1, cz + 1);
            if (c10 == null || c01 == null || c11 == null) return;

            var skyColumns = new HashSet<Point>();
            Gen.Decorate(cx, cz,
                (x, y, z) => GetBlock(x, y, z),
                (x, y, z, id) =>
                {
                    if ((uint)y >= Height) return;
                    var col = GetColumn(x >> 4, z >> 4);
                    if (col == null || col.FromDisk) return;
                    ushort oldId = col.Get(x & 15, y, z & 15);
                    col.SetRaw(x & 15, y, z & 15, id);
                    _light.BlockChanged(new Point3(x, y, z), oldId, id);
                    if (Blocks.Get(oldId).LightOpacity != Blocks.Get(id).LightOpacity) skyColumns.Add(new Point(x, z));
                    col.MarkSectionDirty(y);
                },
                BiomeAt, !c00.FromDisk && !c10.FromDisk && !c01.FromDisk && !c11.FromDisk &&
                    !c00.Modified && !c10.Modified && !c01.Modified && !c11.Modified);
            foreach (Point p in skyColumns) _light.SkyColumnChanged(p.X, p.Y);
            c00.Decorated = true;
            foreach (var c in new[] { c00, c10, c01, c11 })
            {
                if (c.FromDisk) continue;
                c.RecalcAll();
                c.MarkAllDirty();
            }
        }

        private void WorkerLoop()
        {
            while (!_stop)
            {
                long[] wanted = _wanted;
                bool did = false;
                foreach (long k in wanted)
                {
                    if (_stop) return;
                    if (_generated.Count >= GeneratedLimit) break;
                    if (!_inFlight.TryAdd(k, 0)) continue;
                    try
                    {
                        ChunkColumn col = LoadColumn(KeyX(k), KeyZ(k));
                        if (col == null)
                            col = Gen.GenerateTerrain(KeyX(k), KeyZ(k), out _);
                        _generated.Enqueue(col);
                        did = true;
                    }
                    catch (Exception e)
                    {
                        LastError = e.ToString();
                        _inFlight.TryRemove(k, out _);
                    }
                    // Keep processing this snapshot. UpdateStreaming creates a fresh array every frame;
                    // comparing references here aborted after one column per frame and starved terrain generation.
                }
                if (!did) _wake.WaitOne(250);
                else if (_generated.Count >= GeneratedLimit) Thread.Sleep(20);
            }
        }

        // ------------------------------------------------------------- persistence

        private string ColumnPath(int cx, int cz) => SaveDir == null ? null : Path.Combine(SaveDir, $"c.{cx}.{cz}.bin");

        private ChunkColumn LoadColumn(int cx, int cz)
        {
            string path = ColumnPath(cx, cz);
            if (path == null || !File.Exists(path)) return null;
            try
            {
                using var fs = File.OpenRead(path);
                var c = ChunkColumn.Read(fs);
                for (int lz = 0; lz < 16; lz++)
                for (int lx = 0; lx < 16; lx++)
                    c.Biomes[(lz << 4) | lx] = Gen.Climate(cx * 16 + lx, cz * 16 + lz).Biome;
                return c;
            }
            catch (Exception e)
            {
                LastError = "load " + path + ": " + e.Message;
                return null;
            }
        }

        private bool SaveColumn(ChunkColumn c)
        {
            string path = ColumnPath(c.CX, c.CZ);
            if (path == null) return true;
            try
            {
                string tmp = path + ".tmp";
                using (var fs = File.Create(tmp)) c.Write(fs);
                File.Move(tmp, path, true);
                c.Modified = false;
                c.FromDisk = true;
                return true;
            }
            catch (Exception e)
            {
                LastError = "save " + path + ": " + e.Message;
                return false;
            }
        }

        public void SaveAll()
        {
            foreach (var c in _columns.Values)
                if (c.Modified) SaveColumn(c);
        }

        public void Dispose()
        {
            _stop = true;
            _wake.Set();
            _worker.Join(2000);
        }

        // ------------------------------------------------------------- scheduled ticks, fluids, gravity

        public void Schedule(int x, int y, int z, int delay)
        {
            var p = new Point3(x, y, z);
            if (_scheduled.Add(p)) _ticks.Enqueue(p, TickCount + Math.Max(1, delay));
        }

        public void NotifyAround(int x, int y, int z)
        {
            ScheduleFor(x, y, z);
            ScheduleFor(x + 1, y, z); ScheduleFor(x - 1, y, z);
            ScheduleFor(x, y + 1, z); ScheduleFor(x, y - 1, z);
            ScheduleFor(x, y, z + 1); ScheduleFor(x, y, z - 1);
        }

        private void ScheduleFor(int x, int y, int z)
        {
            ushort id = GetBlock(x, y, z);
            if (id == B.Water) Schedule(x, y, z, 5);
            else if (id == B.Lava) Schedule(x, y, z, Gen.Nether ? 10 : 30);
            else if (Blocks.Get(id).Name == "frosted_ice") Schedule(x, y, z, 24 + (int)(Hash.Rand(x, y, z, TickCount) * 17));
            else if (Blocks.Get(id).Name=="repeater")
                Schedule(x,y,z,2+((GetMeta(x,y,z)>>2)&3)*2);
            else if (id != 0) Schedule(x, y, z, 2);
        }

        /// <summary>Runs one 20 Hz game tick worth of scheduled block updates.</summary>
        public void Tick(int budget = 400)
        {
            TickCount++;
            int n = 0;
            while (n < budget && _ticks.TryPeek(out var p, out long due) && due <= TickCount)
            {
                _ticks.Dequeue();
                _scheduled.Remove(p);
                if (GetColumn(p.X >> 4, p.Z >> 4) == null) continue;
                UpdateBlock(p.X, p.Y, p.Z);
                n++;
            }
        }

        private void UpdateBlock(int x, int y, int z)
        {
            ushort id = GetBlock(x, y, z);
            if (id == 0) return;
            BlockDef def = Blocks.Get(id);

            if (Gen.Nether && id == B.Water) { SetBlock(x, y, z, B.Air); return; }
            if(UpdateCircuit(new Point3(x,y,z),id,def.Name)) return;
            if (def.IsFluid) { FluidTick(x, y, z, id); return; }
            if (def.Name=="sponge" && Blocks.TryGet("wet_sponge",out ushort wet)&&AbsorbWater(new Point3(x,y,z)))
            { SetBlock(x,y,z,wet); return; }
            if (def.Name=="wet_sponge"&&Gen.Nether&&Blocks.TryGet("sponge",out ushort dry))
            { SetBlock(x,y,z,dry); return; }
            if (def.Name.EndsWith("_coral_block",StringComparison.Ordinal)&&!def.Name.StartsWith("dead_",StringComparison.Ordinal)&&
                Blocks.TryGet("dead_"+def.Name,out ushort dead)&&!AnyWaterBeside(x,y,z))
            { SetBlock(x,y,z,dead); return; }
            if (def.Name == "frosted_ice")
            {
                int age = GetMeta(x, y, z) & 3;
                if (!Gen.Nether && y < HeightAt(x, z) - 1 && WorldLight.Block(this, x, y, z) < 10) return;
                if (age == 3) SetBlock(x, y, z, Gen.Nether ? B.Air : B.Water);
                else SetBlock(x, y, z, id, (byte)(age + 1));
                return;
            }
            if (def.Name == "nether_portal")
            {
                int axis = GetMeta(x, y, z) & 1;
                bool Valid(int bx, int by, int bz)
                {
                    ushort neighbor = GetBlock(bx, by, bz);
                    return neighbor == id || neighbor == B.Obsidian;
                }
                int dx = 1 - axis, dz = axis;
                if (!Valid(x - dx, y, z - dz) || !Valid(x + dx, y, z + dz) ||
                    !Valid(x, y - 1, z) || !Valid(x, y + 1, z)) SetBlock(x, y, z, B.Air);
                return;
            }

            if (def.Gravity)
            {
                ushort below = GetBlock(x, y - 1, z);
                if (y > 0 && (below == 0 || Blocks.IsFluid(below) || Blocks.Get(below).Layer == RenderLayer.Cross))
                {
                    SetBlock(x, y, z, 0);
                    OnFallingBlock?.Invoke(x, y, z, id);
                }
                return;
            }

            if (def.NeedsSupport && !HasSupport(x, y, z, id))
            {
                SetBlock(x, y, z, 0);
                if (def.Name is not ("seagrass" or "tall_seagrass")) OnBlockDropped?.Invoke(x, y, z, id);
            }
        }

        private bool HasSupport(int x, int y, int z, ushort id)
        {
            ushort below = GetBlock(x, y - 1, z);
            if (Blocks.Get(id).Name == "snow" && Blocks.Get(below).Name == "snow") return GetMeta(x, y - 1, z) == 7;
            if (Blocks.Get(id).AquaticPlant)
            {
                string name = Blocks.Get(id).Name;
                if (name == "tall_seagrass")
                    return GetMeta(x, y, z) == 1
                        ? below == id && GetMeta(x, y - 1, z) == 0
                        : Blocks.IsSolid(below) && GetBlock(x, y + 1, z) == id && GetMeta(x, y + 1, z) == 1;
                return SupportsWaterPlant(name, below);
            }
            switch (id)
            {
                case B.Cactus:
                    if (below != B.Sand && below != B.Cactus) return false;
                    return !Blocks.IsSolid(GetBlock(x + 1, y, z)) && !Blocks.IsSolid(GetBlock(x - 1, y, z))
                           && !Blocks.IsSolid(GetBlock(x, y, z + 1)) && !Blocks.IsSolid(GetBlock(x, y, z - 1));
                case B.SugarCane:
                    return below == B.SugarCane || below == B.Grass || below == B.Dirt || below == B.Sand;
                case B.DeadBush:
                    return below == B.Sand || below == B.Dirt || below == B.Grass;
                default:
                    return Blocks.IsSolid(below) && below != B.Glass;
            }
        }

        private bool AnyWaterBeside(int x,int y,int z)
            => GetFluid(x+1,y,z)==B.Water || GetFluid(x-1,y,z)==B.Water ||
               GetFluid(x,y+1,z)==B.Water || GetFluid(x,y-1,z)==B.Water ||
               GetFluid(x,y,z+1)==B.Water || GetFluid(x,y,z-1)==B.Water;

        private bool AbsorbWater(Point3 origin)
        {
            var visited=new HashSet<Point3>{origin};
            var open=new Queue<(Point3 Point,int Distance)>();
            open.Enqueue((origin,0));
            int absorbed=0;
            while(open.Count>0&&absorbed<64)
            {
                var (cell,depth)=open.Dequeue();
                if(depth>=6) continue;
                for(int side=0;side<6&&absorbed<64;side++)
                {
                    Point3 at=side switch
                    {
                        0=>cell.Offset(1,0,0),1=>cell.Offset(-1,0,0),2=>cell.Offset(0,1,0),
                        3=>cell.Offset(0,-1,0),4=>cell.Offset(0,0,1),_=>cell.Offset(0,0,-1)
                    };
                    ushort tile=GetBlock(at.X,at.Y,at.Z);
                    if(!visited.Add(at)||!Blocks.ContainsWater(tile)||!SetBlock(at.X,at.Y,at.Z,B.Air)) continue;
                    if(tile!=B.Water) OnBlockDropped?.Invoke(at.X,at.Y,at.Z,tile);
                    open.Enqueue((at,depth+1));
                    absorbed++;
                }
            }
            return absorbed>0;
        }

        internal static bool SupportsWaterPlant(string name, ushort below)
            => Blocks.IsSolid(below) && below != B.Glass && Blocks.Get(below).Name != "magma_block" ||
               (name is "kelp" or "kelp_plant") && Blocks.Get(below).Name == "kelp_plant";

        private bool CanFlowInto(int x, int y, int z, out ushort existing)
        {
            existing = GetBlock(x, y, z);
            if ((uint)y >= Height) return false;
            if (GetColumn(x >> 4, z >> 4) == null) return false;
            if (existing == 0) return true;
            BlockDef d = Blocks.Get(existing);
            return d.Layer == RenderLayer.Cross && !d.AquaticPlant;
        }

        private static readonly Point[] FlowSides = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        private void FluidTick(int x, int y, int z, ushort fluid)
        {
            bool water = fluid == B.Water;
            int drop = water || Gen.Nether ? 1 : 2;
            byte current = GetMeta(x, y, z);
            ushort below = GetFluid(x, y - 1, z);
            ushort above = GetFluid(x, y + 1, z);
            int sources = 0, strongest = 8;
            foreach (Point side in FlowSides)
            {
                int nx = x + side.X, nz = z + side.Y;
                ushort neighbor = GetFluid(nx, y, nz);
                if (!water && neighbor == B.Water)
                {
                    SetBlock(x, y, z, current == 0 ? B.Obsidian : B.Cobblestone);
                    return;
                }
                if (neighbor != fluid) continue;
                int level = GetFluidLevel(nx, y, nz);
                if (level == 0) sources++;
                if (level == 8)
                {
                    if (GetFluid(nx, y + 1, nz) != fluid || IsFluidDrop(nx, y, nz, fluid)) continue;
                    level = 0;
                }
                strongest = Math.Min(strongest, level);
            }

            if (!water && above == B.Water)
            {
                SetBlock(x, y, z, current == 0 ? B.Obsidian : B.Cobblestone);
                return;
            }

            if (current != 0)
            {
                bool supported = Blocks.IsSolid(GetBlock(x, y - 1, z)) || below == fluid && GetFluidLevel(x, y - 1, z) == 0;
                int next = water && sources >= 2 && supported ? 0 : above == fluid ? 8 : strongest + drop;
                if (next >= 8 && above != fluid)
                {
                    SetBlock(x, y, z, B.Air);
                    return;
                }
                if (next != current)
                {
                    current = (byte)next;
                    SetBlock(x, y, z, fluid, current);
                }
            }

            if (!water && below == B.Water)
            {
                SetBlock(x, y - 1, z, B.Stone);
                return;
            }
            if (CanFlowInto(x, y - 1, z, out ushort displaced))
            {
                Pour(x, y - 1, z, fluid, 8, displaced);
                if (sources < 3) return;
            }
            else if (below == fluid && GetFluidLevel(x, y - 1, z) != 0)
            {
                if (GetFluidLevel(x, y - 1, z) != 8) Pour(x, y - 1, z, fluid, 8, B.Air);
                if (current != 0 || sources < 3) return;
            }

            int outflow = (current == 8 ? 0 : current) + drop;
            if (outflow > 7) return;
            int search = water || Gen.Nether ? 4 : 2;
            Span<int> paths = stackalloc int[4];
            int shortest = int.MaxValue;
            for (int i = 0; i < FlowSides.Length; i++)
            {
                Point side = FlowSides[i];
                int nx = x + side.X, nz = z + side.Y;
                if (!CanSpreadTo(nx, y, nz, fluid, outflow, out _))
                {
                    paths[i] = -1;
                    continue;
                }
                int path = FindFluidDrop(nx, y, nz, fluid, i ^ 1, search - 1);
                paths[i] = path;
                shortest = Math.Min(path, shortest);
            }
            for (int i = 0; i < FlowSides.Length; i++)
            {
                if (paths[i] != shortest) continue;
                Point side = FlowSides[i];
                int nx = x + side.X, nz = z + side.Y;
                if (CanSpreadTo(nx, y, nz, fluid, outflow, out ushort other))
                    Pour(nx, y, nz, fluid, (byte)outflow, other == fluid ? B.Air : other);
            }
        }

        private bool CanSpreadTo(int x, int y, int z, ushort fluid, int level, out ushort existing)
        {
            if (CanFlowInto(x, y, z, out existing)) return true;
            if (existing != fluid) return false;
            int current = GetFluidLevel(x, y, z);
            return current > level && current < 8;
        }

        private bool IsFluidDrop(int x, int y, int z, ushort fluid)
            => CanFlowInto(x, y - 1, z, out _) ||
                GetFluid(x, y - 1, z) == fluid && GetFluidLevel(x, y - 1, z) != 0;

        private int FindFluidDrop(int x, int y, int z, ushort fluid, int back, int remaining)
        {
            if (IsFluidDrop(x, y, z, fluid)) return 0;
            if (remaining == 0) return 100;
            int best = 100;
            for (int i = 0; i < FlowSides.Length; i++)
            {
                if (i == back) continue;
                Point side = FlowSides[i];
                int nx = x + side.X, nz = z + side.Y;
                bool channel = GetFluid(nx, y, nz) == fluid && GetFluidLevel(nx, y, nz) != 0;
                if (!channel && !CanFlowInto(nx, y, nz, out _)) continue;
                best = Math.Min(best, 1 + FindFluidDrop(nx, y, nz, fluid, i ^ 1, remaining - 1));
            }
            return best;
        }

        private void Pour(int x, int y, int z, ushort fluid, byte level, ushort displaced)
        {
            if (displaced != B.Air) OnBlockDropped?.Invoke(x, y, z, displaced);
            SetBlock(x, y, z, fluid, level);
        }

        public Vector3 FlowDirection(ushort fluid, int x, int y, int z)
        {
            if (fluid == B.Air || GetFluid(x, y, z) != fluid) return Vector3.Zero;
            int level = GetFluidLevel(x, y, z) & 7;
            Vector3 current = Vector3.Zero;
            foreach (Point side in FlowSides)
            {
                int nx = x + side.X, nz = z + side.Y;
                int difference;
                if (GetFluid(nx, y, nz) == fluid) difference = (GetFluidLevel(nx, y, nz) & 7) - level;
                else if (!Blocks.IsSolid(GetBlockOrStone(nx, y, nz)) && GetFluid(nx, y - 1, nz) == fluid)
                    difference = 8 + (GetFluidLevel(nx, y - 1, nz) & 7) - level;
                else continue;
                current += new Vector3(side.X * difference, 0, side.Y * difference);
            }
            if (GetFluidLevel(x, y, z) == 8) current.Y -= 6f;
            return current.LengthSquared() > 0.001f ? Vector3.Normalize(current) : Vector3.Zero;
        }

        public Vector3 FluidCurrent(ushort fluid, Vector3 position)
        {
            int x = (int)MathF.Floor(position.X), y = (int)MathF.Floor(position.Y), z = (int)MathF.Floor(position.Z);
            return FlowDirection(fluid, x, y, z);
        }

        // ------------------------------------------------------------- queries

        public bool IsSolidForCollision(int x, int y, int z)
        {
            return CollisionHeight(x, y, z) > 0f;
        }

        public bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out Point3 hit, out Point3 place)
            => Raycast(origin, dir, maxDistance, out hit, out place, out _);

        public bool Raycast(Vector3 origin, Vector3 dir, float maxDistance, out Point3 hit, out Point3 place,
            out float hitDistance, bool includeFluids = false)
        {
            hit = default;
            place = default;
            hitDistance = float.PositiveInfinity;
            if (dir.LengthSquared() < 1e-8f) return false;
            dir.Normalize();

            int x = (int)MathF.Floor(origin.X), y = (int)MathF.Floor(origin.Y), z = (int)MathF.Floor(origin.Z);
            int stepX = dir.X > 0 ? 1 : -1, stepY = dir.Y > 0 ? 1 : -1, stepZ = dir.Z > 0 ? 1 : -1;
            float tDeltaX = dir.X != 0 ? MathF.Abs(1f / dir.X) : float.MaxValue;
            float tDeltaY = dir.Y != 0 ? MathF.Abs(1f / dir.Y) : float.MaxValue;
            float tDeltaZ = dir.Z != 0 ? MathF.Abs(1f / dir.Z) : float.MaxValue;
            float tMaxX = dir.X != 0 ? (stepX > 0 ? x + 1 - origin.X : origin.X - x) * tDeltaX : float.MaxValue;
            float tMaxY = dir.Y != 0 ? (stepY > 0 ? y + 1 - origin.Y : origin.Y - y) * tDeltaY : float.MaxValue;
            float tMaxZ = dir.Z != 0 ? (stepZ > 0 ? z + 1 - origin.Z : origin.Z - z) * tDeltaZ : float.MaxValue;

            Span<BoundingBox> shapes = stackalloc BoundingBox[2];
            var ray = new Ray(origin,dir);
            int px = x, py = y, pz = z;
            float t = 0f;
            while (t <= maxDistance)
            {
                ushort id = GetBlock(x, y, z);
                if (Blocks.IsTargetable(id) || includeFluids && Blocks.IsFluid(id) && GetMeta(x,y,z) == 0)
                {
                    int count = BlockBoxes(x,y,z,shapes,true);
                    for (int i=0;i<count;i++)
                    {
                        float? distance=ray.Intersects(shapes[i]);
                        if (!distance.HasValue || distance.Value>maxDistance || distance.Value>=hitDistance) continue;
                        hitDistance=distance.Value;
                        Vector3 point=origin+dir*hitDistance;
                        hit=new Point3(x,y,z);
                        place=new Point3(px,py,pz);
                        var box=shapes[i];
                        const float eps=.0005f;
                        if (dir.Y<0 && Math.Abs(point.Y-box.Max.Y)<eps) place=hit.Offset(0,1,0);
                        else if (dir.Y>0 && Math.Abs(point.Y-box.Min.Y)<eps) place=hit.Offset(0,-1,0);
                        else if (dir.X<0 && Math.Abs(point.X-box.Max.X)<eps) place=hit.Offset(1,0,0);
                        else if (dir.X>0 && Math.Abs(point.X-box.Min.X)<eps) place=hit.Offset(-1,0,0);
                        else if (dir.Z<0 && Math.Abs(point.Z-box.Max.Z)<eps) place=hit.Offset(0,0,1);
                        else if (dir.Z>0 && Math.Abs(point.Z-box.Min.Z)<eps) place=hit.Offset(0,0,-1);
                    }
                    if (float.IsFinite(hitDistance)) return true;
                }
                px = x; py = y; pz = z;
                if (tMaxX < tMaxY && tMaxX < tMaxZ) { x += stepX; t = tMaxX; tMaxX += tDeltaX; }
                else if (tMaxY < tMaxZ) { y += stepY; t = tMaxY; tMaxY += tDeltaY; }
                else { z += stepZ; t = tMaxZ; tMaxZ += tDeltaZ; }
            }
            return false;
        }

        /// <summary>Finds a dry surface position near the origin (Java spawn search, simplified).</summary>
        public Vector3? FindSpawnColumn(int startX, int startZ)
        {
            // Search far enough to escape a large ocean spawn region. The old 64-block radius
            // could fail on seeds whose origin is ocean, leaving the player at an invalid fallback.
            for (int r = 0; r < 512; r += 8)
            for (int dx = -r; dx <= r; dx += 8)
            for (int dz = -r; dz <= r; dz += 8)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                var c = Gen.Climate(startX + dx, startZ + dz);
                if (c.Height > SeaLevel + 2 && !BiomeInfo.IsOcean(c.Biome) && c.Biome != Biome.River && c.Height < 100)
                    return new Vector3(startX + dx + 0.5f, c.Height + 1, startZ + dz + 0.5f);
            }
            return null;
        }
    }
}
