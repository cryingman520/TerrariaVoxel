using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using MonoMod.RuntimeDetour;
using Terraria;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>
    /// Raw multi-touch straight from SDL (tModLoader Mobile turns off SDL's touch->mouse and
    /// FNA's TouchPanel stays empty, so we listen to SDL_FINGER* events ourselves).
    /// Positions are returned in the caller's supplied back-buffer pixel dimensions.
    /// </summary>
    public static class TouchInput
    {
        private const uint FingerDown = 0x700, FingerUp = 0x701, FingerMotion = 0x702;

        private sealed class State
        {
            public float X, Y, DownX, DownY;
            public long DownAt, UpAt;
            public bool Released, Reported;
        }

        private static readonly object Sync = new object();
        private static readonly Dictionary<long, State> Active = new Dictionary<long, State>();
        private static SDL2.SDL.SDL_EventFilter _watch;
        public static bool Installed { get; private set; }
        public static bool EverTouched { get; private set; }
        public static bool MouseMode { get; private set; }
        public static string Error;

        public static void Install()
        {
            if (Installed || Main.dedServ) return;
            try
            {
                _watch = OnEvent;
                SDL2.SDL.SDL_AddEventWatch(_watch, IntPtr.Zero);
                Installed = true;
            }
            catch (Exception e)
            {
                Error = e.Message;
            }
        }

        public static void Uninstall()
        {
            if (!Installed) return;
            try { SDL2.SDL.SDL_DelEventWatch(_watch, IntPtr.Zero); } catch { }
            Installed = false;
            lock (Sync) Active.Clear();
        }

        private static int OnEvent(IntPtr userdata, IntPtr ev)
        {
            uint type = (uint)Marshal.ReadInt32(ev);
            // SDL tags mouse events synthesized from touch with SDL_TOUCH_MOUSEID (uint.MaxValue).
            if (type >= 0x400 && type <= 0x403 && unchecked((uint)Marshal.ReadInt32(ev, 12)) != uint.MaxValue)
                MouseMode = true;
            if (type != FingerDown && type != FingerUp && type != FingerMotion) return 1;
            var e = Marshal.PtrToStructure<SDL2.SDL.SDL_TouchFingerEvent>(ev);
            if (e.touchId == -1) return 1; // mouse-emulated
            MouseMode = false;
            long key = (e.touchId << 16) ^ e.fingerId;
            lock (Sync)
            {
                if (type == FingerDown || !Active.TryGetValue(key, out var s))
                {
                    s = new State { DownX = e.x, DownY = e.y, DownAt = Stopwatch.GetTimestamp() };
                    Active[key] = s;
                }
                s.X = e.x; s.Y = e.y;
                if (type == FingerUp)
                {
                    s.Released = true;
                    s.UpAt = Stopwatch.GetTimestamp();
                }
                EverTouched = true;
            }
            return 1;
        }

        /// <summary>Snapshot of fingers; released ones are reported once then dropped.</summary>
        public static List<(int id, Vector2 pos, TouchLocationState state, double age)> Poll(int w, int h)
        {
            var list = new List<(int, Vector2, TouchLocationState, double)>();
            lock (Sync)
            {
                long now = Stopwatch.GetTimestamp();
                List<long> dead = null;
                foreach (var kv in Active)
                {
                    var s = kv.Value;
                    int id = (int)(kv.Key ^ (kv.Key >> 32));
                    if (!s.Reported)
                        list.Add((id, new Vector2(s.DownX * w, s.DownY * h), TouchLocationState.Pressed,
                            (now - s.DownAt) / (double)Stopwatch.Frequency));
                    if (s.Released || s.Reported || s.X != s.DownX || s.Y != s.DownY)
                        list.Add((id, new Vector2(s.X * w, s.Y * h),
                            s.Released ? TouchLocationState.Released : TouchLocationState.Moved,
                            s.Released ? (now - s.UpAt) / (double)Stopwatch.Frequency : 0d));
                    s.Reported = true;
                    if (s.Released) (dead ??= new List<long>()).Add(kv.Key);
                }
                if (dead != null) foreach (var k in dead) Active.Remove(k);
            }
            return list;
        }
    }

    /// <summary>
    /// Switches tModLoader Mobile's own on-screen buttons off while voxel mode is running,
    /// so only our Bedrock-style controls are on screen. Uses reflection: if the mobile UI
    /// assembly isn't there (PC) nothing happens.
    /// </summary>
    public static class NativeControls
    {
        private static readonly List<Hook> Hooks = new List<Hook>();
        public static string Status = "not found";
        public static bool IsMobile { get; private set; }

        public static void Install()
        {
            if (Hooks.Count > 0 || Main.dedServ) return;
            try
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "TmlMobile.MobileUI");
                IsMobile = asm != null || OperatingSystem.IsAndroid();
                var vc = asm?.GetType("TmlMobile.MobileUI.VirtualControls");
                if (vc == null) { Status = "not mobile"; return; }
                const BindingFlags F = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                int n = 0;
                foreach (var name in new[] { "ShouldShow", "ChatOnlyAllowed" })
                {
                    var m = vc.GetMethod(name, F, null, Type.EmptyTypes, null);
                    if (m == null || m.ReturnType != typeof(bool)) continue;
                    Hooks.Add(new Hook(m, new Func<Func<bool>, bool>(orig => !VoxelModSystem.Active && orig())));
                    n++;
                }
                Status = n == 2 ? "hidden" : $"partial ({n}/2)";
            }
            catch (Exception e)
            {
                Status = "failed: " + e.Message;
            }
        }

        public static void Uninstall()
        {
            foreach (var h in Hooks) { try { h.Dispose(); } catch { } }
            Hooks.Clear();
        }
    }
}
