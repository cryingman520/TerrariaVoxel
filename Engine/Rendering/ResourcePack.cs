using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>
    /// Loads textures at runtime from a local folder copied from the user's own game installs
    /// (Java 26.2 client jar, Bedrock 1.26.62.1 touch controls). Nothing is bundled into the mod.
    /// Missing files fall back to generated placeholders so the mod still runs.
    /// </summary>
    public sealed class ResourcePack : IDisposable
    {
        public readonly string Root;
        public readonly bool Exists;
        public readonly List<string> Missing = new List<string>();
        private readonly GraphicsDevice _device;
        private readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>();

        public ResourcePack(GraphicsDevice device, string root)
        {
            _device = device;
            Root = root;
            Exists = Directory.Exists(Path.Combine(root, "java"));
        }

        public string JavaTex(string rel) => Path.Combine(Root, "java", "assets", "minecraft", "textures", rel.Replace('/', Path.DirectorySeparatorChar) + ".png");
        internal string JavaAssets => Path.Combine(Root, "java", "assets", "minecraft");
        public string JavaData => Path.Combine(Root, "java", "data", "minecraft");
        public string BedrockTex(string rel) => Path.Combine(Root, "bedrock", rel.Replace('/', Path.DirectorySeparatorChar) + ".png");

        /// <summary>Loads (and caches) a texture by file path; returns null when missing.</summary>
        public Texture2D Load(string path)
        {
            if (_textures.TryGetValue(path, out var t)) return t;
            Texture2D tex = null;
            try
            {
                if (File.Exists(path))
                    using (var fs = File.OpenRead(path))
                        tex = Texture2D.FromStream(_device, fs);
                else
                    Missing.Add(Path.GetFileName(path));
            }
            catch
            {
                Missing.Add(Path.GetFileName(path));
            }
            _textures[path] = tex;
            return tex;
        }

        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
        {
            ["block/grass"] = "block/short_grass",
            ["block/short_grass"] = "block/grass",
        };

        public Texture2D Java(string rel)
        {
            string path = JavaTex(rel);
            if (!File.Exists(path) && Aliases.TryGetValue(rel, out string alt) && File.Exists(JavaTex(alt)))
                path = JavaTex(alt);
            return Load(path);
        }
        /// <summary>Like Java() but a missing file is not reported as missing (used for version fallbacks).</summary>
        public Texture2D JavaIfExists(string rel)
        {
            string path = JavaTex(rel);
            if (_textures.TryGetValue(path, out var texture)) return texture;
            if (File.Exists(path)) return Load(path);
            _textures[path] = null;
            return null;
        }

        public Texture2D Bedrock(string rel)
        {
            string path = BedrockTex(rel);
            if (_textures.TryGetValue(path, out var cached)) return cached;
            Texture2D texture = Load(path);
            if (texture == null) return null;
            // FNA loads raw PNG channels. The HUD uses SpriteBatch's premultiplied alpha blend.
            var pixels = new Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                if (c.A != 255) pixels[i] = Color.FromNonPremultiplied(c.R, c.G, c.B, c.A);
            }
            texture.SetData(pixels);
            return texture;
        }

        /// <summary>Pixels of a texture (first 16x16 frame for animated strips), or a placeholder.</summary>
        public Color[] Pixels16(string rel, out int w, out int h, bool firstFrameOnly = true)
        {
            var tex = Java(rel);
            if (tex == null)
            {
                w = h = 16;
                var p = new Color[256];
                uint hash = (uint)rel.GetHashCode();
                var c = new Color((int)(hash & 0xFF), (int)((hash >> 8) & 0xFF), (int)((hash >> 16) & 0xFF));
                for (int i = 0; i < 256; i++) p[i] = ((i % 16) / 4 + (i / 64)) % 2 == 0 ? c : Color.Magenta;
                return p;
            }
            var data = new Color[tex.Width * tex.Height];
            tex.GetData(data);
            w = tex.Width;
            h = firstFrameOnly ? Math.Min(tex.Height, tex.Width) : tex.Height;
            if (h == tex.Height) return data;
            var frame = new Color[w * h];
            Array.Copy(data, frame, frame.Length);
            return frame;
        }

        public void Dispose()
        {
            foreach (var t in _textures.Values) t?.Dispose();
            _textures.Clear();
        }
    }

    /// <summary>All block textures stitched into one atlas (16px tiles, point-sampled), plus biome colormaps.</summary>
    public sealed class BlockAtlas : IDisposable
    {
        public const int Tile = 16;
        public readonly Texture2D Texture;
        public readonly int Columns;
        private readonly Dictionary<string, int> _tiles = new Dictionary<string, int>();
        private readonly Color[] _grassMap, _foliageMap;
        private readonly Dictionary<string, Point[]> _particleTexels = new();
        private readonly List<(Rectangle Region, Color[][] Frames, int Ticks)> _fluidFrames = new();
        private int _lastFluidTick = -1;

        public static readonly string[] DestroyStages =
            { "destroy_stage_0", "destroy_stage_1", "destroy_stage_2", "destroy_stage_3", "destroy_stage_4",
              "destroy_stage_5", "destroy_stage_6", "destroy_stage_7", "destroy_stage_8", "destroy_stage_9" };

        public BlockAtlas(GraphicsDevice device, ResourcePack pack)
        {
            var names = new List<string>();
            void Need(string n) { if (n != null && !names.Contains(n)) names.Add(n); }
            foreach (BlockDef d in Blocks.All)
            {
                if (d == null || d.Id == B.Air) continue;
                Need(d.TexTop); Need(d.TexSide); Need(d.TexBottom); Need(d.TexFront);
            }
            foreach (string s in DestroyStages) Need(s);
            Need("water_flow"); Need("lava_flow"); Need("pointed_dripstone_down_tip"); Need("end_socket");
            Need("conduit_face");
            for (int i = 0; i < 4; i++) Need("frosted_ice_" + i);

            Columns = 16;
            int rows = (names.Count + Columns - 1) / Columns;
            int size = Columns * Tile;
            int height = NextPow2(rows * Tile);
            var atlas = new Color[size * height];

            _grassMap = LoadMap(pack, "colormap/grass");
            _foliageMap = LoadMap(pack, "colormap/foliage");
            Color plainsGrass = GrassColor(0.8f, 0.4f);

            for (int i = 0; i < names.Count; i++)
            {
                string n = names[i];
                Color[] px; int w,h;
                if (n.StartsWith("storage_", StringComparison.Ordinal))
                {
                    w = h = Tile;
                    px = StorageTexture(pack,n);
                }
                else px = pack.Pixels16("block/" + n,out w,out h);
                if (n is "end_socket" or "conduit_face")
                {
                    w=h=Tile;
                    px=new Color[Tile*Tile];
                    for(int y=0;y<Tile;y++)
                    for(int x=0;x<Tile;x++)
                    {
                        float distance=MathF.Abs(x-7.5f)+MathF.Abs(y-7.5f);
                        px[y*Tile+x]=distance>7f&&n=="end_socket"?Color.Transparent:
                            distance<3.2f?new Color(57,160,146):
                            distance<=6?new Color(99,193,170):new Color(67,94,91);
                    }
                }
                if (n == "rift_field")
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float wave = MathF.Sin((x + 2 * y) * MathHelper.Pi / 8f) * MathF.Cos(y * MathHelper.Pi / 8f);
                        px[y * w + x] = new Color(0.72f + 0.2f * wave, 0.43f + 0.16f * wave, 1f, 0.82f);
                    }
                if (n == "grass_block_side")
                {
                    // Java draws a tinted overlay on top of the side texture; bake it with the plains colour.
                    Color[] overlay = pack.Pixels16("block/grass_block_side_overlay", out int ow, out int oh);
                    if (ow == w && oh == h)
                        for (int k = 0; k < px.Length; k++)
                            if (overlay[k].A > 0)
                                px[k] = Mul(overlay[k], plainsGrass);
                }
                int tx = (i % Columns) * Tile, ty = (i / Columns) * Tile;
                bool cutout = false;
                for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                {
                    int sx = x * w / Tile, sy = y * Math.Min(h, w) / Tile;
                    Color texel = px[sy * w + sx];
                    cutout |= texel.A < 128;
                    atlas[(ty + y) * size + tx + x] = texel;
                }
                _tiles[n] = i;
                if (cutout)
                {
                    var visible = new List<Point>();
                    for (int y = 0; y < Tile; y++)
                    for (int x = 0; x < Tile; x++)
                        if (atlas[(ty + y) * size + tx + x].A >= 128) visible.Add(new Point(x, y));
                    if (visible.Count > 0) _particleTexels[n] = visible.ToArray();
                }
            }

            Texture = new Texture2D(device, size, height, false, SurfaceFormat.Color);
            Texture.SetData(atlas);
            _uvW = 1f / Columns;
            _uvH = (float)Tile / height;
            LoadFluidFrames(pack, "water_still", 2);
            LoadFluidFrames(pack, "water_flow", 1);
            LoadFluidFrames(pack, "lava_still", 2);
            LoadFluidFrames(pack, "lava_flow", 3);
        }

        private readonly float _uvW, _uvH;

        private void LoadFluidFrames(ResourcePack pack, string name, int ticks)
        {
            if (!_tiles.TryGetValue(name, out int tile) || pack.JavaIfExists("block/" + name) == null) return;
            Color[] strip = pack.Pixels16("block/" + name, out int width, out int height, firstFrameOnly: false);
            int count = height / width;
            if (count <= 1) return;
            var frames = new Color[count][];
            for (int frame = 0; frame < frames.Length; frame++)
            {
                var pixels = frames[frame] = new Color[Tile * Tile];
                for (int y = 0; y < Tile; y++)
                for (int x = 0; x < Tile; x++)
                    pixels[y * Tile + x] = strip[(frame * width + y * width / Tile) * width + x * width / Tile];
            }
            var region = new Rectangle(tile % Columns * Tile, tile / Columns * Tile, Tile, Tile);
            _fluidFrames.Add((region, frames, ticks));
        }

        public void AnimateFluids(float seconds)
        {
            int tick = Math.Max(0, (int)(seconds * 20f));
            if (tick == _lastFluidTick) return;
            foreach (var (region, frames, hold) in _fluidFrames)
                if (_lastFluidTick < 0 || tick / hold != _lastFluidTick / hold)
                    Texture.SetData(0, region, frames[tick / hold % frames.Length], 0, Tile * Tile);
            _lastFluidTick = tick;
        }

        internal static string ContainerTexture(string name)
        {
            if (name.EndsWith("shulker_box",StringComparison.Ordinal))
                return "entity/shulker/shulker" + (name=="shulker_box" ? "" : "_"+name[..^12]);
            string material = name switch
            {
                "ender_chest" => "ender", "trapped_chest" => "trapped",
                _ when name.Contains("copper") => name.Contains("oxidized") ? "copper_oxidized" :
                    name.Contains("weathered") ? "copper_weathered" : name.Contains("exposed") ? "copper_exposed" : "copper",
                _ => "normal"
            };
            return "entity/chest/"+material;
        }

        private static Color[] StorageTexture(ResourcePack pack,string name)
        {
            int split=name.LastIndexOf('_');
            string id=name.Substring(8,split-8), face=name[(split+1)..];
            string texture=ContainerTexture(id);
            if (pack.JavaIfExists(texture)==null)
                return pack.Pixels16(id=="ender_chest" ? "block/obsidian" : id.EndsWith("shulker_box", StringComparison.Ordinal)
                    ? "block/purpur_block" : "block/oak_planks", out _, out _);
            var source=pack.Pixels16(texture,out int width,out int height,false);
            var pixels=new Color[Tile*Tile];
            bool shulker=id.EndsWith("shulker_box",StringComparison.Ordinal);
            for (int y=0; y<Tile; y++)
            for (int x=0; x<Tile; x++)
            {
                int u,v;
                if (shulker) { u=16+x; v=face=="lid" ? y : y<12 ? 16+y : 36+y; }
                else if (face=="lid") { u=28+x*14/16; v=y*14/16; }
                else
                {
                    int row=y*14/16;
                    u=(face=="front" ? 42 : 0) + x*14/16;
                    v=row<5 ? 18-row : 46-row;
                    if (face=="front" && x>=7 && x<=8 && y>=3 && y<7) { u=4+x-7; v=7-y; }
                }
                pixels[x+y*Tile]=source[Math.Min(height-1,v*height/64)*width+Math.Min(width-1,u*width/64)];
            }
            return pixels;
        }

        public Vector4 ChipUv(string texture, float u, float v)
        {
            Vector4 uv = Uv(texture);
            if (texture != null && _particleTexels.TryGetValue(texture, out var choices))
            {
                int index = (int)((u * 315f + v * 811f) % choices.Length);
                Point texel = choices[index];
                u = Math.Clamp(texel.X-1,0,12) / 16f;
                v = Math.Clamp(texel.Y-1,0,12) / 16f;
            }
            return new Vector4(uv.X + uv.Z*u, uv.Y + uv.W*v, uv.Z*.25f, uv.W*.25f);
        }

        private static int NextPow2(int v) { int p = 1; while (p < v) p <<= 1; return p; }

        private static Color[] LoadMap(ResourcePack pack, string rel)
        {
            var tex = pack.Java(rel);
            if (tex == null || tex.Width != 256 || tex.Height != 256) return null;
            var c = new Color[256 * 256];
            tex.GetData(c);
            return c;
        }

        private static Color Mul(Color a, Color b) => new Color(a.R * b.R / 255, a.G * b.G / 255, a.B * b.B / 255, a.A);

        /// <summary>UV rectangle (u0, v0, du, dv) of a named texture.</summary>
        public Vector4 Uv(string name)
        {
            if (name == null || !_tiles.TryGetValue(name, out int i)) i = 0;
            return new Vector4((i % Columns) * _uvW, (i / Columns) * _uvH, _uvW, _uvH);
        }

        private static Color Sample(Color[] map, float temp, float downfall, Color fallback)
        {
            if (map == null) return fallback;
            temp = Math.Clamp(temp, 0f, 1f);
            downfall = Math.Clamp(downfall, 0f, 1f) * temp;
            int x = (int)((1f - temp) * 255f), y = (int)((1f - downfall) * 255f);
            return map[y * 256 + x];
        }

        public Color GrassColor(float temp, float downfall) => Sample(_grassMap, temp, downfall, new Color(0x91, 0xBD, 0x59));
        public Color FoliageColor(float temp, float downfall) => Sample(_foliageMap, temp, downfall, new Color(0x77, 0xAB, 0x2F));

        public Color TintFor(Tint tint, Biome biome)
        {
            var (t, d) = BiomeInfo.Climate(biome);
            return tint switch
            {
                Tint.Grass => GrassColor(t, d),
                Tint.Foliage => FoliageColor(t, d),
                Tint.Birch => new Color(0x80, 0xA7, 0x55),   // Java FoliageColor.getBirchColor
                Tint.Spruce => new Color(0x61, 0x99, 0x61),  // Java FoliageColor.getEvergreenColor
                Tint.Water => biome switch
                {
                    Biome.WarmOcean=>new Color(0x35,0xB5,0xC6), Biome.ColdOcean=>new Color(0x39,0x5D,0xB6),
                    _=>new Color(0x3F,0x76,0xE4)
                },   // Java default water colour
                _ => Color.White
            };
        }

        public void Dispose() => Texture?.Dispose();
    }
}
