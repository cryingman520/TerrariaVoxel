using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public enum CloudMode { Off, Fast, Fancy }

    internal sealed class CloudMesh
    {
        private const int Grid = 32;
        private const float CellSize = 12f;
        private const float Bottom = 192.33f, Height = 4f;
        private readonly VertexPositionColorTexture[] _plane = new VertexPositionColorTexture[(Grid + 1) * (Grid + 1)];
        private readonly short[] _indices = new short[Grid * Grid * 6];
        private readonly List<(Point position, Point normal)> _edges = new();
        private readonly List<VertexPositionColorTexture> _sides = new();
        private readonly Texture2D _texture;

        internal CloudMesh(Texture2D texture)
        {
            _texture = texture;
            int index = 0;
            for (int z = 0; z < Grid; z++)
            for (int x = 0; x < Grid; x++)
            {
                short a = (short)(x + z * (Grid + 1)), b = (short)(a + 1), c = (short)(a + Grid + 1), d = (short)(c + 1);
                _indices[index++] = a; _indices[index++] = b; _indices[index++] = d;
                _indices[index++] = a; _indices[index++] = d; _indices[index++] = c;
            }
            if (texture == null) return;
            int w = texture.Width, h = texture.Height;
            var pixels = new Color[w * h];
            texture.GetData(pixels);
            bool Solid(int x, int z) => pixels[(x + w) % w + (z + h) % h * w].A >= 10;
            var directions = new[] { new Point(-1, 0), new Point(1, 0), new Point(0, -1), new Point(0, 1) };
            for (int z = 0; z < h; z++)
            for (int x = 0; x < w; x++)
            {
                if (!Solid(x, z)) continue;
                foreach (var n in directions)
                    if (!Solid(x + n.X, z + n.Y)) _edges.Add((new Point(x, z), n));
            }
        }

        internal void Draw(GraphicsDevice device, BasicEffect effect, Vector3 camera, float time, Color cloud, CloudMode mode, int chunks)
        {
            if (_texture == null || mode == CloudMode.Off) return;
            float radius = Math.Clamp(chunks, 2, 128) * 16f;
            float width = _texture.Width * CellSize, length = _texture.Height * CellSize;
            float scrollX = (time * 0.6f) % width, scrollZ = 3.96f;
            float y = camera.Y > Bottom + Height && mode == CloudMode.Fancy ? Bottom + Height : Bottom;
            float span = 2f * radius / Grid;
            Color top = Shade(cloud, camera.Y > Bottom + Height || mode == CloudMode.Fast ? 1f : 0.7f);
            for (int iz = 0; iz <= Grid; iz++)
            for (int ix = 0; ix <= Grid; ix++)
            {
                float x = camera.X - radius + ix * span, z = camera.Z - radius + iz * span;
                Vector3 p = new Vector3(x, y, z);
                _plane[ix + iz * (Grid + 1)] = new VertexPositionColorTexture(p, Fog(top, p, camera, radius),
                    new Vector2((x + scrollX) / width, (z + scrollZ) / length));
            }
            effect.Texture = _texture;
            effect.DiffuseColor = Vector3.One;
            effect.FogEnabled = false;
            device.SamplerStates[0] = SamplerState.PointWrap;
            foreach (var pass in effect.CurrentTechnique.Passes)
            {
                pass.Apply();
                device.DrawUserIndexedPrimitives(PrimitiveType.TriangleList, _plane, 0, _plane.Length, _indices, 0, _indices.Length / 3);
            }

            if (mode == CloudMode.Fancy)
            {
                BuildSides(camera, radius, scrollX, scrollZ, width, length, cloud);
                if (_sides.Count > 0)
                {
                    var vertices = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_sides);
                    // Reuse a GPU submit array across frames.
                    if (_sideBuffer.Length < vertices.Length) _sideBuffer = new VertexPositionColorTexture[vertices.Length + 1024];
                    vertices.CopyTo(_sideBuffer);
                    foreach (var pass in effect.CurrentTechnique.Passes)
                    {
                        pass.Apply();
                        device.DrawUserPrimitives(PrimitiveType.TriangleList, _sideBuffer, 0, vertices.Length / 3);
                    }
                }
            }
            device.SamplerStates[0] = SamplerState.PointClamp;
        }

        private VertexPositionColorTexture[] _sideBuffer = Array.Empty<VertexPositionColorTexture>();

        private void BuildSides(Vector3 camera, float radius, float scrollX, float scrollZ, float width, float length, Color cloud)
        {
            _sides.Clear();
            int minX = (int)MathF.Floor((camera.X - radius + scrollX) / width), maxX = (int)MathF.Floor((camera.X + radius + scrollX) / width);
            int minZ = (int)MathF.Floor((camera.Z - radius + scrollZ) / length), maxZ = (int)MathF.Floor((camera.Z + radius + scrollZ) / length);
            for (int rz = minZ; rz <= maxZ; rz++)
            for (int rx = minX; rx <= maxX; rx++)
            foreach (var (p, n) in _edges)
            {
                float x = rx * width + p.X * CellSize - scrollX, z = rz * length + p.Y * CellSize - scrollZ;
                if (MathF.Abs(x - camera.X) > radius + CellSize || MathF.Abs(z - camera.Z) > radius + CellSize) continue;
                Vector3 a = new Vector3(x + (n.X > 0 ? CellSize : 0), Bottom, z + (n.Y > 0 ? CellSize : 0));
                Vector3 b = a + (n.X != 0 ? Vector3.UnitZ : Vector3.UnitX) * CellSize;
                Vector3 viewer = camera - a;
                if (viewer.X * n.X + viewer.Z * n.Y <= 0f) continue;
                Vector3 up = Vector3.UnitY * Height;
                var uv = new Vector2((p.X + 0.5f) / _texture.Width, (p.Y + 0.5f) / _texture.Height);
                Color shade = Shade(cloud, n.X != 0 ? 0.9f : 0.8f);
                var v0 = new VertexPositionColorTexture(a, Fog(shade, a, camera, radius), uv);
                var v1 = new VertexPositionColorTexture(b, Fog(shade, b, camera, radius), uv);
                var v2 = new VertexPositionColorTexture(b + up, Fog(shade, b + up, camera, radius), uv);
                var v3 = new VertexPositionColorTexture(a + up, Fog(shade, a + up, camera, radius), uv);
                if ((v0.Color.A | v1.Color.A | v2.Color.A | v3.Color.A) == 0) continue;
                _sides.Add(v0); _sides.Add(v1); _sides.Add(v2); _sides.Add(v0); _sides.Add(v2); _sides.Add(v3);
            }
        }

        private static Color Shade(Color c, float multiplier)
            => new Color((byte)(c.R * multiplier), (byte)(c.G * multiplier), (byte)(c.B * multiplier), c.A);

        private static Color Fog(Color c, Vector3 p, Vector3 eye, float end)
        {
            // rendertype_clouds fades alpha alone from zero distance to FogCloudsEnd.
            c.A = (byte)(c.A * (1f - Math.Clamp(Vector3.Distance(p, eye) / end, 0f, 1f)));
            return c;
        }
    }
}
