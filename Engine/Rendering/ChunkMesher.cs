using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public sealed class MeshData
    {
        public readonly List<VertexPositionColorTexture> V = new List<VertexPositionColorTexture>();
        public readonly List<int> I = new List<int>();
        public bool Empty => I.Count == 0;
        public void Clear() { V.Clear(); I.Clear(); }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color ca, Color cb, Color cc, Color cd,
            Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, bool flip = false)
        {
            int s = V.Count;
            V.Add(new VertexPositionColorTexture(a, ca, ua));
            V.Add(new VertexPositionColorTexture(b, cb, ub));
            V.Add(new VertexPositionColorTexture(c, cc, uc));
            V.Add(new VertexPositionColorTexture(d, cd, ud));
            if (!flip) { I.Add(s); I.Add(s + 1); I.Add(s + 2); I.Add(s); I.Add(s + 2); I.Add(s + 3); }
            else { I.Add(s + 1); I.Add(s + 2); I.Add(s + 3); I.Add(s + 1); I.Add(s + 3); I.Add(s); }
        }
    }

    /// <summary>Builds the three render layers (opaque, cutout, translucent) of one 16^3 section.</summary>
    public sealed class ChunkMesher
    {
        private readonly BlockAtlas _atlas;
        public readonly MeshData Opaque = new MeshData(), Cutout = new MeshData(), Translucent = new MeshData();
        private readonly List<VertexPositionColorTexture> _box = new();
        private readonly float[] _ao = new float[4];
        private readonly int[] _aoLevel = new int[4];

        public readonly List<Point3> Containers = new();
        private readonly bool _containerModels;
        public ChunkMesher(BlockAtlas atlas, bool containerModels = false)
        {
            _atlas = atlas;
            _containerModels = containerModels;
        }

        // Face table: normal, tangent U, tangent V, java shade.
        private static readonly (Point3 n, Point3 u, Point3 v, float shade)[] Faces =
        {
            (new Point3(0, 1, 0), new Point3(1, 0, 0), new Point3(0, 0, 1), 1.0f),   // up
            (new Point3(0, -1, 0), new Point3(1, 0, 0), new Point3(0, 0, 1), 0.7f),  // down
            (new Point3(0, 0, -1), new Point3(1, 0, 0), new Point3(0, 1, 0), 0.84f),  // north
            (new Point3(0, 0, 1), new Point3(1, 0, 0), new Point3(0, 1, 0), 0.84f),   // south
            (new Point3(-1, 0, 0), new Point3(0, 0, 1), new Point3(0, 1, 0), 0.74f),  // west
            (new Point3(1, 0, 0), new Point3(0, 0, 1), new Point3(0, 1, 0), 0.74f),   // east
        };

        private static readonly float[] AoCurve = { 0.7f, 0.8f, 0.9f, 1f };

        public void Build(VoxelWorld w, ChunkColumn col, int section)
        {
            Opaque.Clear(); Cutout.Clear(); Translucent.Clear(); Containers.Clear();
            int bx = col.CX * 16, bz = col.CZ * 16, by = section * 16;

            Span<BoundingBox> shapes = stackalloc BoundingBox[2];
            for (int ly = 0; ly < 16; ly++)
            for (int lz = 0; lz < 16; lz++)
            for (int lx = 0; lx < 16; lx++)
            {
                int y = by + ly;
                ushort id = col.Get(lx, y, lz);
                if (id == 0) continue;
                BlockDef d = Blocks.Get(id);
                int x = bx + lx, z = bz + lz;
                Biome biome = col.BiomeAt(lx, lz);

                if (d.StorageBox && _containerModels) { Containers.Add(new Point3(x,y,z)); continue; }
                switch (d.Layer)
                {
                    case RenderLayer.None:
                        break;
                    case RenderLayer.Cross:
                        CrossBlock(w, d, x, y, z, biome);
                        if (d.AquaticPlant) Liquid(w, Blocks.Get(B.Water), B.Water, x, y, z, 0, biome);
                        break;
                    case RenderLayer.Liquid:
                        Liquid(w, d, id, x, y, z, col.GetMeta(lx, y, lz), biome);
                        break;
                    default:
                        if (d.StorageBox || d.Slab || d.Stairs)
                        {
                            _box.Clear();
                            int count = w.BlockBoxes(x,y,z,shapes,true);
                            for (int part = 0; part < count; part++)
                            {
                                var shape = shapes[part];
                                Geo.BlockCube(_box, Matrix.CreateScale(shape.Max-shape.Min)*Matrix.CreateTranslation(shape.Min),
                                    d,_atlas,Color.White,Light(w,x,y,z));
                            }
                            foreach (var vertex in _box)
                            {
                                Opaque.I.Add(Opaque.V.Count);
                                Opaque.V.Add(vertex);
                            }
                        }
                        else CubeBlock(w, d, id, x, y, z, biome);
                        break;
                }
            }
        }

        private float Light(VoxelWorld w, int x, int y, int z)
        {
            float sky = WorldLight.Sky(w, x, y, z) / 15f;
            float block = WorldLight.Block(w, x, y, z) / 15f;
            // Evaluate Java's lightmap brightness curve for the cached block-light channel.
            float brightness = block / (4f - 3f * block);
            return MathHelper.Clamp(0.18f + 0.82f * sky / (4f - 3f * sky) + 1.4f * brightness, 0f, 1f);
        }

        private bool Occludes(VoxelWorld w, ushort self, BlockDef selfDef, int x, int y, int z)
        {
            if (y < 0) return true;
            if (y >= ChunkColumn.Height) return false;
            var col = w.GetColumn(x >> 4, z >> 4);
            if (col == null) return true; // unloaded: hide border faces until the neighbour arrives
            ushort n = col.Get(x & 15, y, z & 15);
            if (n == 0) return false;
            BlockDef nd = Blocks.Get(n);
            if (nd.IsOpaqueCube) return true;
            if ((self == B.Ice || selfDef.Name == "frosted_ice") &&
                (n == B.Ice || nd.Name == "frosted_ice")) return true;
            if (n == self && (selfDef.Layer == RenderLayer.Cutout && self == B.Glass || selfDef.Layer == RenderLayer.Translucent)) return true;
            return false;
        }

        private static bool AoSolid(VoxelWorld w, int x, int y, int z) => Blocks.IsOpaque(w.GetBlock(x, y, z));

        private void CubeBlock(VoxelWorld w, BlockDef d, ushort id, int x, int y, int z, Biome biome)
        {
            MeshData target = d.Layer == RenderLayer.Translucent ? Translucent : d.Layer == RenderLayer.Cutout ? Cutout : Opaque;
            bool opened=(w.GetMeta(x,y,z)&8)!=0;
            if(d.Name.EndsWith("_trapdoor",StringComparison.Ordinal)&&opened)
            {
                var panelUv=_atlas.Uv(d.TexTop);
                Vector3 p=new(x,y,z+.05f);
                Color c=Scale(Color.White,Light(w,x,y,z));
                target.Quad(p,p+Vector3.UnitX,p+Vector3.UnitX+Vector3.UnitY,p+Vector3.UnitY,c,c,c,c,
                    new Vector2(panelUv.X,panelUv.Y+panelUv.W),new Vector2(panelUv.X+panelUv.Z,panelUv.Y+panelUv.W),
                    new Vector2(panelUv.X+panelUv.Z,panelUv.Y),new Vector2(panelUv.X,panelUv.Y));
                return;
            }
            if(d.Name=="conduit")
            {
                _box.Clear();
                Geo.BlockCube(_box,Matrix.CreateScale(.42f)*Matrix.CreateTranslation(x+.29f,y+.29f,z+.29f),
                    d,_atlas,Color.White,.92f);
                foreach(var vertex in _box) { target.I.Add(target.V.Count); target.V.Add(vertex); }
                return;
            }
            bool useAo = d.Layer == RenderLayer.Opaque || d.Layer == RenderLayer.Cutout;
            // Cactus is inset by 1px on the sides in Java.
            float inset = id == B.Cactus ? 1f / 16f : 0f;
            bool snow = d.Name == "snow";
            bool ice = id == B.Ice || d.Name == "frosted_ice";
            float height = snow ? (1 + (w.GetMeta(x, y, z) & 7)) / 8f : d.Name switch
            {
                "end_portal_frame"=>.82f,"enchanting_table"=>.75f,"sculk_sensor" or "sculk_shrieker"=>.52f,
                _=>d.Name.EndsWith("_trapdoor",StringComparison.Ordinal)?.1875f:1f
            };

            for (int f = 0; f < 6; f++)
            {
                var (n, u, v, shade) = Faces[f];
                int nx = x + n.X, ny = y + n.Y, nz = z + n.Z;
                float baseHeight = 0f;
                ushort neighbor = w.GetBlock(nx, ny, nz);
                if (snow && f >= 2 && Blocks.Get(neighbor).Name == "snow")
                    baseHeight = (1 + (w.GetMeta(nx, ny, nz) & 7)) / 8f;
                if (ice && Blocks.ContainsWater(neighbor))
                {
                    if (f == 1) continue;
                    if (f >= 2) baseHeight = w.FluidSurface(B.Water, nx, ny, nz, w.GetFluidLevel(nx, ny, nz));
                }
                if (baseHeight >= height) continue;
                if (inset == 0f || n.Y != 0)
                    if (Occludes(w, id, d, nx, ny, nz)) continue;

                string tex = f == 0 ? d.TexTop : f == 1 ? d.TexBottom : (f == 2 && d.TexFront != d.TexSide ? d.TexFront : d.TexSide);
                if (d.Name == "frosted_ice") tex = "frosted_ice_" + (w.GetMeta(x, y, z) & 3);
                if ((id == B.Grass || id == B.SnowyGrass) && f > 1 && Blocks.Get(w.GetBlock(x, y + 1, z)).Name is ("snow" or "snow_block" or "powder_snow")) tex = "grass_block_snow";
                Tint tint = f == 0 ? d.TintTop : f == 1 && !d.IsFoliageTinted ? Tint.None : d.TintSide;
                if (id == B.Grass && f > 1) tint = Tint.None; // side overlay is pre-tinted in the atlas
                Color tintC = tint == Tint.None ? Color.White : _atlas.TintFor(tint, biome);
                float light = Light(w, nx, ny, nz);
                Vector4 uv = _atlas.Uv(tex);
                Color Surface(float shadeAtVertex)
                {
                    Color color = Scale(tintC, shadeAtVertex);
                    if (ice) color.A = 222;
                    return color;
                }

                // Corner positions on the face plane.
                Vector3 basePos = new Vector3(x, y, z);
                if (n.X > 0 || n.Y > 0 || n.Z > 0) basePos += new Vector3(n.X, n.Y, n.Z);
                Vector3 U = new Vector3(u.X, u.Y, u.Z), V = new Vector3(v.X, v.Y, v.Z), N = new Vector3(n.X, n.Y, n.Z);
                if (inset > 0f && n.Y == 0) basePos -= N * inset;

                float[] ao = _ao;
                int[] aoLevel = _aoLevel;
                for (int k = 0; k < 4; k++)
                {
                    int cu = (k == 1 || k == 2) ? 1 : -1;
                    int cv = (k >= 2) ? 1 : -1;
                    if (!useAo) { ao[k] = light * shade; aoLevel[k] = 3; continue; }
                    bool s1 = AoSolid(w, nx + u.X * cu, ny + u.Y * cu, nz + u.Z * cu);
                    bool s2 = AoSolid(w, nx + v.X * cv, ny + v.Y * cv, nz + v.Z * cv);
                    bool cn = AoSolid(w, nx + u.X * cu + v.X * cv, ny + u.Y * cu + v.Y * cv, nz + u.Z * cu + v.Z * cv);
                    int level = s1 && s2 ? 0 : 3 - ((s1 ? 1 : 0) + (s2 ? 1 : 0) + (cn ? 1 : 0));
                    aoLevel[k] = level;
                    float sideU = s1 ? light : Light(w, nx + u.X * cu, ny + u.Y * cu, nz + u.Z * cu);
                    float sideV = s2 ? light : Light(w, nx + v.X * cv, ny + v.Y * cv, nz + v.Z * cv);
                    float corner = cn || s1 && s2 ? light :
                        Light(w, nx + u.X * cu + v.X * cv, ny + u.Y * cu + v.Y * cv, nz + u.Z * cu + v.Z * cv);
                    ao[k] = (light + sideU + sideV + corner) * 0.25f * shade * AoCurve[level];
                }

                Vector3 p0 = basePos, p1 = basePos + U, p2 = basePos + U + V, p3 = basePos + V;
                if (height < 1f)
                {
                    p0.Y = y + (p0.Y - y) * height;
                    p1.Y = y + (p1.Y - y) * height;
                    p2.Y = y + (p2.Y - y) * height;
                    p3.Y = y + (p3.Y - y) * height;
                }
                if (baseHeight > 0f) p0.Y = p1.Y = y + baseHeight;
                if (inset > 0f && n.Y != 0)
                {
                    // shrink top/bottom of cactus
                    Vector3 shrinkU = U * inset, shrinkV = V * inset;
                    p0 += shrinkU + shrinkV; p1 += -shrinkU + shrinkV; p2 += -shrinkU - shrinkV; p3 += shrinkU - shrinkV;
                }

                // Texture orientation: sides use V (up) as image-up; top/bottom map U->u, V->v.
                Vector2 t0, t1, t2, t3;
                if (n.Y != 0)
                {
                    t0 = new Vector2(uv.X, uv.Y); t1 = new Vector2(uv.X + uv.Z, uv.Y);
                    t2 = new Vector2(uv.X + uv.Z, uv.Y + uv.W); t3 = new Vector2(uv.X, uv.Y + uv.W);
                }
                else
                {
                    bool mirror = n.X < 0 || n.Z > 0;
                    float ua = mirror ? uv.X + uv.Z : uv.X, ub = mirror ? uv.X : uv.X + uv.Z;
                    t0 = new Vector2(ua, uv.Y + uv.W); t1 = new Vector2(ub, uv.Y + uv.W);
                    t2 = new Vector2(ub, uv.Y); t3 = new Vector2(ua, uv.Y);
                }

                bool flip = aoLevel[0] + aoLevel[2] < aoLevel[1] + aoLevel[3];
                target.Quad(p0, p1, p2, p3, Surface(ao[0]), Surface(ao[1]), Surface(ao[2]), Surface(ao[3]),
                    t0, t1, t2, t3, flip);
            }
            if(d.Name=="end_portal_frame" && (w.GetMeta(x,y,z)&4)!=0)
            {
                Vector4 uv=_atlas.Uv("end_socket");
                Vector3 p=new(x+.19f,y+.834f,z+.19f);
                Vector3 u=Vector3.UnitX*.62f,v=Vector3.UnitZ*.62f;
                Color c=Color.White;
                Cutout.Quad(p,p+u,p+u+v,p+v,c,c,c,c,new Vector2(uv.X,uv.Y),new Vector2(uv.X+uv.Z,uv.Y),
                    new Vector2(uv.X+uv.Z,uv.Y+uv.W),new Vector2(uv.X,uv.Y+uv.W));
            }
        }

        private static Color Scale(Color c, float f)
            => new Color((byte)Math.Clamp(c.R * f, 0, 255), (byte)Math.Clamp(c.G * f, 0, 255), (byte)Math.Clamp(c.B * f, 0, 255), (byte)255);

        private void CrossBlock(VoxelWorld w, BlockDef d, int x, int y, int z, Biome biome)
        {
            if(d.Name=="redstone_wire")
            {
                Vector4 tex=_atlas.Uv(d.TexSide);
                int strength=w.GetMeta(x,y,z)&15;
                Color color=new((byte)(90+strength*11),(byte)(strength*3),(byte)(strength*2));
                Vector3 at=new(x+.06f,y+.022f,z+.36f);
                Vector3 u=Vector3.UnitX*.88f,v=Vector3.UnitZ*.27f;
                Cutout.Quad(at,at+u,at+u+v,at+v,color,color,color,color,new Vector2(tex.X,tex.Y),
                    new Vector2(tex.X+tex.Z,tex.Y),new Vector2(tex.X+tex.Z,tex.Y+tex.W),new Vector2(tex.X,tex.Y+tex.W));
                return;
            }
            if(d.Name=="ladder")
            {
                Vector4 material=_atlas.Uv(d.TexSide);
                Vector3 at=new(x,y,z+.06f), side=Vector3.UnitX;
                if(w.GetBlock(x,y,z-1)==B.Air)
                {
                    if(Blocks.IsSolid(w.GetBlock(x-1,y,z))) { side=Vector3.UnitZ; at=new Vector3(x+.06f,y,z); }
                    else if(Blocks.IsSolid(w.GetBlock(x+1,y,z))) { side=Vector3.UnitZ; at=new Vector3(x+.94f,y,z); }
                    else if(Blocks.IsSolid(w.GetBlock(x,y,z+1))) at.Z=z+.94f;
                }
                Color ladderLight=Scale(Color.White,Light(w,x,y,z));
                Cutout.Quad(at,at+side,at+side+Vector3.UnitY,at+Vector3.UnitY,
                    ladderLight,ladderLight,ladderLight,ladderLight,
                    new Vector2(material.X,material.Y+material.W),new Vector2(material.X+material.Z,material.Y+material.W),
                    new Vector2(material.X+material.Z,material.Y),new Vector2(material.X,material.Y));
                return;
            }
            if (d.Name is "end_portal" or "end_gateway")
            {
                var portalUv = _atlas.Uv(d.TexSide);
                float rise = d.Name == "end_gateway" ? 0.65f : 0.72f;
                Vector3 basePosition = new(x, y + rise, z);
                Color color = new Color(57, 177, 160, 239);
                Translucent.Quad(basePosition, basePosition + Vector3.UnitX, basePosition + Vector3.UnitX + Vector3.UnitZ,
                    basePosition + Vector3.UnitZ, color, color, color, color, new Vector2(portalUv.X, portalUv.Y),
                    new Vector2(portalUv.X + portalUv.Z, portalUv.Y), new Vector2(portalUv.X + portalUv.Z, portalUv.Y + portalUv.W), new Vector2(portalUv.X, portalUv.Y + portalUv.W));
                return;
            }
            if (d.Name == "nether_portal")
            {
                var tex = _atlas.Uv(d.TexSide);
                Vector3 axis = (w.GetMeta(x, y, z) & 1) == 0 ? Vector3.UnitX : Vector3.UnitZ;
                Vector3 p = new Vector3(x, y, z) + (Vector3.UnitX + Vector3.UnitZ - axis) * 0.5f;
                Color hue = new Color(180, 104, 240, 208);
                Translucent.Quad(p, p + axis, p + axis + Vector3.UnitY, p + Vector3.UnitY, hue, hue, hue, hue,
                    new Vector2(tex.X, tex.Y+tex.W), new Vector2(tex.X+tex.Z, tex.Y+tex.W),
                    new Vector2(tex.X+tex.Z, tex.Y), new Vector2(tex.X, tex.Y));
                return;
            }
            string texture = d.Name switch
            {
                "tall_seagrass" when w.GetMeta(x,y,z)==1=>d.TexTop,
                "pointed_dripstone" when w.GetMeta(x,y,z)==1=>"pointed_dripstone_down_tip",
                _=>d.TexSide
            };
            Vector4 uv = _atlas.Uv(texture);
            Color tint = d.TintSide == Tint.None ? Color.White : _atlas.TintFor(d.TintSide, biome);
            float light = Light(w, x, y, z) * (d.Id == B.Torch ? 1.25f : 0.95f);
            Color c = Scale(tint, Math.Min(1f, light));
            // Small deterministic offset like Java's random block model offset for grass.
            float ox = 0, oz = 0;
            if (d.Id == B.ShortGrass || d.Id == B.Dandelion || d.Id == B.Poppy)
            {
                ox = (Hash.Rand(x, 0, z, 77) - 0.5f) * 0.25f;
                oz = (Hash.Rand(x, 1, z, 77) - 0.5f) * 0.25f;
            }
            float s = d.Id == B.Torch ? 0.0f : 0.15f;
            Vector3 b = new Vector3(x + ox, y, z + oz);
            float h = 1f;
            Vector2 tl = new Vector2(uv.X, uv.Y), tr = new Vector2(uv.X + uv.Z, uv.Y), br = new Vector2(uv.X + uv.Z, uv.Y + uv.W), bl = new Vector2(uv.X, uv.Y + uv.W);

            if (d.Id == B.Torch)
            {
                // Two crossed quads shrink nicely into a stick for the torch texture.
                Cutout.Quad(b + new Vector3(0.5f, 0, 0), b + new Vector3(0.5f, 0, 1), b + new Vector3(0.5f, h, 1), b + new Vector3(0.5f, h, 0), c, c, c, c, bl, br, tr, tl);
                Cutout.Quad(b + new Vector3(0, 0, 0.5f), b + new Vector3(1, 0, 0.5f), b + new Vector3(1, h, 0.5f), b + new Vector3(0, h, 0.5f), c, c, c, c, bl, br, tr, tl);
                return;
            }
            Cutout.Quad(b + new Vector3(s, 0, s), b + new Vector3(1 - s, 0, 1 - s), b + new Vector3(1 - s, h, 1 - s), b + new Vector3(s, h, s), c, c, c, c, bl, br, tr, tl);
            Cutout.Quad(b + new Vector3(1 - s, 0, s), b + new Vector3(s, 0, 1 - s), b + new Vector3(s, h, 1 - s), b + new Vector3(1 - s, h, s), c, c, c, c, bl, br, tr, tl);
        }

        public static float FluidHeight(VoxelWorld w, ushort id, int x, int y, int z, byte meta)
            => w.FluidSurface(id, x, y, z, meta);

        private void Liquid(VoxelWorld w, BlockDef d, ushort id, int x, int y, int z, byte meta, Biome biome)
        {
            bool lava = id == B.Lava;
            Color tint = lava ? Color.White : _atlas.TintFor(Tint.Water, biome);
            Vector3 flow = w.FlowDirection(id, x, y, z);
            bool moving = flow.X * flow.X + flow.Z * flow.Z > 0.001f;
            string flowTexture = lava ? "lava_flow" : "water_flow";
            MeshData target = lava ? Opaque : Translucent;
            float Corner(int px, int pz)
            {
                float sum = 0f, weight = 0f;
                for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int sx = px + dx, sz = pz + dz;
                    if (w.GetFluid(sx, y, sz) == id)
                    {
                        float height = FluidHeight(w, id, sx, y, sz, w.GetFluidLevel(sx, y, sz));
                        if (height >= 1f) return y + 1f;
                        float importance = height >= 0.8f ? 10f : 1f;
                        sum += height * importance;
                        weight += importance;
                    }
                    else if (!Blocks.IsSolid(w.GetBlockOrStone(sx, y, sz))) weight++;
                }
                return y + Math.Max(0.02f, sum / Math.Max(1f, weight));
            }

            float nw = Corner(x, z), ne = Corner(x + 1, z);
            float sw = Corner(x, z + 1), se = Corner(x + 1, z + 1);
            float At(Vector3 position) => position.X > x ? position.Z > z ? se : ne : position.Z > z ? sw : nw;

            for (int face = 0; face < 6; face++)
            {
                var (n, u, v, shade) = Faces[face];
                int nx = x + n.X, ny = y + n.Y, nz = z + n.Z;
                ushort nb = w.GetBlock(nx, ny, nz);
                if (w.GetFluid(nx, ny, nz) == id || Blocks.IsOpaque(nb)) continue;
                if (!lava && (nb == B.Ice || Blocks.Get(nb).Name == "frosted_ice")) continue;
                if (face == 1 && Blocks.IsSolid(nb)) continue;
                Color color = Scale(tint, lava ? 1f : Light(w, nx, ny, nz) * shade);
                color.A = lava ? (byte)255 : (byte)200;

                Vector3 pos = new(x + Math.Max(0, n.X), y + Math.Max(0, n.Y), z + Math.Max(0, n.Z));
                Vector3 uAxis = u.ToVector3(), vAxis = v.ToVector3();
                Vector3 p0 = pos, p1 = pos + uAxis, p2 = p1 + vAxis, p3 = pos + vAxis;
                if (face == 0) { p0.Y = At(p0); p1.Y = At(p1); }
                if (face != 1) { p2.Y = At(p2); p3.Y = At(p3); }

                Vector4 uv = _atlas.Uv(n.Y == 0 || face == 0 && moving || meta == 8 ? flowTexture : d.TexTop);
                Vector2 Pixel(float a, float b) => new(uv.X + (0.03125f + a * 0.9375f) * uv.Z,
                    uv.Y + (0.03125f + b * 0.9375f) * uv.W);
                Vector2 t0, t1, t2, t3;
                if (face == 0 && moving)
                {
                    float angle = MathF.Atan2(flow.X, flow.Z), c = MathF.Cos(angle) * 0.34f, s = MathF.Sin(angle) * 0.34f;
                    t0 = Pixel(0.5f - c - s, 0.5f - c + s); t1 = Pixel(0.5f + c - s, 0.5f - c - s);
                    t2 = Pixel(0.5f + c + s, 0.5f + c - s); t3 = Pixel(0.5f - c + s, 0.5f + c + s);
                }
                else if (n.Y != 0)
                {
                    t0 = Pixel(0, 0); t1 = Pixel(1, 0); t2 = Pixel(1, 1); t3 = Pixel(0, 1);
                }
                else
                {
                    t0 = Pixel(0, 1); t1 = Pixel(1, 1); t2 = Pixel(1, 1 - (p2.Y - y)); t3 = Pixel(0, 1 - (p3.Y - y));
                }
                target.Quad(p0, p1, p2, p3, color, color, color, color, t0, t1, t2, t3);
            }
        }
    }
}
