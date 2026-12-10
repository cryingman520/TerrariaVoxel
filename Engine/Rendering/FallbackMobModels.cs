using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public sealed partial class VoxelRenderer
    {
        private readonly Dictionary<Texture2D,Color[]> _skinMaterialPixels = new();
        private readonly Dictionary<(Texture2D,Color),Vector4> _skinMaterials = new();

        // Sample opaque patches from the local skin for the independently shaped fallback mesh.
        private Vector4 SkinMaterial(Texture2D skin, Color color)
        {
            if (_skinMaterials.TryGetValue((skin,color),out var uv)) return uv;
            if (!_skinMaterialPixels.TryGetValue(skin,out var pixels))
            {
                pixels=new Color[skin.Width*skin.Height];
                skin.GetData(pixels);
                _skinMaterialPixels.Add(skin,pixels);
            }
            int size=Math.Min(4,Math.Min(skin.Width,skin.Height));
            float best=float.MaxValue;
            var wanted=color.ToVector3();
            for (int y=0;y<=skin.Height-size;y+=size)
            for (int x=0;x<=skin.Width-size;x+=size)
            {
                Vector3 sum=Vector3.Zero;
                int opaque=0;
                for (int v=0;v<size;v++)
                for (int u=0;u<size;u++)
                {
                    var pixel=pixels[x+u+(y+v)*skin.Width];
                    if (pixel.A<224) continue;
                    sum+=pixel.ToVector3();
                    opaque++;
                }
                if (opaque!=size*size) continue;
                float distance=Vector3.DistanceSquared(wanted,sum/opaque);
                if (distance>=best) continue;
                best=distance;
                uv=new Vector4((x+.01f)/skin.Width,(y+.01f)/skin.Height,(size-.02f)/skin.Width,(size-.02f)/skin.Height);
            }
            if (best==float.MaxValue) uv=new Vector4(0,0,1,1);
            return _skinMaterials[(skin,color)]=uv;
        }

        private static string FallbackTexture(MobKind kind) => kind switch
        {
            MobKind.Wolf => "entity/wolf/wolf",
            MobKind.Cat => "entity/cat/cat_tabby",
            MobKind.Villager => "entity/villager/villager",
            MobKind.IronGolem => "entity/iron_golem/iron_golem",
            MobKind.ZombifiedPiglin => "entity/piglin/zombified_piglin",
            MobKind.Blaze => "entity/blaze/blaze",
            MobKind.Ghast => "entity/ghast/ghast",
            MobKind.Enderman => "entity/enderman/enderman",
            MobKind.Endermite => "entity/endermite/endermite",
            MobKind.Pillager => "entity/illager/pillager",
            MobKind.Vindicator => "entity/illager/vindicator",
            MobKind.Evoker => "entity/illager/evoker",
            MobKind.Vex => "entity/illager/vex",
            MobKind.Ravager => "entity/illager/ravager",
            MobKind.Witch => "entity/witch/witch",
            MobKind.Piglin => "entity/piglin/piglin",
            MobKind.PiglinBrute => "entity/piglin/piglin_brute",
            MobKind.WitherSkeleton => "entity/skeleton/wither_skeleton",
            MobKind.Shulker => "entity/shulker/shulker",
            MobKind.EnderDragon => "entity/enderdragon/dragon",
            MobKind.EndCrystal => "entity/end_crystal/end_crystal",
            MobKind.Drowned => "entity/zombie/drowned",
            MobKind.Cod => "entity/fish/cod",
            MobKind.Salmon => "entity/fish/salmon",
            MobKind.TropicalFish => "entity/fish/tropical_a",
            MobKind.Pufferfish => "entity/fish/pufferfish",
            MobKind.Squid => "entity/squid/squid",
            MobKind.Dolphin => "entity/dolphin/dolphin",
            MobKind.Turtle => "entity/turtle/turtle",
            MobKind.Guardian => "entity/guardian/guardian",
            MobKind.ElderGuardian => "entity/guardian/guardian_elder",
            MobKind.Warden => "entity/warden/warden",
            MobKind.Silverfish => "entity/silverfish/silverfish",
            MobKind.ZombieVillager => "entity/zombie_villager/zombie_villager",
            MobKind.Axolotl => "entity/axolotl/axolotl_lucy",
            MobKind.GlowSquid => "entity/squid/glow_squid",
            MobKind.Allay => "entity/allay/allay",
            MobKind.Breeze => "entity/breeze/breeze",
            MobKind.Bogged => "entity/skeleton/bogged",
            MobKind.Wither => "entity/wither/wither",
            MobKind.Phantom => "entity/phantom/phantom",
            MobKind.HappyGhast => "entity/ghast/happy_ghast",
            MobKind.Ghastling => "entity/ghast/happy_ghast_baby",
            MobKind.SnowGolem => "entity/snow_golem/snow_golem",
            MobKind.CopperGolem => "entity/copper_golem/copper_golem",
            MobKind.Bee => "entity/bee/bee",
            MobKind.Frog => "entity/frog/frog_temperate",
            MobKind.Tadpole => "entity/tadpole/tadpole",
            MobKind.Slime => "entity/slime/slime",
            MobKind.MagmaCube => "entity/slime/magmacube",
            MobKind.BabyZombie => "entity/zombie/zombie_baby",
            MobKind.Camel => "entity/camel/camel",
            MobKind.ZombieHorse => "entity/horse/horse_zombie",
            MobKind.SkeletonHorse => "entity/horse/horse_skeleton",
            MobKind.Fox => "entity/fox/fox",
            MobKind.Rabbit => "entity/rabbit/rabbit_brown",
            MobKind.Goat => "entity/goat/goat",
            MobKind.PolarBear => "entity/bear/polarbear",
            MobKind.Panda => "entity/panda/panda",
            MobKind.Parrot => "entity/parrot/parrot_red_blue",
            MobKind.Llama => "entity/llama/llama_creamy",
            MobKind.Bat => "entity/bat/bat",
            MobKind.Hoglin => "entity/hoglin/hoglin",
            MobKind.Zoglin => "entity/hoglin/zoglin",
            MobKind.Ocelot => "entity/cat/ocelot",
            MobKind.Horse => "entity/horse/horse_brown",
            MobKind.Donkey => "entity/horse/donkey",
            MobKind.Armadillo => "entity/armadillo/armadillo",
            _ => null
        };

        private void DrawFallbackMob(Mob mob, FrameParams frame, string texture)
        {
            var textureMap=texture==null ? null : Pack.JavaIfExists(texture);
            textureMap??=Pack.JavaIfExists(FallbackTexture(mob.Kind));
            AppendFallbackMob(_dyn,mob,frame,textureMap==null ? null : color=>SkinMaterial(textureMap,color));
            DrawUser(_skinFx,textureMap??_white);
        }

        internal static void AppendFallbackMob(List<VertexPositionColorTexture> mesh, Mob mob, FrameParams frame,
            Func<Color,Vector4> material=null)
        {
            var visual=MobVisualState.Sample(mob,frame.Partial);
            Matrix root=MobModels.RootOf(mob,frame.Partial,out _);
            if (mob.Kind==MobKind.Drowned) root=DrownedTilt(mob,visual)*root;
            if (mob.Kind==MobKind.Warden) root=Matrix.CreateTranslation(0,WardenDepth(visual),0)*root;
            if (mob.Kind==MobKind.Bat && visual.Resting)
                root=Matrix.CreateRotationZ(MathHelper.Pi)*Matrix.CreateTranslation(0,mob.Info.Height,0)*root;
            if (mob.Kind==MobKind.Panda && visual.Action=="roll")
                root=Matrix.CreateTranslation(0,-.57f,0)*Matrix.CreateRotationX(visual.ActionProgress*MathHelper.TwoPi)
                    *Matrix.CreateTranslation(0,.57f,0)*root;
            if (mob.Kind==MobKind.Fox && visual.Action=="pounce")
                root=Matrix.CreateRotationX(Math.Clamp(-mob.Vel.Y*.7f,-.50f,.58f))*root;
            if (visual.Locomotion=="flop")
                root=Matrix.CreateRotationZ(MathF.Cos(visual.Age*.2f)*.20f+.8f)*root;
            if (mob.Kind==MobKind.Pufferfish)
                root=Matrix.CreateScale(1f+visual.Open*.55f)*Matrix.CreateTranslation(0,.05f*MathF.Cos(visual.Age*.08f),0)*root;
            if (mob.Kind is MobKind.Slime or MobKind.MagmaCube)
            {
                float stretch=1f+Math.Clamp(mob.Vel.Y,-.22f,.22f);
                root=Matrix.CreateScale(1f/stretch,stretch,1f/stretch)*root;
            }
            if (visual.Action=="cure")
                root=Matrix.CreateRotationY(MathF.Sin(visual.Age*1.8f)*.07f)*root;
            Color light=LightColor(frame,mob);
            if (mob.HurtTime>0 || mob.Dead) light=new Color(light.R,(byte)(light.G*.58f),(byte)(light.B*.58f));
            if (mob.FreezeTicks>0) light=Color.Lerp(light,Color.LightCyan,Math.Clamp(mob.FreezeTicks/280f,0f,1f));

            void Box(Vector3 position, Vector3 size, Color color, Matrix? pose = null)
            {
                var box=Matrix.CreateScale(size)*Matrix.CreateTranslation(position)*(pose??Matrix.Identity)*root;
                Vector4 uv=material?.Invoke(color)??new Vector4(0,0,1,1);
                if (material!=null) color=Color.White;
                Color tint=new((byte)(color.R*light.R/255),(byte)(color.G*light.G/255),(byte)(color.B*light.B/255));
                Geo.TexturedCube(mesh,box,(uv,tint),(uv,tint*.57f),(uv,tint*.89f),(uv,tint*.81f),(uv,tint*.73f));
            }

            float height=mob.Info.Height;
            float width=mob.Info.Width;
            float walk=MathF.Sin(visual.WalkCycle)*visual.Stride*.60f;
            if (AddAdventureModel(mob,frame,walk,Box)) return;
            if (mob.Kind is MobKind.Wolf or MobKind.Cat)
            {
                var main = mob.Kind == MobKind.Wolf ? new Color(106, 121, 142) : new Color(192, 105, 55);
                var muzzleColor = mob.Kind == MobKind.Wolf ? new Color(208, 216, 219) : new Color(239, 194, 134);
                float y = mob.Sitting ? 0.10f : 0.26f;
                var head=Matrix.CreateRotationX(visual.Pitch)*Matrix.CreateRotationY(-visual.Look)
                    *Matrix.CreateTranslation(0,y+.20f,-.33f);
                Box(new(-0.23f,y,-0.27f),new(0.46f,0.31f,0.62f),main);
                Box(new(-.21f,-.03f,-.16f),new(.42f,.31f,.30f),muzzleColor,head);
                Box(new(-.12f,-.02f,-.24f),new(.24f,.115f,.12f),main,head);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    Box(new(sign*.16f-.045f,.23f,-.01f),new(.09f,.16f,.10f),main,head);
                    Box(new(sign*.11f-.022f,.12f,-.165f),new(.044f,.036f,.012f),Color.DarkSlateGray,head);
                    var fore=Matrix.CreateRotationX(mob.Sitting ? 0f : walk*sign)*
                        Matrix.CreateTranslation(sign*.17f,y+.06f,-.15f);
                    Box(new(-.063f,-y-.06f,-.065f),new(.126f,y+.06f,.13f),main,fore);
                    var hind=Matrix.CreateRotationX(mob.Sitting ? -.75f : -walk*sign)*
                        Matrix.CreateTranslation(sign*.17f,y+.04f,.25f);
                    Box(new(-.063f,-y-.04f,-.06f),new(.126f,y+.04f,.12f),main,hind);
                }
                if (mob.Tamed) Box(new(-.237f,y+.09f,-.27f),new(.474f,.075f,.078f),Color.Teal);
                float tailPitch=mob.Kind==MobKind.Wolf ? .7f-visual.TailAngle : -.3f;
                float wag=mob.Kind==MobKind.Wolf && !visual.TailWags ? 0f : walk*1.6f;
                Matrix tail=Matrix.CreateRotationX(tailPitch)*Matrix.CreateRotationY(wag)*
                    Matrix.CreateTranslation(0,y+.24f,.31f);
                Box(new(-0.045f, 0, 0), new(0.09f, 0.10f, 0.43f), main, tail);
            }
            else if (mob.Kind == MobKind.Endermite)
            {
                for (int segment = 0; segment < 4; segment++)
                {
                    float tail = segment * 0.125f - 0.23f;
                    float wiggle = 0.052f * MathF.Sin(walk * 6f + segment + frame.Time * 5f);
                    Box(new(-0.15f + wiggle, 0.05f, tail), new(0.30f, 0.18f, 0.13f),
                        segment % 2 == 0 ? new Color(76, 38, 95) : new Color(99, 57, 111));
                }
                Box(new(-0.081f, 0.118f, -0.237f), new(0.16f, 0.039f, 0.02f), new Color(179, 111, 235));
            }
            else if (mob.Kind == MobKind.Enderman)
            {
                var shell = new Color(35, 27, 48);
                var ridges = new Color(64, 47, 74);
                float shiver = mob.Aggressive ? MathF.Sin(frame.Time * 58f) * 0.009f : 0f;
                Matrix head = Matrix.CreateRotationY(MathHelper.WrapAngle(mob.HeadYaw - mob.Yaw))
                    * Matrix.CreateTranslation(shiver, 2.37f, -0.025f);
                Box(new(-0.214f, 0, -0.209f), new(0.428f, 0.46f, 0.38f), shell, head);
                Box(new(-0.156f, 0.39f, -0.187f), new(0.31f, 0.085f, 0.33f), ridges, head);
                var eyes = mob.Aggressive ? new Color(255, 174, 237) : new Color(179, 110, 235);
                Box(new(-0.153f, 0.23f, -0.218f), new(0.12f, 0.044f, 0.014f), eyes, head);
                Box(new(0.036f, 0.23f, -0.218f), new(0.12f, 0.044f, 0.014f), eyes, head);
                if (mob.Aggressive) Box(new(-0.096f, 0.06f, -0.214f), new(0.19f, 0.054f, 0.02f), Color.DarkOrchid, head);
                Box(new(-0.172f, 1.46f, -0.127f), new(0.344f, 0.93f, 0.26f), shell);
                Box(new(-0.065f, 1.66f, -0.131f), new(0.13f, 0.64f, 0.012f), ridges);
                for (int side = -1; side <= 1; side += 2)
                {
                    Matrix leg = Matrix.CreateRotationX(walk * side) * Matrix.CreateTranslation(side * 0.103f, 1.49f, 0.007f);
                    Box(new(-0.06f, -1.48f, -0.06f), new(0.12f, 1.48f, 0.12f), shell, leg);
                    float reach = mob.CarriedBlock != B.Air ? 0.63f : -walk * side;
                    Matrix arm = Matrix.CreateRotationX(reach) * Matrix.CreateTranslation(side * 0.236f, 2.29f, -0.02f);
                    Box(new(-0.051f, -1.31f, -0.054f), new(0.102f, 1.34f, 0.108f), shell, arm);
                    Box(new(-0.057f, -1.34f, -0.060f), new(0.114f, 0.16f, 0.12f), ridges, arm);
                }
            }
            else if (mob.Kind is MobKind.Blaze or MobKind.Ghast)
            {
                Color main = mob.Kind == MobKind.Blaze ? new Color(185, 100, 32) : new Color(186, 191, 201);
                Box(new(-width * 0.35f, height * 0.43f, -width * 0.35f), new(width * 0.70f, height * 0.52f, width * 0.70f), main);
                for (int i = 0; i < 8; i++)
                {
                    float a = frame.Time * 2f + i * MathHelper.PiOver4;
                    float radius = width * (mob.Kind == MobKind.Ghast ? 0.24f : 0.58f);
                    var at = new Vector3(MathF.Cos(a) * radius, height * (0.11f + 0.045f * MathF.Sin(a * 2f)), MathF.Sin(a) * radius);
                    Box(at, new Vector3(width * 0.095f, height * 0.42f, width * 0.095f), mob.Kind == MobKind.Blaze ? Color.Gold : Color.SlateGray);
                }
                Box(new(-width * 0.20f,height * 0.65f,-width * 0.355f),new(width * 0.40f,height * 0.066f,0.025f),
                    mob.Targeting ? Color.OrangeRed : Color.DarkSlateGray);
            }
            else
            {
                Color coat = mob.Kind switch
                {
                    MobKind.Villager => mob.Variant switch
                    {
                        "desert"=>new Color(178,132,74),"savanna"=>new Color(168,91,65),"taiga"=>new Color(61,83,68),
                        "snowy"=>new Color(106,137,163),_=>new Color(51,99,104)
                    },
                    MobKind.Pillager or MobKind.Vindicator=>new Color(105,51,58),
                    MobKind.Evoker=>new Color(70,60,91), MobKind.Witch=>new Color(88,57,137),
                    MobKind.WitherSkeleton=>new Color(54,54,61),
                    MobKind.Drowned=>new Color(49,104,112), MobKind.PiglinBrute=>new Color(90,51,45),
                    MobKind.Piglin=>new Color(123,76,53), MobKind.IronGolem=>new Color(136,153,168),
                    _=>new Color(116,136,86)
                };
                Color skin=mob.Kind switch
                {
                    MobKind.Villager=>new Color(176,122,90), MobKind.IronGolem=>Color.LightSteelBlue,
                    MobKind.Pillager or MobKind.Vindicator or MobKind.Evoker=>new Color(160,155,163),
                    MobKind.Drowned=>new Color(60,137,129),
                    MobKind.Piglin or MobKind.PiglinBrute=>new Color(201,136,108),
                    MobKind.WitherSkeleton=>new Color(82,80,88), _=>new Color(152,151,91)
                };
                var head=Matrix.CreateRotationX(visual.Pitch)*Matrix.CreateRotationY(-visual.Look)*
                    Matrix.CreateTranslation(0,height*.77f,0);
                Box(new(-width*.39f,height*.34f,-width*.24f),new(width*.78f,height*.43f,width*.47f),coat);
                Box(new(-width*.27f,0,-width*.25f),new(width*.54f,height*.22f,width*.54f),skin,head);
                float length=height*.35f;
                bool villagerFace=mob.Kind is MobKind.Villager or MobKind.ZombieVillager or MobKind.Witch
                    or MobKind.Pillager or MobKind.Vindicator or MobKind.Evoker;
                if (villagerFace)
                    Box(new(-width*.085f,height*.064f,-width*.34f),new(width*.17f,height*.10f,width*.125f),skin,head);
                for (int sign=-1;sign<=1;sign+=2)
                {
                    var leg=Matrix.CreateRotationX(walk*sign)*Matrix.CreateTranslation(sign*width*.19f,length,0);
                    Box(new(-width*.12f,-length,-width*.13f),new(width*.24f,length,width*.27f),coat,leg);
                    Box(new(sign*width*.11f-.024f,height*.11f,-width*.255f),new(.048f,.044f,.018f),Color.DarkSlateGray,head);
                    if (villagerFace && (mob.Kind is MobKind.Villager or MobKind.Witch || mob.Kind==MobKind.Evoker && visual.Action!="cast"))
                        continue;
                    Matrix arm=FallbackArm(mob,visual,sign);
                    Box(new(-width*.11f,-height*.36f,-width*.11f),new(width*.22f,height*.37f,width*.22f),skin,arm);
                }
                if (villagerFace && (mob.Kind is MobKind.Villager or MobKind.Witch || mob.Kind==MobKind.Evoker && visual.Action!="cast"))
                {
                    Box(new(-width*.33f,height*.40f,-width*.33f),new(width*.66f,height*.12f,width*.21f),coat);
                    Box(new(-width*.16f,height*.42f,-width*.35f),new(width*.32f,height*.074f,width*.14f),skin);
                }
                Box(new(-width * 0.31f,height * 0.58f,-width * 0.28f),new(width * 0.62f,height * 0.06f,0.03f),Color.DarkGoldenrod);
                if (mob.Kind==MobKind.Bogged && !mob.Sheared)
                {
                    for (int i=-1;i<=1;i++)
                    {
                        float y=height*.22f+.03f*MathF.Abs(i);
                        Box(new(i*.13f-.021f,y,-.05f),new(.042f,.12f,.043f),Color.PaleGoldenrod,head);
                        Box(new(i*.13f-.056f,y+.085f,-.083f),new(.112f,.045f,.108f),
                            i==1 ? Color.Firebrick : Color.Sienna,head);
                    }
                }
                if(mob.Kind==MobKind.Witch)
                {
                    Box(new(-.27f,height*.204f,-.24f),new(.54f,.086f,.48f),new Color(48,35,63),head);
                    Box(new(-.15f,height*.23f+.03f,-.135f),new(.31f,.30f,.29f),new Color(56,44,69),head);
                }
                if(mob.Captain)
                {
                    Box(new(-.32f,height-.3f,.18f),new(.51f,.9f,.035f),new Color(190,197,181));
                    Box(new(-.24f,height+.05f,.17f),new(.35f,.14f,.03f),new Color(60,65,67));
                }
            }
        }

        private static Matrix FallbackArm(Mob mob, MobVisualState visual, int side)
        {
            float swing=-MathF.Sin(visual.WalkCycle)*visual.Stride*.65f*side;
            float roll=.055f*side;
            if (visual.Action=="aim") swing=1.36f+visual.Pitch;
            else if (visual.Action=="attack") swing=(mob.Kind==MobKind.IronGolem ? 2.15f : 1.15f)*
                MathF.Sin(visual.ActionProgress*MathHelper.Pi);
            else if (visual.Action=="cast") { swing=1.9f; roll=.38f*side; }
            else if (visual.Swim>0)
                swing=MathHelper.Lerp(swing,1.3f+.52f*MathF.Sin(visual.Age*.28f+side*1.57f),visual.Swim);
            else if (mob.Kind is MobKind.BabyZombie or MobKind.Drowned or MobKind.ZombieVillager && mob.Aggressive)
                swing=1.26f+swing*.1f;
            return Matrix.CreateRotationX(swing)*Matrix.CreateRotationZ(roll)*
                Matrix.CreateTranslation(side*mob.Info.Width*.43f,mob.Info.Height*.79f,0);
        }

        private static Matrix FallbackHand(Mob mob, float partial)
        {
            var pose=MobVisualState.Sample(mob,partial);
            Matrix root=MobModels.RootOf(mob,partial,out _);
            if (mob.Kind==MobKind.Drowned) root=DrownedTilt(mob,pose)*root;
            return Matrix.CreateTranslation(0,-mob.Info.Height*.34f,-mob.Info.Width*.1f)*
                FallbackArm(mob,pose,1)*root;
        }

        private static bool AddAdventureModel(Mob mob,FrameParams frame,float walk,
            Action<Vector3,Vector3,Color,Matrix?> addBox)
        {
            void Box(Vector3 at,Vector3 size,Color color,Matrix? pose=null) => addBox(at,size,color,pose);
            float clock=mob.Age+frame.Partial;
            if(AddMoreMobModel(mob,walk,frame,addBox)) return true;
            switch (mob.Kind)
            {
                case MobKind.Warden:
                {
                    var pose=MobVisualState.Sample(mob,frame.Partial);
                    Color wardenBody=new(33,84,82), bark=new(49,107,99), core=new(79,174,148), boneColor=new(123,157,131);
                    float lean=pose.Action=="sniff" ? .18f*MathF.Sin(pose.ActionProgress*MathHelper.Pi) : 0f;
                    if (pose.Action is "roar" or "sonic_boom")
                        lean=-.19f*MathF.Sin(pose.ActionProgress*MathHelper.Pi);
                    var chest=Matrix.CreateRotationX(lean)*Matrix.CreateTranslation(0,1.18f,0);
                    Box(new(-.40f,0,-.24f),new(.80f,1.05f,.52f),wardenBody,chest);
                    Box(new(-.19f,.24f,-.278f),new(.38f,.60f,.06f),core,chest);
                    var mask=Matrix.CreateRotationX(pose.Pitch+lean*1.3f)*Matrix.CreateRotationY(-pose.Look)*
                        Matrix.CreateTranslation(0,1.05f,0)*chest;
                    Box(new(-.37f,-.045f,-.265f),new(.74f,.56f,.53f),bark,mask);
                    Box(new(-.175f,.08f,-.279f),new(.35f,.078f,.027f),Color.DarkSlateGray,mask);
                    for (int side=-1;side<=1;side+=2)
                    {
                        Matrix frill=Matrix.CreateRotationZ(side*(.23f+.08f*MathF.Sin(clock*.23f)))*
                            Matrix.CreateTranslation(side*.34f,.38f,0)*mask;
                        Box(new(side>0 ? 0f : -.25f,0,-.08f),new(.25f,.20f,.17f),boneColor,frill);
                        Box(new(side*.16f-.027f,.14f,-.06f),new(.054f,.22f,.12f),core,frill);
                        for (int rib=0;rib<3;rib++)
                        {
                            float spread=pose.Action=="sonic_boom" ? MathF.Sin(pose.ActionProgress*MathHelper.Pi)*.22f : 0f;
                            var ribPose=Matrix.CreateRotationY(side*spread)*
                                Matrix.CreateTranslation(side*.27f,.26f+rib*.19f,-.252f)*chest;
                            Box(new(-.15f,0,-.034f),new(.30f,.084f,.08f),boneColor,ribPose);
                        }
                        float armSwing=-walk*side;
                        if (pose.Action is "attack" or "sonic_boom")
                            armSwing+=MathF.Sin(pose.ActionProgress*MathHelper.Pi)*1.22f;
                        Matrix arm=Matrix.CreateRotationX(armSwing)*Matrix.CreateTranslation(.50f*side,.91f,0)*chest;
                        Box(new(-.13f,-.86f,-.15f),new(.26f,.94f,.30f),wardenBody,arm);
                        Box(new(-.16f,-1.08f,-.16f),new(.32f,.26f,.34f),bark,arm);
                        Matrix leg=Matrix.CreateRotationX(walk*side)*Matrix.CreateTranslation(.23f*side,1.24f,0);
                        Box(new(-.15f,-1.18f,-.16f),new(.30f,1.22f,.32f),wardenBody,leg);
                    }
                    return true;
                }
                case MobKind.EndCrystal:
                    Matrix spin=Matrix.CreateRotationY(clock*.058f)*Matrix.CreateRotationZ(.78f)*Matrix.CreateTranslation(0,.84f,0);
                    Box(new(-.31f,-.31f,-.31f),new(.62f),new Color(126,59,167),spin);
                    Box(new(-.19f,-.19f,-.34f),new(.38f,.38f,.68f),new Color(238,133,221),spin);
                    if (mob.Variant!="no_base")
                        Box(new(-.45f,.07f,-.45f),new(.9f,.18f,.9f),new Color(69,72,85));
                    return true;
                case MobKind.EnderDragon:
                    Color scales=new(43,30,55), ridge=new(75,48,80), membrane=new(59,39,75);
                    Box(new(-.79f,.50f,-1.32f),new(1.58f,1.35f,2.62f),scales);
                    var dragonFlight=mob.Flight;
                    float flapPhase=dragonFlight?.Phase(frame.Partial)??clock*.173f;
                    Vector2 newest=dragonFlight?.Sample(0,frame.Partial)??new Vector2(mob.Pos.Y,mob.Yaw);
                    Vector2 trail=dragonFlight?.Sample(5,frame.Partial)??newest;
                    for(int n=0;n<4;n++)
                    {
                        var look=dragonFlight?.Sample(4-n,frame.Partial)??newest;
                        float x=MathHelper.WrapAngle(trail.Y-look.Y)*(.65f+n*.5f);
                        float y=Math.Clamp(look.X-trail.X,-1.2f,1.2f);
                        Box(new(x-.38f,1.24f+n*.05f+y,-1.06f-n*.66f),new(.76f,.58f,.77f),scales);
                    }
                    float headYaw=MathHelper.WrapAngle(trail.Y-newest.Y);
                    Matrix dragonHead=Matrix.CreateTranslation(0,-1.4f,3.9f)*Matrix.CreateRotationY(headYaw*.66f)
                        *Matrix.CreateTranslation(headYaw*2.4f,1.4f+Math.Clamp(newest.X-trail.X,-1.2f,1.2f),-3.9f);
                    Box(new(-.59f,1.17f,-4.38f),new(1.18f,.84f,1.43f),ridge,dragonHead);
                    Box(new(-.42f,1.30f+.08f*MathF.Sin(flapPhase),-4.45f),new(.84f,.34f,.18f),scales,dragonHead);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(new(side*.36f-.11f,1.52f,-4.435f),new(.22f,.11f,.075f),new Color(229,112,219),dragonHead);
                        Box(new(side*.50f-.115f,1.95f,-3.81f),new(.23f,.34f,.32f),ridge,dragonHead);
                        float flap=MathF.Sin(flapPhase)*side*.35f;
                        Matrix wing=Matrix.CreateRotationZ(flap)*Matrix.CreateTranslation(side*.75f,1.55f,.17f);
                        for(int feather=0;feather<4;feather++)
                        {
                            float offset=feather*.72f;
                            float x=side>0?offset:-offset-.78f;
                            Box(new(x,-.04f,-1.25f+feather*.20f),new(.8f,.14f,2.45f-feather*.21f),membrane,wing);
                            Box(new(x,.06f,-1.27f+feather*.2f),new(.82f,.09f,.13f),ridge,wing);
                        }
                    }
                    for(int n=0;n<8;n++)
                    {
                        float size=.76f-n*.063f;
                        var past=dragonFlight?.Sample(6+n*2,frame.Partial)??trail;
                        float turn=MathHelper.WrapAngle(past.Y-trail.Y);
                        float x=turn*n*.48f+MathF.Sin(flapPhase*.5f-n*.5f)*n*.034f;
                        float y=Math.Clamp(past.X-trail.X,-2.2f,2.2f);
                        Box(new(x-size*.5f,.85f-n*.065f+y,1.05f+n*.53f),new(size,size,.66f),scales);
                    }
                    return true;
                case MobKind.Shulker:
                    Color shell=new(136,80,147), band=new(204,150,174);
                    float open=MathHelper.Lerp(mob.PreviousVisualOpen,mob.VisualOpen,frame.Partial);
                    float lift=.38f+open*.34f;
                    Box(new(-.47f,.025f,-.47f),new(.94f,.37f,.94f),shell);
                    Box(new(-.49f,lift,-.49f),new(.98f,.29f,.98f),shell);
                    Box(new(-.46f,lift+.033f,-.505f),new(.92f,.09f,.035f),band);
                    if(open>.02f) Box(new(-.23f,.34f,-.23f),new(.46f,.3f,.46f),new Color(222,176,95));
                    return true;
                case MobKind.Ravager:
                    Color hide=new(106,92,88);
                    Box(new(-.66f,.75f,-.91f),new(1.32f,1.04f,1.78f),hide);
                    Box(new(-.54f,1.15f,-1.46f),new(1.08f,.77f,.59f),new Color(142,132,113));
                    Box(new(-.43f,1.11f,-1.62f),new(.86f,.32f,.27f),new Color(72,56,59));
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(new(side*.47f-.13f,1.67f,-1.28f),new(.26f,.45f,.24f),new Color(224,217,175));
                        Box(new(side*.49f-.14f,0,-.68f+walk*side),new(.28f,.81f,.29f),hide);
                        Box(new(side*.49f-.14f,0,.50f-walk*side),new(.28f,.81f,.29f),hide);
                    }
                    return true;
                case MobKind.Vex: case MobKind.Allay:
                    bool spirit=mob.Kind==MobKind.Allay;
                    var flight=MobVisualState.Sample(mob,frame.Partial);
                    Color glow=spirit ? new Color(67,203,211) : new Color(163,193,220);
                    Color shade=Color.Lerp(glow,Color.DarkSlateBlue,.4f);
                    float torsoY=.21f+MathF.Sin(clock*.15f)*.02f;
                    Box(new(-.105f,torsoY,-.07f),new(.21f,.22f,.16f),glow);
                    var head=Matrix.CreateRotationX(flight.Pitch)*Matrix.CreateRotationY(-flight.Look)*
                        Matrix.CreateTranslation(0,torsoY+.24f,0);
                    Box(new(-.134f,-.014f,-.116f),new(.268f,.235f,.23f),glow,head);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(new(side*.066f-.032f,.105f,-.125f),new(.064f,.056f,.013f),Color.MidnightBlue,head);
                        Matrix wing=Matrix.CreateRotationY(side*MathF.Sin(clock*.65f)*.49f)*
                            Matrix.CreateRotationZ(side*.32f)*Matrix.CreateTranslation(side*.11f,torsoY+.125f,.09f);
                        Box(new(side>0?0f:-.29f,0,0),new(.29f,.145f,.03f),new Color(197,224,229),wing);
                        Matrix arm=Matrix.CreateRotationX(spirit && mob.HeldCollectionId>0 ? 1.18f :
                            flight.Action=="attack" ? 1.6f : MathF.Sin(clock*.19f)*.22f)*
                            Matrix.CreateTranslation(side*.138f,torsoY+.187f,0);
                        Box(new(-.032f,-.196f,-.033f),new(.064f,.201f,.066f),shade,arm);
                    }
                    Box(new(-.070f,torsoY-.12f,.006f),new(.14f,.122f,.103f),shade);
                    return true;
                case MobKind.Silverfish:
                    for(int i=0;i<5;i++)
                        Box(new(-.13f+MathF.Sin(clock*.21f+i)*.05f,.035f,-.23f+i*.1f),new(.26f,.14f,.12f),new Color(120+i*11,126+i*8,123+i*9));
                    return true;
            }

            if (!mob.Info.Aquatic||mob.Kind==MobKind.Drowned) return false;
            float w=mob.Info.Width, h=mob.Info.Height;
            if (mob.Kind==MobKind.Salmon)
                w*=mob.Variant=="small" ? .83f : mob.Variant=="large" ? 1.25f : 1f;
            Color body=mob.Kind switch
            {
                MobKind.Salmon=>new Color(167,88,84), MobKind.TropicalFish=>new Color(231,130,74),
                MobKind.Pufferfish=>new Color(207,164,66),
                MobKind.Squid=>new Color(55,66,103), MobKind.GlowSquid=>new Color(75,197,181),
                MobKind.Dolphin=>new Color(117,150,184), MobKind.Turtle=>new Color(82,128,63),
                MobKind.Guardian=>new Color(66,141,129), MobKind.ElderGuardian=>new Color(170,172,148),
                MobKind.Axolotl=>new Color(225,136,169), _=>new Color(133,111,79)
            };
            Box(new(-w*.40f,h*.25f,-w*.49f),new(w*.8f,h*.53f,w*.91f),body);
            if(mob.Kind is MobKind.Squid or MobKind.GlowSquid)
            {
                for(int i=0;i<8;i++)
                {
                    float angle=i*MathHelper.PiOver4;
                    Matrix tentacle=Matrix.CreateRotationX(.31f*MathF.Sin(clock*.17f+i))*Matrix.CreateRotationY(angle)
                        *Matrix.CreateTranslation(MathF.Cos(angle)*w*.29f,h*.35f,MathF.Sin(angle)*w*.29f);
                    Box(new(-w*.06f,-h*.42f,0),new(w*.12f,h*.49f,w*.14f),body,tentacle);
                }
                return true;
            }
            if(mob.Kind is MobKind.Guardian or MobKind.ElderGuardian)
            {
                Color spike=mob.Kind==MobKind.ElderGuardian?Color.SlateGray:new Color(210,127,73);
                for(int i=0;i<8;i++)
                {
                    float angle=i*MathHelper.PiOver4;
                    Matrix pose=Matrix.CreateRotationZ(.31f)*Matrix.CreateRotationY(angle)
                        *Matrix.CreateTranslation(MathF.Sin(angle)*w*.42f,h*.44f,MathF.Cos(angle)*w*.42f);
                    Box(new(-w*.043f,0,0),new(w*.086f,h*(mob.Targeting ? .48f : .25f),w*.1f),spike,pose);
                }
                Box(new(-w*.16f,h*.43f,-w*.507f),new(w*.32f,h*.23f,w*.04f),Color.MistyRose);
                float look=MathHelper.Clamp(MobManager.WrapAngle(mob.HeadYaw-mob.Yaw),-.8f,.8f);
                Box(new(-w*.07f+look*w*.09f,h*.46f,-w*.535f),new(w*.14f,h*.17f,w*.045f),Color.DarkSlateGray);
                return true;
            }
            if(mob.Kind==MobKind.Pufferfish)
            {
                float open=MathHelper.Lerp(mob.PreviousVisualOpen,mob.VisualOpen,frame.Partial);
                for (int side=-1;side<=1;side+=2)
                {
                    Box(new(side*w*(.28f+open*.19f)-.035f,h*.37f,0),new(.07f,h*.22f,w*.43f),body,
                        Matrix.CreateRotationY(MathF.Sin(clock*.7f)*.36f*side));
                    if (open>.2f)
                        for (int z=-1;z<=1;z++)
                            Box(new(side*w*.32f-.02f,h*.65f,z*w*.28f),new(.04f,h*.35f*open,.04f),Color.SaddleBrown);
                }
            }
            if(mob.Kind==MobKind.Turtle)
                Box(new(-w*.43f,h*.55f,-w*.43f),new(w*.86f,h*.46f,w*.86f),new Color(75,111,55));
            Matrix tail=Matrix.CreateRotationY(MathF.Sin(clock*.33f)*.5f)*Matrix.CreateTranslation(0,h*.43f,w*.29f);
            Box(new(-w*.16f,0,0),new(w*.32f,h*.37f,w*.51f),body,tail);
            for(int side=-1;side<=1;side+=2)
            {
                Box(new(side*w*.29f-w*.06f,h*.53f,-w*.50f),new(w*.12f,h*.16f,w*.055f),Color.DarkSlateGray);
                if(mob.Kind is MobKind.Turtle or MobKind.Axolotl or MobKind.Dolphin)
                {
                    float stroke=side*MathF.Sin(clock*(mob.InWater ? .41f : .20f))*(mob.InWater ? .62f : .25f);
                    var fin=Matrix.CreateRotationY(stroke)*Matrix.CreateRotationZ(-stroke*.25f)*
                        Matrix.CreateTranslation(side*w*.34f,h*.23f,-w*.16f);
                    Box(new(side<0 ? -w*.27f : 0,0,0),new(w*.27f,h*.12f,w*.34f),body,fin);
                }
                if(mob.Kind==MobKind.Axolotl)
                    Box(new(side*w*.45f-w*.09f,h*.44f,-w*.42f),new(w*.18f,h*.64f,w*.12f),new Color(191,83,145));
            }
            return true;
        }

        private static bool AddMoreMobModel(Mob mob,float walk,FrameParams frame,Action<Vector3,Vector3,Color,Matrix?> add)
        {
            void Box(Vector3 p,Vector3 s,Color c,Matrix? pose=null)=>add(p,s,c,pose);
            float w=mob.Info.Width,h=mob.Info.Height,time=frame.Time;
            var visual=MobVisualState.Sample(mob,frame.Partial);
            float impulse=MathF.Sin(visual.ActionProgress*MathHelper.Pi);
            switch(mob.Kind)
            {
                case MobKind.Breeze:
                    float rise=visual.Action=="inhale" ? impulse*.17f : visual.Action=="shoot" ? -impulse*.12f : 0;
                    Box(new(-.25f,1.14f+rise,-.23f),new(.5f,.5f,.46f),new Color(143,163,188));
                    for(int layer=0;layer<4;layer++)
                    {
                        Matrix spin=Matrix.CreateRotationY(time*(1.9f+layer*.45f)+layer);
                        Box(new(-.33f+layer*.04f,.11f+layer*.23f,-.055f),new(.66f-layer*.08f,.105f,.11f),
                            new Color(114+layer*20,152+layer*11,190+layer*8),spin);
                    }
                    return true;
                case MobKind.Wither:
                    Color bone=new(58,49,62);
                    Box(new(-.81f,2.02f,-.10f),new(1.62f,.20f,.20f),bone);
                    Box(new(-.18f,.37f,-.15f),new(.36f,2.15f,.30f),bone);
                    for(int i=-1;i<=1;i++)
                    {
                        Box(new(i*.81f-.23f,2.12f+(i==0 ? .28f:0),-.29f),new(.46f,.43f,.46f),bone);
                        Box(new(i*.81f-.162f,2.33f+(i==0 ? .28f:0),-.309f),new(.324f,.056f,.027f),new Color(196,183,215));
                    }
                    for(int i=0;i<4;i++) Box(new(-.37f,.91f+i*.23f,-.05f),new(.74f,.08f,.34f),bone);
                    return true;
                case MobKind.Bee:
                    Box(new(-.24f,.14f,-.31f),new(.48f,.36f,.6f),new Color(226,163,62));
                    for(int i=0;i<2;i++) Box(new(-.244f,.135f,-.05f+i*.17f),new(.488f,.37f,.078f),new Color(84,55,43));
                    if (!mob.Sheared)
                        Box(new(-.025f,.25f,.285f),new(.05f,.07f,.13f),Color.SaddleBrown);
                    if (mob.StateTicks>0)
                        for (int side=-1;side<=1;side+=2)
                            Box(new(side*.22f-.036f,.13f,.11f),new(.072f,.11f,.14f),Color.Orange);
                    for(int side=-1;side<=1;side+=2)
                    {
                        var beeWing=Matrix.CreateRotationZ(side*(mob.OnGround ? .16f : MathF.Sin(time*38f)*.57f))
                            *Matrix.CreateTranslation(side*.16f,.49f,.05f);
                        Box(new(side>0?0:-.36f,0,-.04f),new(.36f,.034f,.24f),new Color(205,229,236),beeWing);
                        Box(new(side*.12f-.031f,.32f,-.333f),new(.062f,.054f,.031f),Color.DarkSlateGray);
                    }
                    return true;
                case MobKind.Frog:
                    Color frog=mob.Variant=="warm"?new Color(181,176,125):mob.Variant=="cold"?new Color(75,137,91):new Color(180,126,62);
                    Box(new(-.26f,.09f,-.31f),new(.52f,.32f,.63f),frog);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Box(new(side*.175f-.08f,.30f,-.25f),new(.16f,.15f,.17f),frog);
                        float kick=visual.Action=="long_jump" ? impulse*.9f :
                            mob.InWater ? MathF.Sin(visual.Age*.42f+side*.6f)*.48f : walk*side;
                        var hind=Matrix.CreateRotationX(kick)*Matrix.CreateTranslation(side*.22f,.10f,.12f);
                        Box(new(-.086f,-.07f,0),new(.172f,.13f,.28f),frog,hind);
                        Box(new(side*.19f-.040f,.345f,-.264f),new(.08f,.052f,.018f),Color.DarkSlateGray);
                    }
                    return true;
                case MobKind.Armadillo when visual.ArmadilloClosed:
                    float rolled=visual.Action=="roll_up" ? visual.ActionProgress :
                        visual.Action=="unroll" ? 1f-visual.ActionProgress : 1f;
                    var tuck=Matrix.CreateRotationX((1f-rolled)*.24f)*Matrix.CreateTranslation(0,.06f,0);
                    Color scute=new(159,106,86), seam=new(110,73,67);
                    Box(new(-.21f,.01f,-.19f),new(.42f,.39f,.39f),scute,tuck);
                    for (int i=0;i<3;i++)
                        Box(new(-.218f,.115f+i*.089f,-.201f),new(.436f,.032f,.41f),seam,tuck);
                    Box(new(-.10f,.08f,-.203f),new(.20f,.12f,.024f),Color.SaddleBrown,tuck);
                    return true;
                case MobKind.SnowGolem:
                    var snow=new Color(213,229,239);
                    Box(new(-.32f,0,-.29f),new(.64f,.65f,.58f),snow);
                    Box(new(-.26f,.66f,-.25f),new(.52f,.61f,.50f),snow);
                    var snowHead=Matrix.CreateRotationX(visual.Pitch)*Matrix.CreateRotationY(-visual.Look)*
                        Matrix.CreateTranslation(0,1.30f,0);
                    Box(new(-.28f,0,-.265f),new(.56f,.52f,.53f),snow,snowHead);
                    for (int i=-1;i<=1;i+=2)
                    {
                        Box(new(i*.108f-.032f,.30f,-.274f),new(.064f,.059f,.024f),Color.DarkSlateGray,snowHead);
                        var branch=Matrix.CreateRotationY(i*(.20f+(visual.Action=="attack" ? impulse*.83f : 0)))*
                            Matrix.CreateTranslation(i*.26f,.95f,0);
                        Box(new(i<0 ? -.38f : 0,0,-.045f),new(.38f,.08f,.09f),Color.SaddleBrown,branch);
                    }
                    return true;
                case MobKind.CopperGolem:
                    Color copper=Color.Lerp(new Color(181,113,75),new Color(75,145,139),mob.Oxidation/3f);
                    Box(new(-.21f,.34f,-.19f),new(.42f,.42f,.38f),copper);
                    Box(new(-.22f,.75f,-.21f),new(.44f,.34f,.42f),copper);
                    Box(new(-.074f,1.07f,-.054f),new(.148f,.17f,.108f),Color.Goldenrod);
                    for(int i=-1;i<=1;i+=2)
                    {
                        Box(new(i*.125f-.062f,0,walk*i*.1f-.07f),new(.124f,.36f,.14f),copper);
                        var arm=Matrix.CreateRotationX(visual.Action=="sort" ? impulse*1.7f : walk*i)*
                            Matrix.CreateTranslation(i*.26f,.71f,0);
                        Box(new(-.052f,-.34f,-.07f),new(.104f,.36f,.15f),copper,arm);
                    }
                    return true;
                case MobKind.HappyGhast:case MobKind.Ghastling:
                    Box(new(-w*.42f,h*.22f,-w*.42f),new(w*.84f,h*.72f,w*.84f),new Color(217,227,233));
                    for(int i=-1;i<=1;i+=2)
                        Box(new(i*w*.19f-w*.055f,h*.64f,-w*.435f),new(w*.11f,h*.06f,w*.02f),new Color(88,115,139));
                    for(int i=-1;i<=1;i++)
                    for(int j=-1;j<=1;j++)
                        Box(new(i*w*.24f-w*.05f,0,j*w*.23f-w*.05f),new(w*.10f,h*.30f,w*.10f),new Color(187,205,220));
                    return true;
                case MobKind.Phantom:case MobKind.Bat:case MobKind.Parrot:
                    Color wing=mob.Kind==MobKind.Phantom? new Color(81,108,157):mob.Kind==MobKind.Bat?new Color(99,78,77):new Color(63,155,130);
                    Box(new(-w*.15f,h*.17f,-w*.22f),new(w*.3f,h*.50f,w*.5f),wing);
                    for(int i=-1;i<=1;i+=2)
                    {
                        float spread=mob.Resting ? .10f : MathF.Sin(time*10f)*.50f;
                        var pose=Matrix.CreateScale(mob.Resting ? .38f : 1f,1f,1f)*
                            Matrix.CreateRotationZ(i*spread)*Matrix.CreateTranslation(i*w*.13f,h*.49f,0);
                        Box(new(i>0?0:-w*.73f,0,-w*.07f),new(w*.73f,h*.085f,w*.51f),wing,pose);
                    }
                    return true;
                case MobKind.Slime:case MobKind.MagmaCube:
                    Color cube=mob.Kind==MobKind.MagmaCube?new Color(93,50,43):new Color(104,155,76);
                    Box(new(-w*.45f,0,-w*.45f),new(w*.90f,h*.90f,w*.90f),cube);
                    for(int i=-1;i<=1;i+=2)Box(new(i*w*.16f-w*.065f,h*.50f,-w*.465f),new(w*.13f,h*.12f,w*.04f),Color.DarkSlateGray);
                    return true;
            }

            if(mob.Kind is not (MobKind.Camel or MobKind.ZombieHorse or MobKind.SkeletonHorse or MobKind.Fox or MobKind.Rabbit
                or MobKind.Goat or MobKind.PolarBear or MobKind.Panda or MobKind.Llama or MobKind.Hoglin or MobKind.Zoglin
                or MobKind.Ocelot or MobKind.Horse or MobKind.Donkey or MobKind.Armadillo)) return false;
            Color coat=mob.Kind switch
            {
                MobKind.Camel=>new Color(190,153,99),MobKind.ZombieHorse=>new Color(96,136,86),
                MobKind.SkeletonHorse=>new Color(179,175,167),MobKind.Fox=>new Color(176,98,57),
                MobKind.Hoglin or MobKind.Zoglin=>new Color(138,85,76),
                MobKind.PolarBear or MobKind.Goat or MobKind.Llama or MobKind.Panda=>new Color(202,199,186),
                _=>new Color(132,105,81)
            };
            // Separate body plans use the same four-leg gait without sharing a generic silhouette.
            var (bodyWidth,bodyLength,legRatio,neckRatio,snout)=mob.Kind switch
            {
                MobKind.Camel => (.60f,1.08f,.49f,.48f,.28f),
                MobKind.Llama => (.58f,.92f,.39f,.48f,.22f),
                MobKind.Horse or MobKind.Donkey or MobKind.SkeletonHorse or MobKind.ZombieHorse => (.60f,.95f,.48f,.37f,.25f),
                MobKind.PolarBear or MobKind.Panda => (.83f,1.05f,.27f,.10f,.23f),
                MobKind.Fox or MobKind.Ocelot => (.52f,1.02f,.36f,.06f,.29f),
                MobKind.Rabbit or MobKind.Armadillo => (.65f,.76f,.20f,.06f,.18f),
                MobKind.Hoglin or MobKind.Zoglin => (.84f,1.05f,.30f,.16f,.42f),
                _ => (.61f,.83f,.39f,.27f,.22f)
            };
            float bodyHeight=h*(neckRatio>.30f ? .31f : .43f);
            float sit=MobVisualState.SitAmount(visual);
            if (mob.Kind==MobKind.Fox && visual.Resting) sit=1f;
            float legLength=h*legRatio*(1f-.68f*sit);
            float depth=w*bodyLength, width=w*bodyWidth;
            float faceY=legLength+bodyHeight*.61f+h*neckRatio;
            if (mob.Kind==MobKind.Panda && visual.Action=="eat") faceY+=.30f;
            float faceZ=-depth*.47f, headSize=Math.Min(w*.36f,h*.37f);
            Box(new(-width*.5f,legLength,-depth*.5f),new(width,bodyHeight,depth),coat);
            if (neckRatio>.15f)
            {
                var neck=Matrix.CreateRotationX(.31f)*Matrix.CreateTranslation(0,legLength+bodyHeight*.50f,-depth*.29f);
                Box(new(-headSize*.39f,0,-headSize*.33f),new(headSize*.78f,h*(neckRatio+.07f),headSize*.66f),coat,neck);
            }
            if (mob.Kind==MobKind.Camel)
                Box(new(-width*.38f,legLength+bodyHeight*.99f,-depth*.24f),new(width*.76f,h*.15f,depth*.39f),coat);
            if (mob.Kind is MobKind.Hoglin or MobKind.Zoglin)
                Box(new(-width*.17f,legLength+bodyHeight, -depth*.44f),new(width*.34f,h*.20f,depth*.48f),Color.DarkSlateGray);

            float thrust=mob.Kind is MobKind.Hoglin or MobKind.Zoglin && visual.Action=="attack" ? impulse : 0f;
            float chew=visual.Action=="eat" ? MathF.Sin(visual.Age*.48f)*.15f : 0f;
            var head=Matrix.CreateRotationX(visual.Pitch-.33f*thrust+chew)*Matrix.CreateRotationY(-visual.Look)*
                Matrix.CreateTranslation(0,faceY+.10f*thrust,faceZ-.23f*thrust);
            Color muzzle=Color.Lerp(coat,Color.LightGray,.32f);
            Box(new(-headSize*.5f,-headSize*.30f,-headSize*.5f),new(headSize,headSize*.79f,headSize),coat,head);
            Box(new(-headSize*.34f,-headSize*.27f,-w*snout-headSize*.41f),new(headSize*.68f,headSize*.36f,w*snout),muzzle,head);
            for (int side=-1;side<=1;side+=2)
            {
                float ear=mob.Kind is MobKind.Rabbit or MobKind.Donkey ? .97f : .36f;
                if (mob.Kind==MobKind.Armadillo) ear=.25f;
                Box(new(side*headSize*.34f-headSize*.10f,headSize*.44f,headSize*.16f),new(headSize*.20f,headSize*ear,headSize*.23f),coat,head);
                if (mob.Kind is MobKind.Hoglin or MobKind.Zoglin or MobKind.Goat)
                    Box(new(side*headSize*.58f-headSize*.11f,headSize*.06f,-headSize*.33f),new(headSize*.22f,headSize*.67f,headSize*.20f),Color.Ivory,head);
                Box(new(side*headSize*.32f-headSize*.058f,headSize*.12f,-headSize*.516f),
                    new(headSize*.116f,headSize*.105f,headSize*.04f),Color.DarkSlateGray,head);
                for (int end=-1;end<=1;end+=2)
                {
                    float tuck=sit*(end<0 ? -.8f : .59f);
                    if (mob.Kind==MobKind.Panda && visual.Action=="eat" && end<0) tuck=1.15f;
                    var foot=Matrix.CreateRotationX(walk*side*end+tuck)*
                        Matrix.CreateTranslation(side*width*.33f,legLength+bodyHeight*.06f,end*depth*.36f);
                    float legWidth=width*(mob.Kind is MobKind.PolarBear or MobKind.Panda ? .23f : .17f);
                    Box(new(-legWidth*.5f,-legLength-bodyHeight*.06f,-legWidth*.5f),
                        new(legWidth,legLength+bodyHeight*.12f,legWidth),coat,foot);
                }
            }
            if (mob.Kind is MobKind.Fox or MobKind.Ocelot or MobKind.Horse or MobKind.ZombieHorse or MobKind.SkeletonHorse
                or MobKind.Donkey or MobKind.Armadillo)
            {
                bool raised=mob.Kind is MobKind.Fox or MobKind.Ocelot;
                Matrix tail=Matrix.CreateRotationX(raised ? .35f : 1.04f)*Matrix.CreateRotationY(walk*.45f)*
                    Matrix.CreateTranslation(0,legLength+bodyHeight*.62f,depth*.46f);
                float tailWidth=width*(mob.Kind==MobKind.Fox ? .31f : .16f);
                Box(new(-tailWidth*.5f,-tailWidth*.5f,0),new(tailWidth,tailWidth,depth*.60f),muzzle,tail);
            }
            return true;
        }
    }
}
