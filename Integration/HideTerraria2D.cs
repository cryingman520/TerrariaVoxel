using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.ModLoader;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>While 3D mode is on: no hostile spawns and no 2D NPC sprites drawn over the voxel view.</summary>
    public sealed class VoxelGlobalNPC : GlobalNPC
    {
        public override void EditSpawnRate(Player player, ref int spawnRate, ref int maxSpawns)
        {
            if (VoxelModSystem.Active) maxSpawns = 0;
        }

        public override bool PreDraw(NPC npc, SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
            => !VoxelModSystem.Active;
    }

    /// <summary>Suppress the host game's 2D tile sprites while the voxel dimension is active.</summary>
    public sealed class VoxelGlobalTile : GlobalTile
    {
        public override bool PreDraw(int i, int j, int type, SpriteBatch spriteBatch)
            => !VoxelModSystem.Active;
    }

    /// <summary>Suppress vanilla walls while the voxel dimension is active.</summary>
    public sealed class VoxelGlobalWall : GlobalWall
    {
        public override bool PreDraw(int i, int j, int type, SpriteBatch spriteBatch)
            => !VoxelModSystem.Active;
    }

    public sealed class VoxelGlobalProjectile : GlobalProjectile
    {
        public override bool PreDraw(Projectile projectile, ref Color lightColor) => !VoxelModSystem.Active;
    }

    public sealed class VoxelGlobalItem : GlobalItem
    {
        public override bool PreDrawInWorld(Item item, SpriteBatch spriteBatch, Color lightColor, Color alphaColor,
            ref float rotation, ref float scale, int whoAmI) => !VoxelModSystem.Active;
    }
}
