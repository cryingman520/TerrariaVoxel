using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    public readonly record struct BlockChip(Vector3 Position, Vector3 Velocity, string Texture, Tint Tint,
        Biome Biome, float U, float V, float Size, int Life);

    public sealed class BlockChips
    {
        private readonly List<BlockChip> _active = new();
        private readonly Random _random = new();
        public IReadOnlyList<BlockChip> Active => _active;
        public void Clear() => _active.Clear();

        public void Hit(VoxelWorld world, Point3 cell, Point3 face, Vector3 impact, ushort id)
        {
            Vector3 normal = face.ToVector3() - cell.ToVector3();
            if (normal.LengthSquared() != 1f) normal = Vector3.UnitY;
            Span<BoundingBox> shapes = stackalloc BoundingBox[2];
            int count = world.BlockBoxes(cell.X,cell.Y,cell.Z,shapes,true);
            if (count == 0) return;
            var box = shapes[0];
            for (int i=1; i<count; i++)
                if (Vector3.DistanceSquared(impact,Vector3.Clamp(impact,shapes[i].Min,shapes[i].Max)) <
                    Vector3.DistanceSquared(impact,Vector3.Clamp(impact,box.Min,box.Max))) box=shapes[i];
            float Sample(float a, float b) => (a+b)*.5f + Signed()*Math.Max(0,(b-a)*.5f-.1f);
            Vector3 pos = new(Sample(box.Min.X,box.Max.X),Sample(box.Min.Y,box.Max.Y),Sample(box.Min.Z,box.Max.Z));
            if (normal.X != 0) pos.X = normal.X > 0 ? box.Max.X+.1f : box.Min.X-.1f;
            if (normal.Y != 0) pos.Y = normal.Y > 0 ? box.Max.Y+.1f : box.Min.Y-.1f;
            if (normal.Z != 0) pos.Z = normal.Z > 0 ? box.Max.Z+.1f : box.Min.Z-.1f;
            Add(world, cell, id, pos, Vector3.Zero, .6f, .2f);
        }

        public void Break(VoxelWorld world, Point3 cell, ushort id, byte meta = 0)
        {
            Span<BoundingBox> shapes = stackalloc BoundingBox[2];
            int count = world.BlockBoxes(cell.X,cell.Y,cell.Z,shapes,true,id,meta);
            for (int part = 0; part < count; part++)
            {
                var box=shapes[part];
                Vector3 extent=box.Max-box.Min;
                int Grid(float size) => Math.Max(2,(int)MathF.Ceiling(Math.Min(1,size)*4));
                int nx=Grid(extent.X), ny=Grid(extent.Y), nz=Grid(extent.Z);
                for (int x=0;x<nx;x++)
                for (int y=0;y<ny;y++)
                for (int z=0;z<nz;z++)
                {
                    Vector3 unit = new((x+.5f)/nx,(y+.5f)/ny,(z+.5f)/nz);
                    Add(world,cell,id,box.Min+unit*extent,unit-new Vector3(.5f),1f,1f);
                }
            }
        }

        private float Signed() => (float)_random.NextDouble()*2f-1f;

        private void Add(VoxelWorld world, Point3 cell, ushort id, Vector3 pos, Vector3 velocity, float scale, float power)
        {
            if (_active.Count >= 512) _active.RemoveAt(0);
            BlockDef block=Blocks.Get(id);
            string texture=id==B.Grass ? "dirt" : block.TexSide;
            Tint tint=id==B.Grass ? Tint.None : block.TintSide;
            velocity += new Vector3(Signed(), Signed(), Signed())*.4f;
            if (velocity.LengthSquared()>1e-8f) velocity.Normalize();
            velocity *= (.15f + .15f*(_random.NextSingle()+_random.NextSingle()))*.4f;
            velocity.Y += .1f;
            velocity = new Vector3(velocity.X*power,(velocity.Y-.1f)*power+.1f,velocity.Z*power);
            _active.Add(new BlockChip(pos,velocity,texture,tint,world.BiomeAt(cell.X,cell.Z),
                _random.NextSingle()*.75f,_random.NextSingle()*.75f,(.1f+_random.NextSingle()*.1f)*scale,
                (int)(4f/(_random.NextSingle()*.9f+.1f))));
        }

        public void Tick(VoxelWorld world)
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var chip = _active[i];
                if (chip.Life <= 1) { _active.RemoveAt(i); continue; }
                Vector3 speed = chip.Velocity - Vector3.UnitY * 0.04f;
                Vector3 pos = chip.Position + speed;
                int x = (int)MathF.Floor(pos.X), y = (int)MathF.Floor(pos.Y), z = (int)MathF.Floor(pos.Z);
                float height = world.CollisionHeight(x, y, z);
                if (height > 0f && speed.Y < 0f && pos.Y < y + height && chip.Position.Y >= y + height)
                {
                    pos.Y = y + height + 0.004f;
                    speed = new Vector3(speed.X * 0.6f, 0, speed.Z * 0.6f);
                }
                _active[i] = chip with { Position = pos, Velocity = speed*.98f, Life = chip.Life - 1 };
            }
        }
    }
}
