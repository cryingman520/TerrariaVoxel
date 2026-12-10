using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameInput;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class Hud
    {
        private readonly List<string> _chatHistory = new();
        private string _chatText = "";
        private int _chatHistoryIndex;
        private bool _chatIme, _chatUp, _chatDown;
        private int _chatScroll, _chatWheel;
        public bool ChatOpen { get; private set; }

        public void OpenChat(bool touch)
        {
            EndRecipeSearch();
            ChatOpen = true;
            _chatText = "";
            _chatHistoryIndex = _chatHistory.Count;
            _chatUp = _chatDown = false;
            _chatScroll = 0;
            _chatWheel = Microsoft.Xna.Framework.Input.Mouse.GetState().ScrollWheelValue;
            Main.clrInput();
            _chatIme = touch;
            if (_chatIme)
                try { SDL2.SDL.SDL_StartTextInput(); } catch { }
        }

        public void CloseChat()
        {
            ChatOpen = false;
            PlayerInput.WritingText = false;
            if (_chatIme) try { SDL2.SDL.SDL_StopTextInput(); } catch { }
            _chatIme = false;
        }

        private void ProcessChatKeyboard(VoxelGame game)
        {
            if (game.DeathTicks > 0) { CloseChat(); return; }
            PlayerInput.WritingText = true;
            var key = Microsoft.Xna.Framework.Input.Keyboard.GetState();
            bool up = key.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Up);
            bool down = key.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.Down);
            if ((up && !_chatUp) || (down && !_chatDown))
            {
                _chatHistoryIndex = Math.Clamp(_chatHistoryIndex + (up ? -1 : 1), 0, _chatHistory.Count);
                _chatText = _chatHistoryIndex == _chatHistory.Count ? "" : _chatHistory[_chatHistoryIndex];
            }
            _chatUp = up;
            _chatDown = down;
            int wheel = Microsoft.Xna.Framework.Input.Mouse.GetState().ScrollWheelValue;
            if (wheel != _chatWheel)
                _chatScroll = Math.Clamp(_chatScroll + Math.Sign(wheel - _chatWheel) * 3, 0, Math.Max(0, game.Chat.Count - 1));
            _chatWheel = wheel;
            _chatText = Main.GetInputText(_chatText);
            if (_chatText.Length > 256) _chatText = _chatText.Substring(0, 256);
            if (Main.inputTextEscape) CloseChat();
            else if (Main.inputTextEnter) SendChat(game);
        }

        private void SendChat(VoxelGame game)
        {
            string message = _chatText.Trim();
            if (message.Length != 0)
            {
                if (_chatHistory.Count >= 100) _chatHistory.RemoveAt(0);
                _chatHistory.Add(message);
                if (!game.HandleTravelCommand(message) && !game.HandleCheatCommand(message)) game.AddChat("<" + game.PlayerName + "> " + message);
            }
            CloseChat();
        }

        private Rectangle ChatSend => new Rectangle(_w - 48 * Gui, _h - 16 * Gui, 32 * Gui, 14 * Gui);
        private Rectangle ChatCancel => new Rectangle(_w - 15 * Gui, _h - 16 * Gui, 13 * Gui, 14 * Gui);

        private void ChatRelease(VoxelGame game, Finger f)
        {
            if (In(ChatSend, f.Start) && In(ChatSend, f.Pos)) SendChat(game);
            else if (In(ChatCancel, f.Start) && In(ChatCancel, f.Pos)) CloseChat();
            else if (f.Touch && Math.Abs(f.Pos.Y - f.Start.Y) > 9 * Gui)
                _chatScroll = Math.Clamp(_chatScroll + (int)((f.Pos.Y - f.Start.Y) / (9 * Gui)), 0, Math.Max(0, game.Chat.Count - 1));
        }

        private void DrawJavaChat(SpriteBatch sb, VoxelGame game, Texture2D px)
        {
            int scale = Math.Max(1, Gui * 3 / 4);
            int x = 2 * Gui, y = _h - (ChatOpen ? 26 : 81) * Gui;
            int maxWidth = Math.Min(320 * scale, _w - 4 * Gui);
            int lines = ChatOpen ? 18 : 8;
            for (int i = game.Chat.Count - 1 - (ChatOpen ? _chatScroll : 0); i >= 0 && lines > 0; i--)
            {
                var entry = game.Chat[i];
                long age = game.World.TickCount - entry.Tick;
                if (!ChatOpen && age >= 200) break;
                float opacity = ChatOpen ? 1f : MathF.Pow(Math.Clamp((200f - age) / 20f, 0f, 1f), 2f);
                var wrapped = Wrap(entry.Message, maxWidth / scale - 4);
                for (int j = wrapped.Count - 1; j >= 0 && lines > 0; j--, lines--)
                {
                    y -= 9 * scale;
                    sb.Draw(px, new Rectangle(x, y, maxWidth, 9 * scale), Color.Black * (0.5f * opacity));
                    ChatText(sb, wrapped[j], new Vector2(x + scale, y + scale), Color.White * opacity, scale);
                }
            }
            if (!ChatOpen) return;
            Rectangle input = new Rectangle(x, _h - 14 * Gui, _w - x * 2, 12 * Gui);
            sb.Draw(px, input, Color.Black * 0.63f);
            string visible = _chatText;
            int capacity = Math.Max(8, (ChatSend.X - x) / Gui - 12);
            while (visible.Length > 0 && Measure(visible) > capacity) visible = visible.Substring(1);
            bool caret = ((Environment.TickCount64 / 500) & 1) == 0;
            ChatText(sb, visible + (caret ? "_" : ""), new Vector2(x + 2 * Gui, input.Y + 2 * Gui), Color.White, Gui);
            Widget(sb, px, Pressed(ChatSend) ? "button_highlighted" : "button", ChatSend);
            Widget(sb, px, Pressed(ChatCancel) ? "button_highlighted" : "button", ChatCancel);
            Text(sb, "Send", ChatSend.Center.ToVector2(), Color.White, Gui, 0.5f, 0.5f);
            Text(sb, "X", ChatCancel.Center.ToVector2(), Color.White, Gui, 0.5f, 0.5f);
        }

        private List<string> Wrap(string message, int width)
        {
            var lines = new List<string>();
            while (message.Length != 0)
            {
                int n = 1;
                while (n < message.Length && Measure(message.Substring(0, n + 1)) <= width) n++;
                if (n < message.Length)
                {
                    int space = message.LastIndexOf(' ', n - 1);
                    if (space > 0) n = space;
                }
                lines.Add(message.Substring(0, n));
                message = message.Substring(n).TrimStart();
            }
            return lines;
        }

        private int Measure(string s)
        {
            foreach (char c in s)
                if (c > 255) return s.Length * 8;
            return Font.Loaded ? Font.Width(s) : s.Length * 6;
        }

        private void ChatText(SpriteBatch sb, string s, Vector2 at, Color color, int scale)
        {
            foreach (char c in s)
                if (c > 255) { Utils.DrawBorderString(sb, s, at, color, scale / 3.2f); return; }
            Text(sb, s, at, color, scale);
        }
    }
}
