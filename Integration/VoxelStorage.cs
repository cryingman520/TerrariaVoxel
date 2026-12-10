using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public const int StorageSize = 27;
        public Point3? OpenStoragePosition { get; private set; }
        internal readonly System.Collections.Generic.Dictionary<int,ItemStack[]> PackedShulkers = new();
        private int _nextBoxId;
        internal bool OpenShulker => OpenStoragePosition is Point3 p && Blocks.Get(World.GetBlock(p.X,p.Y,p.Z)).ShulkerBox;

        private int PackShulker(Point3 p)
        {
            if (!State.Storage.TryGetValue(p,out var contents) || System.Array.TrueForAll(contents,s=>s.IsEmpty)) return 0;
            while (PackedShulkers.ContainsKey(++_nextBoxId)) { }
            PackedShulkers.Add(_nextBoxId,contents);
            State.Storage.Remove(p);
            return _nextBoxId;
        }
        private bool _openEnderChest;
        public ItemStack[] OpenedStorage => _openEnderChest ? Inv.EnderChest : State.Storage[OpenStoragePosition.Value];

        public Point3? SecondStorage { get; private set; }
        public int StorageSlots => SecondStorage.HasValue ? 54 : StorageSize;
        public string StorageTitle { get; private set; }
        private string _storageSound;
        public ref ItemStack StorageSlot(int index)
        {
            if (index < StorageSize) return ref OpenedStorage[index];
            return ref State.Storage[SecondStorage.Value][index-StorageSize];
        }

        private bool OpenStorage(Point3 position, ushort id)
        {
            var block = Blocks.Get(id);
            if (!block.StorageBox) return false;
            var partner = World.ChestPartner(position);
            bool Blocked(Point3 p)
            {
                if (!block.ShulkerBox) return Blocks.IsOpaque(World.GetBlock(p.X,p.Y+1,p.Z));
                var d = VoxelWorld.ShulkerDirection(World.GetMeta(p.X,p.Y,p.Z));
                var neighbor = p.Offset(d.X,d.Y,d.Z);
                var center = p.ToVector3() + new Vector3(.5f) + d.ToVector3()*.75f;
                var extent = new Vector3(.499f)-new Vector3(System.Math.Abs(d.X),System.Math.Abs(d.Y),System.Math.Abs(d.Z))*.25f;
                var swept = new BoundingBox(center-extent,center+extent);
                System.Span<BoundingBox> shapes=stackalloc BoundingBox[2];
                int count=World.BlockBoxes(neighbor.X,neighbor.Y,neighbor.Z,shapes);
                for (int i=0;i<count;i++) if (swept.Intersects(shapes[i])) return true;
                return false;
            }
            if (Blocked(position) || partner is Point3 other && Blocked(other)) return true;
            _openEnderChest = block.Name == "ender_chest";
            if (partner is Point3 neighbour && World.IsLeftChest(neighbour,position))
                (position,partner) = (neighbour,position);
            if (!_openEnderChest) State.Storage.TryAdd(position,new ItemStack[StorageSize]);
            if (partner is Point3 second) State.Storage.TryAdd(second,new ItemStack[StorageSize]);
            OpenStoragePosition = position;
            SecondStorage = partner;
            StorageTitle = partner.HasValue ? "Large Chest" : block.DisplayName;
            _storageSound = block.ShulkerBox ? "block.shulker_box." : _openEnderChest ? "block.ender_chest." :
                block.Name.Contains("copper") ? "block.copper_chest." : "block.chest.";
            PlaySoundAt?.Invoke(_storageSound+"open",position.ToVector3()+new Vector3(.5f));
            _eatingTicks = 0;
            Screen = Screen.Storage;
            MakeSculkNoise(position.ToVector3()+new Vector3(.5f));
            StartSwing();
            return true;
        }

        private void CloseStorage()
        {
            if (OpenStoragePosition is Point3 at)
                PlaySoundAt?.Invoke(_storageSound+"close",at.ToVector3()+new Vector3(.5f));
            OpenStoragePosition = SecondStorage = null;
        }

        public void RestoreStorage(Point3 position, ItemStack[] slots)
        {
            if ((uint)position.Y < VoxelWorld.Height && slots.Length == StorageSize) State.Storage[position] = slots;
        }

        private void OnStorageReplaced(Point3 position)
        {
            if (OpenStoragePosition.Equals(position) || SecondStorage.Equals(position)) CloseScreen();
            if (!State.Storage.Remove(position, out var slots)) return;
            var center = position.ToVector3() + new Vector3(0.5f);
            foreach (var slot in slots)
                if (!slot.IsEmpty) Entities.SpawnItem(center, slot);
        }
    }
}
