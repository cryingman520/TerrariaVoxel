using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameInput;
using Terraria.ModLoader;

namespace TerrariaVoxel_Dev.Integration
{
    public struct KeyInput
    {
        public bool Up, Down, Left, Right, Jump, UseItem, UseTilePressed, UseTileHeld;
    }

    /// <summary>
    /// Bridges Terraria's player: captures movement/use flags (keyboard or TML Mobile's stick) for the voxel player,
    /// freezes and hides the 2D character and keeps it from taking damage while 3D mode is on.
    /// </summary>
    public sealed class VoxelModPlayer : ModPlayer
    {
        private static KeyInput _captured;
        private static bool _useTileWasDown, _useTileNow;

        public static KeyInput ConsumeInput()
        {
            if (Main.LocalPlayer != null) Capture(Main.LocalPlayer);
            var r = _captured;
            r.UseTileHeld = _useTileNow;
            r.UseTilePressed = _useTileNow && !_useTileWasDown;
            _useTileWasDown = _useTileNow;
            _useTileNow = false;
            _captured = default;
            return r;
        }

        private static void Capture(Player p)
        {
            _captured.Up |= p.controlUp;
            _captured.Down |= p.controlDown;
            _captured.Left |= p.controlLeft;
            _captured.Right |= p.controlRight;
            _captured.Jump |= p.controlJump;
            _captured.UseItem |= p.controlUseItem;
            _useTileNow |= p.controlUseTile;
        }

        private static void Freeze(Player p)
        {
            p.controlUp = p.controlDown = p.controlLeft = p.controlRight = false;
            p.controlJump = p.controlUseItem = p.controlUseTile = false;
            p.controlHook = p.controlMount = p.controlThrow = false;
            // The 2D host player is frozen at its Terraria coordinates. Do not let its stale
            // liquid state paint a full-screen overlay over the independent voxel camera.
            p.wet = p.lavaWet = p.honeyWet = p.shimmerWet = false;
            p.wetCount = 0;
        }

        public override void ProcessTriggers(TriggersSet triggersSet)
        {
            if (global::TerrariaVoxel_Dev.TerrariaVoxel_Dev.TogglePreviewKeybind?.JustPressed == true)
                VoxelModSystem.TogglePreview();
            if (global::TerrariaVoxel_Dev.TerrariaVoxel_Dev.ToggleCameraKeybind?.JustPressed == true)
                VoxelModSystem.CyclePerspective();
            if (global::TerrariaVoxel_Dev.TerrariaVoxel_Dev.InventoryKeybind?.JustPressed == true)
                VoxelModSystem.ToggleInventory();
        }

        public override void SetControls()
        {
            if (Player.whoAmI != Main.myPlayer || !VoxelModSystem.Active) return;
            Capture(Player);
            Freeze(Player);
        }

        public override void PreUpdateMovement()
        {
            if (Player.whoAmI != Main.myPlayer || !VoxelModSystem.Active) return;
            Freeze(Player);
            Player.velocity = Vector2.Zero;
        }

        // Terraria runs its own liquid/environment update after some earlier player hooks.
        // Reassert the frozen host-player state at the end of the update so its water tint,
        // breath and liquid overlays cannot leak into the independent voxel camera.
        public override void PostUpdate()
        {
            if (Player.whoAmI != Main.myPlayer || !VoxelModSystem.Active) return;
            Freeze(Player);
        }

        public override bool FreeDodge(Player.HurtInfo info) => VoxelModSystem.Active && Player.whoAmI == Main.myPlayer;

        public override void HideDrawLayers(PlayerDrawSet drawInfo)
        {
            if (!VoxelModSystem.Active || drawInfo.drawPlayer.whoAmI != Main.myPlayer) return;
            foreach (PlayerDrawLayer layer in PlayerDrawLayerLoader.Layers)
                layer.Hide();
        }
    }
}
