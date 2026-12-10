using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Integration
{
    public sealed partial class VoxelGame
    {
        private int _drawTicks, _drawSlot, _drawItem, _pearlCooldown;
        public float BowProgress => Inv.Held.Def?.Name == "bow" ? Math.Min(1f,_drawTicks/20f) : 0f;
        public float CrossbowProgress => Inv.Held.Def?.Name == "crossbow" ?
            Math.Clamp(_drawTicks/(float)CrossbowChargeTicks(Inv.Held),0f,1f) : 0f;

        public static int CrossbowChargeTicks(ItemStack stack) => 25 - 5*stack.Level(Enchantment.QuickCharge);
        private int Ammunition(bool crossbow)
            => Array.FindIndex(Inv.Slots, stack => !stack.IsEmpty && (stack.Def?.Name is "arrow" or "spectral_arrow" ||
                crossbow && stack.Def?.Name=="firework_rocket"));

        private void TickBow()
        {
            if(_pearlCooldown>0) _pearlCooldown--;
            ItemStack held=Inv.Held;
            string item=held.Def?.Name;
            if(Screen!=Screen.None || _held.MineHeld || item is not ("bow" or "crossbow" or "trident"))
            {
                _drawTicks=0;
                return;
            }
            if(_drawTicks>0&&(_drawSlot!=Inv.Selected||_drawItem!=held.Id)) _drawTicks=0;
            bool crossbow=item=="crossbow";
            if(crossbow&&held.Payload>0) { _drawTicks=0; return; }
            if(_held.UseHeld)
            {
                if(_drawTicks==0)
                {
                    if(item!="trident"&&Ammunition(crossbow)<0) return;
                    _drawSlot=Inv.Selected;
                    _drawItem=held.Id;
                }
                _drawTicks=Math.Min(30,_drawTicks+1);
                if(crossbow&&_drawTicks>=CrossbowChargeTicks(held))
                {
                    int ammo=Ammunition(true);
                    if(ammo>=0)
                    {
                        int payload=Inv.Slots[ammo].Id;
                        Inv.Slots[ammo]=Inv.Slots[ammo].WithCount(Inv.Slots[ammo].Count-1);
                        Inv.Slots[Inv.Selected].Payload=payload;
                        PlaySoundAt?.Invoke("item.crossbow.loading_end",Player.Pos);
                        Toast="Crossbow loaded";ToastTicks=28;
                    }
                    _drawTicks=0;
                }
                return;
            }

            int used=_drawTicks;
            _drawTicks=0;
            if (crossbow || used<3) return;
            if (item=="trident")
            {
                if(used>=10) ThrowTrident(held);
                return;
            }

            int arrow=Ammunition(false);
            if(arrow<0) return;
            int ammoId=Inv.Slots[arrow].Id;
            bool infinite=held.Level(Enchantment.Infinity)>0&&Items.Get(ammoId)?.Name=="arrow";
            if(!infinite&&Mode!=VoxelMode.Creative) Inv.Slots[arrow]=Inv.Slots[arrow].WithCount(Inv.Slots[arrow].Count-1);
            float time=Math.Min(1f,used/20f), strength=(time*time+2f*time)/3f;
            int power=held.Level(Enchantment.Power);
            FirePlayerProjectile(Player.Look,3f*strength,2f,strength>=1f,power==0?0f:power*.5f+.5f,0,ammoId,!infinite&&Mode!=VoxelMode.Creative);
            if(Inv.DamageHeld()) PlaySound?.Invoke("break_tool");
            PlaySoundAt?.Invoke("entity.arrow.shoot",Player.Pos);
            StartSwing();
        }

        private bool TryFireCrossbow()
        {
            ItemStack weapon=Inv.Held;
            if(weapon.Def?.Name!="crossbow"||weapon.Payload==0) return false;
            Inv.Slots[Inv.Selected].Payload=0;
            bool spread=weapon.Level(Enchantment.Multishot)>0;
            bool fireworks=Items.Get(weapon.Payload)?.Name=="firework_rocket";
            int pierce=weapon.Level(Enchantment.Piercing);
            FirePlayerProjectile(Player.Look,fireworks?1.5f:3.15f,2f,false,0,pierce,weapon.Payload);
            if(spread)
            {
                Vector3 look=Player.Look;
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 direction=Vector3.TransformNormal(look,Matrix.CreateRotationY(side*.1745f));
                    FirePlayerProjectile(direction,fireworks?1.5f:3.15f,2f,false,0,0,weapon.Payload,false);
                }
            }
            if(Inv.DamageHeld(fireworks?3:1)) PlaySound?.Invoke("break_tool");
            PlaySoundAt?.Invoke("item.crossbow.shoot",Player.Pos);
            StartSwing();
            return true;
        }

        private void ThrowTrident(ItemStack held)
        {
            if(held.Damage>=held.Def.Durability-1) return;
            held.Damage++;
            Inv.ConsumeHeld();
            FirePlayerProjectile(Player.Look,2.5f,0f,false,8f,0,held.Id,true,held);
            PlaySoundAt?.Invoke("item.trident.throw",Player.Pos);
            StartSwing();
        }

        private void FirePlayerProjectile(Vector3 direction,float speed,float damageScale,bool crit,float extra,int piercing,
            int ammunition,bool pickup=true,ItemStack returnStack=default)
        {
            Vector3 eye=Player.Pos+Vector3.UnitY*Player.EyeHeight;
            var projectile=new ArrowEntity(eye+direction*.22f,direction*speed);
            bool fireworks=Items.Get(ammunition)?.Name=="firework_rocket";
            if(!fireworks&&pickup&&returnStack.IsEmpty) projectile.RecoverableItem=ammunition;
            projectile.ProjectileItem=ammunition;
            int remaining=piercing+1;
            HashSet<Mob> hit=new();
            bool returned=false;
            projectile.OnImpact=at=>
            {
                MakeSculkNoise(at);
                PlaySoundAt?.Invoke(fireworks?"entity.firework_rocket.blast":"entity.arrow.hit",at);
                if(!returned&&!returnStack.IsEmpty)
                {
                    returned=true;
                    if(returnStack.Level(Enchantment.Loyalty)==0 || Inv.Add(returnStack)>0)
                        Entities.SpawnItem(at,returnStack);
                    projectile.Removed=true;
                }
                if(!fireworks) return;
                projectile.Removed=true;
                foreach(var mob in Mobs.Mobs)
                    if(!mob.Dead&&Vector3.DistanceSquared(at,mob.Pos+Vector3.UnitY*.55f)<9f) DamageFromProjectile(mob,6f);
            };
            projectile.HitTest=arrow=>
            {
                foreach(var mob in Mobs.Mobs)
                {
                    if(mob.Dead||hit.Contains(mob)||!mob.Intersects(arrow.Pos-new Vector3(.07f),arrow.Pos+new Vector3(.07f))) continue;
                    hit.Add(mob);
                    if(Mobs.DodgeEnderProjectile(World,mob)) return false;
                    if(!fireworks)
                        DamageFromProjectile(mob,MathF.Ceiling(arrow.Vel.Length()*damageScale)+extra+(crit?_rng.Next(3):0));
                    if(--remaining>0) { PlaySoundAt?.Invoke("entity.arrow.hit",arrow.Pos); return false; }
                    projectile.OnImpact(arrow.Pos);
                    return true;
                }
                return false;
            };
            Entities.Entities.Add(projectile);
        }

        private void DamageFromProjectile(Mob mob,float amount)
        {
            mob.PlayerCredit=100;
            mob.Looting=0;
            if(!Mobs.Hurt(mob,amount,Player.Pos,.23f)) return;
            Mobs.OwnerTarget=mob;
            if(mob.Dead) GrantKillExperience(mob);
        }

        private void GrantKillExperience(Mob mob)
        {
            int points = mob.Info.Hostile ? 5 :
                mob.Kind is MobKind.Pig or MobKind.Sheep or MobKind.Cow or MobKind.Chicken ? _rng.Next(1, 4) : 0;
            SpawnExperience(mob.Pos + Vector3.UnitY * 0.5f, points);
        }

        private bool TryThrowPearl()
        {
            if (_pearlCooldown > 0) return true;
            _pearlCooldown = 20;
            Vector3 eye = Player.Pos + Vector3.UnitY * Player.EyeHeight;
            Entities.Entities.Add(new PhasePearl(eye + Player.Look * 0.28f, Player.Look * 1.42f, OnPearlLanded));
            Inv.ConsumeHeld();
            StartSwing();
            PlaySoundAt?.Invoke("entity.ender_pearl.throw", eye);
            return true;
        }

        private void OnPearlLanded(Vector3 impact)
        {
            if (DeathTicks > 0 || Player.Health <= 0) return;
            int x = (int)MathF.Floor(impact.X), y = (int)MathF.Floor(impact.Y), z = (int)MathF.Floor(impact.Z);
            // Prefer the exposed side of the hit. Raise the feet for ground impacts and avoid embedding the player.
            for (int dy = 0; dy <= 2; dy++)
            {
                Vector3 at = new(impact.X, Math.Clamp(y + dy + 0.01f, 1, VoxelWorld.Height - 2), impact.Z);
                if (BoxPhysics.IntersectsTerrain(World, at, global::TerrariaVoxel_Dev.Engine.Player.PlayerEntity.Width * 0.5f, Player.Height) ||
                    World.GetFluid(x, y + dy, z) == B.Lava) continue;
                Vector3 old = Player.Pos;
                if (_rng.Next(20) == 0) Mobs.Mobs.Add(new Mob(MobKind.Endermite, old, Player.Yaw));
                Player.Pos = Player.PrevPos = at;
                Player.Vel = Vector3.Zero;
                Player.FallDistance = 0;
                Player.Damage(5f, "ender_pearl");
                PlaySoundAt?.Invoke("entity.enderman.teleport", at);
                return;
            }
        }
    }
}
