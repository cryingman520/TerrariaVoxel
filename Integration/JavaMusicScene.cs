using System;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>Replace Terraria's normal biome soundtrack with Java Edition overworld music while voxel mode is active.</summary>
    public sealed class JavaMusicScene : ModSceneEffect
    {
        private static readonly string[] Tracks =
        {
            "sweden", "minecraft", "wet_hands", "subwoofer_lullaby", "mice_on_venus", "haggstrom",
            "living_mice", "clark", "dry_hands", "key", "one_more_day", "floating_dream",
            "comforting_memories", "fireflies", "left_to_bloom", "a_familiar_room"
        };
        private int _slot = -1;
        private string _track;

        public override int Music
        {
            get
            {
                if (_slot < 0)
                {
                    _track = Tracks[new Random().Next(Tracks.Length)];
                    _slot = MusicLoader.GetMusicSlot(Mod, "Music/Java/" + _track);
                    Mod.Logger.Info("Java 26.2 overworld music selected: " + _track + " (slot " + _slot + ").");
                }
                return _slot;
            }
        }

        public override SceneEffectPriority Priority => SceneEffectPriority.BiomeHigh;
        public override bool IsSceneEffectActive(Player player) => VoxelModSystem.Active;
    }
}
