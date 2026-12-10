using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace TerrariaVoxel_Dev.Engine.World
{
    /// <summary>A 16x16 column of the world, 128 blocks tall, stored as 8 sections of 16^3.</summary>
    public sealed class ChunkColumn
    {
        public const int Size = 16;
        public const int Height = 128;
        public const int Sections = Height / Size;

        public readonly int CX, CZ;
        private readonly ushort[] _blocks = new ushort[Size * Size * Height];
        private readonly byte[] _meta = new byte[Size * Size * Height];   // fluid level etc.
        private readonly int[] _height = new int[Size * Size];             // first y above the top sky-blocking block
        public readonly int[] SectionVersion = new int[Sections];
        public readonly bool[] SectionEmpty = new bool[Sections];

        /// <summary>True when the player changed it since it was generated or loaded; such columns are saved.</summary>
        public bool Modified;
        public bool Decorated;
        internal List<(Point3 Cell, LandmarkKind Kind)> LandmarkChests;
        internal List<(Point3 Cell, MobKind Kind, bool Captain)> LandmarkMobs;
        /// <summary>Loaded from a save file: neighbour decoration must not write into it again.</summary>
        public bool FromDisk;
        public Biome[] Biomes = new Biome[256];
        private HashSet<int> _emitters;
        private HashSet<int> _devices;
        internal IEnumerable<Point3> Devices()
        {
            if(_devices==null) yield break;
            foreach(int i in _devices)
                yield return new Point3(CX*16+(i&15),i>>8,CZ*16+((i>>4)&15));
        }
        private byte[] _blockLight;
        private byte[] _skyLight, _directSky;
        private int _litCells;
        internal bool HasBlockLight => _litCells != 0;
        public Biome BiomeAt(int x, int z) => Biomes[(z << 4) | x];

        public ChunkColumn(int cx, int cz)
        {
            CX = cx;
            CZ = cz;
            for (int i = 0; i < Sections; i++) SectionVersion[i] = 1;
        }

        private static int Index(int x, int y, int z) => (y << 8) | (z << 4) | x;

        public ushort Get(int x, int y, int z)
        {
            if ((uint)y >= Height) return 0;
            return _blocks[Index(x, y, z)];
        }

        public byte GetMeta(int x, int y, int z) => (uint)y >= Height ? (byte)0 : _meta[Index(x, y, z)];

        /// <summary>Raw set used during generation (no dirty tracking).</summary>
        public void SetRaw(int x, int y, int z, ushort id, byte meta = 0)
        {
            if ((uint)y >= Height) return;
            int i = Index(x, y, z);
            ushort old = _blocks[i];
            if (old != id)
            {
                if (Blocks.Get(old).LightEmission != 0) _emitters?.Remove(i);
                if (Blocks.Get(id).LightEmission != 0) (_emitters ??= new HashSet<int>()).Add(i);
                if (Blocks.Get(old).RuntimeDevice) _devices?.Remove(i);
                if (Blocks.Get(id).RuntimeDevice) (_devices ??= new HashSet<int>()).Add(i);
            }
            _blocks[i] = id;
            _meta[i] = meta;
        }

        internal IEnumerable<Point3> Emitters()
        {
            if (_emitters == null) yield break;
            foreach (int index in _emitters)
                yield return new Point3(CX * Size + (index & 15), index >> 8, CZ * Size + ((index >> 4) & 15));
        }

        internal int GetBlockLight(int x, int y, int z)
            => _blockLight == null || (uint)y >= Height ? 0 : _blockLight[Index(x, y, z)];

        internal bool SetBlockLight(int x, int y, int z, int value)
        {
            int old = GetBlockLight(x, y, z);
            if (old == value) return false;
            (_blockLight ??= new byte[_blocks.Length])[Index(x, y, z)] = (byte)value;
            if (old == 0) _litCells++;
            else if (value == 0) _litCells--;
            return true;
        }

        internal int GetSkyLight(int x, int y, int z)
        {
            if (y < 0) return 0;
            if (y >= Height) return 15;
            return _skyLight == null ? (y >= HeightAt(x, z) ? 15 : 0) : _skyLight[Index(x, y, z)];
        }

        internal int DirectSky(int x, int y, int z) => _directSky[Index(x, y, z)];

        internal void InitializeSky()
        {
            _skyLight = new byte[_blocks.Length];
            _directSky = new byte[_blocks.Length];
            for (int x = 0; x < Size; x++)
            for (int z = 0; z < Size; z++)
                RefreshSkyRay(x, z, null);
        }

        internal void RefreshSkyRay(int lx, int lz, Action<Point3> changed)
        {
            if (_directSky == null) return;
            int brightness = 15;
            for (int y = Height - 1; y >= 0; y--)
            {
                int i = Index(lx, y, lz);
                brightness = Math.Max(0, brightness - Blocks.Get(_blocks[i]).LightOpacity);
                if (_directSky[i] == brightness) continue;
                _directSky[i] = (byte)brightness;
                if (changed == null) _skyLight[i] = (byte)brightness;
                else changed(new Point3(CX * Size + lx, y, CZ * Size + lz));
            }
        }

        internal bool SetSkyLight(int x, int y, int z, int value)
        {
            int i = Index(x, y, z);
            if (_skyLight[i] == value) return false;
            _skyLight[i] = (byte)value;
            return true;
        }

        public void SetMeta(int x, int y, int z, byte meta)
        {
            if ((uint)y >= Height) return;
            _meta[Index(x, y, z)] = meta;
        }

        public int HeightAt(int x, int z) => _height[(z << 4) | x];

        public void RecalcHeight(int x, int z)
        {
            int y = Height - 1;
            while (y >= 0 && !Blocks.BlocksSkyLight(_blocks[Index(x, y, z)])) y--;
            _height[(z << 4) | x] = y + 1;
        }

        public void RecalcAll()
        {
            for (int z = 0; z < Size; z++)
            for (int x = 0; x < Size; x++)
                RecalcHeight(x, z);
            for (int s = 0; s < Sections; s++)
            {
                bool empty = true;
                int start = s * Size * Size * Size, end = start + Size * Size * Size;
                for (int i = start; i < end; i++)
                    if (_blocks[i] != 0) { empty = false; break; }
                SectionEmpty[s] = empty;
            }
        }

        public void MarkSectionDirty(int y)
        {
            int s = y >> 4;
            if ((uint)s < Sections)
            {
                SectionVersion[s]++;
                SectionEmpty[s] = false;
            }
        }

        public void MarkAllDirty()
        {
            for (int i = 0; i < Sections; i++) SectionVersion[i]++;
        }

        // ------------------------------------------------------------- persistence

        private const int FormatVersion = 1;

        public void Write(Stream stream)
        {
            using var gz = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
            using var w = new BinaryWriter(gz);
            w.Write(FormatVersion);
            w.Write(CX);
            w.Write(CZ);
            // Simple run-length encoding of (block, meta) pairs.
            int i = 0;
            while (i < _blocks.Length)
            {
                ushort b = _blocks[i];
                byte m = _meta[i];
                int run = 1;
                while (i + run < _blocks.Length && run < 65535 && _blocks[i + run] == b && _meta[i + run] == m) run++;
                w.Write((ushort)run);
                w.Write(b);
                w.Write(m);
                i += run;
            }
        }

        public static ChunkColumn Read(Stream stream)
        {
            using var gz = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
            using var r = new BinaryReader(gz);
            int version = r.ReadInt32();
            if (version != FormatVersion) throw new InvalidDataException("Unknown chunk format " + version);
            var c = new ChunkColumn(r.ReadInt32(), r.ReadInt32());
            int i = 0;
            while (i < c._blocks.Length)
            {
                int run = r.ReadUInt16();
                ushort b = r.ReadUInt16();
                byte m = r.ReadByte();
                if (run == 0 || run > c._blocks.Length - i) throw new InvalidDataException("Invalid chunk block run");
                if (Blocks.Get(b).Id != b) b = B.Stone;
                bool emits = Blocks.Get(b).LightEmission != 0;
                for (int k = 0; k < run && i < c._blocks.Length; k++, i++)
                {
                    c._blocks[i] = b;
                    c._meta[i] = m;
                    if (emits) (c._emitters ??= new HashSet<int>()).Add(i);
                }
            }
            // Decoration still runs (deterministically) so features spill into regenerated neighbours,
            // but writes into FromDisk columns are skipped by the world.
            c.Decorated = false;
            c.FromDisk = true;
            c.RecalcAll();
            return c;
        }
    }
}
