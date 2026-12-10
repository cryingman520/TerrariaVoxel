using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;
using TerrariaVoxel_Dev.Engine.Rendering;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private enum Menu { Closed, Pause, Options, Sound, Video, Controls, Emotes }
        private enum Slider { None, Fov, Music, Sound, Sensitivity, Resolution, CloudDistance, ViewDistance, WaterDistance }
        private Menu _menu;
        public bool MenuOpen => _menu != Menu.Closed;
        public float FieldOfView { get; private set; } = 70f;
        public float ResolutionScale { get; private set; } = 1f;
        public CloudMode Clouds { get; private set; } = CloudMode.Fancy;
        public int CloudDistance { get; private set; } = 128;
        public int ViewDistance { get; private set; } = 5;
        public float WaterDistance { get; private set; } = 24f;
        public bool ShowHitboxes { get; private set; }
        private string _settingsPath;
        private bool _deathConfirm;
        private long _deathConfirmAt;
        private readonly record struct Option(Rectangle Rect, string Text, Menu Page, Slider Slider, int Action = 0);

        public void OpenPause()
        {
            EndRecipeSearch();
            _menu = Menu.Pause;
        }

        private void OpenEmotes() => _menu = Menu.Emotes;

        private void LoadOptions()
        {
            _settingsPath = Path.Combine(Path.GetDirectoryName(_pack.Root) ?? _pack.Root, "options.json");
            try
            {
                if (!File.Exists(_settingsPath)) return;
                using var doc = JsonDocument.Parse(File.ReadAllText(_settingsPath));
                var o = doc.RootElement;
                if (o.TryGetProperty("fov", out var f)) FieldOfView = Math.Clamp(f.GetSingle(), 30f, 110f);
                if (o.TryGetProperty("sensitivity", out var s)) Sensitivity = Math.Clamp(s.GetSingle(), 0.0005f, 0.012f);
                if (o.TryGetProperty("resolution", out var r)) ResolutionScale = Math.Clamp(r.GetSingle(), 0.5f, 1f);
                if (o.TryGetProperty("cloudMode", out var c)) Clouds = (CloudMode)Math.Clamp(c.GetInt32(), 0, 2);
                else if (o.TryGetProperty("clouds", out var legacy) && !legacy.GetBoolean()) Clouds = CloudMode.Off;
                if (o.TryGetProperty("cloudDistance", out var range)) CloudDistance = Math.Clamp(range.GetInt32(), 2, 128);
                if (o.TryGetProperty("debug", out var d)) ShowDebug = d.GetBoolean();
                if (o.TryGetProperty("viewDistance", out var view)) ViewDistance = Math.Clamp(view.GetInt32(), 2, 12);
                if (o.TryGetProperty("waterDistance", out var water)) WaterDistance = Math.Clamp(water.GetSingle(), 12f, 60f);
                if (o.TryGetProperty("hitboxes", out var boxes)) ShowHitboxes = boxes.GetBoolean();
            }
            catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or InvalidOperationException)
            { }
        }

        private void SaveOptions()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath));
                string tmp = _settingsPath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new { fov = FieldOfView, sensitivity = Sensitivity,
                    resolution = ResolutionScale, cloudMode = (int)Clouds, cloudDistance = CloudDistance, debug = ShowDebug,
                    viewDistance = ViewDistance, waterDistance = WaterDistance, hitboxes = ShowHitboxes }));
                File.Move(tmp, _settingsPath, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { }
            Main.SaveSettings();
        }

        public bool HandleMenuEscape()
        {
            if (!MenuOpen) return false;
            _menu = _menu is Menu.Pause or Menu.Emotes ? Menu.Closed : _menu == Menu.Options ? Menu.Pause : Menu.Options;
            SaveOptions();
            return true;
        }

        private IEnumerable<Option> Options()
        {
            int x = _w / 2, y = _h / 2;
            Rectangle Pos(int dx, int dy, int width) => new Rectangle(x + dx * Gui, y + dy * Gui, width * Gui, 20 * Gui);
            string Percent(float value) => $"{MathF.Round(100f * value)}%";
            if (_menu == Menu.Pause)
            {
                yield return new Option(Pos(-102, -36, 204), "Back to Game", Menu.Closed, Slider.None);
                yield return new Option(Pos(-102, -12, 204), "Options...", Menu.Options, Slider.None);
                yield return new Option(Pos(-102, 12, 204), "Save and Quit to Title", Menu.Closed, Slider.None, 1);
            }
            else if (_menu == Menu.Options)
            {
                yield return new Option(Pos(-155, -58, 150), $"FOV: {(FieldOfView == 70f ? "Normal" : FieldOfView.ToString("0"))}", _menu, Slider.Fov);
                yield return new Option(Pos(5, -58, 150), "Music & Sounds...", Menu.Sound, Slider.None);
                yield return new Option(Pos(-155, -28, 150), "Video Settings...", Menu.Video, Slider.None);
                yield return new Option(Pos(5, -28, 150), "Controls...", Menu.Controls, Slider.None);
                yield return new Option(Pos(-100, 54, 200), "Done", Menu.Pause, Slider.None);
            }
            else if (_menu == Menu.Emotes)
            {
                yield return new Option(Pos(-100, -22, 200), "Wave", Menu.Closed, Slider.None, 5);
                yield return new Option(Pos(-100, 2, 200), "Back to Game", Menu.Closed, Slider.None);
            }
            else
            {
                if (_menu == Menu.Sound)
                {
                    yield return new Option(Pos(-100, -50, 200), "Music: " + Percent(Main.musicVolume), _menu, Slider.Music);
                    yield return new Option(Pos(-100, -26, 200), "Sound Effects: " + Percent(Main.soundVolume), _menu, Slider.Sound);
                }
                if (_menu == Menu.Video)
                {
                    yield return new Option(Pos(-155, -50, 150), "Clouds: " + Clouds, _menu, Slider.None, 2);
                    yield return new Option(Pos(5, -50, 150), $"Cloud Distance: {CloudDistance} chunks", _menu, Slider.CloudDistance);
                    yield return new Option(Pos(5, -26, 150), "Render Scale: " + Percent(ResolutionScale), _menu, Slider.Resolution);
                    yield return new Option(Pos(-155, -26, 150), "Debug Info: " + (ShowDebug ? "ON" : "OFF"), _menu, Slider.None, 3);
                    yield return new Option(Pos(-155, -2, 150), $"Render Distance: {ViewDistance} chunks", _menu, Slider.ViewDistance);
                    yield return new Option(Pos(5, -2, 150), $"Water Visibility: {WaterDistance:0} blocks", _menu, Slider.WaterDistance);
                    yield return new Option(Pos(-155, 22, 150), "Entity Hitboxes: " + (ShowHitboxes ? "ON" : "OFF"), _menu, Slider.None, 6);
                }
                if (_menu == Menu.Controls)
                {
                    yield return new Option(Pos(-100, -50, 200), "Look Sensitivity: " + Percent((Sensitivity - 0.0005f) / 0.0115f), _menu, Slider.Sensitivity);
                    yield return new Option(Pos(-100, -26, 200), "Change Camera Perspective", _menu, Slider.None, 4);
                }
                yield return new Option(Pos(-100, 54, 200), "Done", Menu.Options, Slider.None);
            }
        }

        private float SliderFraction(Slider id) => id switch
        {
            Slider.Fov => (FieldOfView - 30f) / 80f,
            Slider.Music => Main.musicVolume,
            Slider.Sound => Main.soundVolume,
            Slider.Sensitivity => (Sensitivity - 0.0005f) / 0.0115f,
            Slider.Resolution => (ResolutionScale - 0.5f) * 2f,
            Slider.CloudDistance => (CloudDistance - 2) / 126f,
            Slider.ViewDistance => (ViewDistance - 2) / 10f,
            Slider.WaterDistance => (WaterDistance - 12f) / 48f,
            _ => 0f
        };

        private void MoveSlider(Option b, float x)
        {
            float t = Math.Clamp((x - b.Rect.X - 4 * Gui) / (b.Rect.Width - 8 * Gui), 0f, 1f);
            switch (b.Slider)
            {
                case Slider.Fov: FieldOfView = MathF.Round(30f + t * 80f); break;
                case Slider.Music: Main.musicVolume = t; break;
                case Slider.Sound: Main.soundVolume = t; break;
                case Slider.Sensitivity: Sensitivity = 0.0005f + t * 0.0115f; break;
                case Slider.Resolution: ResolutionScale = MathF.Round((0.5f + t * 0.5f) * 20f) / 20f; break;
                case Slider.CloudDistance: CloudDistance = 2 + (int)MathF.Round(t * 126f); break;
                case Slider.ViewDistance: ViewDistance = 2 + (int)MathF.Round(t * 10f); break;
                case Slider.WaterDistance: WaterDistance = 12f + MathF.Round(t * 48f); break;
            }
        }

        private void OptionsPress(Finger f)
        {
            foreach (var b in Options())
            {
                if (!In(b.Rect, f.Pos)) continue;
                if (b.Slider != Slider.None) MoveSlider(b, f.Pos.X);
                return;
            }
        }

        private void OptionsMove(Finger f)
        {
            foreach (var b in Options())
            {
                if (b.Slider == Slider.None || !In(b.Rect, f.Start)) continue;
                MoveSlider(b, f.Pos.X);
                break;
            }
        }

        private void OptionsRelease(VoxelGame g, Finger f)
        {
            foreach (var b in Options())
            {
                if (!In(b.Rect, f.Start)) continue;
                if (b.Slider != Slider.None) { MoveSlider(b, f.Pos.X); SaveOptions(); return; }
                if (!In(b.Rect, f.Pos)) return;
                UiClick();
                if (b.Action == 1)
                {
                    SaveAndQuit(g);
                    return;
                }
                if (b.Action == 2) Clouds = (CloudMode)(((int)Clouds + 1) % 3);
                if (b.Action == 3) ShowDebug = !ShowDebug;
                if (b.Action == 4) VoxelModSystem.CyclePerspective();
                if (b.Action == 5) g.Wave();
                if (b.Action == 6) ShowHitboxes = !ShowHitboxes;
                _menu = b.Page;
                if (b.Action != 0 || _menu is Menu.Closed or Menu.Pause) SaveOptions();
                return;
            }
        }

        private void SaveAndQuit(VoxelGame g)
        {
            if (g.DeathTicks == 0) g.CloseScreen();
            SaveOptions();
            SystemLoader.PreSaveAndQuit();
            Main.menuMode = 10;
            Main.gameMenu = true;
            _menu = Menu.Closed;
            WorldGen.SaveAndQuit();
        }

        private Rectangle DeathButton(int row)
            => new Rectangle(_w / 2 - 100 * Gui, _h / 4 + (72 + row * 24) * Gui, 200 * Gui, 20 * Gui);

        private bool DeathButtonsReady(VoxelGame g) => g.DeathTicks > VoxelGame.DeathButtonDelay &&
            (!_deathConfirm || Stopwatch.GetElapsedTime(_deathConfirmAt).TotalSeconds >= 1.0);

        private void DeathRelease(VoxelGame g, Finger finger)
        {
            if (!DeathButtonsReady(g)) return;
            for (int row = 0; row < 2; row++)
            {
                var r = DeathButton(row);
                if (!In(r, finger.Start) || !In(r, finger.Pos)) continue;
                if (_deathConfirm && row == 0) SaveAndQuit(g);
                else if (!_deathConfirm && row == 1)
                {
                    _deathConfirm = true;
                    _deathConfirmAt = Stopwatch.GetTimestamp();
                }
                else
                {
                    _deathConfirm = false;
                    g.Respawn();
                }
                return;
            }
        }

        private void DrawDeath(SpriteBatch sb, VoxelGame g, Texture2D px)
        {
            sb.Draw(px, new Rectangle(0, 0, _w, _h), new Color(82, 0, 0) * 0.72f);
            float x = _w / 2f, y = _h / 4f;
            Text(sb, _deathConfirm ? "Are you sure you want to quit?" : "You Died!",
                new Vector2(x, y + 8 * Gui), Color.White, _deathConfirm ? Gui : Gui * 2, 0.5f);
            if (!_deathConfirm && !string.IsNullOrEmpty(g.DeathMessage))
                Text(sb, g.DeathMessage, new Vector2(x, y + 37 * Gui), Color.White, Gui, 0.5f);
            bool ready = DeathButtonsReady(g);
            for (int row = 0; row < 2; row++)
            {
                var r = DeathButton(row);
                Widget(sb, px, !ready ? "button_disabled" : Pressed(r) ? "button_highlighted" : "button", r);
                bool title = _deathConfirm ? row == 0 : row == 1;
                Text(sb, title ? "Title Screen" : "Respawn", r.Center.ToVector2(), ready ? Color.White : Color.Gray, Gui, 0.5f, 0.5f);
            }
        }

        private void Widget(SpriteBatch sb, Texture2D px, string path, Rectangle r)
        {
            if (_pack.JavaIfExists("gui/sprites/widget/" + path) is not Texture2D t)
            {
                sb.Draw(px, r, new Color(86, 86, 86));
                return;
            }
            // The original button uses 3px nine-slice borders; preserve them at the HUD scale.
            int sx = Math.Min(3, t.Width / 3), sy = Math.Min(3, t.Height / 3);
            int dx = Math.Min(r.Width / 3, sx * Gui), dy = Math.Min(r.Height / 3, sy * Gui);
            if (dx == 0 || dy == 0) { sb.Draw(t, r, Color.White); return; }
            for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                int srcX = i == 0 ? 0 : i == 1 ? sx : t.Width - sx, srcY = j == 0 ? 0 : j == 1 ? sy : t.Height - sy;
                int dstX = i == 0 ? r.X : i == 1 ? r.X + dx : r.Right - dx;
                int dstY = j == 0 ? r.Y : j == 1 ? r.Y + dy : r.Bottom - dy;
                sb.Draw(t, new Rectangle(dstX, dstY, i == 1 ? r.Width - 2 * dx : dx, j == 1 ? r.Height - 2 * dy : dy),
                    new Rectangle(srcX, srcY, i == 1 ? t.Width - 2 * sx : sx, j == 1 ? t.Height - 2 * sy : sy), Color.White);
            }
        }

        private void DrawOptions(SpriteBatch sb, Texture2D px)
        {
            sb.Draw(px, new Rectangle(0, 0, _w, _h), Color.Black * 0.58f);
            string title = _menu switch { Menu.Pause => "Game Menu", Menu.Sound => "Music & Sound Options",
                Menu.Video => "Video Settings", Menu.Controls => "Controls", Menu.Emotes => "Emotes", _ => "Options" };
            Text(sb, title, new Vector2(_w / 2, _h / 2 - (_menu == Menu.Pause ? 62 : 84) * Gui), Color.White, Gui, 0.5f);
            foreach (var b in Options())
            {
                bool hot = Pressed(b.Rect) || !TouchMode && In(b.Rect, MousePosition());
                Widget(sb, px, b.Slider != Slider.None ? "slider" : hot ? "button_highlighted" : "button", b.Rect);
                if (b.Slider != Slider.None)
                {
                    int dx = (int)((b.Rect.Width - 8 * Gui) * SliderFraction(b.Slider));
                    Widget(sb, px, hot ? "slider_handle_highlighted" : "slider_handle",
                        new Rectangle(b.Rect.X + dx, b.Rect.Y, 8 * Gui, b.Rect.Height));
                }
                Text(sb, b.Text, b.Rect.Center.ToVector2(), Color.White, Gui, 0.5f, 0.5f);
            }
        }
    }
}
