using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private int _stoneRow, _lastStoneInput;
        private Rectangle StoneRect(int x, int y, int w, int h) => new(_panel.X + x * Gui, _panel.Y + y * Gui, w * Gui, h * Gui);
        private Rectangle StoneCell(int i) => StoneRect(52 + (i % 4) * 16, 16 + (i / 4) * 18, 16, 18);

        private int StoneMaxRow(VoxelGame g)
        {
            var options = g.Stonecuts();
            int id = g.Inv.Craft[0].IsEmpty ? 0 : g.Inv.Craft[0].Id;
            if (_lastStoneInput != id) { _lastStoneInput = id; _stoneRow = 0; }
            return Math.Max(0, (options.Count + 3) / 4 - 3);
        }

        private void StonecutScroll(VoxelGame g, float y)
        {
            if (g.Screen != Screen.Stonecutter) return;
            float t = Math.Clamp((y - _panel.Y - 22f * Gui) / (39f * Gui), 0f, 1f);
            _stoneRow = (int)MathF.Round(t * StoneMaxRow(g));
        }

        private bool StonecutPress(VoxelGame g, Finger f)
        {
            int maxRow = StoneMaxRow(g);
            if (In(StoneRect(119, 14, 13, 55), f.Pos))
            {
                f.StoneScroll = maxRow > 0;
                if (f.StoneScroll) StonecutScroll(g, f.Pos.Y);
                return true;
            }
            var options = g.Stonecuts();
            for (int i = 0; i < 12; i++)
            {
                if (!In(StoneCell(i), f.Pos)) continue;
                int index = _stoneRow * 4 + i;
                if (index < options.Count)
                {
                    g.StonecuttingSelection = index;
                    _selectedSlot = _lastTapped = -1;
                    _splitCount = 0;
                }
                return true;
            }
            return false;
        }

        private void DrawStonecutter(SpriteBatch sb, VoxelGame g, Texture2D pixel)
        {
            var recipes = g.Stonecuts();
            int maxRow = StoneMaxRow(g);
            _stoneRow = Math.Min(_stoneRow, maxRow);
            int y = 15 + (maxRow == 0 ? 0 : (int)(39f * _stoneRow / maxRow));
            Art(maxRow == 0 ? "scroller_disabled" : "scroller", StoneRect(119, y, 12, 15));
            for (int i = 0; i < 12; i++)
            {
                int idx = _stoneRow * 4 + i;
                if (idx >= recipes.Count) break;
                Rectangle r = StoneCell(i);
                Art(g.StonecuttingSelection == idx ? "recipe_selected" : Pressed(r) ? "recipe_highlighted" : "recipe", r);
                var cut = recipes[idx];
                DrawStack(sb, new ItemStack(cut.ResultId, 1), new Rectangle(r.X, r.Y + Gui, 16 * Gui, 16 * Gui));
            }

            void Art(string name, Rectangle r)
            {
                if (_pack.JavaIfExists("gui/sprites/container/stonecutter/" + name) is Texture2D t) sb.Draw(t, r, Color.White);
                else sb.Draw(pixel, r, Color.Gray);
            }
        }
    }
}
