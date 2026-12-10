using Terraria;
using Terraria.Audio;
using ReLogic.Utilities;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Integration
{
    internal static class TerrariaDrawHooks
    {
        public static void Install()
        {
            On_Main.DrawBackground += DrawBackground;
            On_Main.DrawSurfaceBG += DrawSurface;
            On_Main.DrawWaters += DrawWaters;
            On_Main.DoDraw_Waterfalls += DrawWaterfalls;
            On_Main.DrawRain += DrawRain;
            On_Main.GUIBarsDraw += DrawGuiBars;
            On_Main.DrawInterface_16_MapOrMinimap += DrawMinimap;
            On_Main.DrawInterface_29_SettingsButton += DrawHostSettings;
            On_Main.UpdateAudio += UpdateHostAudio;
            On_Main.Ambience += HostAmbience;
            On_Main.OpenPlayerChat += OpenChat;
            On_SoundEngine.PlaySound_int_Vector2_int += HostWeatherSound;
            On_SoundEngine.PlaySound_refSoundStyle_Nullable1_SoundUpdateCallback += HostStyleSound;
        }

        public static void Uninstall()
        {
            On_Main.DrawBackground -= DrawBackground;
            On_Main.DrawSurfaceBG -= DrawSurface;
            On_Main.DrawWaters -= DrawWaters;
            On_Main.DoDraw_Waterfalls -= DrawWaterfalls;
            On_Main.DrawRain -= DrawRain;
            On_Main.GUIBarsDraw -= DrawGuiBars;
            On_Main.DrawInterface_16_MapOrMinimap -= DrawMinimap;
            On_Main.DrawInterface_29_SettingsButton -= DrawHostSettings;
            On_Main.UpdateAudio -= UpdateHostAudio;
            On_Main.Ambience -= HostAmbience;
            On_Main.OpenPlayerChat -= OpenChat;
            On_SoundEngine.PlaySound_int_Vector2_int -= HostWeatherSound;
            On_SoundEngine.PlaySound_refSoundStyle_Nullable1_SoundUpdateCallback -= HostStyleSound;
        }

        private static void DrawBackground(On_Main.orig_DrawBackground orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawSurface(On_Main.orig_DrawSurfaceBG orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawWaters(On_Main.orig_DrawWaters orig, Main self, bool background)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self, background);
        }

        private static void DrawWaterfalls(On_Main.orig_DoDraw_Waterfalls orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawRain(On_Main.orig_DrawRain orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawGuiBars(On_Main.orig_GUIBarsDraw orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawMinimap(On_Main.orig_DrawInterface_16_MapOrMinimap orig, Main self)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig(self);
        }

        private static void DrawHostSettings(On_Main.orig_DrawInterface_29_SettingsButton orig)
        {
            if (!VoxelModSystem.RendersVoxelScene) orig();
        }

        private static void UpdateHostAudio(On_Main.orig_UpdateAudio orig, Main self)
        {
            if (!VoxelModSystem.Active) { orig(self); return; }
            // The host's looping rain/wind cues use ambientVolume, independently of the music and weather visuals.
            float ambient = Main.ambientVolume;
            Main.ambientVolume = 0;
            try { orig(self); }
            finally { Main.ambientVolume = ambient; }
        }

        private static bool _mutedHostAmbience;
        private static void HostAmbience(On_Main.orig_Ambience orig)
        {
            if (!VoxelModSystem.Active) { _mutedHostAmbience = false; orig(); }
            else if (!_mutedHostAmbience)
            {
                SoundEngine.StopAmbientSounds();
                _mutedHostAmbience = true;
            }
        }

        private static void HostWeatherSound(On_SoundEngine.orig_PlaySound_int_Vector2_int orig, int type, Vector2 position, int style)
        {
            // Terraria.Main.UpdateWeather: ID 43 is the delayed thunder one-shot.
            if (VoxelModSystem.Active && type is 10 or 11 or 12 or 43) return;
            orig(type, position, style);
        }

        private static SlotId HostStyleSound(On_SoundEngine.orig_PlaySound_refSoundStyle_Nullable1_SoundUpdateCallback original,
            ref SoundStyle style, Vector2? position, SoundUpdateCallback callback)
        {
            if (VoxelModSystem.Active && style.SoundPath is "Terraria/Sounds/Menu_Tick" or
                "Terraria/Sounds/Menu_Open" or "Terraria/Sounds/Menu_Close") return SlotId.Invalid;
            return original(ref style, position, callback);
        }

        private static void OpenChat(On_Main.orig_OpenPlayerChat original)
        {
            if (!VoxelModSystem.TryOpenChat()) original();
        }
    }
}
