using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>Box geometry helpers shared by the player model and item rendering.</summary>
    public static class Geo
    {
        /// <summary>
        /// Adds a box in model pixels (1px = 1/16 block) using the Java entity-model UV layout
        /// (top, bottom, right, front, left, back strips starting at texture offset u,v).
        /// Model faces -Z; model right = +X.
        /// </summary>
        public static void SkinBox(List<VertexPositionColorTexture> o, Matrix m, Vector3 min, Vector3 size, int u, int v,
            int texW, int texH, float inflate, Color c, bool mirrorX = false)
        {
            float w = size.X, h = size.Y, d = size.Z;
            Vector3 a = min - new Vector3(inflate), b = min + size + new Vector3(inflate);
            Vector2 T(float px, float py) => new Vector2(px / texW, py / texH);
            // corners
            Vector3 P(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z) / 16f, m);
            float left = mirrorX ? a.X : b.X, right = mirrorX ? b.X : a.X;
            Vector3 lbf = P(left, a.Y, a.Z), rbf = P(right, a.Y, a.Z);
            Vector3 ltf = P(left, b.Y, a.Z), rtf = P(right, b.Y, a.Z);
            Vector3 lbb = P(left, a.Y, b.Z), rbb = P(right, a.Y, b.Z);
            Vector3 ltb = P(left, b.Y, b.Z), rtb = P(right, b.Y, b.Z);

            void Q(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float u0, float v0, float u1, float v1, float shade)
            {
                var col = new Color((int)(c.R * shade), (int)(c.G * shade), (int)(c.B * shade), c.A);
                // p0 top-left, p1 top-right, p2 bottom-right, p3 bottom-left in texture space
                o.Add(new VertexPositionColorTexture(p0, col, T(u0, v0)));
                o.Add(new VertexPositionColorTexture(p1, col, T(u1, v0)));
                o.Add(new VertexPositionColorTexture(p2, col, T(u1, v1)));
                o.Add(new VertexPositionColorTexture(p0, col, T(u0, v0)));
                o.Add(new VertexPositionColorTexture(p2, col, T(u1, v1)));
                o.Add(new VertexPositionColorTexture(p3, col, T(u0, v1)));
            }

            Q(ltf, rtf, rbf, lbf, u + d, v + d, u + d + w, v + d + h, 0.8f);              // front (-Z)
            Q(rtb, ltb, lbb, rbb, u + d + w + d, v + d, u + d + w + d + w, v + d + h, 0.8f); // back (+Z)
            Q(ltb, ltf, lbf, lbb, u, v + d, u + d, v + d + h, 0.6f);                        // right (+X)
            Q(rtf, rtb, rbb, rbf, u + d + w, v + d, u + d + w + d, v + d + h, 0.6f);        // left (-X)
            Q(ltb, rtb, rtf, ltf, u + d, v, u + d + w, v + d, 1f);                          // top
            Q(lbf, rbf, rbb, lbb, u + d + w, v, u + d + w + w, v + d, 0.5f);                // bottom
        }

        /// <summary>Unit cube (0..1) with per-face atlas UVs for a block, transformed by m.</summary>
        public static void BlockCube(List<VertexPositionColorTexture> o, Matrix m, BlockDef def, BlockAtlas atlas, Color tint, float light)
        {
            if (def.StorageBox && !def.ShulkerBox)
                m = Matrix.CreateScale(0.875f, 0.875f, 0.875f) * Matrix.CreateTranslation(0.0625f, 0, 0.0625f) * m;

            (Vector4 Uv, Color Color) Material(string texture, float shade, bool tinted)
            {
                Color baseColor = tinted ? tint : Color.White;
                float brightness = shade * light;
                return (atlas.Uv(texture), new Color((int)(baseColor.R * brightness),
                    (int)(baseColor.G * brightness), (int)(baseColor.B * brightness)));
            }

            bool topTint = def.TintTop != Tint.None, sideTint = def.TintSide != Tint.None && def.Id != B.Grass;
            TexturedCube(o, m, Material(def.TexTop, 1f, topTint), Material(def.TexBottom, 0.5f, def.IsFoliageTinted),
                Material(def.TexFront, 0.8f, sideTint), Material(def.TexSide, 0.8f, sideTint), Material(def.TexSide, 0.6f, sideTint));
        }

        /// <summary>Unit cube with the same texture and vertex color on each face.</summary>
        public static void TexturedCube(List<VertexPositionColorTexture> o, Matrix m, Vector4 uv, Color color)
        {
            var face = (uv, color);
            TexturedCube(o, m, face, face, face, face, face);
        }

        internal static void TexturedCube(List<VertexPositionColorTexture> o, Matrix m,
            (Vector4 Uv, Color Color) top, (Vector4 Uv, Color Color) bottom,
            (Vector4 Uv, Color Color) front, (Vector4 Uv, Color Color) back, (Vector4 Uv, Color Color) sides)
        {
            Vector3 P(float x, float y, float z) => Vector3.Transform(new Vector3(x, y, z), m);
            void Face(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, (Vector4 Uv, Color Color) material)
            {
                var (uv, col) = material;
                Vector2 t0 = new Vector2(uv.X, uv.Y), t1 = new Vector2(uv.X + uv.Z, uv.Y), t2 = new Vector2(uv.X + uv.Z, uv.Y + uv.W), t3 = new Vector2(uv.X, uv.Y + uv.W);
                o.Add(new VertexPositionColorTexture(p0, col, t0)); o.Add(new VertexPositionColorTexture(p1, col, t1)); o.Add(new VertexPositionColorTexture(p2, col, t2));
                o.Add(new VertexPositionColorTexture(p0, col, t0)); o.Add(new VertexPositionColorTexture(p2, col, t2)); o.Add(new VertexPositionColorTexture(p3, col, t3));
            }
            Face(P(0, 1, 0), P(1, 1, 0), P(1, 1, 1), P(0, 1, 1), top);
            Face(P(0, 0, 1), P(1, 0, 1), P(1, 0, 0), P(0, 0, 0), bottom);
            Face(P(1, 1, 0), P(0, 1, 0), P(0, 0, 0), P(1, 0, 0), front);
            Face(P(0, 1, 1), P(1, 1, 1), P(1, 0, 1), P(0, 0, 1), back);
            Face(P(0, 1, 0), P(0, 1, 1), P(0, 0, 1), P(0, 0, 0), sides);
            Face(P(1, 1, 1), P(1, 1, 0), P(1, 0, 0), P(1, 0, 1), sides);
        }

        /// <summary>Flat textured quad (0..1 in X/Y plane), both sides, transformed by m.</summary>
        public static void Sprite(List<VertexPositionColorTexture> o, Matrix m, Vector4 uv, Color c)
        {
            Vector3 P(float x, float y) => Vector3.Transform(new Vector3(x, y, 0), m);
            Vector2 t0 = new Vector2(uv.X, uv.Y + uv.W), t1 = new Vector2(uv.X + uv.Z, uv.Y + uv.W), t2 = new Vector2(uv.X + uv.Z, uv.Y), t3 = new Vector2(uv.X, uv.Y);
            Vector3 p0 = P(0, 0), p1 = P(1, 0), p2 = P(1, 1), p3 = P(0, 1);
            o.Add(new VertexPositionColorTexture(p0, c, t0)); o.Add(new VertexPositionColorTexture(p1, c, t1)); o.Add(new VertexPositionColorTexture(p2, c, t2));
            o.Add(new VertexPositionColorTexture(p0, c, t0)); o.Add(new VertexPositionColorTexture(p2, c, t2)); o.Add(new VertexPositionColorTexture(p3, c, t3));
        }

        /// <summary>Java ItemModelGenerator: front, back and one-pixel walls along the opaque outline.</summary>
        public static VertexPositionColorTexture[] GeneratedItem(Texture2D texture)
        {
            const float halfDepth = 0.5f / 16f;
            var vertices = new List<VertexPositionColorTexture>();
            var uv = new Vector4(0f, 0f, 1f, 1f);
            Sprite(vertices, Matrix.CreateTranslation(0, 0, halfDepth), uv, Color.White);
            Sprite(vertices, Matrix.CreateTranslation(0, 0, -halfDepth), uv, Color.White);
            int width = texture.Width, height = texture.Height;
            var pixels = new Color[width * height];
            texture.GetData(pixels);
            bool Solid(int x, int y) => (uint)x < (uint)width && (uint)y < (uint)height && pixels[x + y * width].A > 20;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!Solid(x, y)) continue;
                float left = x / (float)width, right = (x + 1) / (float)width;
                float top = 1f - y / (float)height, bottom = 1f - (y + 1) / (float)height;
                var pixel = new Vector2((x + 0.5f) / width, (y + 0.5f) / height);
                if (!Solid(x - 1, y)) Edge(left, bottom, left, top, pixel);
                if (!Solid(x + 1, y)) Edge(right, top, right, bottom, pixel);
                if (!Solid(x, y - 1)) Edge(left, top, right, top, pixel);
                if (!Solid(x, y + 1)) Edge(right, bottom, left, bottom, pixel);
            }
            return vertices.ToArray();

            void Edge(float ax, float ay, float bx, float by, Vector2 pixel)
            {
                var shade = new Color(210, 210, 210);
                var a = new VertexPositionColorTexture(new Vector3(ax, ay, -halfDepth), shade, pixel);
                var b = new VertexPositionColorTexture(new Vector3(bx, by, -halfDepth), shade, pixel);
                var c = new VertexPositionColorTexture(new Vector3(bx, by, halfDepth), shade, pixel);
                var d = new VertexPositionColorTexture(new Vector3(ax, ay, halfDepth), shade, pixel);
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(a); vertices.Add(c); vertices.Add(d);
            }
        }
    }

    public struct PlayerPose
    {
        public Vector3 Feet;
        public float BodyYaw, HeadYaw, HeadPitch;
        public float LimbSwing, LimbAmount;   // Java limbSwing / limbSwingAmount
        public float AttackAnim;              // 0..1 swing progress
        public float WaveTicks;
        public bool Sneaking, Swimming;
        public float Light;
    }

    /// <summary>Java PlayerModel (wide arms) built from a 64x64 skin.</summary>
    /// <summary>Java 26.2 wide-arm player model, with the renderer's X/Y mirror baked into the model-space matrices.</summary>
    public static class PlayerModel
    {
        // Java's LivingEntityRenderer mirrors X/Y after setupRotations. The world-space model
        // coordinates used by Geo.SkinBox are already in that mirrored coordinate system.
        private static Matrix Part(Vector3 pivotPx, float xRot, float yRot = 0f, float zRot = 0f)
            => Matrix.CreateRotationX(-xRot) * Matrix.CreateRotationY(-yRot) * Matrix.CreateRotationZ(zRot)
               * Matrix.CreateTranslation(pivotPx / 16f);

        private static void GetPoseMatrices(in PlayerPose p, out Matrix root, out Matrix body, out Matrix head,
            out Matrix rightArm, out Matrix leftArm, out Matrix rightLeg, out Matrix leftLeg)
        {
            const float modelScale = 0.9375f; // AvatarRenderer.scale() in Java 26.2
            root = Matrix.CreateScale(modelScale) * Matrix.CreateRotationY(-p.BodyYaw) * Matrix.CreateTranslation(p.Feet);

            if (p.Swimming)
                root = Matrix.CreateTranslation(0,-.9f,0) * Matrix.CreateRotationX(-MathHelper.PiOver2-p.HeadPitch)
                    * Matrix.CreateTranslation(0,.32f,0) * root;
            float attack = MathHelper.Clamp(p.AttackAnim, 0f, 1f);
            float attackBodyYaw = attack > 0f
                ? MathF.Sin(MathF.Sqrt(attack) * MathF.PI * 2f) * 0.2f
                : 0f;

            float sneakBodyY = p.Sneaking ? -3.2f : 0f;
            float sneakHeadY = p.Sneaking ? -4.2f : 0f;
            float bodyTilt = p.Sneaking ? 0.5f : 0f;

            // HumanoidModel.setupAnim() walk cycle, using Java's 0.6662/1.4/2.0 constants.
            float rightLegX = MathF.Cos(p.LimbSwing * 0.6662f) * 1.4f * p.LimbAmount;
            float leftLegX = MathF.Cos(p.LimbSwing * 0.6662f + MathF.PI) * 1.4f * p.LimbAmount;
            float rightArmX = MathF.Cos(p.LimbSwing * 0.6662f + MathF.PI) * p.LimbAmount;
            float leftArmX = MathF.Cos(p.LimbSwing * 0.6662f) * p.LimbAmount;
            float rightArmZ = 0f;

            if (p.Swimming)
            {
                float phase = p.LimbSwing * .7f;
                rightArmX = -1.9f + MathF.Cos(phase) * .85f;
                leftArmX = -1.9f - MathF.Cos(phase) * .85f;
                rightLegX = .22f * MathF.Cos(phase);
                leftLegX = -rightLegX;
            }
            if (p.Sneaking)
            {
                // Java crouch pose: body 0.5 rad, arms +0.4 rad, legs shifted 4px forward.
                rightArmX += 0.4f;
                leftArmX += 0.4f;
            }

            if (attack > 0f)
            {
                // Java 26.2 HumanoidModel.setupAttackAnimation(), WHACK swing.
                float eased = 1f - MathF.Pow(1f - attack, 4f); // Ease.outQuart
                float aa = MathF.Sin(eased * MathF.PI);
                float bb = MathF.Sin(attack * MathF.PI) * -(p.HeadPitch - 0.7f) * 0.75f;
                rightArmX -= aa * 1.2f + bb;
                rightArmZ = MathF.Sin(attack * MathF.PI) * -0.4f;
            }

            // Java attack animation twists the torso and repositions both shoulder pivots.
            float bodyCos = MathF.Cos(attackBodyYaw);
            float bodySin = MathF.Sin(attackBodyYaw);
            body = Part(new Vector3(0f, 24f + sneakBodyY, 0f), bodyTilt, attackBodyYaw) * root;
            head = Part(new Vector3(0f, 24f + sneakHeadY, 0f), p.HeadPitch, p.HeadYaw - p.BodyYaw) * root;

            if (p.WaveTicks > 0)
            {
                float amount = MathHelper.Clamp(Math.Min(p.WaveTicks, 35f - p.WaveTicks) / 4f, 0f, 1f);
                rightArmX = MathHelper.Lerp(rightArmX, -2.6f, amount);
                rightArmZ = MathHelper.Lerp(rightArmZ, 0.55f + 0.22f * MathF.Sin(p.WaveTicks * 0.72f), amount);
            }
            rightArm = Part(new Vector3(5f * bodyCos, 22f + sneakBodyY, 5f * bodySin),
                rightArmX, attackBodyYaw * 3f, rightArmZ) * root;
            leftArm = Part(new Vector3(-5f * bodyCos, 22f + sneakBodyY, -5f * bodySin),
                leftArmX + attackBodyYaw, attackBodyYaw, 0f) * root;

            float legZ = p.Sneaking ? 4f : 0f;
            rightLeg = Part(new Vector3(2f, 12f, legZ), rightLegX, -0.005f, 0.005f) * root;
            leftLeg = Part(new Vector3(-2f, 12f, legZ), leftLegX, 0.005f, -0.005f) * root;
        }

        public static void Build(List<VertexPositionColorTexture> o, in PlayerPose p, bool includeOverlay = true)
        {
            GetPoseMatrices(p, out _, out Matrix body, out Matrix head,
                out Matrix rightArm, out Matrix leftArm, out Matrix rightLeg, out Matrix leftLeg);

            byte lb = (byte)(255 * MathHelper.Clamp(p.Light, 0.15f, 1f));
            var c = new Color(lb, lb, lb);

            // Java PlayerModel's 64x64 skin UV layout (base layer).
            Geo.SkinBox(o, rightLeg, new Vector3(-2, -12, -2), new Vector3(4, 12, 4), 0, 16, 64, 64, 0f, c);
            Geo.SkinBox(o, leftLeg, new Vector3(-2, -12, -2), new Vector3(4, 12, 4), 16, 48, 64, 64, 0f, c);
            Geo.SkinBox(o, body, new Vector3(-4, -12, -2), new Vector3(8, 12, 4), 16, 16, 64, 64, 0f, c);
            Geo.SkinBox(o, rightArm, new Vector3(-1, -10, -2), new Vector3(4, 12, 4), 40, 16, 64, 64, 0.025f, c);
            Geo.SkinBox(o, leftArm, new Vector3(-3, -10, -2), new Vector3(4, 12, 4), 32, 48, 64, 64, 0.025f, c);
            Geo.SkinBox(o, head, new Vector3(-4, 0, -4), new Vector3(8, 8, 8), 0, 0, 64, 64, 0f, c);

            if (!includeOverlay) return;

            // Outer skin layers: hat, jacket, sleeves and pants. Slight arm inflation prevents
            // sub-pixel shoulder seams while preserving the vanilla UV coordinates.
            Geo.SkinBox(o, head, new Vector3(-4, 0, -4), new Vector3(8, 8, 8), 32, 0, 64, 64, 0.5f, c);
            Geo.SkinBox(o, body, new Vector3(-4, -12, -2), new Vector3(8, 12, 4), 16, 32, 64, 64, 0.25f, c);
            Geo.SkinBox(o, rightArm, new Vector3(-1, -10, -2), new Vector3(4, 12, 4), 40, 32, 64, 64, 0.275f, c);
            Geo.SkinBox(o, leftArm, new Vector3(-3, -10, -2), new Vector3(4, 12, 4), 48, 48, 64, 64, 0.275f, c);
            Geo.SkinBox(o, rightLeg, new Vector3(-2, -12, -2), new Vector3(4, 12, 4), 0, 32, 64, 64, 0.25f, c);
            Geo.SkinBox(o, leftLeg, new Vector3(-2, -12, -2), new Vector3(4, 12, 4), 0, 48, 64, 64, 0.25f, c);
        }

        /// <summary>Java 26.2 ItemInHandLayer attachment transform for the right hand.</summary>
        public static Matrix RightHand(in PlayerPose p)
        {
            GetPoseMatrices(p, out _, out _, out _, out Matrix rightArm, out _, out _, out _);
            // PlayerItemInHandLayer: rotate X -90, Y 180, then offset (1,2,-10) pixels.
            // These are the post-mirror equivalents used by this renderer's model coordinates.
            return Matrix.CreateTranslation(-1f / 16f, -2f / 16f, -10f / 16f)
                 * Matrix.CreateRotationY(MathHelper.Pi)
                 * Matrix.CreateRotationX(MathHelper.PiOver2)
                 * rightArm;
        }

        /// <summary>Java 26.2 ItemInHandRenderer.renderPlayerArm() transform, using the same right-arm skin mesh.</summary>
        public static void FirstPersonArm(List<VertexPositionColorTexture> o, float swing, float equip, Color light)
        {
            float attack = MathHelper.Clamp(swing, 0f, 1f);
            float inverseArmHeight = MathHelper.Clamp(equip, 0f, 1f);
            float sqrt = MathF.Sqrt(attack);
            float xSwing = -0.3f * MathF.Sin(sqrt * MathF.PI);
            float ySwing = 0.4f * MathF.Sin(sqrt * MathF.PI * 2f);
            float zSwing = -0.4f * MathF.Sin(attack * MathF.PI);
            float zSwingRotation = MathF.Sin(attack * attack * MathF.PI);
            float ySwingRotation = MathF.Sin(sqrt * MathF.PI);

            // The arm mesh is shared with third person. Undo the baked X/Y mirror, then apply
            // the raw Java right_arm pivot (-5,2,0) and its first-person pose stack.
            Matrix m = Matrix.CreateScale(-1f, -1f, 1f)
                * Matrix.CreateRotationZ(0.1f) * Matrix.CreateTranslation(-5f / 16f, 2f / 16f, 0f)
                * Matrix.CreateTranslation(5.6f, 0f, 0f)
                * Matrix.CreateRotationY(MathHelper.ToRadians(-135f))
                * Matrix.CreateRotationX(MathHelper.ToRadians(200f))
                * Matrix.CreateRotationZ(MathHelper.ToRadians(120f))
                * Matrix.CreateTranslation(-1f, 3.6f, 3.5f)
                * Matrix.CreateRotationZ(MathHelper.ToRadians(-20f * zSwingRotation))
                * Matrix.CreateRotationY(MathHelper.ToRadians(70f * ySwingRotation))
                * Matrix.CreateRotationY(MathHelper.ToRadians(45f))
                * Matrix.CreateTranslation(xSwing + 0.64000005f,
                    ySwing - 0.6f - inverseArmHeight * 0.6f, zSwing - 0.71999997f);

            Geo.SkinBox(o, m, new Vector3(-1, -10, -2), new Vector3(4, 12, 4), 40, 16, 64, 64, 0f, light);
            Geo.SkinBox(o, m, new Vector3(-1, -10, -2), new Vector3(4, 12, 4), 40, 32, 64, 64, 0.25f, light);
        }

        public static Matrix FirstPersonItem(float swing, float equip, float use, bool block)
        {
            float arc = MathF.Sin(MathF.Sqrt(Math.Clamp(swing, 0f, 1f)) * MathHelper.Pi);
            float eating = MathHelper.SmoothStep(0f, 1f, Math.Clamp(use * 5f, 0f, 1f));
            float chew = eating * MathF.Sin(use * 8f * MathHelper.TwoPi);
            Vector3 pivot = block ? new(-0.5f, -0.5f, -0.5f) : new(-0.52f, -0.40f, 0f);
            return Matrix.CreateTranslation(pivot)
                * Matrix.CreateScale(block ? 0.31f : 0.48f)
                * Matrix.CreateRotationY((block ? -0.42f : -0.22f) + 0.27f * arc)
                * Matrix.CreateRotationX(0.12f - 0.38f * arc + 0.24f * eating)
                * Matrix.CreateRotationZ(0.10f + 0.42f * arc + 0.16f * eating)
                * Matrix.CreateTranslation(0.56f - 0.29f * arc - 0.29f * eating,
                    -0.35f - 0.05f * arc - 0.45f * equip + 0.15f * eating + 0.025f * chew,
                    -0.76f - 0.12f * arc);
        }
    }
}
