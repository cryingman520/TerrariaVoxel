using System;
using Microsoft.Xna.Framework;
using TerrariaVoxel_Dev.Engine.Player;

namespace TerrariaVoxel_Dev.Engine.World
{
    public sealed partial class MobManager
    {
        private VoxelWorld _mobWorld;
        private int _nextIdentity;
        public bool PhantomsAllowed;
        public Action<Mob,VoxelWorld> CopperSorter;

        private static bool ZombieFamily(MobKind kind) => kind is MobKind.Zombie or MobKind.Husk or MobKind.Drowned or MobKind.ZombieVillager or MobKind.BabyZombie;
        private static bool SkeletonFamily(MobKind kind) => kind is MobKind.Skeleton or MobKind.Stray or MobKind.Bogged or MobKind.WitherSkeleton;
        public static bool CanFly(MobKind kind) => kind is MobKind.Bee or MobKind.Bat or MobKind.Parrot or MobKind.HappyGhast or MobKind.Ghastling
            or MobKind.Phantom or MobKind.Wither;

        private void EquipNewMob(VoxelWorld world,Mob mob)
        {
            if(mob.Identity==0) mob.Identity=++_nextIdentity;
            if(mob.GearRolled) return;
            mob.GearRolled=true;
            if(!ZombieFamily(mob.Kind)&&!SkeletonFamily(mob.Kind)) return;
            if (mob.Kind==MobKind.Drowned)
            {
                if (R.NextSingle()>.9f)
                    mob.Weapon=new ItemStack(Items.IdOf(R.Next(16)<10 ? "trident" : "fishing_rod"),1);
            }
            else if(ZombieFamily(mob.Kind) && R.NextSingle()<(Difficulty==3 ? .075f:.0125f))
                mob.Weapon=new ItemStack(Items.IdOf(R.Next(3)==0?"iron_sword":"iron_shovel"),1);
            if(R.NextSingle()<(Difficulty==3 ? .27f:Difficulty==2 ? .15f:.055f))
            {
                string[] materials={"leather","golden","chainmail","iron","diamond"};
                int roll=R.Next(100);
                string material=materials[roll<46?0:roll<69?1:roll<85?2:roll<99?3:4];
                string[] pieces={"helmet","chestplate","leggings","boots"};
                for(int index=0;index<4;index++)
                {
                    if(index>0 && R.NextSingle()>(Difficulty==3 ? .80f:.55f)) break;
                    int id=Items.IdOf(material+"_"+pieces[index]);
                    mob.Armor[index]=new ItemStack(id,1);
                    if(R.Next(5)==0) mob.Armor[index].SetLevel(Enchantment.Protection,1);
                }
            }
            if(mob.Persistent||R.Next(150)!=0||Mobs.Count>=65) return;
            MobKind mount=mob.Kind switch
            {
                MobKind.BabyZombie=>MobKind.Chicken, MobKind.Zombie=>MobKind.ZombieHorse,
                MobKind.Husk=>MobKind.Camel, MobKind.Stray=>MobKind.SkeletonHorse,
                MobKind.Skeleton when R.Next(2)==0=>MobKind.Spider, MobKind.Skeleton=>MobKind.SkeletonHorse,
                _=>mob.Kind
            };
            if(mount==mob.Kind || BoxPhysics.IntersectsTerrain(world,mob.Pos,MobInfo.Of(mount).Width*.5f,MobInfo.Of(mount).Height)) return;
            var carrier=new Mob(mount,mob.Pos,mob.Yaw){Persistent=true,Rider=mob,Identity=++_nextIdentity};
            mob.Mount=carrier;mob.Persistent=true;
            Mobs.Add(carrier);
        }

        public void RestoreMobLinks()
        {
            foreach(var mob in Mobs)
            {
                _nextIdentity=Math.Max(_nextIdentity,mob.Identity);
                if(mob.PendingMountIdentity<=0) continue;
                mob.Mount=Mobs.Find(other=>other.Identity==mob.PendingMountIdentity && other!=mob);
                if(mob.Mount!=null) mob.Mount.Rider=mob;
            }
        }

        private void TryZombieReinforcement(Mob mob)
        {
            if(Difficulty!=3||_mobWorld==null||mob.Dead||mob.ReinforcementCount>=3||!ZombieFamily(mob.Kind)||
                R.Next(25)!=0||Mobs.Count>=90) return;
            for(int n=0;n<15;n++)
            {
                int x=(int)MathF.Floor(mob.Pos.X)+R.Next(-20,21),z=(int)MathF.Floor(mob.Pos.Z)+R.Next(-20,21);
                int y=(int)MathF.Floor(mob.Pos.Y)+R.Next(-5,4);
                if(!_mobWorld.HasColumn(x>>4,z>>4)||!ValidGround(_mobWorld.GetBlock(x,y-1,z))||
                    WorldLight.Raw(_mobWorld,x,y,z,SkyDarken)>1) continue;
                Vector3 at=new(x+.5f,y+.04f,z+.5f);
                if(Vector3.DistanceSquared(at,mob.Pos)<72f||!SpaceFree(_mobWorld,at,MobInfo.Of(MobKind.Zombie))) continue;
                Mobs.Add(new Mob(MobKind.Zombie,at,0){Targeting=true,Aggressive=true,ReinforcementCount=mob.ReinforcementCount+1});
                mob.ReinforcementCount++;
                return;
            }
        }

        private static readonly string[] CatCoats={"tabby","black","red","siamese","british_shorthair","calico","persian","ragdoll","white","jellie"};
        private static readonly string[] HorseCoats={"white","creamy","chestnut","brown","black","gray","darkbrown"};
        private static readonly string[] ParrotCoats={"red_blue","blue","green","yellow_blue","grey"};

        private void AssignAppearance(Biome biome,Mob mob)
        {
            if (!string.IsNullOrEmpty(mob.Variant)) return;
            float temperature=BiomeInfo.Climate(biome).temp;
            mob.Variant=mob.Kind switch
            {
                MobKind.Cat=>CatCoats[R.Next(CatCoats.Length)],
                MobKind.Horse=>HorseCoats[R.Next(HorseCoats.Length)],
                MobKind.Llama=>R.Next(4) switch { 0=>"creamy", 1=>"white", 2=>"brown", _=>"gray" },
                MobKind.Parrot=>ParrotCoats[R.Next(ParrotCoats.Length)],
                MobKind.Fox=>temperature<.22f ? "snow" : "red",
                MobKind.Rabbit=>temperature<.22f ? (R.Next(5)==0 ? "white_splotched" : "white") :
                    temperature>.94f ? "gold" : R.Next(3) switch { 0=>"brown", 1=>"salt", _=>"black" },
                MobKind.Frog=>temperature<.22f ? "cold" : temperature>.85f ? "warm" : "temperate",
                MobKind.Salmon=>R.Next(3) switch { 0=>"small", 1=>"medium", _=>"large" },
                MobKind.TropicalFish=>R.Next(2)==0 ? "small" : "large",
                MobKind.Axolotl=>R.Next(1200)==0 ? "blue" : R.Next(4) switch { 0=>"lucy", 1=>"wild", 2=>"gold", _=>"cyan" },
                MobKind.Panda=>R.Next(20) switch { 0=>"brown", 1=>"lazy", 2=>"worried", 3=>"playful", 4=>"aggressive", 5=>"weak", _=>"normal" },
                _=>mob.Variant
            };
        }

        private bool AdditionalBehavior(VoxelWorld world,PlayerEntity player,Mob mob)
        {
            if(mob.Kind<MobKind.Breeze && mob.Rider==null) return false;
            Vector3 eye=mob.Pos+Vector3.UnitY*mob.Info.EyeHeight;
            Vector3 delta=player.Pos+Vector3.UnitY*player.EyeHeight-eye;
            float distance=delta.Length();
            bool canAim=player.Health>0&&distance>0.01f;
            if(mob.Rider is { Dead:false,Removed:false } mounted && mounted.Targeting)
            { Navigate(world,mob,player.Pos); return true; }
            if (mob.Kind==MobKind.Fox && TickFoxPose(world,player,mob,distance)) return true;
            if (mob.Kind==MobKind.Camel && TickCamelPose(mob)) return true;
            if (mob.Kind==MobKind.Panda && TickPandaPose(world,mob)) return true;
            if(mob.Kind==MobKind.Breeze)
            {
                if (!canAim || distance>26)
                {
                    if (mob.Gesture==MobGesture.Inhale) { mob.Gesture=MobGesture.None; mob.GestureTicks=0; }
                    AiPassiveStroll(world,player,mob);
                    return true;
                }
                if (mob.Gesture==MobGesture.Inhale)
                {
                    mob.MoveTarget=null;
                    if (mob.GestureTicks==1)
                    {
                        if (LineOfSight(world,eye,eye+delta))
                        {
                            FireAdventureBolt(mob,player,eye,delta,3f,"wind_burst",1,.65f);
                            mob.StartGesture(MobGesture.Shoot,4);
                        }
                        mob.AttackCooldown=14;
                    }
                    return true;
                }
                if (mob.OnGround && mob.Age%38==0)
                {
                    mob.Vel.Y=.51f;
                    mob.Vel.X+=delta.X/distance*.23f; mob.Vel.Z+=delta.Z/distance*.23f;
                    mob.StartGesture(MobGesture.Jump,14);
                }
                else if (mob.AttackCooldown==0 && mob.Gesture==MobGesture.None && mob.OnGround && LineOfSight(world,eye,eye+delta))
                {
                    mob.StartGesture(MobGesture.Inhale,16);
                    Sound?.Invoke("entity.breeze.inhale",mob.Pos);
                }
                return true;
            }
            if(mob.Kind==MobKind.Wither||mob.Kind==MobKind.Phantom)
            {
                if(!canAim||distance>64) { mob.Vel=new Vector3(0,.06f,0);return true; }
                bool wither=mob.Kind==MobKind.Wither;
                bool dive=wither||mob.Age%165>=103;
                var goal=player.Pos+new Vector3(wither?0:MathF.Cos(mob.Age*.07f)*8,
                    wither?5:dive?1:12,wither?0:MathF.Sin(mob.Age*.07f)*8);
                var path=goal-mob.Pos;
                if(path.LengthSquared()>.05f) mob.Vel=Vector3.Lerp(mob.Vel,Vector3.Normalize(path)*(dive ? .45f:.25f),.13f);
                if(wither&&mob.Age<220) return true;
                if(wither&&mob.Age%20==0) mob.Health=Math.Min(mob.Info.MaxHealth,mob.Health+1f);
                if(wither&&mob.AttackCooldown==0&&LineOfSight(world,eye,eye+delta))
                {
                    FireAdventureBolt(mob,player,eye,delta,8f,"wither",200,.46f);mob.AttackCooldown=32;
                }
                if(!wither&&distance<1.6f&&mob.AttackCooldown==0)
                { HurtPlayer?.Invoke(6,mob.Pos,"mob:Phantom");mob.AttackCooldown=36; }
                return true;
            }
            if(mob.Kind is MobKind.HappyGhast or MobKind.Ghastling)
            {
                if(mob.Kind==MobKind.Ghastling&&mob.Age>24000)
                {
                    mob.Removed=true;
                    Mobs.Add(new Mob(MobKind.HappyGhast,mob.Pos,mob.Yaw){Persistent=true});
                    return true;
                }
                mob.Vel+=new Vector3(MathF.Sin(mob.Age*.07f)*.012f,MathF.Sin(mob.Age*.05f)*.012f,MathF.Cos(mob.Age*.07f)*.012f);
                return true;
            }
            if(mob.Kind==MobKind.CopperGolem)
            {
                if(mob.Oxidation<3)
                {
                    CopperSorter?.Invoke(mob,world);
                    if(mob.Variant!="waxed"&&mob.Age%2400==0&&R.Next(5)==0) mob.Oxidation++;
                }
                else mob.MoveTarget=null;
                return true;
            }
            if(mob.Kind==MobKind.SnowGolem)
            {
                int x=(int)MathF.Floor(mob.Pos.X),y=(int)MathF.Floor(mob.Pos.Y+.05f),z=(int)MathF.Floor(mob.Pos.Z);
                var climate=BiomeInfo.Climate(world.BiomeAt(x,z));
                if(mob.Age%20==0&&(mob.InWater||climate.temp>=1f)) Hurt(mob,1,null,0);
                if(mob.Age%12==0&&MobGriefing&&world.GetBlock(x,y,z)==B.Air&&Blocks.IsSolid(world.GetBlock(x,y-1,z))&&
                    climate.temp<.8f&&Blocks.TryGet("snow",out ushort snow))
                    world.SetBlock(x,y,z,snow);
                var hostile=Mobs.Find(other=>other!=mob&&other.Info.Hostile&&!other.Dead&&Vector3.DistanceSquared(other.Pos,mob.Pos)<80);
                if(hostile!=null&&mob.AttackCooldown==0&&LineOfSight(world,eye,hostile.Pos+Vector3.UnitY))
                {
                    Vector3 push=hostile.Pos-mob.Pos;
                    if(push.LengthSquared()>.05f) hostile.Vel+=Vector3.Normalize(push)*.22f;
                    if(hostile.Kind==MobKind.Blaze) Hurt(hostile,3,mob.Pos,0);
                    mob.AttackCooldown=24;
                    mob.AttackAnim=0;
                }
                AiPassiveStroll(world,player,mob);
                return true;
            }
            if(mob.Kind==MobKind.Bee) { BeeBehavior(world,player,mob,delta,distance);return true; }
            if(mob.Kind==MobKind.Frog)
            {
                if (mob.Gesture==MobGesture.Tongue)
                {
                    if (mob.GestureTicks==4 && mob.CombatTarget is { Dead:false, Removed:false } prey &&
                        Vector3.DistanceSquared(prey.Pos,mob.Pos)<3f)
                    {
                        Hurt(prey,5,mob.Pos,0);
                        if(prey.Dead && prey.Kind==MobKind.MagmaCube)
                        {
                            string glow=mob.Variant=="warm" ? "pearlescent_froglight" : mob.Variant=="cold" ? "verdant_froglight" : "ochre_froglight";
                            Drop?.Invoke(mob.Pos,new ItemStack(Items.IdOf(glow),1));
                        }
                    }
                    return true;
                }
                var food=Mobs.Find(other=>!other.Dead && (other.Kind is MobKind.Slime or MobKind.MagmaCube) &&
                    Vector3.DistanceSquared(other.Pos,mob.Pos)<16f);
                if (food!=null)
                {
                    if (Vector3.DistanceSquared(food.Pos,mob.Pos)<2f && mob.AttackCooldown==0)
                    {
                        mob.MoveTarget=null;
                        mob.CombatTarget=food;
                        mob.GestureTarget=food.Pos+Vector3.UnitY*(food.Info.Height*.55f);
                        mob.Yaw=MathF.Atan2(food.Pos.X-mob.Pos.X,mob.Pos.Z-food.Pos.Z);
                        mob.StartGesture(MobGesture.Tongue,10);
                        mob.AttackCooldown=20;
                    }
                    else Navigate(world,mob,food.Pos);
                    return true;
                }
                mob.CombatTarget=null;
                if (mob.OnGround && mob.Age%50==0)
                {
                    mob.Vel.Y=.44f;
                    mob.StartGesture(MobGesture.Jump,12);
                }
                else if (mob.OnGround && mob.Age%90==0 && mob.MoveTarget==null)
                    mob.StartGesture(MobGesture.Croak,12);
                return false;
            }
            if (mob.Kind==MobKind.Armadillo)
            {
                bool startled=!mob.InWater && ((player.Sprinting && distance<7f) || mob.HurtTime>0 ||
                    Mobs.Exists(other=>!other.Dead && ZombieFamily(other.Kind) && Vector3.DistanceSquared(other.Pos,mob.Pos)<35f));
                if (mob.InWater && (mob.Resting || mob.Gesture==MobGesture.Unroll))
                {
                    mob.Resting=false;
                    mob.StateTicks=0;
                    mob.Gesture=MobGesture.None;
                    mob.GestureTicks=0;
                }
                if (startled)
                {
                    if (!mob.Resting) mob.StartGesture(MobGesture.RollUp,10);
                    mob.Resting=true;
                    mob.StateTicks=Math.Max(mob.StateTicks,60);
                }
                else if (mob.StateTicks>0 && --mob.StateTicks==0)
                {
                    mob.Resting=false;
                    mob.StartGesture(MobGesture.Unroll,14);
                }
                if (mob.Resting || mob.Gesture==MobGesture.Unroll)
                {
                    mob.MoveTarget=null;
                    mob.Vel.X=mob.Vel.Z=0f;
                    return true;
                }
            }
            if(mob.Kind==MobKind.Tadpole&&mob.Age>6000)
            {
                mob.Removed=true;
                Mobs.Add(new Mob(MobKind.Frog,mob.Pos,mob.Yaw){Persistent=mob.Persistent,Variant=mob.Variant});
                return true;
            }
            if (mob.Kind==MobKind.Bat)
            {
                int x=(int)MathF.Floor(mob.Pos.X), y=(int)MathF.Floor(mob.Pos.Y+mob.Info.Height+.1f), z=(int)MathF.Floor(mob.Pos.Z);
                bool ceiling=world.IsSolidForCollision(x,y,z);
                if (distance>4f && ceiling && (mob.Resting || mob.Age%28==0))
                {
                    mob.Pos.Y=y-mob.Info.Height;
                    mob.Vel=Vector3.Zero;
                    mob.Resting=true;
                    return true;
                }
                mob.Resting=false;
            }
            if(mob.Kind is MobKind.Bat or MobKind.Parrot)
            {
                mob.Vel+=new Vector3(MathF.Sin(mob.Age*.17f)*.025f,MathF.Cos(mob.Age*.09f)*.015f,MathF.Cos(mob.Age*.14f)*.018f);
                return true;
            }
            if(mob.Kind is MobKind.Slime or MobKind.MagmaCube && mob.OnGround && mob.Age%21==0) mob.Vel.Y=.37f;
            return false;
        }

        private bool TickFoxPose(VoxelWorld world,PlayerEntity player,Mob fox,float playerDistance)
        {
            if (fox.Gesture==MobGesture.Pounce)
            {
                if (fox.CombatTarget is { Dead:false, Removed:false } victim && fox.AttackCooldown==0 &&
                    Vector3.DistanceSquared(fox.Pos,victim.Pos)<1.8f)
                {
                    Hurt(victim,fox.Info.AttackDamage,fox.Pos,.25f);
                    fox.AttackCooldown=20;
                }
                return true;
            }
            bool awake=fox.InWater || fox.HurtTime>0 || player.Health>0 && playerDistance<5f && !player.Sneaking;
            bool daytime=DayTime>=0 && DayTime<12000;
            if (fox.Resting && (awake || !daytime || fox.Age>=fox.PostureUntil)) fox.Resting=false;
            if (!fox.Resting && !awake && daytime && fox.OnGround && fox.MoveTarget==null && fox.Age%180==0)
            {
                fox.Resting=true;
                fox.PostureUntil=fox.Age+180+R.Next(160);
            }
            if (fox.Resting)
            {
                fox.MoveTarget=null;
                fox.Vel.X=fox.Vel.Z=0f;
                return true;
            }
            if (!fox.OnGround || awake || fox.AttackCooldown>0 || fox.Age%28!=0) return false;
            var prey=Mobs.Find(other=>!other.Dead && !other.Removed && other.Kind is MobKind.Rabbit or MobKind.Chicken &&
                Vector3.DistanceSquared(other.Pos,fox.Pos)<15f);
            if (prey==null) return false;
            var delta=prey.Pos-fox.Pos;
            if (!LineOfSight(world,fox.Pos+Vector3.UnitY*.32f,prey.Pos+Vector3.UnitY*.18f)) return false;
            delta.Y=0;
            fox.CombatTarget=prey;
            fox.MoveTarget=null;
            fox.Yaw=MathF.Atan2(delta.X,-delta.Z);
            fox.Vel=delta*.17f+Vector3.UnitY*.68f;
            fox.StartGesture(MobGesture.Pounce,18);
            return true;
        }

        private bool TickCamelPose(Mob camel)
        {
            const int sitTicks=40, riseTicks=52;
            bool wake=camel.InWater || camel.HurtTime>0 || camel.Rider is { Dead:false, Removed:false } ||
                camel.Sitting && camel.Age>=camel.PostureUntil;
            if (camel.Sitting && wake)
            {
                camel.Sitting=false;
                camel.StartGesture(MobGesture.StandUp,riseTicks);
            }
            if (!wake && !camel.Sitting && camel.OnGround && camel.MoveTarget==null &&
                camel.Gesture==MobGesture.None && camel.Age%360==0)
            {
                camel.Sitting=true;
                camel.PostureUntil=camel.Age+120+R.Next(180);
                camel.StartGesture(MobGesture.SitDown,sitTicks);
            }
            if (!camel.Sitting && camel.Gesture!=MobGesture.StandUp) return false;
            camel.MoveTarget=null;
            camel.Vel.X=camel.Vel.Z=0f;
            return true;
        }

        private bool TickPandaPose(VoxelWorld world,Mob panda)
        {
            if (panda.InWater || panda.HurtTime>0)
            {
                if (panda.Gesture is MobGesture.Eat or MobGesture.Roll)
                {
                    panda.Gesture=MobGesture.None;
                    panda.GestureTicks=0;
                    panda.Sitting=false;
                }
                return false;
            }
            if (panda.Gesture==MobGesture.Eat)
            {
                panda.MoveTarget=null;
                panda.Vel.X=panda.Vel.Z=0f;
                return true;
            }
            if (panda.Gesture==MobGesture.Roll)
            {
                panda.MoveTarget=null;
                return true;
            }
            panda.Sitting=false;
            if (!panda.OnGround || panda.MoveTarget!=null || panda.Gesture!=MobGesture.None || panda.Age%140!=0)
                return false;
            int x=(int)MathF.Floor(panda.Pos.X),y=(int)MathF.Floor(panda.Pos.Y),z=(int)MathF.Floor(panda.Pos.Z);
            bool bamboo=false;
            for (int dx=-2;dx<=2&&!bamboo;dx++)
            for (int dz=-2;dz<=2&&!bamboo;dz++)
                bamboo=Blocks.Get(world.GetBlock(x+dx,y,z+dz)).Name=="bamboo";
            if (bamboo)
            {
                panda.Sitting=true;
                panda.StartGesture(MobGesture.Eat,76);
                return true;
            }
            if (panda.Variant=="playful")
            {
                panda.StartGesture(MobGesture.Roll,32);
                panda.Vel=new Vector3(MathF.Sin(panda.Yaw)*.21f,.04f,-MathF.Cos(panda.Yaw)*.21f);
                return true;
            }
            return false;
        }

        private void BeeBehavior(VoxelWorld world,PlayerEntity player,Mob bee,Vector3 delta,float distance)
        {
            if(bee.Aggressive&&distance<12&&distance>.01f)
            {
                bee.Vel+=Vector3.Normalize(delta)*.065f;
                if(distance<1.2f&&bee.AttackCooldown==0)
                {
                    HurtPlayer?.Invoke(2,bee.Pos,"mob:Bee");
                    if(Difficulty>=2) ApplyStatus?.Invoke("poison",Difficulty==3?360:200);
                    bee.AttackCooldown=80;bee.Aggressive=false;bee.AttackAnim=0;bee.Sheared=true;
                }
                return;
            }
            if(bee.Age%40==0)
            {
                int x=(int)MathF.Floor(bee.Pos.X),y=(int)MathF.Floor(bee.Pos.Y),z=(int)MathF.Floor(bee.Pos.Z);
                for(int i=0;i<24;i++)
                {
                    var at=new Point3(x+R.Next(-6,7),y+R.Next(-3,4),z+R.Next(-6,7));
                    ushort id=world.GetBlock(at.X,at.Y,at.Z);
                    string tile=Blocks.Get(id).Name;
                    if(bee.StateTicks==0&&tile is ("poppy" or "dandelion" or "cornflower" or "blue_orchid" or "sunflower"))
                    {
                        bee.MoveTarget=at.ToVector3()+new Vector3(.5f,.8f,.5f);
                        bee.StateTicks=120;break;
                    }
                    if(bee.StateTicks>0&&tile is ("bee_nest" or "beehive"))
                    {
                        bee.MoveTarget=at.ToVector3()+new Vector3(.5f,.9f,.5f);
                        if(Vector3.DistanceSquared(bee.Pos,bee.MoveTarget.Value)<9)
                        {
                            byte honey=world.GetMeta(at.X,at.Y,at.Z);
                            if(honey<5) world.SetBlock(at.X,at.Y,at.Z,id,(byte)(honey+1));
                            bee.StateTicks=0;
                        }
                        break;
                    }
                }
            }
            Vector3 toward=bee.MoveTarget.GetValueOrDefault(bee.Pos+new Vector3(0,.2f,0))-bee.Pos;
            if(toward.LengthSquared()>.01f) bee.Vel+=Vector3.Normalize(toward)*.027f;
        }

        private void SpawnExtraWildlife(VoxelWorld world,PlayerEntity player)
        {
            if(GameTime%140!=15||Mobs.Count>=75||world.Gen.End||world.Gen.Nether) return;
            int x=(int)MathF.Floor(player.Pos.X)+R.Next(-43,44),z=(int)MathF.Floor(player.Pos.Z)+R.Next(-43,44);
            if(!world.IsFinal(x>>4,z>>4)) return;
            var biome=world.BiomeAt(x,z);
            int y=world.HeightAt(x,z);
            if(y<1) return;
            var pos=new Vector3(x+.5f,y+.03f,z+.5f);
            if(Vector3.DistanceSquared(pos,player.Pos)<20*20) return;
            int roll=R.Next(100);
            MobKind? kind=BiomeInfo.Profile(biome) switch
            {
                Biome.Swamp=>roll<80?MobKind.Frog:MobKind.Bogged,
                Biome.SnowyPlains or Biome.SnowyTaiga or Biome.SnowyPeaks=>roll<48?MobKind.PolarBear:roll<75?MobKind.Rabbit:MobKind.Fox,
                Biome.Jungle=>roll<48?MobKind.Panda:roll<75?MobKind.Parrot:MobKind.Ocelot,
                Biome.Mountains or Biome.Meadow=>roll<65?MobKind.Goat:MobKind.Llama,
                Biome.Desert=>roll<45?MobKind.Camel:MobKind.Rabbit,
                Biome.Savanna or Biome.Badlands=>roll<50?MobKind.Armadillo:MobKind.Donkey,
                Biome.Taiga=>MobKind.Fox,
                Biome.Forest or Biome.BirchForest or Biome.Plains=>roll<44?MobKind.Bee:roll<80?MobKind.Horse:MobKind.Rabbit,
                _=>null
            };
            if(PhantomsAllowed&&Difficulty>0&&SkyDarken>=8&&R.Next(4)==0)
            {
                kind=MobKind.Phantom; pos.Y=Math.Max(pos.Y+12,player.Pos.Y+14);
            }
            if(kind==null||Difficulty==0&&MobInfo.Of(kind.Value).Hostile||!SpaceFree(world,pos,MobInfo.Of(kind.Value))) return;
            var mob=new Mob(kind.Value,pos,0);
            Mobs.Add(mob);
        }
    }
}
