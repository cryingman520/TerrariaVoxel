using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public enum Perspective { FirstPerson, ThirdPersonBack, ThirdPersonFront }

    public sealed class FrameParams
    {
        public Vector3 Eye;
        public float Yaw, Pitch;
        public float Fov = 70f;
        public float Daylight = 1f;         // 0..1
        internal JavaSky.Sample? Sky;
        public float CelestialAngle;        // 0..1 (Java), 0 = noon
        public int MoonPhase;
        public float Time;                  // seconds, for clouds
        public Point3? Selection, StorageA, StorageB;
        public int BreakStage = -1;         // 0..9
        public bool Underwater, InLava;
        public CloudMode Clouds = CloudMode.Fancy;
        public int CloudDistance = 128;
        public Biome WaterBiome = Biome.Plains;
        public float WaterDistance = 24f;
        public bool Hitboxes, Nether, End;
        public int PlayerFireTicks, FreezeTicks, DarknessTicks;
        public bool ShowInventoryAvatar;
        public Perspective Perspective;
        public PlayerPose Pose;
        public ItemStack Held;
        public float SwingProgress, EquipProgress, EatingProgress, BowProgress, CrossbowProgress;
        public IReadOnlyList<BlockChip> Chips;
        public IReadOnlyList<global::TerrariaVoxel_Dev.Integration.ExperienceMote> ExperienceMotes;
        public float Precipitation;
        public int LightningFlash;
        public float BobX, BobY, BobRoll, BobPitch;
        public IReadOnlyList<Entity> Entities;
        public IReadOnlyList<Mob> Mobs;
        public IReadOnlyList<WaterParticle> WaterParticles;
        public Func<Vector3, float> LightAt;   // 0..1 brightness for entity shading
        public float Partial;
        public int ViewRadius = 5;
    }

    /// <summary>Main-thread renderer. Draws into its own render target with a depth buffer and composites it over the screen.</summary>
    public sealed partial class VoxelRenderer : IDisposable
    {
        private sealed class SectionGpu
        {
            public VertexBuffer[] Vb = new VertexBuffer[3];
            public IndexBuffer[] Ib = new IndexBuffer[3];
            public int[] Prims = new int[3];
            public int Version = -1;
            public Point3[] Containers = Array.Empty<Point3>();
            public void Release()
            {
                for (int i = 0; i < 3; i++) { Vb[i]?.Dispose(); Ib[i]?.Dispose(); Vb[i] = null; Ib[i] = null; Prims[i] = 0; }
            }
        }

        public readonly ResourcePack Pack;
        public readonly BlockAtlas Atlas;
        public readonly ItemAtlas ItemIcons;
        private readonly GraphicsDevice _device;
        private readonly BasicEffect _opaque, _translucent, _plain, _color;
        private readonly AlphaTestEffect _cutout, _skinFx;
        private readonly SpriteBatch _sb;
        private readonly ChunkMesher _mesher;
        private readonly Texture2D _skin, _sun, _moon, _arrow;
        private readonly CloudMesh _clouds;
        private readonly Texture2D[] _moonPhases = new Texture2D[8];
        private readonly Texture2D[] _bows = new Texture2D[4];
        private readonly Texture2D[] _splashTextures = new Texture2D[4];
        private readonly Texture2D[] _sonicTextures = new Texture2D[16];
        private readonly Texture2D _bubbleTexture, _guardianBeam;
        private readonly VertexPositionColorTexture[][] _bowMesh = new VertexPositionColorTexture[4][];
        private readonly Dictionary<string,VertexPositionColorTexture[]> _weaponStages = new(StringComparer.Ordinal);
        private readonly Dictionary<int, VertexPositionColorTexture[]> _heldMeshes = new();
        private readonly Dictionary<string, Texture2D> _mobTex = new Dictionary<string, Texture2D>();
        private VertexPositionColor[] _stars;
        private RenderTarget2D _target;
        private FrameParams _presentedFrame;
        public bool HasFrame => _target != null && _presentedFrame != null;
        private RenderTarget2D _inventoryAvatar;
        public Texture2D InventoryAvatar => _inventoryAvatar;
        private readonly Dictionary<long, SectionGpu> _gpu = new Dictionary<long, SectionGpu>();
        private VoxelWorld _renderedWorld;
        private readonly Texture2D _white;
        private readonly List<(long key, float dist, ChunkColumn col, int s)> _visible = new List<(long, float, ChunkColumn, int)>();
        private readonly List<VertexPositionColorTexture> _dyn = new List<VertexPositionColorTexture>();
        private readonly Stopwatch _sw = new Stopwatch();
        private static readonly BlendState Crumble = new BlendState
        {
            ColorSourceBlend = Blend.DestinationColor, ColorDestinationBlend = Blend.SourceColor,
            AlphaSourceBlend = Blend.One, AlphaDestinationBlend = Blend.Zero
        };

        public int SectionsDrawn, PendingMeshes;
        public float MeshBudgetMs = 6f;
        public float RenderScale = 1f;

        public VoxelRenderer(GraphicsDevice device, ResourcePack pack)
        {
            _device = device;
            Pack = pack;
            _javaLayers = new JavaEntityLayers(pack.Root);
            _white = Solid(device, 1, 1, Color.White);
            Atlas = new BlockAtlas(device, pack);
            _mesher = new ChunkMesher(Atlas,_javaLayers.Models.ContainsKey("Chest"));
            _opaque = new BasicEffect(device) { TextureEnabled = true, Texture = Atlas.Texture, VertexColorEnabled = true, FogEnabled = true };
            _translucent = new BasicEffect(device) { TextureEnabled = true, Texture = Atlas.Texture, VertexColorEnabled = true, FogEnabled = true };
            _plain = new BasicEffect(device) { TextureEnabled = true, VertexColorEnabled = true };
            _color = new BasicEffect(device) { VertexColorEnabled = true };
            _cutout = new AlphaTestEffect(device) { Texture = Atlas.Texture, VertexColorEnabled = true, FogEnabled = true, AlphaFunction = CompareFunction.Greater, ReferenceAlpha = 100 };
            _skinFx = new AlphaTestEffect(device) { VertexColorEnabled = true, FogEnabled = true, AlphaFunction = CompareFunction.Greater, ReferenceAlpha = 20 };
            _sb = new SpriteBatch(device);
            _skin = pack.Java("entity/player/wide/steve") ?? Solid(device, 64, 64, new Color(200, 150, 110));
            _sun = pack.Java("environment/celestial/sun") ?? pack.Java("environment/sun");
            _moon = pack.Java("environment/moon_phases");
            string[] phases = { "full_moon", "waning_gibbous", "third_quarter", "waning_crescent", "new_moon", "waxing_crescent", "first_quarter", "waxing_gibbous" };
            for (int i = 0; i < 8; i++) _moonPhases[i] = pack.Java("environment/celestial/moon/" + phases[i]);
            BuildStars();
            _clouds = new CloudMesh(pack.Java("environment/clouds"));
            _arrow = pack.JavaIfExists("entity/projectiles/arrow");
            for (int stage = 0; stage < _bows.Length; stage++)
            {
                string name = stage == 0 ? "bow" : "bow_pulling_" + (stage - 1);
                _bows[stage] = pack.JavaIfExists("item/" + name) ?? _bows[0];
                if (_bows[stage] != null) _bowMesh[stage] = Geo.GeneratedItem(_bows[stage]);
            }
            ItemIcons = new ItemAtlas(device, pack, Atlas);
            for (int i = 0; i < _splashTextures.Length; i++)
                _splashTextures[i] = pack.JavaIfExists("particle/splash_" + i);
            _bubbleTexture = pack.JavaIfExists("particle/bubble");
            _guardianBeam=pack.JavaIfExists("entity/guardian/guardian_beam");
            for (int i=0;i<_sonicTextures.Length;i++)
                _sonicTextures[i]=pack.JavaIfExists("particle/sonic_boom_"+i);
        }

        private Texture2D MobTex(string path)
        {
            if (!_mobTex.TryGetValue(path, out var t)) _mobTex[path] = t = Pack.Java(path);
            return t;
        }

        /// <summary>SkyRenderer.buildStars: 1500 random quads at distance 100, sizes 0.15..0.25.</summary>
        private void BuildStars()
        {
            var r = new Random(10842);
            var list = new List<VertexPositionColor>();
            for (int i = 0; i < 1500; i++)
            {
                float x = (float)r.NextDouble() * 2f - 1f, y = (float)r.NextDouble() * 2f - 1f, z = (float)r.NextDouble() * 2f - 1f;
                float size = 0.15f + (float)r.NextDouble() * 0.1f;
                float l2 = x * x + y * y + z * z;
                if (l2 <= 0.01f || l2 >= 1f) continue;
                Vector3 c = Vector3.Normalize(new Vector3(x, y, z)) * 100f;
                Vector3 n = Vector3.Normalize(c);
                Vector3 a = Vector3.Normalize(Vector3.Cross(n, Math.Abs(n.Y) > 0.9f ? Vector3.UnitX : Vector3.UnitY));
                Vector3 b = Vector3.Cross(n, a);
                float rot = (float)(r.NextDouble() * Math.PI * 2);
                Vector3 u = (a * MathF.Cos(rot) + b * MathF.Sin(rot)) * size, v = (-a * MathF.Sin(rot) + b * MathF.Cos(rot)) * size;
                Vector3 p0 = c + u - v, p1 = c + u + v, p2 = c - u + v, p3 = c - u - v;
                list.Add(new VertexPositionColor(p0, Color.White)); list.Add(new VertexPositionColor(p1, Color.White)); list.Add(new VertexPositionColor(p2, Color.White));
                list.Add(new VertexPositionColor(p0, Color.White)); list.Add(new VertexPositionColor(p2, Color.White)); list.Add(new VertexPositionColor(p3, Color.White));
            }
            _stars = list.ToArray();
        }

        private static Texture2D Solid(GraphicsDevice d, int w, int h, Color c)
        {
            var t = new Texture2D(d, w, h);
            var data = new Color[w * h];
            Array.Fill(data, c);
            t.SetData(data);
            return t;
        }

        private static long SKey(int cx, int cz, int s) => ((long)cx << 36) ^ ((long)(cz & 0xFFFFFFF) << 4) ^ (long)s;

        // ------------------------------------------------------------- sky colours (Java Level.getSkyColor / getFogColor)

        public static Color SkyColor(float daylight, bool underwater)
        {
            if (underwater) return new Color(0x05, 0x15, 0x3A);
            var day = new Color(0x78, 0xA7, 0xFF);
            var night = new Color(0x00, 0x00, 0x05);
            return Color.Lerp(night, day, daylight);
        }

        public static Color FogColor(float daylight, bool underwater, bool lava)
        {
            if (lava) return new Color(0x99, 0x19, 0);
            if (underwater) return new Color(0x05, 0x05, 0x33);
            var day = new Color(0xC0, 0xD8, 0xFF);
            var night = new Color(0x03, 0x05, 0x10);
            return Color.Lerp(night, day, daylight);
        }

        private static (Color color, float end) WaterFog(Biome biome, float daylight)
        {
            // Fixed-distance water fog values from the Bedrock resource pack.
            var (day, end) = biome switch
            {
                Biome.Ocean => (new Color(0x11, 0x65, 0xB0), 60f),
                Biome.DeepOcean => (new Color(0x14, 0x63, 0xA5), 60f),
                Biome.River => (new Color(0x00, 0x84, 0xFF), 60f),
                Biome.Swamp => (new Color(0x23, 0x23, 0x17), 30f),
                _ => (new Color(0x44, 0xAF, 0xF5), 60f)
            };
            var night = biome == Biome.Swamp ? new Color(0x0C, 0x0E, 0x09) : FogColor(0f, true, false);
            return (Color.Lerp(night, day, daylight), end);
        }

        // ------------------------------------------------------------- frame

        public void Render(VoxelWorld w, FrameParams f)
        {
            if (!ReferenceEquals(_renderedWorld, w))
            {
                foreach (var section in _gpu.Values) section.Release();
                _gpu.Clear();
                _renderedWorld = w;
            }
            Viewport vp = _device.Viewport;
            if (vp.Width <= 0 || vp.Height <= 0) return;
            int tw = Math.Max(64, (int)(vp.Width * RenderScale)), th = Math.Max(64, (int)(vp.Height * RenderScale));
            if (_target == null || _target.Width != tw || _target.Height != th || _target.IsDisposed)
            {
                _target?.Dispose();
                _target = new RenderTarget2D(_device, tw, th, false, SurfaceFormat.Color, DepthFormat.Depth24, 0, RenderTargetUsage.DiscardContents);
            }

            var oldTargets = _device.GetRenderTargets();
            BlendState oldBlend = _device.BlendState;
            DepthStencilState oldDepth = _device.DepthStencilState;
            RasterizerState oldRaster = _device.RasterizerState;
            SamplerState oldSampler = _device.SamplerStates[0];

            try
            {
                _device.Textures[0] = null;
                Atlas.AnimateFluids(f.Time);
                if (f.ShowInventoryAvatar) RenderInventoryAvatar();
                _device.SetRenderTarget(_target);
                Color fog = !f.Underwater && !f.InLava && f.Sky.HasValue
                    ? f.Sky.Value.Fog : FogColor(f.Daylight, f.Underwater, f.InLava);
                float far = (f.ViewRadius + 0.5f) * 16f;
                float fogStart = far * 0.6f, fogEnd = far;
                if (f.Underwater)
                {
                    (fog, float waterDistance) = WaterFog(f.WaterBiome, f.Daylight);
                    fogStart = 0f;
                    fogEnd = Math.Min(far, Math.Min(waterDistance, f.WaterDistance));
                }
                if (f.InLava) { fogStart = 0.25f; fogEnd = 1f; }
                else if (f.Nether)
                {
                    fog = new Color(68, 31, 41);
                    fogStart = 8f;
                    fogEnd = Math.Min(far, 55f);
                }
                if (f.End && !f.Underwater && !f.InLava)
                {
                    fog = new Color(31, 27, 46);
                    fogStart = far * 0.46f;
                }
                if (!f.Nether && !f.End && !f.InLava && !f.Underwater)
                {
                    fog = WeatherColor(f, fog);
                    fogEnd *= 1f - f.Precipitation * 0.22f;
                    fogStart = Math.Min(fogStart, fogEnd * 0.7f);
                }
                if(f.DarknessTicks>0&& !f.InLava)
                {
                    fog=Color.Lerp(fog,new Color(14,13,20),.84f);
                    fogStart=0f; fogEnd=Math.Min(fogEnd,17f+.9f*MathF.Sin(f.Time*3.6f));
                }
                _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, fog, 1f, 0);

                Vector3 look = new Vector3(MathF.Sin(f.Yaw) * MathF.Cos(f.Pitch), MathF.Sin(f.Pitch), -MathF.Cos(f.Yaw) * MathF.Cos(f.Pitch));
                Vector3 camPos = f.Eye;
                Matrix view = Matrix.CreateLookAt(camPos, camPos + look, Vector3.Up);
                if (f.Perspective == Perspective.FirstPerson)
                    view *= Matrix.CreateRotationX(f.BobPitch) * Matrix.CreateRotationZ(f.BobRoll) * Matrix.CreateTranslation(f.BobX, f.BobY, 0);
                // Clouds have their own radius, independent of how many terrain chunks are loaded.
                float depthFar = Math.Max(far + 32f, f.Clouds == CloudMode.Off ? 0f : f.CloudDistance * 16f + 32f);
                Matrix proj = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(f.Fov), (float)tw / th, 0.05f, depthFar);
                var frustum = new BoundingFrustum(view * proj);

                Vector3 light = f.End ? new Vector3(.81f,.75f,.87f) : f.Nether ? new Vector3(0.92f, 0.76f, 0.73f) :
                    new Vector3((f.Sky?.SkyLight ?? MathHelper.Lerp(0.55f, 1f, f.Daylight)) * (1f - f.Precipitation * 0.24f));
                Vector3 fogV = fog.ToVector3();
                foreach (var e in new IEffectFog[] { _opaque, _translucent, _cutout, _skinFx })
                {
                    e.FogColor = fogV; e.FogStart = fogStart; e.FogEnd = fogEnd;
                }
                foreach (IEffectMatrices e in new IEffectMatrices[] { _opaque, _translucent, _cutout, _skinFx, _plain })
                {
                    e.World = Matrix.Identity; e.View = view; e.Projection = proj;
                }
                _opaque.DiffuseColor = light; _translucent.DiffuseColor = light; _cutout.DiffuseColor = light; _skinFx.DiffuseColor = Vector3.One;

                _device.RasterizerState = RasterizerState.CullNone;
                _device.SamplerStates[0] = SamplerState.PointClamp;

                if (!f.Nether && !f.End) DrawSky(f, view, proj, camPos);

                CollectVisible(w, camPos, far, frustum);
                BuildMeshes(w);

                _device.BlendState = BlendState.Opaque;
                _device.DepthStencilState = DepthStencilState.Default;
                SectionsDrawn = 0;
                DrawLayer(0, _opaque, false);
                _device.SamplerStates[0] = SamplerState.PointClamp;
                DrawLayer(1, _cutout, false);

                DrawContainers(w,f);
                DrawEntities(f);
                DrawBlockChips(f, view, camPos);
                if (f.Perspective != Perspective.FirstPerson) DrawThirdPerson(f);

                _device.BlendState = BlendState.NonPremultiplied;
                _device.DepthStencilState = DepthStencilState.DepthRead;
                DrawLayer(2, _translucent, true);
                DrawWaterParticles(f, view, proj, camPos);
                DrawWeatherAndExperience(w, f, view, proj, camPos);
                DrawBeaconBeams(w, view, proj, camPos);
                DrawBurningMobs(f, view, proj);
                DrawFireOrbs(f, view, proj);
                DrawWardenSonic(f,view,proj);
                DrawGuardianBeams(f,view,proj);
                if (f.Hitboxes) DrawMobHitboxes(f, view, proj);
                if (!f.Underwater && !f.InLava && !f.Nether && !f.End)
                {
                    Color cloud = f.Sky?.Cloud ?? Color.Lerp(new Color(30, 30, 40), Color.White, f.Daylight);
                    cloud = WeatherColor(f, cloud);
                    cloud.A = 200;
                    _clouds.Draw(_device, _plain, camPos, f.Time, cloud, f.Clouds, f.CloudDistance);
                }

                if (f.Selection.HasValue) DrawSelection(w, f.Selection.Value, f.BreakStage);

                if (f.Perspective == Perspective.FirstPerson)
                {
                    _device.Clear(ClearOptions.DepthBuffer, Color.Black, 1f, 0);
                    DrawFirstPerson(f, (float)tw / th);
                }

                _device.SetVertexBuffer(null);
                _device.Indices = null;
            }
            finally
            {
                if (oldTargets != null && oldTargets.Length > 0) _device.SetRenderTargets(oldTargets);
                else _device.SetRenderTarget(null);
                _device.BlendState = oldBlend;
                _device.DepthStencilState = oldDepth;
                _device.RasterizerState = oldRaster;
                _device.SamplerStates[0] = oldSampler;
            }
            _presentedFrame = f;
        }

        public void Present()
        {
            if (!HasFrame) return;
            BlendState oldBlend = _device.BlendState;
            DepthStencilState oldDepth = _device.DepthStencilState;
            RasterizerState oldRaster = _device.RasterizerState;
            SamplerState oldSampler = _device.SamplerStates[0];
            _sb.Begin(SpriteSortMode.Immediate, BlendState.Opaque, RenderScale < 1f ? SamplerState.LinearClamp : SamplerState.PointClamp,
                DepthStencilState.None, RasterizerState.CullNone);
            _sb.Draw(_target, new Rectangle(0, 0, _device.Viewport.Width, _device.Viewport.Height), Color.White);
            _sb.End();
            DrawStatusOverlays(_presentedFrame);

            _device.BlendState = oldBlend;
            _device.DepthStencilState = oldDepth;
            _device.RasterizerState = oldRaster;
            _device.SamplerStates[0] = oldSampler;
        }

        private void DrawStatusOverlays(FrameParams frame)
        {
            if (frame.Perspective != Perspective.FirstPerson || frame.FreezeTicks <= 0 && frame.PlayerFireTicks <= 0) return;
            _sb.Begin(SpriteSortMode.Deferred, BlendState.NonPremultiplied, SamplerState.PointClamp, DepthStencilState.None, RasterizerState.CullNone);
            var viewport = _device.Viewport;
            if (frame.FreezeTicks > 0)
            {
                float frost = frame.FreezeTicks / 140f;
                for (int band = 0; band < 6; band++)
                    IceBand(viewport.Width, viewport.Height, band, frost);
            }
            if (frame.PlayerFireTicks > 0)
            {
                int count = 24, width = viewport.Width / count + 1;
                for (int i = 0; i < count; i++)
                {
                    float wave = MathF.Sin(i * 2.3f + frame.Time * 15f) * 0.45f + 0.55f;
                    int h = (int)(viewport.Height * (0.035f + wave * 0.17f) * (0.6f + 0.5f * Math.Abs(i - 11.5f) / 11.5f));
                    _sb.Draw(_white, new Rectangle(i * width, viewport.Height - h, width, h), new Color(253, 90, 25, 156));
                    _sb.Draw(_white, new Rectangle(i * width, viewport.Height - h / 3, width, h / 3), new Color(255, 186, 50, 205));
                }
            }
            _sb.End();
        }

        private void DrawBurningMobs(FrameParams frame, Matrix view, Matrix projection)
        {
            if (frame.Mobs == null) return;
            var flames = new List<VertexPositionColor>();
            foreach (var mob in frame.Mobs)
            {
                if (mob.FireTicks <= 0 || mob.Dead) continue;
                var position = Vector3.Lerp(mob.PrevPos, mob.Pos, frame.Partial);
                for (int i = 0; i < 9; i++)
                    {
                        float cycle = (frame.Time * 1.9f + i * 0.37f) % 1f, angle = i * 2.3999f + cycle * 0.7f;
                        Vector3 root = position + new Vector3(MathF.Cos(angle) * mob.HalfW, cycle * mob.Info.Height, MathF.Sin(angle) * mob.HalfW);
                        Vector3 half = new Vector3(MathF.Cos(frame.Yaw), 0f, MathF.Sin(frame.Yaw)) * mob.Info.Width * 0.32f * (1f - cycle * 0.6f);
                        flames.Add(new VertexPositionColor(root - half, new Color(255, 103, 32, 155)));
                        flames.Add(new VertexPositionColor(root + half, new Color(255, 187, 60, 205)));
                        flames.Add(new VertexPositionColor(root + Vector3.UnitY * (0.28f + cycle * 0.5f) + half * 0.45f, new Color(255, 142, 28, 25)));
                    }
            }
            DrawColored(flames, view, projection);
        }

        private void DrawMobHitboxes(FrameParams frame, Matrix view, Matrix projection)
        {
            if (frame.Mobs == null) return;
            var lines = new List<VertexPositionColor>();
            int[] edges = { 0,1, 1,2, 2,3, 3,0, 4,5, 5,6, 6,7, 7,4, 0,4, 1,5, 2,6, 3,7 };
            foreach (var mob in frame.Mobs)
            {
                if (mob.Dead) continue;
                var pos = Vector3.Lerp(mob.PrevPos, mob.Pos, frame.Partial);
                var a = pos - new Vector3(mob.HalfW, 0, mob.HalfW);
                var b = pos + new Vector3(mob.HalfW, mob.Info.Height, mob.HalfW);
                Vector3[] corners = { new(a.X,a.Y,a.Z), new(b.X,a.Y,a.Z), new(b.X,a.Y,b.Z), new(a.X,a.Y,b.Z),
                    new(a.X,b.Y,a.Z), new(b.X,b.Y,a.Z), new(b.X,b.Y,b.Z), new(a.X,b.Y,b.Z) };
                foreach (int edge in edges) lines.Add(new VertexPositionColor(corners[edge], Color.White));
                var eye = pos + Vector3.UnitY * mob.Info.EyeHeight;
                lines.Add(new VertexPositionColor(eye, Color.Blue));
                lines.Add(new VertexPositionColor(eye + new Vector3(MathF.Sin(mob.HeadYaw), -MathF.Sin(mob.Pitch), -MathF.Cos(mob.HeadYaw)) * 2f, Color.Blue));
            }
            if (lines.Count == 0) return;
            _color.World = Matrix.Identity; _color.View = view; _color.Projection = projection;
            foreach (var pass in _color.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.LineList, lines.ToArray(), 0, lines.Count / 2);
            }
        }

        private void RenderInventoryAvatar()
        {
            _inventoryAvatar ??= new RenderTarget2D(_device, 86, 134, false, SurfaceFormat.Color,
                DepthFormat.Depth24, 0, RenderTargetUsage.PreserveContents);
            _device.SetRenderTarget(_inventoryAvatar);
            _device.Clear(ClearOptions.Target | ClearOptions.DepthBuffer, Color.Transparent, 1f, 0);
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.RasterizerState = RasterizerState.CullNone;
            _device.SamplerStates[0] = SamplerState.PointClamp;
            _skinFx.World = Matrix.Identity;
            _skinFx.View = Matrix.CreateLookAt(new Vector3(0, 1.18f, -5f), new Vector3(0, 0.9f, 0), Vector3.Up);
            _skinFx.Projection = Matrix.CreateOrthographic(1.34f, 2.09f, 0.01f, 10f);
            _skinFx.FogEnabled = false;
            _skinFx.DiffuseColor = Vector3.One;
            _dyn.Clear();
            PlayerModel.Build(_dyn, new PlayerPose { BodyYaw = -0.38f, HeadYaw = -0.16f, Light = 1f });
            DrawUser(_skinFx, _skin);
            _skinFx.FogEnabled = true;
        }

        private void CollectVisible(VoxelWorld w, Vector3 cam, float far, BoundingFrustum frustum)
        {
            _visible.Clear();
            foreach (var col in w.Columns)
            {
                float dx = col.CX * 16 + 8 - cam.X, dz = col.CZ * 16 + 8 - cam.Z;
                if (dx * dx + dz * dz > (far + 24) * (far + 24)) continue;
                if (!w.IsFinal(col.CX, col.CZ)) continue;
                for (int s = 0; s < ChunkColumn.Sections; s++)
                {
                    if (col.SectionEmpty[s]) continue;
                    var min = new Vector3(col.CX * 16, s * 16, col.CZ * 16);
                    var box = new BoundingBox(min, min + new Vector3(16));
                    if (frustum.Contains(box) == ContainmentType.Disjoint) continue;
                    float dist = Vector3.DistanceSquared(min + new Vector3(8), cam);
                    _visible.Add((SKey(col.CX, col.CZ, s), dist, col, s));
                }
            }
            _visible.Sort((a, b) => a.dist.CompareTo(b.dist));

            // Drop GPU buffers of sections no longer loaded.
            if (_gpu.Count > _visible.Count * 3 + 512)
            {
                var keep = new HashSet<long>();
                foreach (var v in _visible) keep.Add(v.key);
                var remove = new List<long>();
                foreach (var k in _gpu.Keys) if (!keep.Contains(k)) remove.Add(k);
                foreach (var k in remove) { _gpu[k].Release(); _gpu.Remove(k); }
            }
        }

        private void BuildMeshes(VoxelWorld w)
        {
            _sw.Restart();
            PendingMeshes = 0;
            foreach (var (key, _, col, s) in _visible)
            {
                if (!_gpu.TryGetValue(key, out var g)) _gpu[key] = g = new SectionGpu();
                if (g.Version == col.SectionVersion[s]) continue;
                if (_sw.Elapsed.TotalMilliseconds > MeshBudgetMs && g.Version >= 0) { PendingMeshes++; continue; }
                if (_sw.Elapsed.TotalMilliseconds > MeshBudgetMs * 2) { PendingMeshes++; continue; }
                g.Version = col.SectionVersion[s];
                _mesher.Build(w, col, s);
                g.Containers=_mesher.Containers.ToArray();
                Upload(g, 0, _mesher.Opaque);
                Upload(g, 1, _mesher.Cutout);
                Upload(g, 2, _mesher.Translucent);
            }
        }

        private void Upload(SectionGpu g, int layer, MeshData m)
        {
            g.Vb[layer]?.Dispose(); g.Ib[layer]?.Dispose();
            g.Vb[layer] = null; g.Ib[layer] = null; g.Prims[layer] = 0;
            if (m.Empty) return;
            var vb = new VertexBuffer(_device, typeof(VertexPositionColorTexture), m.V.Count, BufferUsage.WriteOnly);
            vb.SetData(m.V.ToArray());
            IndexBuffer ib;
            if (m.V.Count <= ushort.MaxValue)
            {
                var idx = new ushort[m.I.Count];
                for (int i = 0; i < idx.Length; i++) idx[i] = (ushort)m.I[i];
                ib = new IndexBuffer(_device, IndexElementSize.SixteenBits, idx.Length, BufferUsage.WriteOnly);
                ib.SetData(idx);
            }
            else
            {
                ib = new IndexBuffer(_device, IndexElementSize.ThirtyTwoBits, m.I.Count, BufferUsage.WriteOnly);
                ib.SetData(m.I.ToArray());
            }
            g.Vb[layer] = vb; g.Ib[layer] = ib; g.Prims[layer] = m.I.Count / 3;
        }

        private void DrawLayer(int layer, Effect fx, bool backToFront)
        {
            int n = _visible.Count;
            for (int k = 0; k < n; k++)
            {
                var v = _visible[backToFront ? n - 1 - k : k];
                if (!_gpu.TryGetValue(v.key, out var g) || g.Prims[layer] == 0) continue;
                _device.SetVertexBuffer(g.Vb[layer]);
                _device.Indices = g.Ib[layer];
                foreach (var pass in fx.CurrentTechnique.Passes)
                {
                    pass.Apply();
                    _device.DrawIndexedPrimitives(PrimitiveType.TriangleList, 0, 0, g.Vb[layer].VertexCount, 0, g.Prims[layer]);
                }
                if (layer == 0) SectionsDrawn++;
            }
        }

        private void DrawUser(Effect fx, Texture2D tex)
        {
            if (_dyn.Count == 0) return;
            if (fx is BasicEffect be) be.Texture = tex;
            else if (fx is AlphaTestEffect ae) ae.Texture = tex;
            var arr = _dyn.ToArray();
            foreach (var pass in fx.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, arr, 0, arr.Length / 3);
            }
            _dyn.Clear();
        }

        private void DrawWaterParticles(FrameParams f, Matrix view, Matrix projection, Vector3 camera)
        {
            if (f.WaterParticles == null || f.WaterParticles.Count == 0) return;
            Matrix cameraRotation = Matrix.Invert(view);
            cameraRotation.Translation = Vector3.Zero;
            _plain.World = Matrix.Identity;
            _plain.View = view;
            _plain.Projection = projection;
            _plain.DiffuseColor = Vector3.One;
            for (int frame = 0; frame <= _splashTextures.Length; frame++)
            {
                bool bubbles = frame == _splashTextures.Length;
                Texture2D texture = bubbles ? _bubbleTexture : _splashTextures[frame];
                if (texture == null) continue;
                foreach (var particle in f.WaterParticles)
                {
                    if (particle.Bubble != bubbles) continue;
                    if (!bubbles && Math.Min(3, particle.Age * 4 / particle.Life) != frame) continue;
                    var position = Vector3.Lerp(particle.Previous, particle.Position, f.Partial);
                    if (Vector3.DistanceSquared(position, camera) > 48 * 48) continue;
                    float light = Math.Max(0.35f, f.LightAt?.Invoke(position) ?? 1f);
                    float opacity = Math.Min(1f, (particle.Life - particle.Age - f.Partial) * 0.4f);
                    var color = new Color(0.69f * light, 0.86f * light, light, opacity);
                    Matrix transform = Matrix.CreateTranslation(-0.5f, -0.5f, 0f) * Matrix.CreateScale(particle.Size) *
                        cameraRotation * Matrix.CreateTranslation(position);
                    Geo.Sprite(_dyn, transform, new Vector4(0f, 0f, 1f, 1f), color);
                }
                DrawUser(_plain, texture);
            }
        }

        // ------------------------------------------------------------- sky

        private void DrawSky(FrameParams f, Matrix view, Matrix proj, Vector3 cam)
        {
            if (f.Underwater || f.InLava) return;
            _device.DepthStencilState = DepthStencilState.None;
            _device.BlendState = BlendState.Additive;
            Matrix skyView = view;
            skyView.Translation = Vector3.Zero; // sky follows the camera
            _plain.View = skyView;
            _plain.Projection = proj;
            _plain.DiffuseColor = Vector3.One;

            // Java sky: a plane 16 units above the camera in the sky colour, fading to the fog colour at the horizon.
            _device.BlendState = BlendState.Opaque;
            Color skyC = WeatherColor(f, f.Sky?.Sky ?? SkyColor(f.Daylight, false));
            Color fogC = WeatherColor(f, f.Sky?.Fog ?? FogColor(f.Daylight, false, false));
            var fan = new VertexPositionColor[16 * 3];
            for (int i = 0; i < 16; i++)
            {
                float a0 = i / 16f * MathHelper.TwoPi, a1 = (i + 1) / 16f * MathHelper.TwoPi;
                fan[i * 3] = new VertexPositionColor(new Vector3(0, 16, 0), skyC);
                fan[i * 3 + 1] = new VertexPositionColor(new Vector3(MathF.Cos(a0) * 512, -24, MathF.Sin(a0) * 512), fogC);
                fan[i * 3 + 2] = new VertexPositionColor(new Vector3(MathF.Cos(a1) * 512, -24, MathF.Sin(a1) * 512), fogC);
            }
            _color.World = Matrix.Identity; _color.View = skyView; _color.Projection = proj;
            foreach (var pass in _color.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, fan, 0, 16);
            }
            _device.BlendState = BlendState.Additive;

            Matrix rot = Matrix.CreateRotationZ(f.CelestialAngle * MathHelper.TwoPi);
            float a2 = f.CelestialAngle * MathHelper.TwoPi;

            // Sunrise / sunset glow (DimensionSpecialEffects.getSunriseColor + SkyRenderer.renderSunriseAndSunset).
            float cg = MathF.Cos(a2);
            if (cg >= -0.4f && cg <= 0.4f)
            {
                float i = cg / 0.4f * 0.5f + 0.5f;
                float alpha = 1f - (1f - MathF.Sin(i * MathF.PI)) * 0.99f;
                alpha *= alpha;
                var rgb = new Vector3(i * 0.3f + 0.7f, i * i * 0.7f + 0.2f, 0.2f);
                float sgn = MathF.Sin(a2) < 0f ? 1f : -1f;
                var centre = new Color(rgb.X, rgb.Y, rgb.Z, alpha);
                var ring = new Color(rgb.X, rgb.Y, rgb.Z, 0f);
                var glow = new VertexPositionColor[16 * 3];
                for (int k = 0; k < 16; k++)
                {
                    float t0 = k * MathHelper.TwoPi / 16f, t1 = (k + 1) * MathHelper.TwoPi / 16f;
                    glow[k * 3] = new VertexPositionColor(new Vector3(sgn * 100f, 0, 0), centre);
                    glow[k * 3 + 1] = new VertexPositionColor(new Vector3(sgn * 120f * MathF.Cos(t0), 40f * alpha * MathF.Cos(t0), -sgn * 120f * MathF.Sin(t0)), ring);
                    glow[k * 3 + 2] = new VertexPositionColor(new Vector3(sgn * 120f * MathF.Cos(t1), 40f * alpha * MathF.Cos(t1), -sgn * 120f * MathF.Sin(t1)), ring);
                }
                _device.BlendState = BlendState.NonPremultiplied;
                foreach (var pass in _color.CurrentTechnique.Passes) { pass.Apply(); _device.DrawUserPrimitives(PrimitiveType.TriangleList, glow, 0, 16); }
                _device.BlendState = BlendState.Additive;
            }

            // Java: sun/moon quads are +-1 scaled by 30 / 20 at distance 100 (so 60 and 40 units across).
            if (_sun != null)
            {
                _dyn.Clear();
                Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0) * Matrix.CreateScale(60f) * Matrix.CreateRotationX(-MathHelper.PiOver2) * Matrix.CreateTranslation(0, 100, 0) * rot,
                    new Vector4(0, 0, 1, 1), Color.White);
                DrawUser(_plain, _sun);
            }
            int ph = f.MoonPhase & 7;
            Texture2D moonTex = _moonPhases[ph] ?? _moon;
            if (moonTex != null)
            {
                var uv = _moonPhases[ph] != null ? new Vector4(0, 0, 1, 1) : new Vector4((ph % 4) * 0.25f, (ph / 4) * 0.5f, 0.25f, 0.5f);
                _dyn.Clear();
                Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0) * Matrix.CreateScale(40f) * Matrix.CreateRotationX(MathHelper.PiOver2) * Matrix.CreateTranslation(0, -100, 0) * rot,
                    uv, Color.White);
                DrawUser(_plain, moonTex);
            }

            // Stars (1.20 getStarBrightness).
            float sb = 1f - (MathF.Cos(a2) * 2f + 0.25f);
            sb = MathHelper.Clamp(sb, 0f, 1f);
            sb = sb * sb * 0.5f;
            sb = f.Sky?.Stars ?? sb;
            if (sb > 0f && _stars != null && _stars.Length > 0)
            {
                _color.World = rot;
                _color.DiffuseColor = new Vector3(sb);
                foreach (var pass in _color.CurrentTechnique.Passes) { pass.Apply(); _device.DrawUserPrimitives(PrimitiveType.TriangleList, _stars, 0, _stars.Length / 3); }
                _color.World = Matrix.Identity;
                _color.DiffuseColor = Vector3.One;
            }
            _plain.View = view;
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.Default;
        }

        // ------------------------------------------------------------- selection / crack overlay

        private void DrawSelection(VoxelWorld world, Point3 p, int stage)
        {
            _device.BlendState = BlendState.Opaque;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            const float g = 0.002f;
            Span<BoundingBox> shapes = stackalloc BoundingBox[2];
            int count = world.BlockBoxes(p.X,p.Y,p.Z,shapes,true);
            for (int part = 0; part < count; part++)
                DrawSelectionBox(shapes[part],stage,g);
        }

        private void DrawSelectionBox(BoundingBox bounds, int stage, float g)
        {
            Vector3 a = bounds.Min - new Vector3(g), b = bounds.Max + new Vector3(g);
            Vector3[] k =
            {
                new Vector3(a.X, a.Y, a.Z), new Vector3(b.X, a.Y, a.Z), new Vector3(b.X, a.Y, b.Z), new Vector3(a.X, a.Y, b.Z),
                new Vector3(a.X, b.Y, a.Z), new Vector3(b.X, b.Y, a.Z), new Vector3(b.X, b.Y, b.Z), new Vector3(a.X, b.Y, b.Z)
            };
            int[] e = { 0, 1, 1, 2, 2, 3, 3, 0, 4, 5, 5, 6, 6, 7, 7, 4, 0, 4, 1, 5, 2, 6, 3, 7 };
            var lines = new VertexPositionColor[e.Length];
            for (int i = 0; i < e.Length; i++) lines[i] = new VertexPositionColor(k[e[i]], new Color(0, 0, 0, 102));
            var basic = new BasicEffect(_device) { VertexColorEnabled = true, View = _opaque.View, Projection = _opaque.Projection, World = Matrix.Identity };
            foreach (var pass in basic.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.LineList, lines, 0, e.Length / 2);
            }
            basic.Dispose();

            if (stage >= 0 && stage <= 9)
            {
                _dyn.Clear();
                var transform = Matrix.CreateScale(b-a) * Matrix.CreateTranslation(a);
                Geo.TexturedCube(_dyn, transform, Atlas.Uv(BlockAtlas.DestroyStages[stage]), new Color(128, 128, 128));
                // Java's crumbling render type: multiply blend, transparent texels discarded.
                _device.BlendState = Crumble;
                Vector3 oldDiffuse = _cutout.DiffuseColor;
                _cutout.DiffuseColor = Vector3.One;
                _cutout.FogEnabled = false;
                DrawUser(_cutout, Atlas.Texture);
                _cutout.DiffuseColor = oldDiffuse;
                _cutout.FogEnabled = true;
                _device.BlendState = BlendState.Opaque;
            }
        }

        // ------------------------------------------------------------- entities and players

        private void DrawEntities(FrameParams f)
        {
            if (f.Entities == null || f.Entities.Count == 0)
            {
                DrawMobs(f);
                return;
            }
            _dyn.Clear();
            var itemDyn = new List<VertexPositionColorTexture>();
            foreach (var e in f.Entities)
            {
                Vector3 pos = Vector3.Lerp(e.PrevPos, e.Pos, f.Partial);
                if (e is FallingBlockEntity fb)
                {
                    Geo.BlockCube(_dyn, Matrix.CreateTranslation(pos - new Vector3(0.5f, 0, 0.5f)), Blocks.Get(fb.Block), Atlas, Color.White, 0.9f);
                }
                else if (e is ItemEntity ie)
                {
                    // Java ItemEntityRenderer: bob 0.1, spin, block items as 0.25 cubes, flat items as 0.5 sprites.
                    float t = e.Age + f.Partial;
                    float bob = MathF.Sin(t / 10f + ie.Spin) * 0.1f + 0.1f;
                    Matrix spin = Matrix.CreateRotationY(t / 20f + ie.Spin);
                    ItemDef d = ie.Stack.Def;
                    if (d != null && ItemIcons.IsCube(d))
                        Geo.BlockCube(_dyn, Matrix.CreateTranslation(-0.5f, 0, -0.5f) * Matrix.CreateScale(0.25f) * spin * Matrix.CreateTranslation(pos + new Vector3(0, bob, 0)),
                            Blocks.Get(d.PlacesBlock), Atlas, Atlas.TintFor(Blocks.Get(d.PlacesBlock).TintTop, Biome.Plains), 1f);
                    else if (d != null && ItemIcons.HasSprite(d))
                        Geo.Sprite(itemDyn, Matrix.CreateTranslation(-0.5f, 0, 0) * Matrix.CreateScale(0.5f) * spin * Matrix.CreateTranslation(pos + new Vector3(0, bob, 0)),
                            ItemIcons.FlatUv(d), Color.White);
                }
            }
            DrawUser(_cutout, Atlas.Texture);
            if (itemDyn.Count > 0)
            {
                _dyn.AddRange(itemDyn);
                DrawUser(_cutout, ItemIcons.Flat);
                _cutout.Texture = Atlas.Texture;
            }
            DrawArrows(f);
            DrawMobs(f);
        }

        private void DrawArrows(FrameParams f)
        {
            if (_arrow == null) return;
            foreach (var e in f.Entities)
            {
                if (e is not ArrowEntity a) continue;
                Vector3 pos = Vector3.Lerp(e.PrevPos, e.Pos, f.Partial);
                float shake = Math.Max(0f, a.ShakeTicks - f.Partial);
                float wobble = MathHelper.ToRadians(-MathF.Sin(shake * 3f) * shake);
                Matrix m = Matrix.CreateScale(0.9f) * Matrix.CreateRotationZ(wobble) *
                    Matrix.CreateRotationY(MathHelper.PiOver2) * Matrix.CreateRotationX(a.Pitch) *
                    Matrix.CreateRotationY(-a.Yaw) * Matrix.CreateTranslation(pos);
                float level = f.LightAt?.Invoke(pos) ?? 1f;
                Color tint = new Color(level, level, level);
                // Java ArrowModel's two shaft planes and rear cap, using the entity texture.
                var shaft = new Vector3(-12f, -2f, 0f);
                var shaftSize = new Vector3(16f, 4f, 0f);
                Geo.SkinBox(_dyn, Matrix.CreateRotationX(MathHelper.PiOver4) * m, shaft, shaftSize, 0, 0, 32, 32, 0f, tint);
                Geo.SkinBox(_dyn, Matrix.CreateRotationX(3f * MathHelper.PiOver4) * m, shaft, shaftSize, 0, 0, 32, 32, 0f, tint);
                Matrix back = Matrix.CreateScale(0.8f) * Matrix.CreateRotationX(MathHelper.PiOver4) *
                    Matrix.CreateTranslation(-11f / 16f, 0f, 0f) * m;
                Geo.SkinBox(_dyn, back, new Vector3(0f, -2.5f, -2.5f), new Vector3(0f, 5f, 5f), 0, 0, 32, 32, 0f, tint);
            }
            if (_dyn.Count > 0) { DrawUser(_skinFx, _arrow); _skinFx.Texture = _skin; }
        }

        private void DrawMobs(FrameParams f)
        {
            if (f.Mobs == null || f.Mobs.Count == 0) return;
            float far2 = (f.ViewRadius * 16f + 16f) * (f.ViewRadius * 16f + 16f);
            _skinFx.DiffuseColor = Vector3.One;
            foreach (MobKind kind in Enum.GetValues(typeof(MobKind)))
            {
                if (kind >= MobKind.Wolf) continue;
                var info = MobInfo.Of(kind);
                Texture2D tex = MobTex(info.Texture);
                if (tex == null) continue;
                bool any = false;
                foreach (var m in f.Mobs)
                {
                    if (m.Kind != kind || Vector3.DistanceSquared(m.Pos, f.Eye) > far2) continue;
                    any = true;
                    MobModels.Build(_dyn, m, f.Partial, LightColor(f, m), texture: tex);
                }
                if (!any) continue;
                DrawUser(_skinFx, tex);

                if (kind == MobKind.Sheep && MobTex("entity/sheep/sheep_wool") is Texture2D wool)
                {
                    foreach (var m in f.Mobs)
                        if (m.Kind == kind && !m.Sheared && Vector3.DistanceSquared(m.Pos, f.Eye) <= far2)
                            MobModels.Build(_dyn, m, f.Partial, LightColor(f, m), wool: true, texture: wool);
                    DrawUser(_skinFx, wool);
                }
                if (kind == MobKind.Spider && MobTex("entity/spider/spider_eyes") is Texture2D eyes)
                {
                    foreach (var m in f.Mobs)
                        if (m.Kind == kind && Vector3.DistanceSquared(m.Pos, f.Eye) <= far2)
                            MobModels.Build(_dyn, m, f.Partial, Color.White, texture: eyes);
                    var ob = _device.BlendState;
                    var od = _device.DepthStencilState;
                    _device.BlendState = BlendState.Additive;
                    _device.DepthStencilState = DepthStencilState.DepthRead;
                    _plain.DiffuseColor = Vector3.One;
                    DrawUser(_plain, eyes);
                    _device.BlendState = ob;
                    _device.DepthStencilState = od;
                }
                if (kind == MobKind.Stray && MobTex("entity/skeleton/stray_overlay") is Texture2D cloak)
                {
                    foreach (var m in f.Mobs)
                        if (m.Kind == kind && Vector3.DistanceSquared(m.Pos, f.Eye) <= far2)
                            MobModels.Build(_dyn, m, f.Partial, LightColor(f, m), texture: cloak, inflate: 0.25f);
                    DrawUser(_skinFx, cloak);
                }
            }
            DrawNewMobModels(f,far2);
            DrawSkeletonBows(f, far2);
        }

        private void DrawSkeletonBows(FrameParams f, float farSquared)
        {
            for (int stage = 0; stage < _bows.Length; stage++)
            {
                if (_bowMesh[stage] == null) continue;
                foreach (var mob in f.Mobs)
                {
                    if (mob.Kind is not (MobKind.Skeleton or MobKind.Stray or MobKind.Bogged) || mob.DeathTime != 0 || Vector3.DistanceSquared(mob.Pos, f.Eye) > farSquared) continue;
                    int pull = mob.BowPullTicks;
                    // bow.json uses thresholds 0.65 and 0.9 of the 20-tick draw.
                    int model = pull < 0 ? 0 : pull < 13 ? 1 : pull < 18 ? 2 : 3;
                    if (stage != model) continue;
                    Matrix hand = MobModels.SkeletonHand(mob, f.Partial);
                    Color light = LightColor(f, mob);
                    foreach (var v in _bowMesh[stage])
                    {
                        byte shade = (byte)(v.Color.R * light.R / 255);
                        _dyn.Add(new VertexPositionColorTexture(Vector3.Transform(v.Position, hand), new Color(shade, shade, shade), v.TextureCoordinate));
                    }
                }
                DrawUser(_skinFx, _bows[stage]);
            }
        }

        private static Color LightColor(FrameParams f, Mob m)
        {
            float l = f.LightAt?.Invoke(m.Pos + new Vector3(0, m.Info.Height * 0.5f, 0)) ?? 1f;
            byte b = (byte)(255 * MathHelper.Clamp(l, 0.12f, 1f));
            return new Color(b, b, b);
        }

        private void DrawThirdPerson(FrameParams f)
        {
            _dyn.Clear();
            PlayerModel.Build(_dyn, f.Pose);
            _skinFx.Texture = _skin;
            DrawUser(_skinFx, _skin);
            DrawHeldThirdPerson(f);
        }

        private void DrawHeldThirdPerson(FrameParams f)
        {
            ItemDef d = f.Held.Def;
            if (d == null) return;
            _dyn.Clear();
            Matrix hand = PlayerModel.RightHand(f.Pose);
            if (ItemIcons.IsCube(d))
            {
                Geo.BlockCube(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, -0.5f) * Matrix.CreateScale(0.25f) * Matrix.CreateTranslation(0, -0.1f, -0.1f) * hand,
                    Blocks.Get(d.PlacesBlock), Atlas, Atlas.TintFor(Blocks.Get(d.PlacesBlock).TintTop, Biome.Plains), f.Pose.Light);
                DrawUser(_cutout, Atlas.Texture);
            }
            else if (ItemIcons.HasSprite(d))
            {
                Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.2f, 0) * Matrix.CreateScale(0.55f) * Matrix.CreateRotationY(MathHelper.PiOver2)
                                 * Matrix.CreateRotationX(-MathHelper.PiOver2 * 0.6f) * Matrix.CreateTranslation(0, -0.1f, -0.05f) * hand, ItemIcons.FlatUv(d), Color.White);
                DrawUser(_cutout, ItemIcons.Flat);
                _cutout.Texture = Atlas.Texture;
            }
        }

        private static Color WeatherColor(FrameParams f, Color natural)
        {
            Color wet = Color.Lerp(natural, new Color(natural.R * 0.53f / 255f, natural.G * 0.68f / 255f,
                natural.B * 0.74f / 255f), f.Precipitation);
            return f.LightningFlash > 0 ? Color.Lerp(wet, new Color(197, 208, 233), f.LightningFlash * 0.11f) : wet;
        }

        private void DrawWeatherAndExperience(VoxelWorld world, FrameParams f, Matrix view, Matrix projection, Vector3 camera)
        {
            _dyn.Clear();
            Matrix facing = Matrix.Invert(view);
            facing.Translation = Vector3.Zero;
            var uv = new Vector4(0f, 0f, 1f, 1f);
            if (f.ExperienceMotes != null)
            {
                foreach (var mote in f.ExperienceMotes)
                {
                    if (mote.Dimension != (f.End ? 2 : f.Nether ? 1 : 0) || Vector3.DistanceSquared(camera, mote.Position) > 64f * 64f) continue;
                    float pulse = 0.5f + 0.5f * MathF.Sin(f.Time * 7f + mote.Points);
                    Vector3 center = mote.Position + new Vector3(0f, pulse * 0.055f, 0f);
                    Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0f) * Matrix.CreateScale(0.16f + pulse * 0.05f)
                        * Matrix.CreateRotationZ(MathHelper.PiOver4) * facing * Matrix.CreateTranslation(center),
                        uv, new Color(0.62f + pulse * 0.15f, 0.94f, 0.34f, 0.88f));
                }
            }

            if (f.Entities != null)
                foreach (var entity in f.Entities)
                {
                    if(entity is ThrowingPotion bottle)
                    {
                        Vector3 p=Vector3.Lerp(bottle.PrevPos,bottle.Pos,f.Partial);
                        if(Vector3.DistanceSquared(camera,p)>60*60) continue;
                        Color hue=bottle.Payload<0?new Color(183,216,249):new Color(177,122,213);
                        Geo.Sprite(_dyn,Matrix.CreateTranslation(-.5f,-.5f,0)*Matrix.CreateScale(.18f)
                            *Matrix.CreateRotationZ(f.Time*6f)*facing*Matrix.CreateTranslation(p),uv,hue);
                        continue;
                    }
                    if(entity is AdventureBolt bolt)
                    {
                        Vector3 boltAt=Vector3.Lerp(bolt.PrevPos,bolt.Pos,f.Partial);
                        if(Vector3.DistanceSquared(camera,boltAt)>65*65) continue;
                        Color color=bolt.Effect switch
                        {
                            "levitation"=>new Color(220,177,235),"dragon_breath"=>new Color(178,83,213),
                            "trident"=>Color.Aquamarine,"evoker_fangs"=>Color.Wheat,_=>Color.MediumSeaGreen
                        };
                        Geo.Sprite(_dyn,Matrix.CreateTranslation(-.5f,-.5f,0)*Matrix.CreateScale(.18f)
                            *Matrix.CreateRotationZ(f.Time*4f)*facing*Matrix.CreateTranslation(boltAt),uv,color);
                        continue;
                    }
                    if (entity is not PhasePearl pearl || Vector3.DistanceSquared(pearl.Pos, camera) > 64f * 64f) continue;
                    Vector3 at = Vector3.Lerp(pearl.PrevPos, pearl.Pos, f.Partial);
                    Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0) * Matrix.CreateScale(0.2f)
                        * Matrix.CreateRotationZ(f.Time * 5f) * facing * Matrix.CreateTranslation(at), uv, new Color(91, 238, 187));
                }

            if (f.Mobs != null)
                foreach (var mob in f.Mobs)
                {
                    if (mob.Kind != MobKind.Enderman || mob.Dead || Vector3.DistanceSquared(camera, mob.Pos) > 45f * 45f) continue;
                    for (int i = 0; i < (mob.TeleportTicks > 0 ? 13 : 5); i++)
                    {
                        float t = f.Time * (1.2f + i * 0.09f) + i * 2.1f;
                        Vector3 center = i >= 5 && (i & 1) == 0 ? mob.LastTeleport : mob.Pos;
                        center += new Vector3(MathF.Cos(t) * (0.34f + (i % 3) * 0.16f), (t % 1f) * 2.9f, MathF.Sin(t) * 0.5f);
                        Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0) * Matrix.CreateScale(i >= 5 ? 0.073f : 0.042f)
                            * Matrix.CreateRotationZ(t) * facing * Matrix.CreateTranslation(center), uv, new Color(0.74f, 0.38f, 0.94f, 0.68f));
                    }
                }

            if (f.Precipitation > 0f && !f.Underwater && !f.InLava && !f.Nether)
            {
                int cx = (int)MathF.Floor(camera.X), cz = (int)MathF.Floor(camera.Z);
                for (int dz = -10; dz <= 10; dz++)
                for (int dx = -10; dx <= 10; dx++)
                {
                    int radius = dx * dx + dz * dz;
                    if (radius > 110 || radius < 2) continue;
                    int x = cx + dx, z = cz + dz;
                    int floor = world.HeightAt(x, z);
                    if (floor <= 0 || floor > camera.Y + 8) continue;
                    int mode = global::TerrariaVoxel_Dev.Integration.VoxelGame.PrecipitationType(world.BiomeAt(x, z), floor);
                    if (mode == 0) continue;
                    bool snow = mode == 2;
                    float seed = Hash.Rand(x, 42, z, 769);
                    float alpha = f.Precipitation * (1f - radius / 125f) * (snow ? 0.82f : 0.55f);
                    for (int drop = 0; drop < (snow ? 2 : 3); drop++)
                    {
                        float travel = f.Time * (snow ? 1.25f : 8.5f) + seed * 14f + drop * 5.5f;
                        float y = (float)Math.Floor(camera.Y) + 8f - travel % 18f;
                        if (y < floor) continue;
                        Vector3 pos = new(x + 0.15f + seed * 0.65f + (snow ? 0.16f * MathF.Sin(travel + drop) : 0f),
                            y, z + 0.1f + Hash.Rand(x, drop, z, 554) * 0.8f);
                        Matrix transform = Matrix.CreateTranslation(-0.5f, 0, 0)
                            * Matrix.CreateScale(snow ? 0.045f : 0.017f, snow ? 0.052f : 0.55f, 1f)
                            * Matrix.CreateRotationY(f.Yaw) * Matrix.CreateTranslation(pos);
                        Color color = snow ? new Color(0.92f, 0.97f, 1f, alpha) : new Color(0.63f, 0.76f, 0.90f, alpha);
                        Geo.Sprite(_dyn, transform, uv, color);
                    }
                }
            }

            if (_dyn.Count == 0) return;
            _plain.World = Matrix.Identity; _plain.View = view; _plain.Projection = projection;
            _plain.DiffuseColor = Vector3.One;
            _device.BlendState = BlendState.NonPremultiplied;
            _device.DepthStencilState = DepthStencilState.DepthRead;
            DrawUser(_plain, _white);
        }

        private void DrawBeaconBeams(VoxelWorld world,Matrix view,Matrix projection,Vector3 camera)
        {
            _dyn.Clear();
            Vector4 uv=new(0,0,1,1);
            foreach(var chunk in world.Columns)
            {
                if(Math.Abs(chunk.CX*16+8-camera.X)>95||Math.Abs(chunk.CZ*16+8-camera.Z)>95) continue;
                foreach(var cell in chunk.Devices())
                {
                    if(Blocks.Get(world.GetBlock(cell.X,cell.Y,cell.Z)).Name!="beacon"||
                        world.GetMeta(cell.X,cell.Y,cell.Z)==0||world.HeightAt(cell.X,cell.Z)>cell.Y+1) continue;
                    Vector3 at=cell.ToVector3()+new Vector3(.5f,.72f,.5f);
                    Color color=new(151,216,241,104);
                    foreach(float turn in new[]{0f,MathHelper.PiOver2})
                        Geo.Sprite(_dyn,Matrix.CreateTranslation(-.5f,0,0)*Matrix.CreateScale(.39f,93f,1f)
                            *Matrix.CreateRotationY(turn)*Matrix.CreateTranslation(at),uv,color);
                }
            }
            if(_dyn.Count==0)return;
            _plain.World=Matrix.Identity;_plain.View=view;_plain.Projection=projection;
            _plain.DiffuseColor=Vector3.One;
            _device.BlendState=BlendState.NonPremultiplied;
            _device.DepthStencilState=DepthStencilState.DepthRead;
            DrawUser(_plain,_white);
        }

        private void DrawBlockChips(FrameParams f, Matrix view, Vector3 camera)
        {
            if (f.Chips == null || f.Chips.Count == 0) return;
            _dyn.Clear();
            Matrix facing = Matrix.Invert(view);
            facing.Translation = Vector3.Zero;
            foreach (var chip in f.Chips)
            {
                Vector3 pos = chip.Position + chip.Velocity * f.Partial;
                if (Vector3.DistanceSquared(camera, pos) > 48f * 48f) continue;
                Vector4 uv = Atlas.ChipUv(chip.Texture, chip.U, chip.V);
                float light = Math.Clamp(f.LightAt?.Invoke(pos) ?? 1f, 0.12f, 1f);
                Color color = Atlas.TintFor(chip.Tint, chip.Biome) * (light*.6f);
                color.A = 255;
                Geo.Sprite(_dyn, Matrix.CreateTranslation(-0.5f, -0.5f, 0)
                    * Matrix.CreateScale(chip.Size)
                    * facing * Matrix.CreateTranslation(pos), uv, color);
            }
            if (_dyn.Count == 0) return;
            _device.DepthStencilState = DepthStencilState.Default;
            _device.BlendState = BlendState.Opaque;
            DrawUser(_cutout, Atlas.Texture);
        }

        private void DrawFirstPerson(FrameParams f, float aspect)
        {
            Matrix proj = Matrix.CreatePerspectiveFieldOfView(MathHelper.ToRadians(70f), aspect, 0.01f, 10f);
            Matrix bob = Matrix.CreateRotationZ(f.BobRoll * 0.5f) * Matrix.CreateTranslation(f.BobX * 0.5f, f.BobY * 0.5f, 0);
            float l = MathHelper.Clamp(f.Pose.Light, 0.2f, 1f);
            byte lb = (byte)(255 * l);
            Color light = new Color(lb, lb, lb);
            _device.DepthStencilState = DepthStencilState.Default;
            _device.BlendState = BlendState.NonPremultiplied;

            foreach (IEffectMatrices e in new IEffectMatrices[] { _skinFx, _cutout })
            {
                e.World = Matrix.Identity; e.View = bob; e.Projection = proj;
            }
            _skinFx.FogEnabled = false; _cutout.FogEnabled = false;

            // Regular Java item rendering draws the held model. The empty-hand branch draws the arm.
            ItemDef d = f.Held.Def;
            _dyn.Clear();
            if (d == null || !ItemIcons.IsCube(d) && !ItemIcons.HasSprite(d))
            {
                PlayerModel.FirstPersonArm(_dyn, f.SwingProgress, f.EquipProgress, light);
                DrawUser(_skinFx, _skin);
            }
            else
            {
                bool block = ItemIcons.IsCube(d);
                Matrix m = PlayerModel.FirstPersonItem(f.SwingProgress, f.EquipProgress, f.EatingProgress, block);
                _dyn.Clear();
                if (block)
                {
                    Geo.BlockCube(_dyn, m, Blocks.Get(d.PlacesBlock), Atlas, Atlas.TintFor(Blocks.Get(d.PlacesBlock).TintTop, Biome.Plains), l);
                    DrawUser(_cutout, Atlas.Texture);
                }
                else
                {
                    if (d.Name=="crossbow" && (f.CrossbowProgress>0f || f.Held.Payload>0))
                    {
                        string stage = f.Held.Payload>0 ? (Items.Get(f.Held.Payload)?.Name=="firework_rocket"?"crossbow_firework":"crossbow_arrow")
                            : "crossbow_pulling_" + Math.Clamp((int)(f.CrossbowProgress*3f),0,2);
                        if(Pack.JavaIfExists("item/"+stage) is Texture2D state)
                        {
                            if(!_weaponStages.TryGetValue(stage,out var mesh))
                                _weaponStages[stage]=mesh=Geo.GeneratedItem(state);
                            Matrix pose=m*Matrix.CreateTranslation(-.12f,.024f,.08f);
                            foreach(var vertex in mesh)
                                _dyn.Add(new VertexPositionColorTexture(Vector3.Transform(vertex.Position,pose),light,vertex.TextureCoordinate));
                            DrawUser(_cutout,state);
                            _cutout.Texture=Atlas.Texture;
                            _skinFx.FogEnabled=true;
                            _cutout.FogEnabled=true;
                            return;
                        }
                    }
                    if (d.Name == "bow" && f.BowProgress > 0f)
                    {
                        int stage = f.BowProgress > 0.85f ? 3 : f.BowProgress > 0.52f ? 2 : 1;
                        if (_bowMesh[stage] != null)
                        {
                            Matrix pose = m * Matrix.CreateTranslation(-0.18f * f.BowProgress, 0.035f, 0.07f * f.BowProgress);
                            foreach (var v in _bowMesh[stage])
                                _dyn.Add(new VertexPositionColorTexture(Vector3.Transform(v.Position, pose), light, v.TextureCoordinate));
                            DrawUser(_cutout, _bows[stage]);
                            _cutout.Texture = Atlas.Texture;
                            _skinFx.FogEnabled = true; _cutout.FogEnabled = true;
                            return;
                        }
                    }

                    var texture = d.Texture == null ? null : Pack.JavaIfExists("item/" + d.Texture);
                    if (texture != null && (d.Tool != ToolType.None || d.Durability > 0 || d.Nutrition > 0))
                    {
                        if (!_heldMeshes.TryGetValue(d.Id, out var mesh))
                            _heldMeshes[d.Id] = mesh = Geo.GeneratedItem(texture);
                        foreach (var vertex in mesh)
                            _dyn.Add(new VertexPositionColorTexture(Vector3.Transform(vertex.Position, m), light, vertex.TextureCoordinate));
                        DrawUser(_cutout, texture);
                    }
                    else
                    {
                        Geo.Sprite(_dyn, m, ItemIcons.FlatUv(d), light);
                        DrawUser(_cutout, ItemIcons.Flat);
                    }
                }
            }
            _cutout.Texture = Atlas.Texture;
            _skinFx.FogEnabled = true; _cutout.FogEnabled = true;
        }

        public void Dispose()
        {
            foreach (var g in _gpu.Values) g.Release();
            _white.Dispose();
            _gpu.Clear();
            _target?.Dispose();
            _inventoryAvatar?.Dispose();
            Atlas.Dispose();
            ItemIcons.Dispose();
            _opaque.Dispose(); _translucent.Dispose(); _plain.Dispose(); _color.Dispose(); _cutout.Dispose(); _skinFx.Dispose();
            _sb.Dispose();
            Pack.Dispose();
        }
    }
}
