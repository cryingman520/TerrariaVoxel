using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private int _tradePage;
        private Rectangle TradeRow(int row) => new Rectangle(_panel.X + 8 * Gui, _panel.Y + (18 + row * 20) * Gui, 160 * Gui, 18 * Gui);

        private bool TradePress(VoxelGame game, Finger finger)
        {
            var offers = game.TradeOffers();
            for (int row = 0; row < 3; row++)
            {
                int index = _tradePage * 3 + row;
                if (index >= offers.Count || !In(TradeRow(row), finger.Pos)) continue;
                if (!game.Trade(offers[index])) JavaSoundBank.Play("entity.villager.no", 0.5f);
                else UiClick();
                return true;
            }
            var previous = new Rectangle(_panel.X + 8 * Gui, _panel.Y + 77 * Gui, 30 * Gui, 7 * Gui);
            var next = new Rectangle(_panel.Right - 38 * Gui, previous.Y, 30 * Gui, previous.Height);
            if (In(previous, finger.Pos)) { _tradePage = Math.Max(0, _tradePage - 1); UiClick(); return true; }
            if (In(next, finger.Pos)) { _tradePage = Math.Min(Math.Max(0, (offers.Count - 1) / 3), _tradePage + 1); UiClick(); return true; }
            return false;
        }

        private void DrawTrades(SpriteBatch batch, VoxelGame game, Texture2D pixel)
        {
            var offers = game.TradeOffers();
            _tradePage = Math.Clamp(_tradePage, 0, Math.Max(0, (offers.Count - 1) / 3));
            for (int row = 0; row < 3; row++)
            {
                int index = _tradePage * 3 + row;
                if (index >= offers.Count) break;
                var offer = offers[index];
                var area = TradeRow(row);
                bool exhausted = game.TradingVillager.TradeUses.GetValueOrDefault(offer.Name) >= offer.MaxUses;
                Widget(batch, pixel, exhausted ? "button_disabled" : Pressed(area) ? "button_highlighted" : "button", area);
                DrawStack(batch, new ItemStack(offer.BuyId, offer.BuyCount), new Rectangle(area.X + 3 * Gui, area.Y + Gui, 16 * Gui, 16 * Gui));
                if (offer.SecondId != 0) DrawStack(batch, new ItemStack(offer.SecondId, offer.SecondCount),
                    new Rectangle(area.X + 28 * Gui, area.Y + Gui, 16 * Gui, 16 * Gui));
                Text(batch, exhausted ? "X" : ">", new Vector2(area.X + 70 * Gui, area.Y + 5 * Gui), exhausted ? Color.Red : Color.White, Gui);
                DrawStack(batch, new ItemStack(offer.SellId, offer.SellCount), new Rectangle(area.Right - 21 * Gui, area.Y + Gui, 16 * Gui, 16 * Gui));
            }
            if (offers.Count == 0) Text(batch, "No trades", new Vector2(_panel.X + 50 * Gui, _panel.Y + 38 * Gui), Color.DarkGray, Gui);
            Text(batch, "<", new Vector2(_panel.X + 10 * Gui, _panel.Y + 76 * Gui), Color.DarkGray, Gui);
            Text(batch, ">", new Vector2(_panel.Right - 15 * Gui, _panel.Y + 76 * Gui), Color.DarkGray, Gui);
        }
    }
}
