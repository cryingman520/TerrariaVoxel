using Terraria.ModLoader;

namespace TerrariaVoxel_Dev
{
    public sealed class TerrariaVoxel_Dev : Mod
    {
        internal static ModKeybind TogglePreviewKeybind;
        internal static ModKeybind ToggleCameraKeybind;
        internal static ModKeybind InventoryKeybind;

        public override void Load()
        {
            TogglePreviewKeybind = KeybindLoader.RegisterKeybind(this, "ToggleVoxelPreview", "F8");
            ToggleCameraKeybind = KeybindLoader.RegisterKeybind(this, "ToggleVoxelCamera", "F5");
            InventoryKeybind = KeybindLoader.RegisterKeybind(this, "VoxelInventory", "E");
            if (!Terraria.Main.dedServ)
            {
                global::TerrariaVoxel_Dev.Integration.TouchInput.Install();
                global::TerrariaVoxel_Dev.Integration.NativeControls.Install();
            }
        }

        public override void Unload()
        {
            global::TerrariaVoxel_Dev.Integration.NativeControls.Uninstall();
            global::TerrariaVoxel_Dev.Integration.TouchInput.Uninstall();
            TogglePreviewKeybind = null;
            ToggleCameraKeybind = null;
            InventoryKeybind = null;
        }
    }
}
