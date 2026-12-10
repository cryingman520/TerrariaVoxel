using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>
    /// Flat item sprites (textures/item + plant block textures) in one atlas, plus pre-rendered GUI icons
    /// (block items drawn as Java's isometric 3D cubes) in a render target.
    /// </summary>
    public sealed class ItemAtlas : IDisposable
    {
        public const int Cell = 48;
        public readonly Texture2D Flat;
        public readonly RenderTarget2D Icons;
        private readonly Dictionary<int, int> _flatIndex = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _iconIndex = new Dictionary<int, int>();
        private readonly HashSet<int> _cubes = new HashSet<int>();
        private readonly HashSet<int> _solidIcons = new HashSet<int>();
        private readonly int _flatCols = 32, _iconCols;
        private readonly float _flatUvH;

        public ItemAtlas(GraphicsDevice device, ResourcePack pack, BlockAtlas blocks)
        {
            // ---- flat sprites
            var modelTextures = new JavaItemTextures(pack, blocks);
            var models = new Dictionary<int, List<JavaIconFace>>();
            var flatItems = new List<(ItemDef item, List<(string path, Color tint)> layers)>();
            bool HasBlock(string tex) => tex != null && (FileExists(tex) || (tex == "grass" && FileExists("short_grass")));
            bool FileExists(string tex) => System.IO.File.Exists(pack.JavaTex("block/" + tex));
            string IconMaterial(string path)
            {
                const string blockPrefix = "block/";
                if (!path.StartsWith(blockPrefix, StringComparison.Ordinal)) return path;
                string bedrockPath = pack.BedrockTex("icon_materials/" + path.Substring(blockPrefix.Length));
                return System.IO.File.Exists(bedrockPath) ? bedrockPath : path;
            }
            foreach (ItemDef d in Items.All)
            {
                if (!Java26Registries.IsGameplayItem(d.Name)) continue;
                var block = d.IsBlock ? Blocks.Get(d.PlacesBlock) : null;
                // A planks inventory stack always shows all three visible faces.
                if (block != null && d.Name.EndsWith("_planks", StringComparison.Ordinal))
                {
                    _cubes.Add(d.Id);
                    models.Add(d.Id, JavaItemTextures.PlankCube(IconMaterial("block/" + d.Name)));
                    continue;
                }
                if (block?.StorageBox == true)
                {
                    _cubes.Add(d.Id);
                    continue;
                }
                if (modelTextures.Cuboids(d) is List<JavaIconFace> faces)
                {
                    for (int i = 0; i < faces.Count; i++)
                        faces[i] = faces[i] with { Texture = IconMaterial(faces[i].Texture) };
                    models[d.Id] = faces;
                }
                bool cube = block != null && d.Texture == null && HasBlock(block.TexTop) && HasBlock(block.TexSide) &&
                    HasBlock(block.TexBottom) && HasBlock(block.TexFront);
                if (cube && block.Layer is RenderLayer.Opaque or RenderLayer.Translucent)
                {
                    _cubes.Add(d.Id);
                    continue;
                }
                var layers = modelTextures.Resolve(d, cube);
                if (layers.Count > 0) flatItems.Add((d, layers));
                else if (cube) _cubes.Add(d.Id);
            }
            int rows = (flatItems.Count + _flatCols - 1) / _flatCols;
            int w = _flatCols * 16, h = 16;
            while (h < rows * 16) h <<= 1;
            var data = new Color[w * h];
            for (int i = 0; i < flatItems.Count; i++)
            {
                var (d, layers) = flatItems[i];
                int ox = (i % _flatCols) * 16, oy = (i / _flatCols) * 16;
                foreach (var (path, tint) in layers)
                {
                    Color[] px = pack.Pixels16(path, out int pw, out int ph);
                    for (int y = 0; y < 16; y++)
                    for (int x = 0; x < 16; x++)
                    {
                        Color c = px[(y * ph / 16) * pw + x * pw / 16];
                        c = new Color(c.R * tint.R / 255, c.G * tint.G / 255, c.B * tint.B / 255, c.A);
                        int p = (oy + y) * w + ox + x;
                        Color previous = data[p];
                        int kept = previous.A * (255 - c.A) / 255, alpha = c.A + kept;
                        if (alpha != 0) data[p] = new Color((c.R * c.A + previous.R * kept) / alpha,
                            (c.G * c.A + previous.G * kept) / alpha, (c.B * c.A + previous.B * kept) / alpha, alpha);
                    }
                }
                _flatIndex[d.Id] = i;
            }
            Flat = new Texture2D(device, w, h, false, SurfaceFormat.Color);
            Flat.SetData(data);
            _flatUvH = 16f / h;

            // ---- GUI icons
            var all = new List<ItemDef>();
            foreach (var item in Items.All)
                if (models.ContainsKey(item.Id) || HasSprite(item) || IsCube(item)) all.Add(item);
            _iconCols = 40;
            int iconRows = (all.Count + _iconCols - 1) / _iconCols;
            int ih = Math.Max(1, iconRows) * Cell;
            Icons = new RenderTarget2D(device, _iconCols * Cell, ih, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
            using var materialAtlas = BuildMaterials(device, pack, models, out var materials);
            RenderIcons(device, all, blocks, models, materialAtlas, materials);
        }

        public bool HasSprite(ItemDef d) => _flatIndex.ContainsKey(d.Id);
        public bool IsCube(ItemDef d) => _cubes.Contains(d.Id);
        public bool HasSolidIcon(int id) => _solidIcons.Contains(id);

        public Vector4 FlatUv(ItemDef d)
        {
            if (!_flatIndex.TryGetValue(d.Id, out int i)) return new Vector4(0, 0, 0, 0);
            return new Vector4((i % _flatCols) / (float)_flatCols, (i / _flatCols) * _flatUvH, 1f / _flatCols, _flatUvH);
        }

        public Rectangle IconRect(int itemId)
        {
            if (!_iconIndex.TryGetValue(itemId, out int i)) return Rectangle.Empty;
            return new Rectangle((i % _iconCols) * Cell, (i / _iconCols) * Cell, Cell, Cell);
        }

        private static Texture2D BuildMaterials(GraphicsDevice device, ResourcePack pack,
            Dictionary<int, List<JavaIconFace>> models, out Dictionary<string, Vector4> regions)
        {
            var paths = new HashSet<string>();
            foreach (var model in models.Values)
                foreach (var face in model) paths.Add(face.Texture);
            const int columns = 32, tile = 16;
            int width = columns * tile, height = Math.Max(1, (paths.Count + columns - 1) / columns) * tile;
            var data = new Color[width * height];
            regions = new Dictionary<string, Vector4>();
            int index = 0;
            foreach (string path in paths)
            {
                int left = (index % columns) * tile, top = (index / columns) * tile;
                index++;
                Color[] pixels;
                int w, h;
                if (System.IO.Path.IsPathRooted(path) && pack.Load(path) is Texture2D bedrock)
                {
                    w = bedrock.Width;
                    h = bedrock.Height;
                    pixels = new Color[w * h];
                    bedrock.GetData(pixels);
                }
                else
                    pixels = pack.Pixels16(path, out w, out h);
                for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                    data[(top + y) * width + left + x] = pixels[(y * h / tile) * w + x * w / tile];
                regions[path] = new Vector4((left + 0.01f) / width, (top + 0.01f) / height, (tile - 0.02f) / width, (tile - 0.02f) / height);
            }
            var texture = new Texture2D(device, width, height, false, SurfaceFormat.Color);
            texture.SetData(data);
            return texture;
        }

        private void RenderIcons(GraphicsDevice device, List<ItemDef> all, BlockAtlas blocks,
            Dictionary<int, List<JavaIconFace>> models, Texture2D modelTextures, Dictionary<string, Vector4> materials)
        {
            var oldTargets = device.GetRenderTargets();
            var oldViewport = device.Viewport;
            device.SetRenderTarget(Icons);
            device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
            device.RasterizerState = RasterizerState.CullNone;
            device.SamplerStates[0] = SamplerState.PointClamp;
            using var iconBlend = new BlendState { ColorSourceBlend = Blend.SourceAlpha,
                ColorDestinationBlend = Blend.InverseSourceAlpha, AlphaSourceBlend = Blend.One,
                AlphaDestinationBlend = Blend.InverseSourceAlpha };
            var oldBlend = device.BlendState;
            device.BlendState = iconBlend;
            device.DepthStencilState = DepthStencilState.Default;

            using var fx = new AlphaTestEffect(device) { VertexColorEnabled = true, AlphaFunction = CompareFunction.Greater, ReferenceAlpha = 24 };
            var verts = new List<VertexPositionColorTexture>();
            Matrix blockDisplay = Matrix.CreateTranslation(-0.5f, -0.5f, -0.5f) * Matrix.CreateRotationY(MathHelper.ToRadians(225f)) *
                Matrix.CreateRotationX(MathHelper.ToRadians(30f)) * Matrix.CreateScale(1.23f);
            fx.View = Matrix.CreateLookAt(new Vector3(0, 0, 5), Vector3.Zero, Vector3.Up);
            fx.Projection = Matrix.CreateOrthographicOffCenter(0, Icons.Width, Icons.Height, 0, 0.1f, 20f);
            // Keep one render-target viewport. Android FNA can flip viewport Y on render targets.
            device.Viewport = new Viewport(0, 0, Icons.Width, Icons.Height);
            for (int i = 0; i < all.Count; i++)
            {
                ItemDef d = all[i];
                _iconIndex[d.Id] = i;
                int cx = (i % _iconCols) * Cell, cy = (i / _iconCols) * Cell;
                verts.Clear();
                Texture2D tex;
                if (models.TryGetValue(d.Id, out var faces))
                {
                    foreach (var face in faces)
                    {
                        Vector4 uv = materials[face.Texture];
                        VertexPositionColorTexture V(Vector3 p, Vector2 u)
                            => new VertexPositionColorTexture(Vector3.Transform(p, blockDisplay), face.Tint,
                                new Vector2(uv.X + uv.Z * u.X, uv.Y + uv.W * u.Y));
                        var a = V(face.A, face.UvA); var b = V(face.B, face.UvB);
                        var c = V(face.C, face.UvC); var e = V(face.D, face.UvD);
                        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(a); verts.Add(c); verts.Add(e);
                    }
                    tex = modelTextures;
                    _solidIcons.Add(d.Id);
                }
                else if (IsCube(d))
                {
                    BlockDef bd = Blocks.Get(d.PlacesBlock);
                    Geo.BlockCube(verts, blockDisplay, bd, blocks, blocks.TintFor(bd.TintTop, Biome.Plains), 1f);
                    tex = blocks.Texture;
                    _solidIcons.Add(d.Id);
                }
                else
                {
                    Geo.Sprite(verts, Matrix.CreateTranslation(-0.5f, -0.5f, 0) * Matrix.CreateScale(2f), FlatUv(d), Color.White);
                    tex = Flat;
                }
                fx.Texture = tex;
                float extent = 1f;
                foreach (var vertex in verts)
                    extent = Math.Max(extent, Math.Max(Math.Abs(vertex.Position.X), Math.Abs(vertex.Position.Y)));
                float half = (Cell * 0.5f - 0.5f) / extent;
                fx.World = Matrix.CreateScale(half, -half, 1f) *
                    Matrix.CreateTranslation(cx + Cell * 0.5f, cy + Cell * 0.5f, 0f);
                var arr = verts.ToArray();
                if (arr.Length == 0) continue;
                foreach (var pass in fx.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    device.DrawUserPrimitives(PrimitiveType.TriangleList, arr, 0, arr.Length / 3);
                }
            }

            if (oldTargets != null && oldTargets.Length > 0) device.SetRenderTargets(oldTargets);
            else device.SetRenderTarget(null);
            device.Viewport = oldViewport;
            device.BlendState = oldBlend;
        }

        public void Dispose()
        {
            Flat?.Dispose();
            Icons?.Dispose();
        }
    }
}
