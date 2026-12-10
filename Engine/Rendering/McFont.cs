using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>
    /// Minecraft's default bitmap font (textures/font/ascii.png, 16x16 cells, height 8, ascent 7):
    /// glyph advance = rightmost opaque column + 1, plus 1 px spacing; space = 4; drop shadow at (+1,+1) in 25% colour.
    /// </summary>
    public sealed class McFont
    {
        private readonly Texture2D _tex;
        private readonly int _cell;
        private readonly int[] _width = new int[256];
        public bool Loaded => _tex != null;

        public McFont(ResourcePack pack)
        {
            _tex = pack.Java("font/ascii");
            if (_tex == null) return;
            _cell = _tex.Width / 16;
            var data = new Color[_tex.Width * _tex.Height];
            _tex.GetData(data);
            for (int ch = 0; ch < 256; ch++)
            {
                int cx = (ch % 16) * _cell, cy = (ch / 16) * _cell;
                int right = -1;
                for (int x = _cell - 1; x >= 0 && right < 0; x--)
                    for (int y = 0; y < _cell; y++)
                        if (data[(cy + y) * _tex.Width + cx + x].A > 0) { right = x; break; }
                _width[ch] = right < 0 ? 0 : (right + 1) * 8 / _cell;
            }
            _width[' '] = 4;
        }

        private int Advance(char c) => c < 256 ? (c == ' ' ? 4 : _width[c] + 1) : 6;

        /// <summary>Width in font pixels (multiply by scale for screen pixels).</summary>
        public int Width(string s)
        {
            int w = 0;
            foreach (char c in s) w += Advance(c);
            return Math.Max(0, w - 1);
        }

        /// <summary>Draws text; one font pixel = <paramref name="scale"/> screen pixels.</summary>
        public void Draw(SpriteBatch sb, string s, Vector2 pos, Color color, float scale, bool shadow = true)
        {
            if (_tex == null || string.IsNullOrEmpty(s)) return;
            if (shadow)
            {
                var sc = new Color(color.R / 4, color.G / 4, color.B / 4, color.A);
                DrawRaw(sb, s, pos + new Vector2(scale, scale), sc, scale);
            }
            DrawRaw(sb, s, pos, color, scale);
        }

        private void DrawRaw(SpriteBatch sb, string s, Vector2 pos, Color color, float scale)
        {
            float x = pos.X, y = pos.Y;
            float k = scale * 8f / _cell;
            foreach (char c in s)
            {
                if (c == '\n') { x = pos.X; y += 10 * scale; continue; }
                int ch = c < 256 ? c : '?';
                if (ch != ' ')
                    sb.Draw(_tex, new Vector2(x, y), new Rectangle((ch % 16) * _cell, (ch / 16) * _cell, _cell, _cell), color, 0f, Vector2.Zero, k, SpriteEffects.None, 0f);
                x += Advance((char)ch) * scale;
            }
        }
    }
}
