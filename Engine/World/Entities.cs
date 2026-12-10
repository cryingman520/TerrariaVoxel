using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    public abstract class Entity
    {
        public Vector3 Pos, PrevPos, Vel;
        public int Age;
        public bool Removed;
        public float HalfWidth = 0.125f, Height = 0.25f;
        public bool OnGround;

        public abstract void Tick(VoxelWorld w, EntityManager m);

        /// <summary>Simple AABB vs voxel movement shared by item and falling-block entities.</summary>
        protected void Move(VoxelWorld w)
        {
            PrevPos = Pos;
            Vector3 p = Pos;
            p.Y += Vel.Y;
            if (Blocked(w, p)) { if (Vel.Y < 0) { OnGround = true; p.Y = MathF.Floor(Pos.Y + Vel.Y) + 1f; if (Blocked(w, p)) p.Y = Pos.Y; } Vel.Y = 0; }
            else OnGround = false;
            Vector3 q = p; q.X += Vel.X;
            if (Blocked(w, q)) Vel.X = 0; else p = q;
            q = p; q.Z += Vel.Z;
            if (Blocked(w, q)) Vel.Z = 0; else p = q;
            Pos = p;
        }

        protected bool Blocked(VoxelWorld w, Vector3 feet)
        {
            int x0 = (int)MathF.Floor(feet.X - HalfWidth), x1 = (int)MathF.Floor(feet.X + HalfWidth);
            int z0 = (int)MathF.Floor(feet.Z - HalfWidth), z1 = (int)MathF.Floor(feet.Z + HalfWidth);
            int y0 = (int)MathF.Floor(feet.Y), y1 = (int)MathF.Floor(feet.Y + Height - 0.001f);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (w.IsSolidForCollision(x, y, z)) return true;
            return false;
        }
    }

    internal sealed class ThrowingPotion : Entity
    {
        private readonly Action<Vector3> _land;
        private readonly Func<Vector3,bool> _contact;
        public readonly int Payload;
        public ThrowingPotion(Vector3 position,Vector3 velocity,int payload,Action<Vector3> land,Func<Vector3,bool> contact)
        { Pos=PrevPos=position;Vel=velocity;Payload=payload;_land=land;_contact=contact; }

        public override void Tick(VoxelWorld world,EntityManager manager)
        {
            PrevPos=Pos;
            if(++Age>160){Removed=true;return;}
            float length=Vel.Length();
            if(length>.001f && world.Raycast(Pos,Vel,length,out _,out _,out float distance))
            {
                Removed=true;_land(Pos+Vector3.Normalize(Vel)*Math.Max(0,distance-.05f));return;
            }
            Pos+=Vel;
            if(_contact(Pos)){Removed=true;_land(Pos);return;}
            if(Payload>=0) Vel.Y-=.045f;
        }
    }

    internal sealed class LingeringPotion : Entity
    {
        private readonly int _payload;
        private readonly Action<Vector3,int,float,float> _apply;
        public float Radius => Math.Max(.5f,3f-Age/240f);
        public LingeringPotion(Vector3 position,int payload,Action<Vector3,int,float,float> apply)
        { Pos=PrevPos=position;_payload=payload;_apply=apply; }
        public override void Tick(VoxelWorld world,EntityManager manager)
        {
            if(++Age>600){Removed=true;return;}
            if(Age%25==0) _apply(Pos,_payload,Radius,.25f);
        }
    }

    internal sealed class AdventureBolt : Entity
    {
        private readonly global::TerrariaVoxel_Dev.Engine.Player.PlayerEntity _target;
        private readonly Action<Vector3> _hit;
        public readonly string Effect;
        public AdventureBolt(Vector3 start,Vector3 velocity,global::TerrariaVoxel_Dev.Engine.Player.PlayerEntity target,string effect,Action<Vector3> hit)
        { Pos=PrevPos=start; Vel=velocity; _target=target; Effect=effect; _hit=hit; }

        public override void Tick(VoxelWorld world,EntityManager manager)
        {
            PrevPos=Pos;
            if(++Age>95) { Removed=true; return; }
            if(Effect=="levitation")
            {
                Vector3 goal=_target.Pos+Vector3.UnitY*.75f-Pos;
                if(goal.LengthSquared()>.04f) Vel=Vector3.Lerp(Vel,Vector3.Normalize(goal)*.32f,.11f);
            }
            float length=Vel.Length();
            if(length>.001f&&world.Raycast(Pos,Vel,length,out _,out _)) { Removed=true; return; }
            float alpha=Vel.LengthSquared()>.00001f?
                Math.Clamp(Vector3.Dot(_target.Pos+Vector3.UnitY*.65f-Pos,Vel)/Vel.LengthSquared(),0f,1f):0f;
            Vector3 contact=Pos+Vel*alpha-_target.Pos;
            if(contact.Y>-.15f&&contact.Y<_target.Height+.15f&&contact.X*contact.X+contact.Z*contact.Z<.32f)
            { Removed=true; _hit(Pos+Vel*alpha); return; }
            Pos+=Vel;
        }
    }

    internal sealed class PhasePearl : Entity
    {
        private readonly Action<Vector3> _landed;
        public PhasePearl(Vector3 position, Vector3 velocity, Action<Vector3> landed)
        {
            Pos = PrevPos = position;
            Vel = velocity;
            _landed = landed;
        }

        public override void Tick(VoxelWorld world, EntityManager entities)
        {
            PrevPos = Pos;
            if (++Age > 160) { Removed = true; return; }
            float travel = Vel.Length();
            if (travel > 0.0001f && world.Raycast(Pos, Vel, travel, out _, out _, out float contact))
            {
                Removed = true;
                _landed(Pos + Vector3.Normalize(Vel) * Math.Max(0f, contact - 0.05f));
                return;
            }
            Pos += Vel;
            Vel *= world.IsSubmerged(Pos, B.Water) ? 0.8f : 0.99f;
            Vel.Y -= 0.03f;
        }
    }

    /// <summary>Dropped item (Java ItemEntity): pickup delay 10 ticks, despawns after 5 minutes, merges nearby stacks.</summary>
    public sealed class ItemEntity : Entity
    {
        public ItemStack Stack;
        public int PickupDelay = 10;
        public float Spin;

        public ItemEntity(Vector3 pos, ItemStack stack, Random rng)
        {
            Pos = PrevPos = pos;
            Stack = stack;
            Vel = new Vector3((float)rng.NextDouble() * 0.2f - 0.1f, 0.2f, (float)rng.NextDouble() * 0.2f - 0.1f);
            Spin = (float)rng.NextDouble() * MathF.PI * 2;
        }

        public override void Tick(VoxelWorld w, EntityManager m)
        {
            Age++;
            if (PickupDelay > 0) PickupDelay--;
            ushort inBlock = w.GetBlock((int)MathF.Floor(Pos.X), (int)MathF.Floor(Pos.Y + 0.1f), (int)MathF.Floor(Pos.Z));
            if (Blocks.ContainsWater(inBlock))
            {
                Vel.Y += 0.005f;
                Vel = (Vel + w.FluidCurrent(B.Water, Pos + Vector3.UnitY * 0.10f) * 0.012f) * 0.9f;
            }
            else Vel.Y -= 0.04f;
            Move(w);
            float f = OnGround ? 0.6f * 0.98f : 0.98f;
            Vel.X *= f; Vel.Z *= f; Vel.Y *= 0.98f;
            if (Age > 6000 || Pos.Y < -16) Removed = true;
        }
    }

    /// <summary>Java FallingBlockEntity: falls with gravity 0.04, lands back as a block (or drops as an item).</summary>
    public sealed class FallingBlockEntity : Entity
    {
        public ushort Block;

        public FallingBlockEntity(int x, int y, int z, ushort block)
        {
            Pos = PrevPos = new Vector3(x + 0.5f, y, z + 0.5f);
            Block = block;
            HalfWidth = 0.49f;
            Height = 0.98f;
        }

        public override void Tick(VoxelWorld w, EntityManager m)
        {
            Age++;
            Vel.Y -= 0.04f;
            Move(w);
            Vel *= 0.98f;
            if (OnGround)
            {
                int x = (int)MathF.Floor(Pos.X), y = (int)MathF.Floor(Pos.Y + 0.5f), z = (int)MathF.Floor(Pos.Z);
                if (Blocks.IsReplaceable(w.GetBlock(x, y, z)))
                    w.SetBlock(x, y, z, Block);
                else
                    m.SpawnItem(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), new ItemStack(Block, 1));
                Removed = true;
            }
            if (Age > 600) Removed = true;
        }
    }

    public sealed class EntityManager
    {
        public readonly List<Entity> Entities = new List<Entity>();
        private readonly Random _rng = new Random();

        public void SpawnItem(Vector3 pos, ItemStack stack)
        {
            if (stack.IsEmpty) return;
            Entities.Add(new ItemEntity(pos, stack, _rng));
        }

        public void Tick(VoxelWorld w)
        {
            for (int i = 0; i < Entities.Count; i++)
            {
                var e = Entities[i];
                // Freeze entities in unloaded columns.
                if (w.GetColumn((int)MathF.Floor(e.Pos.X) >> 4, (int)MathF.Floor(e.Pos.Z) >> 4) == null) continue;
                e.Tick(w, this);
            }

            // Merge nearby identical item stacks (Java ItemEntity.mergeWithNeighbours), cheap O(n^2) for small n.
            for (int i = 0; i < Entities.Count; i++)
            {
                if (Entities[i] is not ItemEntity a || a.Removed || a.Age % 20 != 0) continue;
                for (int j = i + 1; j < Entities.Count; j++)
                {
                    if (Entities[j] is not ItemEntity b || b.Removed || !a.Stack.SameVariant(b.Stack)) continue;
                    if (Vector3.DistanceSquared(a.Pos, b.Pos) > 0.5f * 0.5f) continue;
                    int max = a.Stack.Def?.MaxStack ?? 64;
                    if (a.Stack.Count + b.Stack.Count > max) continue;
                    a.Stack.Count += b.Stack.Count;
                    b.Removed = true;
                }
            }
            Entities.RemoveAll(e => e.Removed);
        }
    }
}
