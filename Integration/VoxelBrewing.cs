using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        public Point3? BrewingPosition {get;private set;}
        public BrewingStand OpenedBrewing => BrewingPosition is Point3 pos ? State.Brewing.GetValueOrDefault(pos) : null;
        public IReadOnlyDictionary<Point3,BrewingStand> BrewingIn(int dimension) => _dimensions[dimension].Brewing;
        public void RestoreBrewing(Point3 pos,BrewingStand stand)
        {
            if((uint)pos.Y<VoxelWorld.Height) State.Brewing[pos]=stand;
        }

        private bool OpenBrewing(Point3 pos,ushort id)
        {
            if(Blocks.Get(id).Name!="brewing_stand") return false;
            State.Brewing.TryAdd(pos,new BrewingStand());
            BrewingPosition=pos;
            Screen=Screen.Brewing;
            _eatingTicks=0;
            return true;
        }

        private void TickBrewing()
        {
            foreach(var (pos,stand) in State.Brewing)
                if(World.HasColumn(pos.X>>4,pos.Z>>4)&&stand.Tick())
                    PlaySoundAt?.Invoke("block.brewing_stand.brew",pos.ToVector3());
        }

        private void BreakBrewing(Point3 pos)
        {
            if(!State.Brewing.Remove(pos,out var stand)) return;
            if(BrewingPosition is Point3 open&&open.Equals(pos)) CloseScreen();
            Vector3 at=pos.ToVector3()+new Vector3(.5f);
            foreach(var stack in stand.Slots) if(!stack.IsEmpty) Entities.SpawnItem(at,stack);
        }

        private bool FillGlassBottle(Point3 at,ushort tile)
        {
            if(Inv.Held.Def?.Name!="glass_bottle" || !Blocks.ContainsWater(tile)) return false;
            SwapConsumable(new ItemStack(Items.IdOf("potion"),1));
            PlaySoundAt?.Invoke("item.bottle.fill",at.ToVector3());
            return true;
        }

        private void SwapConsumable(ItemStack result)
        {
            if(Mode==VoxelMode.Creative) { Inv.Add(result); return; }
            if(Inv.Held.Count==1) Inv.Slots[Inv.Selected]=result;
            else
            {
                Inv.ConsumeHeld();
                if(Inv.Add(result)>0) Entities.SpawnItem(Player.Pos+Vector3.UnitY,result);
            }
        }

        private bool UsePotion()
        {
            ItemStack held=Inv.Held;
            if(!Potions.IsBottle(held.Def?.Name)) return false;
            if(held.Def.Name=="potion")
            {
                Player.ApplyPotion(held.Payload,1f);
                SwapConsumable(new ItemStack(Items.IdOf("glass_bottle"),1));
                PlaySound?.Invoke("eat");
                StartSwing();
                return true;
            }
            Vector3 eye=Player.Pos+Vector3.UnitY*(Player.EyeHeight-.12f);
            int payload=held.Payload;
            bool cloud=held.Def.Name=="lingering_potion";
            var projectile=new ThrowingPotion(eye + Player.Look*.18f,Player.Look*.68f+Vector3.UnitY*.04f,payload,
                at=>
                {
                    PlaySoundAt?.Invoke("entity.splash_potion.break",at);
                    if(cloud) Entities.Entities.Add(new LingeringPotion(at,payload,ApplyPotionSplash));
                    else ApplyPotionSplash(at,payload,4f,1f);
                }, at => Mobs.Mobs.Exists(m=>!m.Dead&&m.Intersects(at-new Vector3(.12f),at+new Vector3(.12f))));
            Entities.Entities.Add(projectile);
            if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            return true;
        }

        private void ApplyPotionSplash(Vector3 position,int payload,float radius,float potency)
        {
            float playerDistance=Vector3.Distance(position,Player.Pos+Vector3.UnitY*.7f);
            if(playerDistance<radius) Player.ApplyPotion(payload,potency*(1-playerDistance/radius));
            foreach(var mob in Mobs.Mobs)
            {
                if(mob.Dead) continue;
                float distance=Vector3.Distance(position,mob.Pos+Vector3.UnitY*(mob.Info.Height*.45f));
                if(distance>=radius) continue;
                var type=Potions.Kind(payload);
                int ticks=(int)(Potions.Duration(payload)*potency*(1-distance/radius));
                bool undead=mob.Kind is MobKind.Zombie or MobKind.Husk or MobKind.Drowned or MobKind.ZombieVillager or
                    MobKind.Skeleton or MobKind.Stray or MobKind.WitherSkeleton or MobKind.ZombifiedPiglin;
                switch(type)
                {
                    case PotionKind.Weakness: mob.WeaknessTicks=Math.Max(mob.WeaknessTicks,ticks); break;
                    case PotionKind.Slowness: mob.SlowedTicks=Math.Max(mob.SlowedTicks,ticks); break;
                    case PotionKind.Poison when !undead: mob.PoisonedTicks=Math.Max(mob.PoisonedTicks,ticks); break;
                    case PotionKind.Healing when !undead: case PotionKind.Harming when undead:
                        mob.Health=Math.Min(mob.Info.MaxHealth,mob.Health+4*Potions.Level(payload)); break;
                    case PotionKind.Harming: case PotionKind.Healing: Mobs.Hurt(mob,6*Potions.Level(payload),Player.Pos,0); break;
                }
            }
        }

        private bool ApplyNamedPotion(string name,int duration)
        {
            if(!Enum.TryParse(name.Replace("_","",StringComparison.Ordinal),true,out PotionKind kind)
                || !Enum.IsDefined(kind)||kind<=PotionKind.Awkward) return false;
            Player.ApplyPotion((int)kind,1f,duration);
            return true;
        }
        private void ClearPotionEffects() => Player.ClearPotions();

        private bool TryCureVillager(Mob mob)
        {
            if(mob.Kind!=MobKind.ZombieVillager || mob.CureTicks>0 || mob.WeaknessTicks<=0 || Inv.Held.Def?.Name!="golden_apple")
                return false;
            if(Mode!=VoxelMode.Creative) Inv.ConsumeHeld();
            mob.CureTicks=_rng.Next(3600,6001);
            mob.WeaknessTicks=0;
            mob.Persistent=true;
            PlaySoundAt?.Invoke("entity.zombie_villager.cure",mob.Pos);
            AddChat("The zombie villager is recovering.");
            return true;
        }
    }
}
