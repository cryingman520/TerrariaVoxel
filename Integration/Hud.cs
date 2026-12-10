using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using Terraria;
using Terraria.GameContent;
using TerrariaVoxel_Dev.Engine.Player;
using TerrariaVoxel_Dev.Engine.Rendering;
using TerrariaVoxel_Dev.Engine.World;
using Recipe = TerrariaVoxel_Dev.Engine.Player.Recipe;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>
    /// Java-style HUD (widgets.png hotbar, icons.png hearts/crosshair, inventory.png / crafting_table.png screens)
    /// plus Bedrock Edition "classic" touch controls (d-pad, jump, sneak, sprint; drag to look, hold to break, tap to place).
    /// Everything is laid out in raw screen pixels.
    /// </summary>
    public sealed partial class Hud
    {
        private enum Role { None, World, DPad, Jump, Sink, Sneak, Sprint, Hotbar, InvButton, Pause, Chat, Emote, Screen }

        private sealed class Finger
        {
            public int Id;
            public Role Role;
            public Vector2 Start, Pos, Last;
            public double StartTime;
            public bool Moved;
            public bool UsingItem;
            public bool Mining;          // hold-to-break session started; keeps mining while the finger looks around
            public bool DragActive, PendingClick;
            public int DragOrigin;
            public bool Touch;
            public bool SplitSlider;
            public bool StoneScroll;
            public int PressSlot = -1;
            public int EnchantOption = -1;
            public readonly List<int> DragVisited = new List<int>();
            public float Travel;
        }

        // Bedrock 1.26.62.1 TouchTurnInteractControl has separate hold and tap thresholds.
        internal const double HoldToBreak = 0.400;
        internal const double TapDuration = 0.250;
        private const float GestureTravelLimit = 0.05f;

        private readonly Dictionary<int, Finger> _fingers = new Dictionary<int, Finger>();
        private readonly ResourcePack _pack;
        private readonly ItemAtlas _icons;
        public readonly McFont Font;
        private int _w, _h;
        private Viewport _hudViewport;
        private int _bufferW, _bufferH;
        public int Gui = 3;
        private float _btn;
        private Rectangle _up, _down, _left, _right, _upLeft, _upRight, _center, _jump, _sprintBtn, _invBtn, _pauseBtn, _chatBtn, _emoteBtn, _hotbar, _panel;
        private Rectangle _swimUp, _swimDown;
        private bool _swimControls;
        private bool _sneakToggle, _sprintToggle;
        private double _lastForwardTap;
        private bool _forwardWasDown;
        public bool TouchSeen;          // multi-touch API delivered something
        public int ActiveTouches;
        public bool ShowDebug;
        public float Sensitivity = 0.0055f;
        private bool _mouseWasDown;
        private bool _mouseRightWasDown;
        private bool _chatKeyDown;
        private bool TouchMode => !TouchInput.MouseMode && (NativeControls.IsMobile || TouchSeen);
        private int _selectedSlot = -1, _lastTapped = -1, _splitCount;
        private long _detailsUntil, _mouseDetailsUntil;
        private int _hoverKey = -1;
        private double _lastTapAt;
        private bool _recipeBookOpen;
        private int _recipePage, _recipeFilter = -1;
        private const int RecipesPerPage = 20;
        private readonly List<Recipe> _bookRecipes = new List<Recipe>();

        public Hud(ResourcePack pack, ItemAtlas icons)
        {
            _pack = pack;
            _icons = icons;
            Font = new McFont(pack);
            LoadOptions();
        }

        private static bool In(Rectangle r, Vector2 p) => r.Contains((int)p.X, (int)p.Y);

        public void SetViewport(Viewport viewport, PresentationParameters presentation)
        {
            if (viewport.Width <= 0 || viewport.Height <= 0) return;
            _hudViewport = viewport;
            _bufferW = Math.Max(viewport.X + viewport.Width, presentation.BackBufferWidth);
            _bufferH = Math.Max(viewport.Y + viewport.Height, presentation.BackBufferHeight);
            Layout(viewport.Width, viewport.Height);
        }

        private Vector2 ToHud(Vector2 backBufferPosition) => backBufferPosition - new Vector2(_hudViewport.X, _hudViewport.Y);

        private Vector2 MousePosition()
        {
            // FNA's Mouse.GetState is already in back-buffer pixels. Terraria's Main.mouseX/Y are UI-scaled.
            var mouse = Mouse.GetState();
            return ToHud(new Vector2(mouse.X, mouse.Y));
        }

        private int _storageRows;
        private void Layout(int w, int h)
        {
            _w = w; _h = h;
            Gui = Math.Max(1, Math.Min(w / (_recipeBookOpen ? 380 : 320), h / 220));
            _btn = 22f * Gui * 1.75f;
            int b = (int)_btn;
            int cx = (int)(b * 1.60f), cy = h - (int)(b * 1.50f);
            _up = new Rectangle(cx - b / 2, cy - b - b / 2, b, b);
            _down = new Rectangle(cx - b / 2, cy + b / 2, b, b);
            _left = new Rectangle(cx - b - b / 2, cy - b / 2, b, b);
            _right = new Rectangle(cx + b / 2, cy - b / 2, b, b);
            _center = new Rectangle(cx - b / 2, cy - b / 2, b, b);
            _upLeft = new Rectangle(_left.X, _up.Y, b, b);
            _upRight = new Rectangle(_right.X, _up.Y, b, b);
            _jump = new Rectangle(w - (int)(b * 1.32f) - b / 2, cy - b / 2, b, b);
            _swimUp = new Rectangle(_jump.X, _jump.Y - (int)MathF.Round(b * 0.08f), b, b);
            _swimDown = new Rectangle(_swimUp.X, _swimUp.Bottom, b, b);
            _sprintBtn = new Rectangle(_right.Right + b / 3, _up.Y - b / 3, (int)(b * 0.8f), (int)(b * 0.8f));
            int hbW = 181 * Gui, hbH = 22 * Gui;
            _hotbar = new Rectangle(w / 2 - (hbW + 21 * Gui) / 2, h - hbH - Gui, hbW, hbH);
            _invBtn = new Rectangle(_hotbar.Right, _hotbar.Y, 20 * Gui, hbH);
            int small = 14 * Gui, center = w / 2 - small / 2;
            _chatBtn = new Rectangle(center, Gui, small, small);
            _pauseBtn = new Rectangle(center + 15 * Gui, Gui, small, small);
            _emoteBtn = new Rectangle(center - 15 * Gui, Gui, small, small);
            int height = _storageRows == 0 ? 166 : 114 + _storageRows * 18;
            _panel = new Rectangle(w / 2 + (_recipeBookOpen && _storageRows == 0 ? -11 : -88) * Gui, (h - height * Gui) / 2, 176 * Gui, height * Gui);
        }

        // ------------------------------------------------------------- input

        private IEnumerable<(int id, Vector2 pos, TouchLocationState state, double age)> ReadTouches()
        {
            if (TouchInput.Installed && TouchInput.EverTouched)
            {
                TouchSeen = true;
                var fingers = TouchInput.Poll(_bufferW, _bufferH);
                if (fingers.Count != 0 || !TouchInput.MouseMode)
                {
                    for (int i = 0; i < fingers.Count; i++)
                    {
                        var f = fingers[i];
                        fingers[i] = (f.id, ToHud(f.pos), f.state, f.age);
                    }
                    return fingers;
                }
            }
            var list = new List<(int, Vector2, TouchLocationState, double)>();
            TouchCollection tc;
            try { tc = TouchPanel.GetState(); }
            catch { tc = default; }
            float sx = TouchPanel.DisplayWidth > 0 ? _bufferW / (float)TouchPanel.DisplayWidth : 1f;
            float sy = TouchPanel.DisplayHeight > 0 ? _bufferH / (float)TouchPanel.DisplayHeight : 1f;
            if (tc.Count > 0)
            {
                TouchSeen = true;
                foreach (var t in tc)
                    list.Add((t.Id, ToHud(new Vector2(t.Position.X * sx, t.Position.Y * sy)), t.State, 0d));
            }
            else
            {
                // Fallback: single pointer from SDL's touch->mouse emulation when no active SDL/TouchPanel finger is reported.
                bool down = Main.mouseLeft;
                var p = MousePosition();
                if (down && !_mouseWasDown) list.Add((-1, p, TouchLocationState.Pressed, 0d));
                else if (down) list.Add((-1, p, TouchLocationState.Moved, 0d));
                else if (_mouseWasDown) list.Add((-1, p, TouchLocationState.Released, 0d));
                _mouseWasDown = down;
            }
            return list;
        }

        public void CancelInput()
        {
            // Drain events while a host menu is open. A finger already down cannot start a new gesture.
            ReadTouches();
            _fingers.Clear();
            ActiveTouches = 0;
            _forwardWasDown = forwardHeld = false;
        }

        /// <summary>Processes touches; returns the control state for this frame.</summary>
        public ControlState Process(VoxelGame g, double now)
        {
            _storageRows = g.Screen == Screen.Storage ? g.StorageSlots/9 : 0;
            if (_w > 0) Layout(_w,_h);
            if (_w == 0)
            {
                var device = Main.instance.GraphicsDevice;
                SetViewport(device.Viewport, device.PresentationParameters);
            }
            if (g.Screen == Screen.None)
            {
                _recipeBookOpen = false;
                EndRecipeSearch();
                _selectedSlot = _lastTapped = -1;
                _splitCount = 0;
            }
            else if (g.Screen is Screen.Furnace or Screen.Stonecutter or Screen.Smithing or Screen.Trading or Screen.Storage or Screen.Enchanting or Screen.Anvil or Screen.Brewing)
            {
                _recipeBookOpen = false;
                EndRecipeSearch();
            }
            _swimControls = g.Player.InWater && !g.Player.Flying;
            bool chatKey = Keyboard.GetState().IsKeyDown(Keys.T);
            if (chatKey && !_chatKeyDown && !ChatOpen && !MenuOpen && g.DeathTicks == 0 && g.Screen == Screen.None)
                OpenChat(false);
            _chatKeyDown = chatKey;
            if (ChatOpen) ProcessChatKeyboard(g);
            else if (!MenuOpen) UpdateRecipeSearch(g);
            int hover = -1;
            if (!TouchMode && !ChatOpen && !MenuOpen && g.Screen != Screen.None
                && ScreenSlotAt(g, MousePosition()) is { } hovered && hovered.kind != 2)
                hover = SlotKey(hovered.kind, hovered.index);
            if (hover != _hoverKey)
            {
                _hoverKey = hover;
                _mouseDetailsUntil = g.World.TickCount + 60;
            }
            bool right = Main.mouseRight;
            if (!ChatOpen && !MenuOpen && !TouchMode && right && !_mouseRightWasDown && g.Screen != Screen.None)
            {
                var slot = ScreenSlotAt(g, MousePosition());
                if (slot.HasValue && slot.Value.kind != 2)
                {
                    int key = SlotKey(slot.Value.kind, slot.Value.index);
                    if (CanPlaceStack(g, key, g.Inv.Cursor))
                        Inventory.Click(ref StackAt(g, key), ref g.Inv.Cursor, half: true);
                }
            }
            _mouseRightWasDown = right;
            var c = new ControlState();
            var seen = new HashSet<int>();
            float gestureTravel = GestureTravelLimit * Math.Max(1, Math.Min(_w, _h));
            foreach (var (id, pos, state, age) in ReadTouches())
            {
                seen.Add(id);
                if (state == TouchLocationState.Pressed && !_fingers.ContainsKey(id))
                {
                    var f = new Finger { Id = id, Start = pos, Pos = pos, Last = pos, StartTime = now - age, Role = Classify(g, pos), Touch = id != -1 || TouchMode };
                    _fingers[id] = f;
                    OnPress(g, f);
                }
                else if (_fingers.TryGetValue(id, out var f))
                {
                    f.Last = f.Pos;
                    f.Pos = pos;
                    if (f.Role == Role.World) f.Travel += Vector2.Distance(f.Pos, f.Last);
                    if (Vector2.Distance(f.Pos, f.Start) > 12f * Gui / 3f) f.Moved = true;
                    if (state == TouchLocationState.Released || state == TouchLocationState.Invalid)
                    {
                        if (state == TouchLocationState.Released)
                        {
                            if (f.Role == Role.Screen)
                            {
                                HandleSplitHold(g, f, now - age);
                                ScreenMove(g, f);
                            }
                            OnRelease(g, f, now - age, gestureTravel);
                        }
                        _fingers.Remove(id);
                    }
                }
            }
            // Fingers that vanished without a release event.
            if (TouchSeen)
            {
                var gone = new List<int>();
                foreach (var k in _fingers.Keys) if (!seen.Contains(k)) gone.Add(k);
                foreach (var k in gone) _fingers.Remove(k);
            }
            ActiveTouches = _fingers.Count;

            bool forward = false;
            foreach (var f in _fingers.Values)
            {
                switch (f.Role)
                {
                    case Role.World:
                        if (g.Screen != Screen.None || ChatOpen)
                        {
                            f.Role = Role.None;
                            break;
                        }
                        c.LookDX += (f.Pos.X - f.Last.X) * Sensitivity;
                        c.LookDY += (f.Pos.Y - f.Last.Y) * Sensitivity;
                        f.Last = f.Pos;
                        if (!f.Mining && !f.UsingItem && f.Travel < gestureTravel && now - f.StartTime >= HoldToBreak)
                        {
                            f.UsingItem = g.Player.Food.CanEat(g.Inv.Held.Def) || g.Inv.Held.Def?.Name is ("bow" or "crossbow" or "trident" or "brush");
                            f.Mining = !f.UsingItem;
                        }
                        if (f.UsingItem) c.UseHeld = true;
                        // Once mining starts it continues block after block, even while the finger aims.
                        if (f.Mining) c.MineHeld = true;
                        break;
                    case Role.DPad:
                    case Role.Sneak:
                        // Bedrock lets the finger slide between arrows.
                        if (In(_up, f.Pos) || (In(_upLeft, f.Pos) && forwardHeld) || (In(_upRight, f.Pos) && forwardHeld)) { c.Forward = 1f; forward = true; }
                        if (In(_down, f.Pos)) c.Forward = -1f;
                        if (In(_left, f.Pos)) c.Strafe = -1f;
                        if (In(_right, f.Pos)) c.Strafe = 1f;
                        if (forwardHeld && In(_upLeft, f.Pos)) c.Strafe = -1f;
                        if (forwardHeld && In(_upRight, f.Pos)) c.Strafe = 1f;
                        break;
                    case Role.Jump:
                        if (_swimControls && In(_swimDown, f.Pos)) c.Sink = true;
                        else c.Jump = true;
                        break;
                    case Role.Sink:
                        if (_swimControls)
                        {
                            if (In(_swimUp, f.Pos)) c.Jump = true;
                            else if (In(_swimDown, f.Pos)) c.Sink = true;
                        }
                        break;
                    case Role.Screen:
                        HandleSplitHold(g, f, now);
                        ScreenMove(g, f);
                        break;
                }
            }

            // Double-tap forward to sprint (Bedrock); releasing forward stops it.
            if (forward && !_forwardWasDown)
            {
                if (now - _lastForwardTap < 0.3) _sprintToggle = true;
                _lastForwardTap = now;
            }
            if (!forward) _sprintToggle = false;
            _forwardWasDown = forward;
            forwardHeld = forward;

            c.Sneak = !_swimControls && _sneakToggle;
            c.Sprint = _sprintToggle || _sprintLatched;
            return ChatOpen ? default : c;
        }

        private bool forwardHeld;
        private bool _sprintLatched;

        private Role Classify(VoxelGame g, Vector2 p)
        {
            if (g.DeathTicks > 0 || ChatOpen || MenuOpen || g.Screen != Screen.None) return Role.Screen;
            if (In(_pauseBtn, p)) return Role.Pause;
            if (In(_chatBtn, p)) return Role.Chat;
            if (In(_emoteBtn, p)) return Role.Emote;
            if (In(_invBtn, p)) return Role.InvButton;
            if (In(_hotbar, p)) return Role.Hotbar;
            if (!_swimControls && In(_center, p)) return Role.Sneak;
            if (In(_up, p) || In(_down, p) || In(_left, p) || In(_right, p)) return Role.DPad;
            if (In(_swimControls ? _swimUp : _jump, p)) return Role.Jump;
            if (_swimControls && In(_swimDown, p)) return Role.Sink;
            if (In(_sprintBtn, p)) return Role.Sprint;
            foreach (var f in _fingers.Values)
                if (f.Role == Role.World) return Role.None;
            return Role.World;
        }

        private void OnPress(VoxelGame g, Finger f)
        {
            if (f.Role is Role.InvButton or Role.Pause or Role.Chat or Role.Emote) UiClick();
            switch (f.Role)
            {
                case Role.Hotbar:
                    g.SelectHotbar(Math.Clamp((int)((f.Pos.X - _hotbar.X - Gui) / (20f * Gui)), 0, 8));
                    break;
                case Role.Sneak:
                    _sneakToggle = !_sneakToggle;
                    break;
                case Role.Sprint:
                    _sprintLatched = !_sprintLatched;
                    break;
                case Role.InvButton:
                    g.Screen = g.Mode==VoxelMode.Creative?Screen.Creative:Screen.Inventory;
                    break;
                case Role.Pause:
                    OpenPause();
                    break;
                case Role.Chat:
                    OpenChat(f.Touch);
                    break;
                case Role.Emote:
                    OpenEmotes();
                    break;
                case Role.Screen:
                    ScreenPress(g, f);
                    break;
            }
        }

        private void OnRelease(VoxelGame g, Finger f, double now, float gestureTravel)
        {
            if (!ChatOpen && f.Role == Role.World && g.Screen == Screen.None && !f.Mining && !f.UsingItem &&
                f.Travel <= gestureTravel && now - f.StartTime < TapDuration)
            {
                g.QueueAttackTap();
                g.QueueUse();
            }
            if (f.Role == Role.Screen)
            {
                if (g.DeathTicks > 0) { DeathRelease(g, f); return; }
                if (ChatOpen) { ChatRelease(g, f); return; }
                if (MenuOpen) { OptionsRelease(g, f); return; }
                if (f.EnchantOption>=0)
                {
                    if(g.Screen==Screen.Enchanting && In(EnchantOptionRect(f.EnchantOption),f.Pos))
                        g.CompleteEnchanting(f.EnchantOption);
                    return;
                }
                if (f.SplitSlider) return;
                if (f.DragActive && (f.DragVisited.Count > 1 || f.Touch && f.Moved && f.DragVisited.Count > 0)) DistributeDrag(g, f);
                else if (f.PendingClick && !f.Moved) ScreenTap(g, f, now);
                f.DragActive = false;
                f.PendingClick = false;
                f.DragVisited.Clear();
            }
        }

        // ------------------------------------------------------------- inventory screen

        private Rectangle SlotRect(int px, int py) => new Rectangle(_panel.X + px * Gui, _panel.Y + py * Gui, 16 * Gui, 16 * Gui);

        private IEnumerable<(Rectangle r, int kind, int index)> ScreenSlots(VoxelGame g)
        {
            if(g.Screen==Screen.Creative) yield break;
            int invY = g.Screen == Screen.Storage ? 31 + 18*(g.StorageSlots/9) : 84;
            // kind 0 = inventory slot, 1 = craft grid (3x3 index), 2 = result
            for (int i = 0; i < 27; i++) yield return (SlotRect(8 + (i % 9) * 18, invY + (i / 9) * 18), 0, 9 + i);
            for (int i = 0; i < 9; i++) yield return (SlotRect(8 + i * 18, invY+58), 0, i);
            if (g.Screen == Screen.Trading) yield break;
            if(g.Screen==Screen.Brewing)
            {
                for(int i=0;i<3;i++) yield return (SlotRect(57+i*20,55),1,i);
                yield return (SlotRect(77,23),1,3);
                yield return (SlotRect(35,23),1,4);
                yield break;
            }
            if(g.Screen is Screen.Enchanting or Screen.Anvil)
            {
                yield return (SlotRect(12,28),1,0);
                yield return (SlotRect(32,28),1,1);
                if(g.Screen==Screen.Anvil) yield return (SlotRect(125,28),2,0);
                yield break;
            }
            if (g.Screen == Screen.Storage)
            {
                for (int i = 0; i < g.StorageSlots; i++)
                    yield return (SlotRect(8 + (i % 9) * 18, 18 + (i / 9) * 18), 4, i);
                yield break;
            }
            if (g.Screen == Screen.Inventory)
                for (int i = 0; i < 4; i++) yield return (SlotRect(8, 8 + i * 18), 3, i);
            if (g.Screen == Screen.Smithing)
            {
                yield return (SlotRect(8, 48), 1, 0);
                yield return (SlotRect(26, 48), 1, 1);
                yield return (SlotRect(44, 48), 1, 2);
                yield return (SlotRect(98, 48), 2, 0);
            }
            else if (g.Screen == Screen.Furnace)
            {
                yield return (SlotRect(56, 17), 1, 0);
                if (g.OpenedFurnace.Kind != FurnaceKind.Campfire) yield return (SlotRect(56, 53), 1, 1);
                yield return (SlotRect(116, 35), 2, 0);
            }
            else if (g.Screen == Screen.Stonecutter)
            {
                yield return (SlotRect(20, 33), 1, 0);
                yield return (SlotRect(143, 33), 2, 0);
            }
            else if (g.Screen == Screen.CraftingTable)
            {
                for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    yield return (SlotRect(30 + x * 18, 17 + y * 18), 1, y * 3 + x);
                yield return (SlotRect(124, 35), 2, 0);
            }
            else
            {
                for (int y = 0; y < 2; y++)
                for (int x = 0; x < 2; x++)
                    yield return (SlotRect(98 + x * 18, 18 + y * 18), 1, y * 3 + x);
                yield return (SlotRect(154, 28), 2, 0);
            }
        }

        private (Rectangle r, int kind, int index)? ScreenSlotAt(VoxelGame g, Vector2 p)
        {
            foreach (var slot in ScreenSlots(g))
            {
                Rectangle hit = slot.r;
                hit.Inflate(Gui, Gui);
                if (In(hit, p)) return slot;
            }
            return null;
        }

        private const int StorageKey = Inventory.Size + 13;
        private static int SlotKey(int kind, int index) => kind switch
        {
            0 => index, 3 => Inventory.Size + 9 + index, 4 => StorageKey + index, _ => Inventory.Size + index
        };
        private static ref ItemStack StackAt(VoxelGame g, int key)
        {
            if (key < Inventory.Size) return ref g.Inv.Slots[key];
            if (key >= StorageKey) return ref g.StorageSlot(key - StorageKey);
            if (key >= Inventory.Size + 9) return ref g.Inv.Armor[key - Inventory.Size - 9];
            if(g.Screen==Screen.Brewing) return ref g.OpenedBrewing.Slots[key-Inventory.Size];
            return ref (g.Screen == Screen.Furnace ? ref g.OpenedFurnace.Slots[key - Inventory.Size] : ref g.Inv.Craft[key - Inventory.Size]);
        }

        private static bool CanPlaceStack(VoxelGame g, int key, ItemStack stack)
        {
            if (key >= StorageKey && g.OpenShulker && stack.Def is ItemDef item && Blocks.Get(item.PlacesBlock).ShulkerBox) return false;
            if (stack.IsEmpty || key >= StorageKey) return true;
            if(g.Screen==Screen.Brewing&&key>=Inventory.Size)
            {
                int index=key-Inventory.Size;
                if(index<3) return Potions.IsBottle(stack.Def?.Name);
                if(index==4) return stack.Def?.Name=="blaze_powder";
            }
            if(g.Screen==Screen.Enchanting&&key==Inventory.Size+1) return stack.Def?.Name=="lapis_lazuli";
            if (key >= Inventory.Size + 9)
            {
                string suffix = new[] { "_helmet", "_chestplate", "_leggings", "_boots" }[key - Inventory.Size - 9];
                return stack.Def?.Name.EndsWith(suffix, StringComparison.Ordinal) == true ||
                    suffix == "_helmet" && stack.Def?.Name == "carved_pumpkin" ||
                    suffix == "_chestplate" && stack.Def?.Name == "elytra";
            }
            return g.Screen != Screen.Furnace || key != Inventory.Size + 1 ||
                (g.Recipes?.FuelTicks(stack.Id) ?? 0) > 0 || stack.Def?.Name == "bucket";
        }

        private void ScreenPress(VoxelGame g, Finger f)
        {
            if (g.DeathTicks > 0 || ChatOpen) return;
            if (MenuOpen) { OptionsPress(f); return; }
            if(g.Screen==Screen.Creative){CreativePress(g,f.Pos);return;}
            if (g.Screen == Screen.Trading && TradePress(g, f)) return;
            if (g.Screen == Screen.Stonecutter && StonecutPress(g, f)) return;
            if(g.Screen==Screen.Enchanting)
                for(int i=0;i<3;i++)
                    if(In(EnchantOptionRect(i),f.Pos)) { f.EnchantOption=i; return; }
            if ((g.Screen is Screen.Inventory or Screen.CraftingTable) && HandleRecipeBook(g, f.Pos)) return;
            if (!In(_panel, f.Pos)) { g.CloseScreen(); return; }
            var slot = ScreenSlotAt(g, f.Pos);
            if (slot == null) return;
            f.PendingClick = true;
            if (slot.Value.kind == 2) return;
            int key = SlotKey(slot.Value.kind, slot.Value.index);
            f.PressSlot = key;
            f.DragOrigin = f.Touch ? _selectedSlot : -1;
            f.DragActive = f.Touch ? f.DragOrigin >= 0 && !StackAt(g, f.DragOrigin).IsEmpty : !g.Inv.Cursor.IsEmpty;
            if (f.DragActive) ScreenMove(g, f);
        }

        private void ScreenMove(VoxelGame g, Finger f)
        {
            if (g.DeathTicks > 0 || ChatOpen) return;
            if (MenuOpen) { OptionsMove(f); return; }
            if (f.StoneScroll) { StonecutScroll(g, f.Pos.Y); return; }
            if (!f.DragActive) return;
            var source = f.Touch ? StackAt(g, f.DragOrigin) : g.Inv.Cursor;
            if (source.IsEmpty) return;
            // Fast swipes can cross more than one slot between frames.
            int steps = Math.Clamp((int)MathF.Ceiling(Vector2.Distance(f.Last, f.Pos) / (4f * Gui)), 1, 256);
            for (int i = 0; i <= steps; i++)
            {
                var slot = ScreenSlotAt(g, Vector2.Lerp(f.Last, f.Pos, i / (float)steps));
                if (!slot.HasValue || slot.Value.kind == 2) continue;
                int key = SlotKey(slot.Value.kind, slot.Value.index);
                if (key == f.DragOrigin || f.DragVisited.Contains(key) || !CanPlaceStack(g, key, source)) continue;
                var target = StackAt(g, key);
                if (f.Touch ? !target.IsEmpty : !target.IsEmpty && !Inventory.Same(source, target)) continue;
                f.DragVisited.Add(key);
            }
            f.Last = f.Pos;
        }

        private void HandleSplitHold(VoxelGame g, Finger f, double now)
        {
            if (MenuOpen || !f.Touch || f.PressSlot < 0 || g.Screen == Screen.None) return;
            var stack = StackAt(g, f.PressSlot);
            if (stack.IsEmpty || stack.Count < 2) return;
            if (!f.SplitSlider)
            {
                if (f.Moved || now - f.StartTime < HoldToBreak) return;
                f.SplitSlider = true;
                f.DragActive = false;
                f.DragVisited.Clear();
                _selectedSlot = f.PressSlot;
                _lastTapped = -1;
            }
            float portion = Math.Clamp(0.5f + (f.Pos.X - f.Start.X) / (80f * Gui), 0f, 1f);
            _splitCount = Math.Clamp((int)MathF.Ceiling(stack.Count * portion), 1, stack.Count);
        }

        // Divide the cursor stack as evenly as possible among compatible slots visited by this gesture.
        private void DistributeDrag(VoxelGame g, Finger f)
        {
            ref var source = ref (f.Touch ? ref StackAt(g, f.DragOrigin) : ref g.Inv.Cursor);
            int total = f.Touch && _splitCount > 0 ? Math.Min(source.Count, _splitCount) : source.Count;
            int share = total / f.DragVisited.Count, remainder = total % f.DragVisited.Count;
            for (int i = 0; i < f.DragVisited.Count && !source.IsEmpty; i++)
            {
                int key = f.DragVisited[i];
                if (!CanPlaceStack(g, key, source)) continue;
                ref var target = ref StackAt(g, key);
                if (f.Touch ? !target.IsEmpty : !target.IsEmpty && !Inventory.Same(source, target)) continue;
                Inventory.MoveTo(ref source, ref target, share + (f.Touch && i < remainder ? 1 : 0));
            }
            if (f.Touch && source.IsEmpty) _selectedSlot = -1;
            _splitCount = 0;
            _lastTapped = -1;
        }

        private void ScreenTap(VoxelGame g, Finger f, double now)
        {
            var slot = ScreenSlotAt(g, f.Pos);
            if (!slot.HasValue) return;
            bool held = f.Touch && now - f.StartTime >= HoldToBreak;
            if (slot.Value.kind == 2)
            {
                g.TakeCraftResult(maximum: held, toInventory: f.Touch);
                _selectedSlot = -1;
                _splitCount = 0;
                _lastTapped = -1;
                return;
            }

            int key = SlotKey(slot.Value.kind, slot.Value.index);
            ref ItemStack target = ref StackAt(g, key);
            _detailsUntil = g.World.TickCount + 60;
            bool doubleTap = _lastTapped == key && now - _lastTapAt < 0.3 && !held;
            _lastTapped = doubleTap || held ? -1 : key;
            _lastTapAt = now;
            if (!f.Touch)
            {
                if (doubleTap && !g.Inv.Cursor.IsEmpty) CollectStacks(g, ref g.Inv.Cursor, -1);
                else if (CanPlaceStack(g, key, g.Inv.Cursor)) Inventory.Click(ref target, ref g.Inv.Cursor);
                return;
            }
            if (!g.Inv.Cursor.IsEmpty)
            {
                if (CanPlaceStack(g, key, g.Inv.Cursor)) Inventory.Click(ref target, ref g.Inv.Cursor);
                return;
            }
            if (doubleTap && !target.IsEmpty)
            {
                CollectStacks(g, ref target, key);
                _selectedSlot = -1;
                _splitCount = 0;
                return;
            }
            if (held && !target.IsEmpty)
            {
                _selectedSlot = key;
                _splitCount = (target.Count + 1) / 2;
                return;
            }
            if (_selectedSlot >= 0 && _selectedSlot != key)
            {
                ref ItemStack source = ref StackAt(g, _selectedSlot);
                if (CanPlaceStack(g, key, source) && (target.IsEmpty || Inventory.Same(source, target) ||
                    CanPlaceStack(g, _selectedSlot, target)))
                    Inventory.MoveTo(ref source, ref target, _splitCount > 0 ? _splitCount : source.Count);
                _selectedSlot = -1;
            }
            else _selectedSlot = target.IsEmpty || _selectedSlot == key ? -1 : key;
            _splitCount = 0;
        }

        private static void UiClick() => JavaSoundBank.Play("ui.button.click", 0.25f);

        private void CollectStacks(VoxelGame g, ref ItemStack target, int skip)
        {
            int max = target.Def?.MaxStack ?? 1;
            foreach (var (_, kind, index) in ScreenSlots(g))
            {
                if (kind == 2 || target.Count >= max) continue;
                int key = SlotKey(kind, index);
                if (key == skip) continue;
                ref ItemStack source = ref StackAt(g, key);
                if (Inventory.Same(source, target)) Inventory.MoveTo(ref source, ref target, source.Count);
            }
        }

        private void DrawTouchSplit(SpriteBatch sb, VoxelGame g, Texture2D px)
        {
            if (!TouchMode || _selectedSlot < 0) return;
            var selected = StackAt(g, _selectedSlot);
            if (selected.IsEmpty) return;
            Finger drag = null;
            foreach (var f in _fingers.Values)
                if (f.Touch && f.DragActive && f.Moved && f.DragOrigin == _selectedSlot) { drag = f; break; }
            int total = _splitCount > 0 ? Math.Min(_splitCount, selected.Count) : selected.Count;
            foreach (var (r, kind, index) in ScreenSlots(g))
            {
                if (kind == 2) continue;
                int key = SlotKey(kind, index);
                if (key == _selectedSlot && _splitCount > 0)
                {
                    var bar = new Rectangle(r.Center.X - 40 * Gui, r.Y - 22 * Gui, 80 * Gui, 26 * Gui);
                    var frame = _pack.Bedrock("ui/stack_progress_bar_down_arrow");
                    var fill = _pack.Bedrock("ui/stack_progress_bar_fill");
                    var shaft = new Rectangle(bar.X + 8 * Gui, bar.Y + 8 * Gui, 64 * Gui, 10 * Gui);
                    if (frame != null) sb.Draw(frame, bar, Color.White);
                    else sb.Draw(px, shaft, Color.Black);
                    shaft.Width = shaft.Width * total / selected.Count;
                    if (fill != null && shaft.Width > 0)
                        sb.Draw(fill, shaft, new Rectangle(0, 0, Math.Max(1, fill.Width * total / selected.Count), fill.Height), Color.White);
                    else if (shaft.Width > 0) sb.Draw(px, shaft, new Color(118, 209, 82));
                    Text(sb, total.ToString(), new Vector2(bar.Center.X, bar.Y + 13 * Gui), Color.White, Gui, 0.5f, 0.5f);
                }
                if (drag == null || drag.DragVisited.Count == 0) continue;
                int visited = drag.DragVisited.IndexOf(key);
                if (visited < 0) continue;
                int amount = total / drag.DragVisited.Count + (visited < total % drag.DragVisited.Count ? 1 : 0);
                if (amount <= 0) continue;
                sb.Draw(px, r, new Color(177, 245, 125) * 0.68f);
                DrawStack(sb, selected.WithCount(amount), r);
            }
        }

        // ------------------------------------------------------------- drawing

        public void Draw(SpriteBatch sb, VoxelGame g, string debug, Texture2D inventoryAvatar = null)
        {
            _storageRows = g.Screen == Screen.Storage ? g.StorageSlots/9 : 0;
            Layout(_hudViewport.Width, _hudViewport.Height);
            Texture2D px = TextureAssets.MagicPixel.Value;
            if (g.DeathTicks > 0) { DrawDeath(sb, g, px); DrawJavaChat(sb, g, px); return; }
            _deathConfirm = false;
            if (MenuOpen) { DrawOptions(sb, px); return; }

            // Crosshair (Java draws it inverted; white with alpha reads fine on phones).
            if (g.Perspective == Perspective.FirstPerson && g.Screen == Screen.None)
            {
                var r = new Rectangle(_w / 2 - 15 * Gui / 2, _h / 2 - 15 * Gui / 2, 15 * Gui, 15 * Gui);
                if (Gfx("hud/crosshair", "gui/icons", new Rectangle(0, 0, 15, 15), out var t, out var src)) sb.Draw(t, r, src, Color.White * 0.9f);
                else { sb.Draw(px, new Rectangle(_w / 2 - 9, _h / 2 - 1, 18, 2), Color.White); sb.Draw(px, new Rectangle(_w / 2 - 1, _h / 2 - 9, 2, 18), Color.White); }
            }

            // Hotbar: Bedrock pocket UI sprites (hotbar_start_cap + hotbar_0..8 + hotbar_end_cap, selected_hotbar_slot),
            // with the "..." inventory slot after it like Bedrock on phones. Falls back to Java's widgets.
            Texture2D BU(string n) => _pack.Bedrock("ui/" + n);
            if (BU("hotbar_0") is Texture2D)
            {
                int x = _hotbar.X;
                if (BU("hotbar_start_cap") is Texture2D sc) sb.Draw(sc, new Rectangle(x, _hotbar.Y, Gui, 22 * Gui), Color.White * 0.65f);
                x += Gui;
                for (int i = 0; i < 9; i++, x += 20 * Gui)
                    if (BU("hotbar_" + i) is Texture2D cell) sb.Draw(cell, new Rectangle(x, _hotbar.Y, 20 * Gui, 22 * Gui), Color.White);
                if (BU("hotbar_8") is Texture2D endSlot) sb.Draw(endSlot, _invBtn, Color.White);
                if (BU("hotbar_end_cap") is Texture2D ec)
                    sb.Draw(ec, new Rectangle(_invBtn.Right, _hotbar.Y, Gui, 22 * Gui), Color.White * 0.65f);
                bool pressed = Pressed(_invBtn);
                // The pocket button is centered over its own hotbar slot, with a one-pixel bevel.
                Rectangle button = new Rectangle(_invBtn.X + 2 * Gui, _invBtn.Y + 3 * Gui, 16 * Gui, 16 * Gui);
                if (BU(pressed ? "button_borderless_lightpressed" : "button_borderless_light") is Texture2D art)
                    DrawBedrockBevel(sb, art, button, Color.White * 0.45f);
                if ((BU("elipses") ?? BU("more_dots")) is Texture2D dots)
                    sb.Draw(dots, new Rectangle(_invBtn.Center.X - 7 * Gui, _invBtn.Center.Y - Gui - Gui / 2, 14 * Gui, 4 * Gui), Color.White * 0.65f);
                if (BU("selected_hotbar_slot") is Texture2D sel)
                    sb.Draw(sel, new Rectangle(_hotbar.X + g.Inv.Selected * 20 * Gui - Gui, _hotbar.Y - Gui, 24 * Gui, 24 * Gui), Color.White);
            }
            else if (Gfx("hud/hotbar", "gui/widgets", new Rectangle(0, 0, 182, 22), out var hb, out var hbSrc))
            {
                sb.Draw(hb, _hotbar, hbSrc, Color.White);
                if (Gfx("hud/hotbar_selection", "gui/widgets", new Rectangle(0, 22, 24, 24), out var sel, out var selSrc))
                    sb.Draw(sel, new Rectangle(_hotbar.X - Gui + g.Inv.Selected * 20 * Gui, _hotbar.Y - Gui, 24 * Gui, selSrc.Height * Gui), selSrc, Color.White);
                for (int k = -1; k <= 1; k++)
                    sb.Draw(px, new Rectangle(_invBtn.Center.X + k * 5 * Gui - Gui, _invBtn.Center.Y - Gui, 2 * Gui, 2 * Gui), Color.White);
            }
            else sb.Draw(px, _hotbar, Color.Black * 0.5f);
            for (int i = 0; i < 9; i++)
                DrawStack(sb, g.Inv.Slots[i], new Rectangle(_hotbar.X + (3 + i * 20) * Gui, _hotbar.Y + 3 * Gui, 16 * Gui, 16 * Gui));

            // Hearts (1.20.2+: gui/sprites/hud/heart/*; older: icons.png 16,0 / 52,0 / 61,0)
            {
                int hp = (int)MathF.Ceiling(g.Player.Health);
                bool flash = g.Player.HurtTime > 0 && g.Player.HurtTime % 4 < 2;
                bool hasC = Gfx(flash ? "hud/heart/container_blinking" : "hud/heart/container", "gui/icons", new Rectangle(flash ? 25 : 16, 0, 9, 9), out var ct, out var cs);
                bool hasF = Gfx("hud/heart/full", "gui/icons", new Rectangle(52, 0, 9, 9), out var ft, out var fs);
                bool hasH = Gfx("hud/heart/half", "gui/icons", new Rectangle(61, 0, 9, 9), out var ht, out var hs);
                for (int i = 0; i < 10 && hasC; i++)
                {
                    var r = new Rectangle(_hotbar.X + i * 8 * Gui, _hotbar.Y - 10 * Gui, 9 * Gui, 9 * Gui);
                    sb.Draw(ct, r, cs, Color.White);
                    if (hp >= i * 2 + 2 && hasF) sb.Draw(ft, r, fs, Color.White);
                    else if (hp == i * 2 + 1 && hasH) sb.Draw(ht, r, hs, Color.White);
                }
            }

            DrawFoodAndAir(sb, g.Player);
            if(g.Screen==Screen.None) DrawAdventureStatus(sb,g,px);

            // Held item name (Java shows it above the hotbar after switching)
            if (g.DeathTicks == 0)
            {
                var experience = g.ExperienceLevel();
                var bar = new Rectangle(_hotbar.X + Gui, _hotbar.Y - 3 * Gui, _hotbar.Width - 22 * Gui, 2 * Gui);
                sb.Draw(px, bar, new Color(22, 42, 27));
                if (experience.Progress > 0)
                    sb.Draw(px, new Rectangle(bar.X, bar.Y, Math.Max(1, (int)(bar.Width * experience.Progress)), bar.Height), new Color(137, 230, 85));
                if (experience.Level > 0)
                    Text(sb, experience.Level.ToString(), new Vector2(bar.Center.X, bar.Y - 7 * Gui), new Color(147, 235, 86), Gui, 0.5f);
            }
            if (g.ToastTicks > 0 && g.Toast != null)
            {
                float a = Math.Min(1f, g.ToastTicks / 10f);
                Text(sb, g.Toast, new Vector2(_w / 2f, _hotbar.Y - 22 * Gui), Color.White * a, Gui, 0.5f, 0.5f);
            }

            if (g.Screen != Screen.None) DrawScreen(sb, g, px, inventoryAvatar);
            else if (!ChatOpen) DrawTouchControls(sb, px);
            DrawJavaChat(sb, g, px);

            if (ShowDebug && debug != null)
                Text(sb, debug, new Vector2(Gui * 2, Gui * 2), Color.White, Math.Max(1, Gui / 2));

        }

        private void DrawFoodAndAir(SpriteBatch sb, PlayerEntity player)
        {
            var foodEmpty = _pack.JavaIfExists("gui/sprites/hud/food_empty");
            var foodFull = _pack.JavaIfExists("gui/sprites/hud/food_full");
            var foodHalf = _pack.JavaIfExists("gui/sprites/hud/food_half");
            bool showAir = player.HeadInWater || player.Air < PlayerEntity.MaxAir;
            var airFull = showAir ? _pack.JavaIfExists("gui/sprites/hud/air") : null;
            var airEmpty = showAir ? _pack.JavaIfExists("gui/sprites/hud/air_empty") : null;
            int bubbles = (int)MathF.Ceiling(Math.Max(0, player.Air) / 30f);
            for (int i = 0; i < 10; i++)
            {
                var r = new Rectangle(_hotbar.Right - (9 + 8 * i) * Gui, _hotbar.Y - 10 * Gui, 9 * Gui, 9 * Gui);
                if (foodEmpty != null) sb.Draw(foodEmpty, r, Color.White);
                int level = player.Food.Level - 2 * i;
                var food = level >= 2 ? foodFull : level == 1 ? foodHalf : null;
                if (food != null) sb.Draw(food, r, Color.White);
                var bubble = i < bubbles ? airFull : airEmpty;
                if (bubble != null)
                {
                    r.Y -= 10 * Gui;
                    sb.Draw(bubble, r, Color.White);
                }
            }
        }

        /// <summary>Minecraft-font text; falls back to Terraria's font if ascii.png is missing. anchorX: 0 left, 0.5 centre, 1 right.</summary>
        private void Text(SpriteBatch sb, string s, Vector2 at, Color c, float scale, float anchorX = 0f, float anchorY = 0f, bool shadow = true)
        {
            if (Font.Loaded)
            {
                float w = Font.Width(s) * scale, h = 8 * scale * (1 + s.Split('\n').Length - 1);
                Font.Draw(sb, s, new Vector2(MathF.Round(at.X - w * anchorX), MathF.Round(at.Y - h * anchorY)), c, scale, shadow);
            }
            else Utils.DrawBorderString(sb, s, at, c, scale / 3f, anchorX, anchorY);
        }

        /// <summary>GUI sprite from 1.20.2+ (gui/sprites/...) or the legacy sheet region.</summary>
        private bool Gfx(string sprite, string legacySheet, Rectangle legacyRect, out Texture2D tex, out Rectangle src)
        {
            tex = _pack.JavaIfExists("gui/sprites/" + sprite);
            if (tex != null) { src = new Rectangle(0, 0, tex.Width, tex.Height); return true; }
            tex = _pack.JavaIfExists(legacySheet);
            src = legacyRect;
            return tex != null;
        }

        private void DrawStack(SpriteBatch sb, ItemStack s, Rectangle r)
        {
            if (s.IsEmpty) return;
            Rectangle src = _icons.IconRect(s.Id);
            if (src != Rectangle.Empty)
            {
                var dest = r;
                if (_icons.HasSolidIcon(s.Id)) dest.Inflate(Gui, Gui);
                sb.Draw(_icons.Icons, dest, src, Color.White);
            }
            else Text(sb, "?", r.Center.ToVector2(), Color.LightGray, Gui, 0.5f, 0.5f);
            if (s.Count > 1)
            {
                // ItemRenderer.renderGuiItemDecorations: count right-aligned at (x + 19 - 2 - w, y + 6 + 3).
                string n = s.Count.ToString();
                float k = r.Width / 16f;
                if (Font.Loaded) Font.Draw(sb, n, new Vector2(r.X + (17 - Font.Width(n)) * k, r.Y + 9 * k), Color.White, k);
                else Utils.DrawBorderString(sb, n, new Vector2(r.Right + Gui, r.Bottom + Gui), Color.White, Gui / 3.2f, 1f, 1f);
            }
            ItemDef d = s.Def;
            if (d != null && d.Durability > 0 && s.Damage > 0)
            {
                float frac = 1f - s.Damage / (float)d.Durability;
                var px = TextureAssets.MagicPixel.Value;
                var bar = new Rectangle(r.X + Gui, r.Bottom - 2 * Gui, 13 * Gui, 2 * Gui);
                sb.Draw(px, bar, Color.Black);
                sb.Draw(px, new Rectangle(bar.X, bar.Y, (int)(bar.Width * frac), Gui), Color.Lerp(Color.Red, Color.Lime, frac));
            }
        }

        private void DrawBedrockBevel(SpriteBatch sb, Texture2D texture, Rectangle area, Color tint)
        {
            int[] x = { area.Left, area.Left + Gui, area.Right - Gui, area.Right };
            int[] y = { area.Top, area.Top + Gui, area.Bottom - Gui, area.Bottom };
            int[] u = { 0, 1, texture.Width - 1, texture.Width };
            int[] v = { 0, 1, texture.Height - 1, texture.Height };
            for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                sb.Draw(texture, new Rectangle(x[col], y[row], x[col + 1] - x[col], y[row + 1] - y[row]),
                    new Rectangle(u[col], v[row], u[col + 1] - u[col], v[row + 1] - v[row]), tint);
        }

        private void Button(SpriteBatch sb, Texture2D tex, Texture2D pressedTex, Rectangle r, bool pressed, Texture2D px, float opacity = 0.85f)
        {
            Texture2D t = pressed && pressedTex != null ? pressedTex : tex;
            if (t != null) sb.Draw(t, r, Color.White * opacity);
            else sb.Draw(px, r, (pressed ? Color.White : Color.Gray) * 0.4f);
        }

        private bool Pressed(Rectangle r)
        {
            foreach (var f in _fingers.Values) if (In(r, f.Pos)) return true;
            return false;
        }

        private void DrawTouchControls(SpriteBatch sb, Texture2D px)
        {
            Texture2D B(string n) => _pack.Bedrock("controls/" + n);
            float opacity = _swimControls ? 0.50f : 0.85f;
            Button(sb, B("up"), B("up_pressed"), _up, Pressed(_up), px, opacity);
            Button(sb, B("down"), B("down_pressed"), _down, Pressed(_down), px, opacity);
            Button(sb, B("left"), B("left_pressed"), _left, Pressed(_left), px, opacity);
            Button(sb, B("right"), B("right_pressed"), _right, Pressed(_right), px, opacity);
            if (forwardHeld)
            {
                Button(sb, B("up_left"), B("up_left_pressed"), _upLeft, Pressed(_upLeft), px, opacity);
                Button(sb, B("up_right"), B("up_right_pressed"), _upRight, Pressed(_upRight), px, opacity);
            }
            if (_swimControls)
            {
                Button(sb, B("waterascend"), B("waterascend_pressed"), _swimUp, Pressed(_swimUp), px, opacity);
                Button(sb, B("waterdescend"), B("waterdescend_pressed"), _swimDown, Pressed(_swimDown), px, opacity);
            }
            else
            {
                Button(sb, B("sneak_dpad"), B("sneak_dpad_pressed"), _center, _sneakToggle, px);
                Button(sb, B("jump"), B("jump_pressed"), _jump, Pressed(_jump), px);
            }
            Button(sb, B(_sprintLatched ? "sprint_pressed" : "sprint"), null, _sprintBtn, _sprintLatched, px, opacity);
            var gui = _pack.Bedrock("ui/vanilla_gui");
            TopButton(_emoteBtn, new Rectangle(236, 46, 18, 18), "☺");
            TopButton(_chatBtn, new Rectangle(200, 82, 18, 18), "...");
            TopButton(_pauseBtn, new Rectangle(200, 64, 18, 18), "≡");

            void TopButton(Rectangle r, Rectangle source, string fallback)
            {
                if (gui != null && gui.Width >= source.Right && gui.Height >= source.Bottom)
                    sb.Draw(gui, r, source, Pressed(r) ? Color.White * 0.78f : Color.White);
                else
                {
                    Button(sb, null, null, r, Pressed(r), px);
                    Text(sb, fallback, r.Center.ToVector2(), Color.Black, Gui, 0.5f, 0.5f);
                }
            }
        }

        private void DrawScreen(SpriteBatch sb, VoxelGame g, Texture2D px, Texture2D inventoryAvatar)
        {
            sb.Draw(px, new Rectangle(0, 0, _w, _h), Color.Black * 0.55f);
            if(g.Screen==Screen.Creative){DrawCreativeCatalog(sb,g,px);return;}
            var furnace = g.OpenedFurnace;
            string asset = g.Screen switch
            {
                Screen.Furnace => furnace.Kind switch { FurnaceKind.BlastFurnace => "blast_furnace", FurnaceKind.Smoker => "smoker",
                    FurnaceKind.Campfire => null, _ => "furnace" },
                Screen.Stonecutter => "stonecutter",
                Screen.Storage => null,
                Screen.Smithing or Screen.Trading or Screen.Enchanting or Screen.Anvil or Screen.Brewing => null,
                Screen.CraftingTable => "crafting_table",
                _ => "inventory"
            };
            Texture2D bg = asset == null ? null : _pack.Java("gui/container/" + asset);
            if (bg != null) sb.Draw(bg, _panel, new Rectangle(0, 0, 176, 166), Color.White);
            else
            {
                sb.Draw(px, _panel, new Color(45, 60, 65));
                var inside = _panel;
                inside.Inflate(-2 * Gui, -2 * Gui);
                sb.Draw(px, inside, new Color(211, 218, 213));
                foreach (var (slot, _, _) in ScreenSlots(g))
                    sb.Draw(px, slot, new Color(144, 160, 154));
            }
            if (g.Screen == Screen.Inventory && inventoryAvatar != null)
                sb.Draw(inventoryAvatar, new Rectangle(_panel.X + 28 * Gui, _panel.Y + 8 * Gui, 43 * Gui, 67 * Gui), Color.White);
            string title = g.Screen switch
            {
                Screen.Furnace => furnace.Kind switch { FurnaceKind.BlastFurnace => "Blast Furnace", FurnaceKind.Smoker => "Smoker",
                    FurnaceKind.Campfire => "Campfire", _ => "Furnace" },
                Screen.Stonecutter => "Stonecutter",
                Screen.Storage => g.StorageTitle,
                Screen.Enchanting => "Enchanting Table",
                Screen.Anvil => "Anvil",
                Screen.Brewing => "Brewing Stand",
                Screen.Smithing => "Upgrade Gear",
                Screen.Trading => g.TradingVillager?.Profession ?? "Villager",
                _ => "Crafting"
            };
            if (g.Screen == Screen.Storage)
                Text(sb,"Inventory",new Vector2(_panel.X+8*Gui,_panel.Y+(20+_storageRows*18)*Gui),new Color(64,64,64),Gui,shadow:false);
            int titleX = g.Screen switch { Screen.Furnace => 88, Screen.Stonecutter or Screen.Smithing or Screen.Trading or Screen.Storage or Screen.Enchanting or Screen.Anvil or Screen.Brewing => 8, Screen.CraftingTable => 28, _ => 97 };
            Text(sb, title, new Vector2(_panel.X + titleX * Gui, _panel.Y + 6 * Gui), new Color(64, 64, 64), Gui,
                g.Screen == Screen.Furnace ? 0.5f : 0f, shadow: false);

            if (g.Screen == Screen.Trading)
            {
                sb.Draw(px, new Rectangle(_panel.X + 5 * Gui, _panel.Y + 15 * Gui, 166 * Gui, 68 * Gui), new Color(198, 198, 198));
                DrawTrades(sb, g, px);
            }
            else if (g.Screen == Screen.Furnace)
            {
                if (asset != null) DrawFurnaceProgress(sb, asset, furnace);
                else
                {
                    float progress = furnace.CookTotal > 0 ? (float)furnace.CookProgress / furnace.CookTotal : 0f;
                    sb.Draw(px, new Rectangle(_panel.X + 78 * Gui, _panel.Y + 42 * Gui, 26 * Gui, 4 * Gui), Color.DarkSlateGray);
                    sb.Draw(px, new Rectangle(_panel.X + 78 * Gui, _panel.Y + 42 * Gui, (int)(26 * Gui * progress), 4 * Gui), Color.OrangeRed);
                }
            }
            else if(g.Screen==Screen.Brewing)
            {
                var brew=g.OpenedBrewing;
                if(brew!=null)
                {
                    var bar=new Rectangle(_panel.X+105*Gui,_panel.Y+29*Gui,51*Gui,4*Gui);
                    sb.Draw(px,bar,Color.DarkSlateGray);
                    if(brew.Remaining>0)
                    {
                        int fill=(int)(bar.Width*(1-brew.Remaining/400f));
                        if(fill>0) sb.Draw(px,new Rectangle(bar.X,bar.Y,fill,bar.Height),Color.Orange);
                    }
                    Text(sb,$"Fuel {brew.Fuel}",new Vector2(bar.X,bar.Y+7*Gui),Color.DarkSlateGray,Gui);
                }
            }
            else if (g.Screen == Screen.Enchanting) DrawEnchantOptions(sb,g,px);
            else if (g.Screen == Screen.Anvil)
            {
                var result=g.AnvilResult();
                if(!result.Result.IsEmpty)
                    Text(sb,$"{result.Cost} levels",new Vector2(_panel.X+66*Gui,_panel.Y+53*Gui),Color.DarkSlateGray,Gui);
            }
            else if (g.Screen == Screen.Smithing)
            {
                Text(sb, "Template  Gear  Material", new Vector2(_panel.X + 8 * Gui, _panel.Y + 31 * Gui), Color.DarkSlateGray, Gui, shadow: false);
                Text(sb, ">", new Vector2(_panel.X + 76 * Gui, _panel.Y + 51 * Gui), Color.DarkSlateGray, Gui);
            }
            else if (g.Screen == Screen.Stonecutter) DrawStonecutter(sb, g, px);
            else if (g.Recipes != null && (g.Screen is Screen.Inventory or Screen.CraftingTable)) DrawRecipeBook(sb, g, px);

            Recipe recipe = g.CurrentRecipe();
            foreach (var (r, kind, index) in ScreenSlots(g))
            {
                int key = SlotKey(kind, index);
                if (kind != 2 && TouchMode && key == _selectedSlot)
                {
                    if (_pack.Bedrock("ui/pocket_ui_highlight_selected_slot") is Texture2D t)
                        sb.Draw(t, new Rectangle(r.X - 2 * Gui, r.Y - 2 * Gui, 20 * Gui, 20 * Gui), Color.White);
                    else
                    {
                        Color highlight = new Color(205, 239, 109);
                        sb.Draw(px, new Rectangle(r.X - Gui, r.Y - Gui, r.Width + 2 * Gui, Gui), highlight);
                        sb.Draw(px, new Rectangle(r.X - Gui, r.Bottom, r.Width + 2 * Gui, Gui), highlight);
                        sb.Draw(px, new Rectangle(r.X - Gui, r.Y, Gui, r.Height), highlight);
                        sb.Draw(px, new Rectangle(r.Right, r.Y, Gui, r.Height), highlight);
                    }
                }
                if (kind == 0) DrawStack(sb, g.Inv.Slots[index], r);
                else if (kind == 3) DrawStack(sb, g.Inv.Armor[index], r);
                else if (kind is 1 or 4) DrawStack(sb, StackAt(g, key), r);
                else if (g.Screen == Screen.Furnace) DrawStack(sb, furnace.Slots[2], r);
                else if (g.Screen == Screen.Anvil) DrawStack(sb,g.AnvilResult().Result,r);
                else if (g.Screen == Screen.Smithing) DrawStack(sb, g.SmithingResult(), r);
                else if (g.Screen == Screen.Stonecutter) DrawStack(sb, g.StonecutResult(), r);
                else if (recipe != null) DrawStack(sb, new ItemStack(recipe.ResultId, recipe.ResultCount), r);
                if (kind == 1 && (g.Screen is Screen.Inventory or Screen.CraftingTable) && g.Inv.Craft[index].IsEmpty)
                    DrawGhostIngredient(sb, r, index, g.GridSize, px);
            }
            DrawTouchSplit(sb, g, px);
            DrawItemDetails(sb, g, px);
            if (!g.Inv.Cursor.IsEmpty)
            {
                Vector2 at = MousePosition();
                DrawStack(sb, g.Inv.Cursor, new Rectangle((int)at.X - 8 * Gui, (int)at.Y - 8 * Gui, 16 * Gui, 16 * Gui));
            }
        }

        private void DrawAdventureStatus(SpriteBatch sb,VoxelGame game,Texture2D px)
        {
            int dragon=game.InEnd?game.Mobs.EndDragonHealth:0;
            bool raid=game.DimensionIndex==0&&game.RaidActive;
            var boss=game.Mobs.Mobs.Find(m=>m.Kind==MobKind.Wither&&!m.Dead&&!m.Removed&&
                Vector3.DistanceSquared(m.Pos,game.Player.Pos)<6400);
            if(dragon<=0&&!raid&&boss==null) return;
            int width=Math.Min(_w/3,185*Gui);
            int y=Math.Max(20*Gui,_h/15);
            var rect=new Rectangle((_w-width)/2,y+10*Gui,width,3*Gui);
            float progress=dragon>0?Math.Clamp(dragon/200f,0f,1f):
                boss!=null?Math.Clamp(boss.Health/300f,0f,1f):game.RaidWarningTicks>0?1f-Math.Clamp(game.RaidWarningTicks/600f,0f,1f):game.RaidWave/(float)game.RaidWaveLimit;
            string title=dragon>0?"Ender Dragon":boss!=null?"Wither":game.RaidWarningTicks>0?$"Raid Omen   {(game.RaidWarningTicks+19)/20}s":$"Raid   {game.RaidWave}/{game.RaidWaveLimit}";
            sb.Draw(px,rect,new Color(35,29,41));
            if(progress>0f) sb.Draw(px,new Rectangle(rect.X,rect.Y,(int)(rect.Width*progress),rect.Height),
                dragon>0?new Color(198,106,219):new Color(213,113,78));
            Text(sb,title,new Vector2(rect.Center.X,y),Color.White,Gui,.5f);
        }

        private Rectangle EnchantOptionRect(int row)
            => new(_panel.X+53*Gui,_panel.Y+(16+row*19)*Gui,116*Gui,17*Gui);

        private void DrawEnchantOptions(SpriteBatch sb,VoxelGame game,Texture2D px)
        {
            int level=game.ExperienceLevel().Level;
            for(int row=0;row<3;row++)
            {
                Rectangle area=EnchantOptionRect(row);
                var offer=game.EnchantmentChoice(row);
                bool available=offer is EnchantOffer entry && level>=entry.Required &&
                    game.Inv.Craft[1].Def?.Name=="lapis_lazuli" && game.Inv.Craft[1].Count>=entry.Cost;
                sb.Draw(px,area,available?new Color(49,100,91):new Color(75,82,95));
                if(offer is not EnchantOffer option) continue;
                var label=new Vector2(area.X+4*Gui,area.Y+Gui);
                Text(sb,$"{Enchantments.Name(option.Effect)} {Enchantments.LevelLabel(option.Rank)}",label,Color.White,Gui);
                label.Y+=8*Gui;
                Text(sb,$"Lv {option.Required}   Lapis {option.Cost}",label,new Color(134,218,222),Gui);
            }
        }

        private void DrawItemDetails(SpriteBatch sb, VoxelGame g, Texture2D px)
        {
            ItemStack stack = default;
            if (TouchMode && _selectedSlot >= 0 && g.World.TickCount < _detailsUntil)
                stack = StackAt(g, _selectedSlot);
            else if (!TouchMode && g.World.TickCount < _mouseDetailsUntil
                && ScreenSlotAt(g, MousePosition()) is { } hovered && hovered.kind != 2
                && SlotKey(hovered.kind, hovered.index) == _hoverKey)
                stack = StackAt(g, _hoverKey);
            if (stack.IsEmpty || stack.Def is not ItemDef item) return;

            string details = item.Tool != ToolType.None
                ? $"Damage {item.AttackDamage:0.#}  Attack rate {item.AttackSpeed:0.#}\nDurability {Math.Max(0, item.Durability - stack.Damage)}/{item.Durability}"
                : item.Name == "bow" ? $"Damage depends on draw\\nDurability {Math.Max(0, item.Durability - stack.Damage)}/{item.Durability}"
                : item.Durability > 0 ? $"Durability {Math.Max(0, item.Durability - stack.Damage)}/{item.Durability}"
                : item.Nutrition > 0 ? $"Food +{item.Nutrition}" : item.IsBlock ? "Building block" : "Item";
            if(Potions.IsBottle(item.Name)) details=Potions.DisplayName(stack.Payload);
            if(item.Name=="crossbow") details += stack.Payload>0?"\nLoaded":"\nUnloaded";
            foreach(var effect in Enchantments.All)
                if(stack.Level(effect) is int level && level>0)
                    details+=$"\n{Enchantments.Name(effect)} {Enchantments.LevelLabel(level)}";
            var lines = details.Split('\n');
            int width = Font.Loaded ? Font.Width(item.DisplayName) : item.DisplayName.Length * 6;
            foreach (var line in lines)
                width = Math.Max(width, Font.Loaded ? Font.Width(line) : line.Length * 6);
            int top = Math.Max(0, _panel.Bottom - (22 + 9 * lines.Length) * Gui);
            var bounds = new Rectangle(_panel.Center.X - (width + 12) * Gui / 2, top,
                (width + 12) * Gui, (15 + 9 * lines.Length) * Gui);
            sb.Draw(px, bounds, new Color(26, 34, 43, 245));
            sb.Draw(px, new Rectangle(bounds.X, top, bounds.Width, Gui), new Color(106, 174, 171));
            Vector2 label = new(bounds.X + 6 * Gui, top + 5 * Gui);
            Text(sb, item.DisplayName, label, Color.White, Gui);
            foreach (var line in lines)
            {
                label.Y += 9 * Gui;
                Text(sb, line, label, new Color(178, 213, 215), Gui);
            }
        }

        private void DrawFurnaceProgress(SpriteBatch sb, string asset, FurnaceState furnace)
        {
            const string prefix = "gui/sprites/container/";
            if (furnace.BurnRemaining > 0 && _pack.JavaIfExists(prefix + asset + "/lit_progress") is Texture2D flame)
            {
                int height = Math.Clamp((int)MathF.Ceiling(furnace.BurnRemaining * 13f / Math.Max(1, furnace.BurnTotal)) + 1, 1, 14);
                sb.Draw(flame, new Rectangle(_panel.X + 56 * Gui, _panel.Y + (50 - height) * Gui, 14 * Gui, height * Gui),
                    new Rectangle(0, 14 - height, 14, height), Color.White);
            }
            if (furnace.CookProgress > 0 && _pack.JavaIfExists(prefix + asset + "/burn_progress") is Texture2D arrow)
            {
                int width = Math.Clamp((int)MathF.Ceiling(furnace.CookProgress * 24f / Math.Max(1, furnace.CookTotal)), 1, 24);
                sb.Draw(arrow, new Rectangle(_panel.X + 79 * Gui, _panel.Y + 34 * Gui, width * Gui, 16 * Gui),
                    new Rectangle(0, 0, width, 16), Color.White);
            }
        }
    }
}
