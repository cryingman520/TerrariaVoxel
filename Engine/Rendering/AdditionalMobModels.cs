using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public sealed partial class VoxelRenderer
    {
        private void IceBand(int width, int height, int band, float amount)
        {
            int depth = (int)(height * 0.009f * band);
            int line = Math.Max(2, height / 110);
            var color = new Color(176, 227, 245, (byte)(76 * amount * (1 - band / 6f)));
            _sb.Draw(_white, new Rectangle(depth, depth, width - depth * 2, line), color);
            _sb.Draw(_white, new Rectangle(depth, height - depth - line, width - depth * 2, line), color);
            _sb.Draw(_white, new Rectangle(depth, depth, line, height - depth * 2), color);
            _sb.Draw(_white, new Rectangle(width - depth - line, depth, line, height - depth * 2), color);
        }

        private void DrawColored(List<VertexPositionColor> vertices, Matrix view, Matrix projection)
        {
            if (vertices.Count == 0) return;
            _color.World = Matrix.Identity; _color.View = view; _color.Projection = projection;
            var buffer = vertices.ToArray();
            foreach (var pass in _color.CurrentTechnique.Passes)
            {
                pass.Apply();
                _device.DrawUserPrimitives(PrimitiveType.TriangleList, buffer, 0, buffer.Length / 3);
            }
        }

        private void DrawFireOrbs(FrameParams frame, Matrix view, Matrix projection)
        {
            if (frame.Entities == null) return;
            var vertices = new List<VertexPositionColor>();
            foreach (var entity in frame.Entities)
            {
                if (entity is not FireOrb orb) continue;
                Vector3 pos = Vector3.Lerp(orb.PrevPos, orb.Pos, frame.Partial);
                float s = orb.Radius;
                Color hue = new Color(255, 150, 48, 225);
                for (int theta = 0; theta < 4; theta++)
                {
                    float a = theta * MathHelper.PiOver2;
                    float b = a + MathHelper.PiOver2;
                    var p = pos + new Vector3(MathF.Cos(a) * s, 0, MathF.Sin(a) * s);
                    var q = pos + new Vector3(MathF.Cos(b) * s, 0, MathF.Sin(b) * s);
                    vertices.Add(new VertexPositionColor(p, hue));
                    vertices.Add(new VertexPositionColor(q, hue));
                    vertices.Add(new VertexPositionColor(pos + Vector3.UnitY * s, Color.OrangeRed));
                    vertices.Add(new VertexPositionColor(p, hue));
                    vertices.Add(new VertexPositionColor(q, hue));
                    vertices.Add(new VertexPositionColor(pos - Vector3.UnitY * s, Color.Yellow));
                }
            }
            DrawColored(vertices, view, projection);
        }

        private void DrawWardenSonic(FrameParams frame, Matrix view, Matrix projection)
        {
            if (frame.Mobs==null) return;
            Matrix camera=Matrix.Invert(view);
            camera.Translation=Vector3.Zero;
            for (int index=0;index<_sonicTextures.Length;index++)
            {
                var texture=_sonicTextures[index];
                if (texture==null) continue;
                foreach (var mob in frame.Mobs)
                {
                    if (mob.Kind!=MobKind.Warden || mob.WardenState!=WardenActivity.SonicBoom ||
                        mob.Age-mob.WardenStateSince-MobManager.SonicReleaseTick!=index) continue;
                    float length=mob.SonicVector.Length();
                    if (length<.01f) continue;
                    var direction=mob.SonicVector/length;
                    var sprite=Matrix.CreateTranslation(-.5f,-.5f,0)*Matrix.CreateScale(1.5f)*camera;
                    for (int n=1;n<MathF.Floor(length)+7;n++)
                        Geo.Sprite(_dyn,sprite*Matrix.CreateTranslation(mob.SonicOrigin+direction*n),new Vector4(0,0,1,1),Color.White);
                }
                if (_dyn.Count==0) continue;
                _plain.World=Matrix.Identity;
                _plain.View=view;
                _plain.Projection=projection;
                _plain.DiffuseColor=Vector3.One;
                DrawUser(_plain,texture);
            }
        }

        private void DrawGuardianBeams(FrameParams frame,Matrix view,Matrix projection)
        {
            if (frame.Mobs==null || _guardianBeam==null) return;
            foreach (var mob in frame.Mobs)
            {
                if (mob.Gesture!=MobGesture.Beam || mob.Dead) continue;
                var start=Vector3.Lerp(mob.PrevPos,mob.Pos,frame.Partial)+Vector3.UnitY*mob.Info.EyeHeight;
                Vector3 delta=mob.GestureTarget-start;
                float length=delta.Length();
                if (length<.01f) continue;
                Vector3 forward=delta/length;
                Vector3 up=Math.Abs(forward.Y)>.96f ? Vector3.UnitX : Vector3.Up;
                Vector3 side=Vector3.Normalize(Vector3.Cross(up,forward));
                up=Vector3.Cross(forward,side);
                float charge=MobVisualState.Sample(mob,frame.Partial).ActionProgress;
                Color color=Color.Lerp(new Color(73,142,104,180),Color.White,charge*charge);
                var uv=new Vector4(0,0,.5f,1f);
                for (int i=0;i<2;i++)
                {
                    Vector3 across=i==0 ? side : up;
                    Vector3 normal=i==0 ? up : side;
                    Matrix transform=new(across.X,across.Y,across.Z,0,forward.X,forward.Y,forward.Z,0,
                        normal.X,normal.Y,normal.Z,0,start.X,start.Y,start.Z,1);
                    Geo.Sprite(_dyn,Matrix.CreateTranslation(-.5f,0,0)*Matrix.CreateScale(.30f,length,1f)*transform,uv,color);
                }
            }
            if (_dyn.Count==0) return;
            _plain.World=Matrix.Identity; _plain.View=view; _plain.Projection=projection;
            _plain.DiffuseColor=Vector3.One;
            DrawUser(_plain,_guardianBeam);
        }

        private void DrawMobArmor(FrameParams frame)
        {
            foreach (var mob in frame.Mobs)
            {
                if (Vector3.DistanceSquared(frame.Eye,mob.Pos)>5200) continue;
                for (int slot=0;slot<4;slot++)
                {
                    var item=mob.Armor[slot].Def;
                    if (item==null) continue;
                    string suffix=slot switch { 0=>"helmet",1=>"chestplate",2=>"leggings",_=>"boots" };
                    string mat=item.Name.Split('_')[0];
                    if (mat=="golden") mat="gold";
                    string layer=mob.Kind switch { MobKind.BabyZombie=>"SmallArmor", MobKind.Skeleton or MobKind.Stray
                        or MobKind.Bogged or MobKind.WitherSkeleton=>"SkelArmor",MobKind.Piglin or MobKind.ZombifiedPiglin=>"PigArmor",_=>"Armor" };
                    string skin="entity/equipment/"+(slot==2?"humanoid_leggings/":"humanoid/")+mat;
                    if (!DrawJavaMob(mob,frame,layer+suffix,skin,preferBase:false))
                        DrawFallbackArmor(mob,frame,slot,skin,mat);
                }
            }
            foreach(var mob in frame.Mobs)
            {
                if(mob.Kind is MobKind.Skeleton or MobKind.Stray or MobKind.Bogged ||
                    mob.Weapon.Def is not ItemDef item||!ItemIcons.HasSprite(item)||Vector3.DistanceSquared(frame.Eye,mob.Pos)>5200) continue;
                var pose=HeldMobItemPose(mob,frame.Partial);
                Geo.Sprite(_dyn,pose,ItemIcons.FlatUv(item),Color.White);
            }
            if(_dyn.Count>0) DrawUser(_skinFx,ItemIcons.Flat);
        }

        private static Matrix HeldMobItemPose(Mob mob, float partial)
        {
            if (mob.Kind==MobKind.Panda && mob.Gesture==MobGesture.Eat)
            {
                float chew=MathF.Sin((mob.Age+partial)*.48f)*.038f;
                return Matrix.CreateTranslation(-.5f,-.25f,0)*Matrix.CreateScale(.47f)*
                    Matrix.CreateRotationY(.2f)*Matrix.CreateRotationZ(.65f)*
                    Matrix.CreateTranslation(0,.51f+chew,-.55f)*MobModels.RootOf(mob,partial,out _);
            }
            return Matrix.CreateTranslation(-.50f,-.23f,0)*Matrix.CreateScale(Math.Min(.52f,mob.Info.Height*.34f))
                *Matrix.CreateRotationY(.62f)*FallbackHand(mob,partial);
        }

        private bool DrawPillagerCrossbow(Mob mob,FrameParams frame)
        {
            int charge=mob.BowPullTicks;
            string part=charge<0 ? "crossbow" : charge<15 ? "crossbow_pulling_0" :
                charge<23 ? "crossbow_pulling_1" : "crossbow_pulling_2";
            var texture=Pack.JavaIfExists("item/"+part);
            if (texture==null) return false;
            if (_dyn.Count>0) DrawUser(_skinFx,ItemIcons.Flat);
            Geo.Sprite(_dyn,HeldMobItemPose(mob,frame.Partial),new Vector4(0,0,1,1),LightColor(frame,mob));
            DrawUser(_skinFx,texture);
            return true;
        }

        private void DrawFallbackArmor(Mob mob, FrameParams frame, int slot, string path, string material)
        {
            var map=Pack.JavaIfExists(path);
            Color hue=material switch
            {
                "gold"=>new Color(227,178,67), "leather"=>new Color(127,83,59), "diamond"=>new Color(67,187,176),
                "netherite"=>new Color(86,76,86), _=>new Color(158,166,177)
            };
            float h=mob.Info.Height,w=mob.Info.Width;
            var state=MobVisualState.Sample(mob,frame.Partial);
            var root=MobModels.RootOf(mob,frame.Partial,out _);
            Vector4 uv=map==null ? new Vector4(0,0,1,1) : SkinMaterial(map,hue);
            Color light=LightColor(frame,mob);
            Color tint=map!=null ? light : new Color((byte)(hue.R*light.R/255),(byte)(hue.G*light.G/255),(byte)(hue.B*light.B/255));
            void Plate(Vector3 at, Vector3 size, Matrix joint)
                => Geo.TexturedCube(_dyn,Matrix.CreateScale(size)*Matrix.CreateTranslation(at)*joint*root,uv,tint);
            if (slot==0)
            {
                Matrix head=Matrix.CreateRotationX(state.Pitch)*Matrix.CreateRotationY(-state.Look)*Matrix.CreateTranslation(0,h*.77f,0);
                Plate(new(-w*.295f,h*.13f,-w*.30f),new(w*.59f,h*.108f,w*.63f),head);
                for (int side=-1;side<=1;side+=2)
                    Plate(new(side*w*.272f-w*.038f,h*.039f,-w*.28f),new(w*.078f,h*.13f,w*.58f),head);
            }
            else if (slot==1)
            {
                Plate(new(-w*.409f,h*.45f,-w*.268f),new(w*.818f,h*.294f,w*.54f),Matrix.Identity);
                for (int side=-1;side<=1;side+=2)
                    Plate(new(-w*.121f,-h*.12f,-w*.121f),new(w*.242f,h*.124f,w*.242f),FallbackArm(mob,state,side));
            }
            else for (int side=-1;side<=1;side+=2)
            {
                float stride=MathF.Sin(state.WalkCycle)*state.Stride*.6f*side;
                Matrix leg=Matrix.CreateRotationX(stride)*Matrix.CreateTranslation(w*.19f*side,h*.35f,0);
                float y=slot==2 ? -.238f : -.354f;
                Plate(new(-.129f*w,h*y,-w*.15f),new(.258f*w,h*(slot==2 ? .24f : .14f),.30f*w),leg);
            }
            DrawUser(_skinFx,map??_white);
        }

        internal static string StateSkin(Mob mob)
        {
            string variant=mob.Variant;
            return mob.Kind switch
            {
                MobKind.Wolf => "entity/wolf/wolf" +
                    (variant is "ashen" or "black" or "chestnut" or "rusty" or "snowy" or "spotted" or "striped" or "woods" ? "_"+variant : "") +
                    (mob.Tamed ? "_tame" : mob.Aggressive ? "_angry" : ""),
                MobKind.Cat when variant is "all_black" or "black" or "british_shorthair" or "calico" or "jellie"
                    or "persian" or "ragdoll" or "red" or "siamese" or "white" => "entity/cat/cat_"+variant,
                MobKind.Frog when variant is "warm" or "cold" => "entity/frog/frog_"+variant,
                MobKind.Fox when mob.Resting => variant=="snow" ? "entity/fox/fox_snow_sleep" : "entity/fox/fox_sleep",
                MobKind.Fox when variant=="snow" => "entity/fox/fox_snow",
                MobKind.Rabbit when variant is "white" or "white_splotched" or "black" or "gold" or "salt"
                    or "toast" or "caerbannog" => "entity/rabbit/rabbit_"+variant,
                MobKind.Horse when variant is "black" or "chestnut" or "creamy" or "darkbrown" or "gray" or "white"
                    => "entity/horse/horse_"+variant,
                MobKind.Llama when variant is "brown" or "white" or "gray" => "entity/llama/llama_"+variant,
                MobKind.Parrot when variant is "blue" or "green" or "grey" or "yellow_blue" => "entity/parrot/parrot_"+variant,
                MobKind.Axolotl when variant is "wild" or "gold" or "cyan" or "blue" => "entity/axolotl/axolotl_"+variant,
                MobKind.Bee when mob.Aggressive || mob.StateTicks>0 => "entity/bee/bee"+
                    (mob.Aggressive ? "_angry" : "")+(mob.StateTicks>0 ? "_nectar" : ""),
                MobKind.CopperGolem when mob.Oxidation>0 => "entity/copper_golem/copper_golem"+CopperSuffix(mob.Oxidation),
                MobKind.Vex when mob.Targeting => "entity/illager/vex_charging",
                MobKind.Panda when variant is "brown" or "lazy" or "worried" or "playful" or "aggressive" or "weak"
                    => "entity/panda/panda_"+variant,
                MobKind.TropicalFish when variant=="large" => "entity/fish/tropical_b",
                MobKind.Ghast when mob.Targeting && mob.ShootCooldown>10 => "entity/ghast/ghast_shooting",
                _ => null
            };
        }

        internal static string HarnessTexture(Mob mob)
        {
            string dye=mob.HarnessColor is "white" or "orange" or "magenta" or "light_blue" or "yellow" or "lime" or
                "pink" or "gray" or "light_gray" or "cyan" or "purple" or "blue" or "brown" or "green" or "red" or "black"
                ? mob.HarnessColor : "white";
            return "entity/equipment/happy_ghast_body/"+dye+"_harness";
        }

        private void DrawSnowGolemPumpkin(Mob mob,FrameParams frame,bool imported)
        {
            if (!Blocks.TryGet("carved_pumpkin",out ushort id)) return;
            var visual=MobVisualState.Sample(mob,frame.Partial);
            Matrix root=MobModels.RootOf(mob,frame.Partial,out _);
            var headPose=Matrix.CreateTranslation(-.28f,0,-.28f)*Matrix.CreateRotationX(visual.Pitch)*
                Matrix.CreateRotationY(-visual.Look)*Matrix.CreateTranslation(0,imported ? 1.38f : 1.30f,0);
            Geo.BlockCube(_dyn,Matrix.CreateScale(.56f)*headPose*root,
                Blocks.Get(id),Atlas,Color.White,frame.LightAt?.Invoke(mob.Pos+Vector3.UnitY*1.7f)??1f);
            DrawUser(_skinFx,Atlas.Texture);
        }

        private void DrawFallbackHarness(Mob mob,FrameParams frame)
        {
            var texture=Pack.JavaIfExists(HarnessTexture(mob));
            Color color=mob.HarnessColor switch
            {
                "red"=>Color.Firebrick, "blue"=>Color.SteelBlue,"green"=>Color.OliveDrab,
                "black"=>Color.DarkSlateGray,"yellow"=>Color.Goldenrod,"purple"=>Color.MediumPurple, _=>Color.Silver
            };
            Vector4 uv=texture==null ? new Vector4(0,0,1,1) : SkinMaterial(texture,color);
            var root=MobModels.RootOf(mob,frame.Partial,out _);
            float w=mob.Info.Width,h=mob.Info.Height;
            var saddle=Matrix.CreateScale(w*.63f,h*.10f,w*.59f)*
                Matrix.CreateTranslation(-w*.315f,h*.93f,-w*.295f)*root;
            Geo.TexturedCube(_dyn,saddle,uv,texture==null ? color : Color.White);
            for (int sign=-1;sign<=1;sign+=2)
            {
                var belt=Matrix.CreateScale(w*.09f,h*.66f,w*.34f)*
                    Matrix.CreateTranslation(w*(sign*.40f-.045f),h*.29f,-w*.17f)*root;
                Geo.TexturedCube(_dyn,belt,uv,texture==null ? color : Color.White);
            }
            DrawUser(_skinFx,texture??_white);
        }

        private void DrawFrogTongue(Mob mob,FrameParams frame)
        {
            float extend=MathF.Sin(MobVisualState.Sample(mob,frame.Partial).ActionProgress*MathHelper.Pi);
            if (extend<=0f) return;
            var root=MobModels.RootOf(mob,frame.Partial,out _);
            Vector3 mouth=Vector3.Transform(new Vector3(0,.17f,-.31f),root);
            Vector3 pull=mob.GestureTarget-mouth;
            float distance=pull.Length();
            if (distance<.03f) return;
            Vector3 direction=pull/distance;
            Vector3 side=Vector3.Cross(direction,Vector3.Up);
            side=side.LengthSquared()<1e-5f ? Vector3.UnitX : Vector3.Normalize(side);
            var transform=new Matrix(side.X,side.Y,side.Z,0,
                direction.X,direction.Y,direction.Z,0,0,1,0,0,mouth.X,mouth.Y,mouth.Z,1);
            Geo.Sprite(_dyn,Matrix.CreateTranslation(-.5f,0,0)*Matrix.CreateScale(.067f,extend*distance,1f)*transform,
                new Vector4(0,0,1,1),new Color(183,94,114));
            DrawUser(_skinFx,_white);
        }

        private static string CopperSuffix(int oxidation) => oxidation switch
        {
            <=0=>"", 1=>"_exposed", 2=>"_weathered", _=>"_oxidized"
        };

        private void DrawNewMobModels(FrameParams frame, float farSquared)
        {
            foreach (var mob in frame.Mobs)
            {
                if (mob.Kind < MobKind.Wolf || Vector3.DistanceSquared(frame.Eye,mob.Pos)>farSquared) continue;
                string layer=mob.Kind.ToString();
                string texture=StateSkin(mob);
                string alternate=mob.Kind switch
                {
                    MobKind.Pufferfish when mob.VisualOpen>.7f=>"PufferfishFull",
                    MobKind.Pufferfish when mob.VisualOpen>.2f=>"PufferfishHalf",
                    MobKind.Salmon when mob.Variant=="small"=>"SalmonSmall",
                    MobKind.Salmon when mob.Variant=="large"=>"SalmonLarge",
                    MobKind.TropicalFish when mob.Variant=="large"=>"TropicalFishLarge",
                    _=>null
                };
                if (alternate!=null && DrawJavaMob(mob,frame,alternate))
                {
                    NoteCreatureDraw(mob,alternate);
                    continue;
                }
                if (mob.Kind==MobKind.TropicalFish) texture=null;
                bool imported=DrawJavaMob(mob,frame,layer,texture);
                if (!imported) DrawFallbackMob(mob,frame,texture??StateSkin(mob));
                NoteCreatureDraw(mob,imported ? "local model" : "fallback");

                if (mob.Kind==MobKind.SnowGolem && !mob.Sheared)
                    DrawSnowGolemPumpkin(mob,frame,imported);
                if (mob.Kind==MobKind.Frog && !imported && mob.Gesture==MobGesture.Tongue)
                    DrawFrogTongue(mob,frame);
                if (mob.Kind==MobKind.HappyGhast && !imported && mob.Variant=="harness")
                    DrawFallbackHarness(mob,frame);
                if (!imported) continue;
                switch(mob.Kind)
                {
                    case MobKind.Enderman:
                    case MobKind.Phantom:
                    case MobKind.EnderDragon:
                        string eyes=mob.Kind switch
                        {
                            MobKind.Enderman=>"entity/enderman/enderman_eyes",
                            MobKind.Phantom=>"entity/phantom/phantom_eyes",
                            _=>"entity/enderdragon/dragon_eyes"
                        };
                        DrawJavaMob(mob,frame,layer,eyes,emissive:true,preferBase:false);
                        break;
                    case MobKind.Wolf:
                    case MobKind.Cat:
                        if (mob.Tamed) DrawJavaMob(mob,frame,layer,mob.Kind==MobKind.Wolf ?
                            "entity/wolf/wolf_collar" : "entity/cat/cat_collar",overlay:true,preferBase:false);
                        break;
                    case MobKind.IronGolem:
                        float health=mob.Health/mob.Info.MaxHealth;
                        string crack=health<.25f ? "high" : health<.5f ? "medium" : health<.75f ? "low" : null;
                        if (crack!=null)
                            DrawJavaMob(mob,frame,layer,"entity/iron_golem/iron_golem_crackiness_"+crack,overlay:true,preferBase:false);
                        break;
                    case MobKind.Warden:
                        DrawJavaMob(mob,frame,"WardenBioluminescent","entity/warden/warden_bioluminescent_layer",emissive:true,preferBase:false);
                        DrawJavaMob(mob,frame,"WardenHeart","entity/warden/warden_heart",emissive:true,preferBase:false);
                        break;
                    case MobKind.HappyGhast:
                        if (mob.Variant=="harness" && !DrawJavaMob(mob,frame,"HappyGhastHarness",HarnessTexture(mob),preferBase:false))
                            DrawFallbackHarness(mob,frame);
                        break;
                    case MobKind.Wither:
                        if (mob.Health<=mob.Info.MaxHealth*.5f)
                            DrawJavaMob(mob,frame,"WitherArmor","entity/wither/wither_armor",translucent:true,preferBase:false);
                        break;
                    case MobKind.CopperGolem:
                        DrawJavaMob(mob,frame,layer,"entity/copper_golem/copper_golem_eyes"+CopperSuffix(mob.Oxidation),
                            emissive:true,preferBase:false);
                        break;
                    case MobKind.Drowned:
                        DrawJavaMob(mob,frame,"DrownedOuter");
                        break;
                    case MobKind.Bogged:
                        if (!mob.Sheared) DrawJavaMob(mob,frame,"BoggedOuter");
                        break;
                    case MobKind.Breeze:
                        DrawJavaMob(mob,frame,"BreezeWind",translucent:true);
                        DrawJavaMob(mob,frame,"BreezeEyes","entity/breeze/breeze_eyes",emissive:true,preferBase:false);
                        break;
                    case MobKind.Slime:
                        DrawJavaMob(mob,frame,"SlimeOuter",translucent:true);
                        break;
                    case MobKind.Villager:
                    case MobKind.ZombieVillager:
                        string prefix=mob.Kind==MobKind.Villager ? "entity/villager/" : "entity/zombie_villager/";
                        string style=mob.Variant is "desert" or "jungle" or "savanna" or "snow" or "swamp" or "taiga"
                            ? mob.Variant : mob.Variant=="snowy" ? "snow" : "plains";
                        DrawJavaMob(mob,frame,layer,prefix+"type/"+style,overlay:true,preferBase:false);
                        if (!string.IsNullOrEmpty(mob.Profession) && mob.Profession!="none" && mob.Profession.IndexOfAny(new[]{'/', '\\', '.', ':'})<0)
                            DrawJavaMob(mob,frame,layer,prefix+"profession/"+mob.Profession,overlay:true,preferBase:false);
                        break;
                }
            }
            foreach (var mob in frame.Mobs)
            {
                if (mob.Kind != MobKind.Enderman || mob.CarriedBlock == B.Air ||
                    Vector3.DistanceSquared(frame.Eye, mob.Pos) > farSquared) continue;
                Matrix root = MobModels.RootOf(mob, frame.Partial, out _);
                var block = Blocks.Get(mob.CarriedBlock);
                Geo.BlockCube(_dyn, Matrix.CreateScale(0.42f) * Matrix.CreateTranslation(-0.21f, 1.04f, -0.9f) * root,
                    block, Atlas, Atlas.TintFor(block.TintTop, Biome.Plains), frame.LightAt?.Invoke(mob.Pos) ?? 1f);
            }
            if (_dyn.Count > 0) DrawUser(_skinFx, Atlas.Texture);
            foreach(var mob in frame.Mobs)
            {
                if (mob.Weapon.Def!=null) continue;
                string held=mob.Kind switch
                {
                    MobKind.Pillager=>"crossbow", MobKind.Vindicator=>"iron_axe", MobKind.Piglin=>"golden_sword",
                    MobKind.PiglinBrute=>"golden_axe", MobKind.WitherSkeleton=>"stone_sword",
                    MobKind.Allay when mob.HeldCollectionId>0=>Items.Get(mob.HeldCollectionId)?.Name,
                    MobKind.Panda when mob.Gesture==MobGesture.Eat=>"bamboo",
                    MobKind.Witch when mob.SpellTicks>0=>"potion", _=>null
                };
                if(held==null||Vector3.DistanceSquared(frame.Eye,mob.Pos)>7000f) continue;
                var item=Items.Get(Items.IdOf(held));
                if(item==null||!ItemIcons.HasSprite(item)) continue;
                if (mob.Kind==MobKind.Pillager && DrawPillagerCrossbow(mob,frame)) continue;
                var transform=HeldMobItemPose(mob,frame.Partial);
                Geo.Sprite(_dyn,transform,ItemIcons.FlatUv(item),Color.White);
            }
            if(_dyn.Count>0) DrawUser(_skinFx,ItemIcons.Flat);
            DrawMobArmor(frame);
        }
    }
}
