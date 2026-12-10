using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>
    /// Java Edition 26.2 entity models (PigModel, CowModel, SheepModel/SheepFurModel, AdultChickenModel, ZombieModel,
    /// SkeletonModel, CreeperModel, SpiderModel) converted from Java model space (pixels, Y down, ground at y=24).
    /// </summary>
    public static class MobModels
    {
        private struct Ctx
        {
            public List<VertexPositionColorTexture> O;
            public Matrix Root;
            public int TW, TH;
            public Color C;
            public float Inflate;
        }

        /// <summary>Java PartPose (offset px, rotations rad, applied X then Y then Z) to a matrix in our space.</summary>
        private static Matrix Part(float px, float py, float pz, float xr = 0, float yr = 0, float zr = 0)
            => Matrix.CreateRotationX(-xr) * Matrix.CreateRotationY(-yr) * Matrix.CreateRotationZ(zr)
               * Matrix.CreateTranslation(-px / 16f, (24f - py) / 16f, pz / 16f);

        /// <summary>Same as Part but for children: offsets relative to the parent pivot (no ground shift).</summary>
        private static Matrix Child(float px, float py, float pz, float xr = 0, float yr = 0, float zr = 0)
            => Matrix.CreateRotationX(-xr) * Matrix.CreateRotationY(-yr) * Matrix.CreateRotationZ(zr)
               * Matrix.CreateTranslation(-px / 16f, -py / 16f, pz / 16f);

        /// <summary>Java addBox(x, y, z, w, h, d) in part space.</summary>
        private static void Box(in Ctx c, Matrix part, int u, int v, float x, float y, float z, float w, float h, float d, float inflate = 0f, bool mirror = false)
            => Geo.SkinBox(c.O, part * c.Root, new Vector3(-(x + w), -(y + h), z), new Vector3(w, h, d), u, v, c.TW, c.TH, inflate + c.Inflate, c.C, mirror);

        public static (int w, int h) TexSize(MobKind k) => k switch
        {
            MobKind.Pig or MobKind.Cow or MobKind.Zombie => (64, 64),
            _ => (64, 32),
        };

        /// <summary>Root transform (LivingEntityRenderer.setupRotations + scale).</summary>
        public static Matrix RootOf(Mob m, float partial, out float creeperFlash)
        {
            creeperFlash = 0f;
            Vector3 pos = Vector3.Lerp(m.PrevPos, m.Pos, partial);
            float yaw = m.PrevYaw + MobManager.WrapAngle(m.Yaw - m.PrevYaw) * partial;
            Matrix root = Matrix.CreateRotationY(-yaw);
            if (m.Kind == MobKind.Husk) root = Matrix.CreateScale(1.0625f) * root;
            if (m.DeathTime > 0)
            {
                float fall = (m.DeathTime + partial - 1f) / 20f * 1.6f;
                fall = MathF.Min(1f, MathF.Sqrt(MathF.Max(0f, fall)));
                root = Matrix.CreateRotationZ(-fall * MathHelper.PiOver2) * root;
            }
            if (m.Kind == MobKind.Creeper)
            {
                // CreeperRenderer.scale
                float g = MathHelper.Lerp(m.PrevSwell, m.Swell, partial) / 28f;
                float wobble = 1f + MathF.Sin(g * 100f) * g * 0.01f;
                g = MathHelper.Clamp(g, 0f, 1f);
                g *= g; g *= g;
                float s = (1f + g * 0.4f) * wobble, hs = (1f + g * 0.1f) / wobble;
                root = Matrix.CreateScale(s, hs, s) * root;
                float step = MathHelper.Lerp(m.PrevSwell, m.Swell, partial) / 28f;
                creeperFlash = (int)(step * 10f) % 2 == 0 ? 0f : MathHelper.Clamp(step, 0.5f, 1f);
            }
            return root * Matrix.CreateTranslation(pos);
        }

        public static void Build(List<VertexPositionColorTexture> o, Mob m, float partial, Color light, bool wool = false, bool eyes = false, Texture2D texture = null, float inflate = 0f)
        {
            var (tw, th) = TexSize(m.Kind);
            if (texture != null) { tw = texture.Width; th = texture.Height; }
            Color col = light;
            if (m.FreezeTicks > 0) col = Color.Lerp(col, new Color(121, 193, 235), m.FreezeTicks / 240f);
            if (m.HurtTime > 0 || m.DeathTime > 0) col = new Color((int)col.R, (int)(col.G * 0.6f), (int)(col.B * 0.6f));
            Matrix root = RootOf(m, partial, out float flash);
            if (flash > 0f) col = Color.Lerp(col, Color.White, flash * 0.6f);
            var c = new Ctx { O = o, Root = root, TW = tw, TH = th, C = col, Inflate = inflate };

            float pos = m.WalkPos - m.WalkSpeed * (1f - partial);
            float spd = MathHelper.Clamp(MathHelper.Lerp(m.PrevWalkSpeed, m.WalkSpeed, partial), 0f, 1f);
            if (m.DeathTime > 0) spd = 0f;
            float bodyYaw = m.PrevYaw + MobManager.WrapAngle(m.Yaw - m.PrevYaw) * partial;
            float headYaw = MobManager.WrapAngle(m.PrevHeadYaw + MobManager.WrapAngle(m.HeadYaw - m.PrevHeadYaw) * partial - bodyYaw);
            headYaw = MathHelper.Clamp(headYaw, -MathHelper.PiOver2, MathHelper.PiOver2);
            float headPitch = MathHelper.Lerp(m.PrevPitch, m.Pitch, partial);
            float age = m.Age + partial;
            float p6 = pos * 0.6662f;

            switch (m.Kind)
            {
                case MobKind.Pig:
                case MobKind.Cow:
                case MobKind.Sheep:
                    Quadruped(c, m.Kind, p6, spd, headYaw, headPitch, wool);
                    break;
                case MobKind.Chicken:
                {
                    float flap = (MathF.Sin(MathHelper.Lerp(m.PrevFlap, m.Flap, partial)) + 1f) * MathHelper.Lerp(m.PrevFlapSpeed, m.FlapSpeed, partial);
                    Matrix head = Part(0, 15, -4, headPitch, headYaw);
                    Box(c, head, 0, 0, -2, -6, -2, 4, 6, 3);
                    Box(c, head, 14, 0, -2, -4, -4, 4, 2, 2);
                    Box(c, head, 14, 4, -1, -2, -3, 2, 2, 2);
                    Box(c, Part(0, 16, 0, MathHelper.PiOver2), 0, 9, -3, -4, -3, 6, 8, 6);
                    Box(c, Part(-2, 19, 1, MathF.Cos(p6) * 1.4f * spd), 26, 0, -1, 0, -3, 3, 5, 3);
                    Box(c, Part(1, 19, 1, MathF.Cos(p6 + MathF.PI) * 1.4f * spd), 26, 0, -1, 0, -3, 3, 5, 3);
                    Box(c, Part(-4, 13, 0, 0, 0, flap), 24, 13, 0, 0, -3, 1, 4, 6);
                    Box(c, Part(4, 13, 0, 0, 0, -flap), 24, 13, -1, 0, -3, 1, 4, 6);
                    break;
                }
                case MobKind.Creeper:
                {
                    Box(c, Part(0, 6, 0, headPitch, headYaw), 0, 0, -4, -8, -4, 8, 8, 8);
                    Box(c, Part(0, 6, 0), 16, 16, -4, 0, -2, 8, 12, 4);
                    Box(c, Part(-2, 18, 4, MathF.Cos(p6) * 1.4f * spd), 0, 16, -2, 0, -2, 4, 6, 4);
                    Box(c, Part(2, 18, 4, MathF.Cos(p6 + MathF.PI) * 1.4f * spd), 0, 16, -2, 0, -2, 4, 6, 4);
                    Box(c, Part(-2, 18, -4, MathF.Cos(p6 + MathF.PI) * 1.4f * spd), 0, 16, -2, 0, -2, 4, 6, 4);
                    Box(c, Part(2, 18, -4, MathF.Cos(p6) * 1.4f * spd), 0, 16, -2, 0, -2, 4, 6, 4);
                    break;
                }
                case MobKind.Spider:
                    Spider(c, p6, spd, headYaw, headPitch);
                    break;
                case MobKind.Zombie:
                case MobKind.Skeleton:
                case MobKind.Husk:
                case MobKind.Stray:
                    Humanoid(c, m, p6, spd, headYaw, headPitch, age, partial);
                    break;
            }
        }

        private static void Quadruped(in Ctx c, MobKind k, float p6, float spd, float headYaw, float headPitch, bool wool)
        {
            float rh = MathF.Cos(p6) * 1.4f * spd, lh = MathF.Cos(p6 + MathF.PI) * 1.4f * spd;
            float rf = lh, lf = rh;
            if (k == MobKind.Pig)
            {
                Matrix head = Part(0, 12, -6, headPitch, headYaw);
                Box(c, head, 0, 0, -4, -4, -8, 8, 8, 8);
                Box(c, head, 16, 16, -2, 0, -9, 4, 3, 1);
                Box(c, Part(0, 11, 2, MathHelper.PiOver2), 28, 8, -5, -10, -7, 10, 16, 8);
                Box(c, Part(-3, 18, 7, rh), 0, 16, -2, 0, -2, 4, 6, 4);
                Box(c, Part(3, 18, 7, lh), 0, 16, -2, 0, -2, 4, 6, 4);
                Box(c, Part(-3, 18, -5, rf), 0, 16, -2, 0, -2, 4, 6, 4);
                Box(c, Part(3, 18, -5, lf), 0, 16, -2, 0, -2, 4, 6, 4);
            }
            else if (k == MobKind.Cow)
            {
                Matrix head = Part(0, 4, -8, headPitch, headYaw);
                Box(c, head, 0, 0, -4, -4, -6, 8, 8, 6);
                Box(c, head, 1, 33, -3, 1, -7, 6, 3, 1);
                Box(c, head, 22, 0, -5, -5, -5, 1, 3, 1);
                Box(c, head, 22, 0, 4, -5, -5, 1, 3, 1);
                Matrix body = Part(0, 5, 2, MathHelper.PiOver2);
                Box(c, body, 18, 4, -6, -10, -7, 12, 18, 10);
                Box(c, body, 52, 0, -2, 2, -8, 4, 6, 1);
                Box(c, Part(-4, 12, 7, rh), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(4, 12, 7, lh), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(-4, 12, -5, rf), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(4, 12, -5, lf), 0, 16, -2, 0, -2, 4, 12, 4);
            }
            else if (!wool)
            {
                Box(c, Part(0, 6, -8, headPitch, headYaw), 0, 0, -3, -4, -6, 6, 6, 8);
                Box(c, Part(0, 5, 2, MathHelper.PiOver2), 28, 8, -4, -10, -7, 8, 16, 6);
                Box(c, Part(-3, 12, 7, rh), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(3, 12, 7, lh), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(-3, 12, -5, rf), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(3, 12, -5, lf), 0, 16, -2, 0, -2, 4, 12, 4);
            }
            else
            {
                // SheepFurModel
                Box(c, Part(0, 6, -8, headPitch, headYaw), 0, 0, -3, -4, -4, 6, 6, 6, 0.6f);
                Box(c, Part(0, 5, 2, MathHelper.PiOver2), 28, 8, -4, -10, -7, 8, 16, 6, 1.75f);
                Box(c, Part(-3, 12, 7, rh), 0, 16, -2, 0, -2, 4, 6, 4, 0.5f);
                Box(c, Part(3, 12, 7, lh), 0, 16, -2, 0, -2, 4, 6, 4, 0.5f);
                Box(c, Part(-3, 12, -5, rf), 0, 16, -2, 0, -2, 4, 6, 4, 0.5f);
                Box(c, Part(3, 12, -5, lf), 0, 16, -2, 0, -2, 4, 6, 4, 0.5f);
            }
        }

        private static void Spider(Ctx c, float p6, float spd, float headYaw, float headPitch)
        {
            Box(c, Part(0, 15, -3, headPitch, headYaw), 32, 4, -4, -4, -8, 8, 8, 8);
            Box(c, Part(0, 15, 0), 0, 0, -3, -3, -3, 6, 6, 6);
            Box(c, Part(0, 15, 9), 0, 12, -5, -4, -6, 10, 8, 12);

            const float q = MathF.PI / 4f, e = MathF.PI / 8f, m = 0.58119464f;
            float swingHind = -(MathF.Cos(p6 * 2f) * 0.4f) * spd;
            float swingMidHind = -(MathF.Cos(p6 * 2f + MathF.PI) * 0.4f) * spd;
            float swingMidFront = -(MathF.Cos(p6 * 2f + MathF.PI / 2f) * 0.4f) * spd;
            float swingFront = -(MathF.Cos(p6 * 2f + MathF.PI * 1.5f) * 0.4f) * spd;
            float stepHind = Math.Abs(MathF.Sin(p6) * 0.4f) * spd;
            float stepMidHind = Math.Abs(MathF.Sin(p6 + MathF.PI) * 0.4f) * spd;
            float stepMidFront = Math.Abs(MathF.Sin(p6 + MathF.PI / 2f) * 0.4f) * spd;
            float stepFront = Math.Abs(MathF.Sin(p6 + MathF.PI * 1.5f) * 0.4f) * spd;

            void R(float px, float pz, float yr, float zr) => Box(c, Part(px, 15, pz, 0, yr, zr), 18, 0, -15, -1, -1, 16, 2, 2);
            void L(float px, float pz, float yr, float zr) => Box(c, Part(px, 15, pz, 0, yr, zr), 18, 0, -1, -1, -1, 16, 2, 2);
            R(-4, 2, q + swingHind, -q + stepHind);
            L(4, 2, -q - swingHind, q - stepHind);
            R(-4, 1, e + swingMidHind, -m + stepMidHind);
            L(4, 1, -e - swingMidHind, m - stepMidHind);
            R(-4, 0, -e + swingMidFront, -m + stepMidFront);
            L(4, 0, e - swingMidFront, m - stepMidFront);
            R(-4, -1, -q + swingFront, -q + stepFront);
            L(4, -1, q - swingFront, q - stepFront);
        }

        private static void Humanoid(in Ctx c, Mob m, float p6, float spd, float headYaw, float headPitch, float age, float partial)
        {
            bool skel = m.Kind is MobKind.Skeleton or MobKind.Stray;
            float rightLeg = MathF.Cos(p6) * 1.4f * spd, leftLeg = MathF.Cos(p6 + MathF.PI) * 1.4f * spd;
            float rax = MathF.Cos(p6 + MathF.PI) * 2f * spd * 0.5f, lax = MathF.Cos(p6) * 2f * spd * 0.5f;
            float ray = 0, lay = 0, raz = 0, laz = 0;

            if (!skel)
            {
                // AnimationUtils.animateZombieArms
                float attack = m.AttackAnim < 0 ? 0f : (m.AttackAnim + partial) / 6f;
                float yMod = MathF.Sin(attack * MathF.PI);
                float xMod = MathF.Sin((1f - (1f - attack) * (1f - attack)) * MathF.PI);
                float drop = -MathF.PI / (m.Aggressive ? 1.5f : 2.25f);
                float xr = drop + yMod * 1.2f - xMod * 0.4f;
                float yr = 0.1f - yMod * 0.6f;
                rax = xr; lax = xr; ray = -yr; lay = yr; raz = 0; laz = 0;
            }
            else if (m.Targeting)
            {
                (rax, ray, raz, lax, lay, laz) = SkeletonArmAngles(headYaw, headPitch);
            }
            if (!skel || !m.Targeting)
            {
                if (skel) { rax = rax * 0.5f - MathHelper.Pi / 10f; }
                raz += MathF.Cos(age * 0.09f) * 0.05f + 0.05f; laz -= MathF.Cos(age * 0.09f) * 0.05f + 0.05f;
                rax += MathF.Sin(age * 0.067f) * 0.05f; lax -= MathF.Sin(age * 0.067f) * 0.05f;
            }

            Matrix head = Part(0, 0, 0, headPitch, headYaw);
            Box(c, head, 0, 0, -4, -8, -4, 8, 8, 8);
            Box(c, head, 32, 0, -4, -8, -4, 8, 8, 8, 0.5f);
            Box(c, Part(0, 0, 0), 16, 16, -4, 0, -2, 8, 12, 4);
            if (skel)
            {
                Box(c, Part(-5, 2, 0, rax, ray, raz), 40, 16, -1, -2, -1, 2, 12, 2);
                Box(c, Part(5, 2, 0, lax, lay, laz), 40, 16, -1, -2, -1, 2, 12, 2, mirror: true);
                Box(c, Part(-2, 12, 0, rightLeg, 0.005f, 0.005f), 0, 16, -1, 0, -1, 2, 12, 2);
                Box(c, Part(2, 12, 0, leftLeg, -0.005f, -0.005f), 0, 16, -1, 0, -1, 2, 12, 2, mirror: true);
            }
            else
            {
                Box(c, Part(-5, 2, 0, rax, ray, raz), 40, 16, -3, -2, -2, 4, 12, 4);
                Box(c, Part(5, 2, 0, lax, lay, laz), 40, 16, -1, -2, -2, 4, 12, 4, mirror: true);
                Box(c, Part(-1.9f, 12, 0, rightLeg), 0, 16, -2, 0, -2, 4, 12, 4);
                Box(c, Part(1.9f, 12, 0, leftLeg), 0, 16, -2, 0, -2, 4, 12, 4, mirror: true);
            }
        }

        /// <summary>Right-hand matrix for a held bow (skeleton): unit sprite space.</summary>
        public static Matrix SkeletonHand(Mob m, float partial)
        {
            Matrix root = RootOf(m, partial, out _);
            float bodyYaw = m.PrevYaw + MobManager.WrapAngle(m.Yaw - m.PrevYaw) * partial;
            float head = m.PrevHeadYaw + MobManager.WrapAngle(m.HeadYaw - m.PrevHeadYaw) * partial;
            float headYaw = MathHelper.Clamp(MobManager.WrapAngle(head - bodyYaw), -MathHelper.PiOver2, MathHelper.PiOver2);
            float x, y = 0f, z = 0f;
            if (m.Targeting)
                (x, y, z, _, _, _) = SkeletonArmAngles(headYaw, MathHelper.Lerp(m.PrevPitch, m.Pitch, partial));
            else
            {
                float age = m.Age + partial;
                float phase = (m.WalkPos - m.WalkSpeed * (1f - partial)) * 0.6662f;
                float speed = MathHelper.Lerp(m.PrevWalkSpeed, m.WalkSpeed, partial);
                x = MathF.Cos(phase + MathHelper.Pi) * speed * 0.5f - MathHelper.Pi / 10f + MathF.Sin(age * 0.067f) * 0.05f;
                z = MathF.Cos(age * 0.09f) * 0.05f + 0.05f;
            }
            const float deg = MathHelper.Pi / 180f;
            // bow.json display transform, then ItemInHandLayer, then SkeletonModel.translateToHand.
            Matrix display = Matrix.CreateScale(0.9f) * Matrix.CreateRotationZ(-40f * deg)
                * Matrix.CreateRotationY(260f * deg) * Matrix.CreateRotationX(-80f * deg) *
                Matrix.CreateTranslation(-1f / 16f, -2f / 16f, 2.5f / 16f);
            Matrix handLayer = Matrix.CreateTranslation(1f / 16f, 2f / 16f, -10f / 16f) *
                Matrix.CreateRotationY(MathHelper.Pi) * Matrix.CreateRotationX(-MathHelper.PiOver2);
            return Matrix.CreateTranslation(-0.5f, -0.5f, 0) * display * handLayer *
                Matrix.CreateScale(-1, -1, 1) * Part(-4, 2, 0, x, y, z) * root;
        }

        private static (float rx, float ry, float rz, float lx, float ly, float lz) SkeletonArmAngles(float yaw, float pitch)
            => (-MathHelper.PiOver2 + pitch, -0.1f + yaw, 0f, -MathHelper.PiOver2 + pitch, 0.5f + yaw, 0f);
    }
}
