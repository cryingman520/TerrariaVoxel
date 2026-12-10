using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    internal readonly record struct JavaIconFace(string Texture, Color Tint, Vector3 A, Vector3 B, Vector3 C, Vector3 D,
        Vector2 UvA, Vector2 UvB, Vector2 UvC, Vector2 UvD);

    // Resolve default GUI icons from the 26.2 item and model definitions.
    internal sealed class JavaItemTextures
    {
        private readonly ResourcePack _pack;
        private readonly BlockAtlas _blocks;
        private readonly Dictionary<string, JsonElement> _models = new Dictionary<string, JsonElement>();
        internal JavaItemTextures(ResourcePack pack, BlockAtlas blocks) { _pack = pack; _blocks = blocks; }

        private static JsonElement Prop(JsonElement e, string key) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) ? v : default;
        private static string Str(JsonElement e) => e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        private static string Id(string id)
        {
            if (id == null) return null;
            if (id.StartsWith("minecraft:", StringComparison.Ordinal)) id = id.Substring(10);
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c is '_' or '/' or '-')) return null;
            return id;
        }

        private JsonElement Read(string dir, string id)
        {
            id = Id(id);
            if (id == null) return default;
            if (dir == "models" && _models.TryGetValue(id, out var cached)) return cached;
            JsonElement result = default;
            try
            {
                string file = Path.Combine(_pack.JavaAssets, dir, id + ".json");
                if (File.Exists(file))
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(file));
                    result = json.RootElement.Clone();
                }
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
            if (dir == "models") _models[id] = result;
            return result;
        }

        private static JsonElement GuiModel(JsonElement e, int depth = 0)
        {
            if (depth >= 12) return default;
            switch (Id(Str(Prop(e, "type"))))
            {
                case "model":
                case "special": return e;
                case "condition": return GuiModel(Prop(e, "on_false"), depth + 1);
                case "select":
                    var cases = Prop(e, "cases");
                    if (Id(Str(Prop(e, "property"))) == "display_context" && cases.ValueKind == JsonValueKind.Array)
                        foreach (var c in cases.EnumerateArray())
                        {
                            var when = Prop(c, "when");
                            if (Str(when) == "gui") return GuiModel(Prop(c, "model"), depth + 1);
                            if (when.ValueKind == JsonValueKind.Array)
                                foreach (var k in when.EnumerateArray())
                                    if (Str(k) == "gui") return GuiModel(Prop(c, "model"), depth + 1);
                        }
                    return GuiModel(Prop(e, "fallback"), depth + 1);
                case "range_dispatch": return GuiModel(Prop(e, "fallback"), depth + 1);
                case "composite":
                    var models = Prop(e, "models");
                    if (models.ValueKind == JsonValueKind.Array)
                        foreach (var m in models.EnumerateArray())
                        {
                            var found = GuiModel(m, depth + 1);
                            if (found.ValueKind != JsonValueKind.Undefined) return found;
                        }
                    break;
            }
            return default;
        }

        internal List<(string path, Color tint)> Resolve(ItemDef d, bool cubeTexturesExist)
        {
            string name = d.Name == "grass" ? "short_grass" : d.Name;
            var model = GuiModel(Prop(Read("items", name), "model"));
            bool special = Id(Str(Prop(model, "type"))) == "special";
            string parent = Str(Prop(model, special ? "base" : "model"));
            JsonElement tints = Prop(model, "tints");
            var material = new Dictionary<string, string>();
            for (int level = 0; parent != null && level < 16; level++)
            {
                var definition = Read("models", parent);
                var textures = Prop(definition, "textures");
                if (textures.ValueKind == JsonValueKind.Object)
                    foreach (var t in textures.EnumerateObject()) material.TryAdd(t.Name, Str(t.Value));
                parent = Str(Prop(definition, "parent"));
            }
            string Material(string key)
            {
                for (int i = 0; i < 12 && material.TryGetValue(key, out string v) && v != null; i++)
                {
                    if (!v.StartsWith("#", StringComparison.Ordinal)) return Id(v);
                    key = v.Substring(1);
                }
                return null;
            }
            var result = new List<(string, Color)>();
            for (int n = 0; n < 5; n++)
            {
                string path = Material("layer" + n);
                if (path == null) break;
                if (_pack.JavaIfExists(path) == null) continue;
                Color tint = Color.White;
                if (tints.ValueKind == JsonValueKind.Array && tints.GetArrayLength() > n)
                {
                    var entry = tints[n];
                    var value = Prop(entry, "value");
                    if (value.ValueKind != JsonValueKind.Number) value = Prop(entry, "default");
                    if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int c))
                        tint = new Color((c >> 16) & 255, (c >> 8) & 255, c & 255);
                    else if (Id(Str(Prop(entry, "type"))) == "grass") tint = _blocks.GrassColor(0.5f, 1f);
                }
                result.Add((path, tint));
            }
            if (result.Count > 0) return result;
            if (d.IsBlock && d.Texture == null && cubeTexturesExist) return result;
            var def = d.IsBlock ? Blocks.Get(d.PlacesBlock) : null;
            foreach (var path in new[] { "item/" + name, Material("particle"), Material("all"), Material("side"), def?.TexSide == null ? null : "block/" + def.TexSide, "block/" + name })
            {
                if (path == null || _pack.JavaIfExists(path) == null) continue;
                Color tint = def != null && path.StartsWith("block/", StringComparison.Ordinal) ? _blocks.TintFor(def.TintSide, Biome.Plains) : Color.White;
                result.Add((path, tint));
                break;
            }
            return result;
        }

        internal List<JavaIconFace> Cuboids(ItemDef item)
        {
            if (!item.IsBlock) return null;
            string name = item.Name == "grass" ? "short_grass" : item.Name;
            var model = GuiModel(Prop(Read("items", name), "model"));
            if (Id(Str(Prop(model, "type"))) != "model") return null;
            string parent = Str(Prop(model, "model"));
            var materials = new Dictionary<string, string>();
            JsonElement elements = default;
            for (int level = 0; parent != null && level < 16; level++)
            {
                var definition = Read("models", parent);
                if (elements.ValueKind == JsonValueKind.Undefined) elements = Prop(definition, "elements");
                var textures = Prop(definition, "textures");
                if (textures.ValueKind == JsonValueKind.Object)
                    foreach (var tex in textures.EnumerateObject()) materials.TryAdd(tex.Name, Str(tex.Value));
                parent = Str(Prop(definition, "parent"));
            }
            if (elements.ValueKind != JsonValueKind.Array) return null;

            var result = new List<JavaIconFace>();
            var def = Blocks.Get(item.PlacesBlock);
            foreach (var element in elements.EnumerateArray())
            {
                if (!Vector(Prop(element, "from"), out var min) || !Vector(Prop(element, "to"), out var max)) continue;
                var faces = Prop(element, "faces");
                if (faces.ValueKind != JsonValueKind.Object) continue;
                Matrix geometry = ElementRotation(Prop(element, "rotation"));
                bool shaded = Prop(element, "shade").ValueKind != JsonValueKind.False;
                foreach (var entry in faces.EnumerateObject())
                {
                    var face = entry.Value;
                    string texture = Str(Prop(face, "texture"));
                    for (int level = 0; level < 12 && texture?.StartsWith("#", StringComparison.Ordinal) == true; level++)
                        materials.TryGetValue(texture.Substring(1), out texture);
                    texture = Id(texture);
                    if (texture == null || _pack.JavaIfExists(texture) == null) continue;
                    if (!Corners(entry.Name, min, max, out var a, out var b, out var c, out var d, out var bounds, out float shade)) continue;
                    var uv = Prop(face, "uv");
                    if (uv.ValueKind == JsonValueKind.Array && uv.GetArrayLength() == 4)
                        bounds = new Vector4(uv[0].GetSingle(), uv[1].GetSingle(), uv[2].GetSingle(), uv[3].GetSingle());
                    var corners = new[] { new Vector2(bounds.X, bounds.Y), new Vector2(bounds.Z, bounds.Y),
                        new Vector2(bounds.Z, bounds.W), new Vector2(bounds.X, bounds.W) };
                    var tintIndex = Prop(face, "tintindex");
                    Color tint = tintIndex.ValueKind == JsonValueKind.Number && tintIndex.GetInt32() >= 0
                        ? _blocks.TintFor(def.TintTop != Tint.None ? def.TintTop : def.TintSide, Biome.Plains)
                        : Color.White;
                    if (shaded)
                        tint = new Color((byte)(tint.R * shade), (byte)(tint.G * shade), (byte)(tint.B * shade));
                    var rotate = Prop(face, "rotation");
                    int uvOffset = rotate.ValueKind == JsonValueKind.Number ? (rotate.GetInt32() / 90 + 4) % 4 : 0;
                    result.Add(new JavaIconFace(texture, tint,
                        Vector3.Transform(a, geometry) / 16f, Vector3.Transform(b, geometry) / 16f,
                        Vector3.Transform(c, geometry) / 16f, Vector3.Transform(d, geometry) / 16f,
                        corners[uvOffset] / 16f, corners[(uvOffset + 1) % 4] / 16f,
                        corners[(uvOffset + 2) % 4] / 16f, corners[(uvOffset + 3) % 4] / 16f));
                }
            }
            return result.Count > 0 ? result : null;
        }

        internal static List<JavaIconFace> PlankCube(string texture)
        {
            var faces = new List<JavaIconFace>(6);
            foreach (string side in new[] { "up", "down", "north", "south", "west", "east" })
            {
                if (!Corners(side, Vector3.Zero, new Vector3(16f), out var a, out var b, out var c, out var d, out _, out float shade))
                    continue;
                faces.Add(new JavaIconFace(texture, new Color(shade, shade, shade, 1f),
                    a / 16f, b / 16f, c / 16f, d / 16f, Vector2.Zero, Vector2.UnitX, Vector2.One, Vector2.UnitY));
            }
            return faces;
        }

        private static bool Vector(JsonElement value, out Vector3 v)
        {
            v = default;
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 3) return false;
            v = new Vector3(value[0].GetSingle(), value[1].GetSingle(), value[2].GetSingle());
            return true;
        }

        private static Matrix ElementRotation(JsonElement node)
        {
            if (!Vector(Prop(node, "origin"), out var origin)) return Matrix.Identity;
            var angle = Prop(node, "angle");
            string axis = Str(Prop(node, "axis"));
            Matrix rotation;
            Vector3 scale = Vector3.One;
            if (angle.ValueKind == JsonValueKind.Number && axis != null)
            {
                float radians = MathHelper.ToRadians(angle.GetSingle());
                rotation = axis switch { "x" => Matrix.CreateRotationX(radians), "y" => Matrix.CreateRotationY(radians),
                    "z" => Matrix.CreateRotationZ(radians), _ => Matrix.Identity };
                if (Prop(node, "rescale").ValueKind == JsonValueKind.True)
                {
                    float s = 1f / Math.Max(0.2f, MathF.Abs(MathF.Cos(radians)));
                    scale = axis switch { "x" => new Vector3(1, s, s), "y" => new Vector3(s, 1, s), "z" => new Vector3(s, s, 1), _ => scale };
                }
            }
            else
            {
                // 26.2 also supports Euler rotations inside the element rotation object.
                float R(string key)
                {
                    var a = Prop(node, key);
                    return a.ValueKind == JsonValueKind.Number ? MathHelper.ToRadians(a.GetSingle()) : 0f;
                }
                rotation = Matrix.CreateRotationZ(R("z")) * Matrix.CreateRotationY(R("y")) * Matrix.CreateRotationX(R("x"));
            }
            return Matrix.CreateTranslation(-origin) * rotation * Matrix.CreateScale(scale) * Matrix.CreateTranslation(origin);
        }

        private static bool Corners(string side, Vector3 lo, Vector3 hi,
            out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 d, out Vector4 uv, out float shade)
        {
            var l = lo; var h = hi;
            (Vector3, Vector3, Vector3, Vector3, Vector4, float) corners = side switch
            {
                "up" => (new(l.X, h.Y, l.Z), new(h.X, h.Y, l.Z), new(h.X, h.Y, h.Z), new(l.X, h.Y, h.Z),
                    new(l.X, l.Z, h.X, h.Z), 1f),
                "down" => (new(l.X, l.Y, h.Z), new(h.X, l.Y, h.Z), new(h.X, l.Y, l.Z), new(l.X, l.Y, l.Z),
                    new(l.X, 16 - h.Z, h.X, 16 - l.Z), 0.5f),
                "north" => (new(h.X, h.Y, l.Z), new(l.X, h.Y, l.Z), new(l.X, l.Y, l.Z), new(h.X, l.Y, l.Z),
                    new(16 - h.X, 16 - h.Y, 16 - l.X, 16 - l.Y), 0.8f),
                "south" => (new(l.X, h.Y, h.Z), new(h.X, h.Y, h.Z), new(h.X, l.Y, h.Z), new(l.X, l.Y, h.Z),
                    new(l.X, 16 - h.Y, h.X, 16 - l.Y), 0.8f),
                "west" => (new(l.X, h.Y, l.Z), new(l.X, h.Y, h.Z), new(l.X, l.Y, h.Z), new(l.X, l.Y, l.Z),
                    new(l.Z, 16 - h.Y, h.Z, 16 - l.Y), 0.6f),
                "east" => (new(h.X, h.Y, h.Z), new(h.X, h.Y, l.Z), new(h.X, l.Y, l.Z), new(h.X, l.Y, h.Z),
                    new(16 - h.Z, 16 - h.Y, 16 - l.Z, 16 - l.Y), 0.6f),
                _ => default
            };
            (a, b, c, d, uv, shade) = corners;
            return shade != 0f;
        }
    }
}
