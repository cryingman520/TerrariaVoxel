using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    public sealed partial class VoxelRenderer
    {
        private readonly JavaEntityLayers _javaLayers;
        internal string CreatureImportStatus => _javaLayers.ImportStatus+"; "+_javaLayers.Clips.ImportStatus;
        internal Action<string> CreatureDrawLog;
        private readonly System.Collections.Generic.HashSet<(MobKind,string)> _observedCreatureDraws = new();

        private void NoteCreatureDraw(Mob mob,string path)
        {
            if (CreatureDrawLog!=null && _observedCreatureDraws.Add((mob.Kind,path)))
                CreatureDrawLog($"Creature mesh submitted: {mob.Kind} [{path}].");
        }
        public int ImportedCreatureModels
        {
            get
            {
                int count=0;
                foreach (var kind in Enum.GetValues<MobKind>())
                    if (kind>=MobKind.Wolf && _javaLayers.Models.TryGetValue(kind.ToString(),out var model) &&
                        System.IO.File.Exists(Pack.JavaTex(model.Texture)))
                        count++;
                return count;
            }
        }
        private readonly System.Collections.Generic.Dictionary<Point3,float> _lids = new();
        private float _lastLidTime;
        private VoxelWorld _lidWorld;

        private void DrawContainers(VoxelWorld world,FrameParams frame)
        {
            if (_lidWorld != world) { _lids.Clear(); _lidWorld=world; }
            float change=MathHelper.Clamp(frame.Time-_lastLidTime,0f,.25f)*3f;
            _lastLidTime=frame.Time;
            foreach (var section in _visible)
            {
                if (!_gpu.TryGetValue(section.key,out var gpu)) continue;
                foreach (var p in gpu.Containers)
                {
                    var block=Blocks.Get(world.GetBlock(p.X,p.Y,p.Z));
                    if (!block.StorageBox) continue;
                    _lids.TryGetValue(p,out float lid);
                    bool opening=frame.StorageA.Equals(p) || frame.StorageB.Equals(p);
                    lid=MathHelper.Clamp(lid+(opening ? change : -change),0f,1f);
                    if (lid>0f) _lids[p]=lid; else _lids.Remove(p);
                    AppendStorage(world,p,block,frame,lid);
                }
            }
            DrawUser(_skinFx,Atlas.Texture);
        }

        private void AppendStorage(VoxelWorld world, Point3 p, BlockDef block, FrameParams frame, float lid)
        {
            var origin=p.ToVector3();
            byte orientation=world.GetMeta(p.X,p.Y,p.Z);
            float illumination=MathHelper.Clamp(frame.LightAt?.Invoke(origin+Vector3.UnitY)??1f,.12f,1f);
            void Box(Vector3 lo, Vector3 hi, Matrix transform, bool cover)
            {
                var shape=Matrix.CreateScale(hi-lo)*Matrix.CreateTranslation(lo)*transform;
                (Vector4,Color) Face(string texture, float shade) => (Atlas.Uv(texture),Color.White*(illumination*shade));
                Geo.TexturedCube(_dyn,shape,Face(cover ? block.TexTop : block.TexSide,1f),Face(block.TexBottom,.6f),
                    Face(cover ? block.TexFront : block.TexSide,.86f),Face(block.TexSide,.86f),Face(block.TexSide,.74f));
            }

            if (block.ShulkerBox)
            {
                var rotation=orientation switch
                {
                    1 => Matrix.CreateRotationX(MathHelper.Pi), 2 => Matrix.CreateRotationZ(-MathHelper.PiOver2),
                    3 => Matrix.CreateRotationZ(MathHelper.PiOver2), 4 => Matrix.CreateRotationX(MathHelper.PiOver2),
                    5 => Matrix.CreateRotationX(-MathHelper.PiOver2), _ => Matrix.Identity
                };
                var transform=Matrix.CreateTranslation(0,-.5f,0)*rotation*Matrix.CreateTranslation(origin+new Vector3(.5f));
                Box(new(-.5f,0,-.5f),new(.5f,.57f,.5f),transform,false);
                var lift=Matrix.CreateRotationY(lid*MathHelper.PiOver2)*Matrix.CreateTranslation(0,lid*.5f,0);
                Box(new(-.5f,.56f,-.5f),new(.5f,1f,.5f),lift*transform,true);
                return;
            }

            float angle=(2-(orientation&3))*MathHelper.PiOver2;
            Matrix rotationY=Matrix.CreateRotationY(angle);
            Matrix root=rotationY*Matrix.CreateTranslation(origin+new Vector3(.5f,0,.5f));
            float left=-.4375f,right=.4375f;
            if (world.ChestPartner(p) is Point3 partner)
            {
                float adjoiningSide=Vector3.TransformNormal(partner.ToVector3()-origin,Matrix.Transpose(rotationY)).X;
                if (adjoiningSide>0) right=.5f; else left=-.5f;
            }
            Box(new(left,0,-.4375f),new(right,.625f,.4375f),root,false);
            var hinge=new Vector3(0,.625f,.4375f);
            float eased=1f-MathF.Pow(1f-lid,3f);
            Matrix lidPose=Matrix.CreateTranslation(-hinge)*Matrix.CreateRotationX(eased*1.45f)*Matrix.CreateTranslation(hinge)*root;
            Box(new(left,.625f,-.4375f),new(right,.875f,.4375f),lidPose,true);
        }

        private static Matrix ImportedMobRoot(Mob mob, float partial, MobVisualState state)
        {
            Matrix root=MobModels.RootOf(mob,partial,out _);
            var basis=Matrix.CreateScale(-1,-1,1)*Matrix.CreateTranslation(0,1.5f,0);
            if (mob.Kind==MobKind.Panda && state.Action=="roll")
            {
                const float pivot=.57f;
                return basis*Matrix.CreateTranslation(0,-pivot,0)*Matrix.CreateRotationX(state.ActionProgress*MathHelper.TwoPi)
                    *Matrix.CreateTranslation(0,pivot,0)*root;
            }
            if (mob.Kind==MobKind.Fox && state.Action=="pounce")
                return basis*Matrix.CreateRotationX(Math.Clamp(-mob.Vel.Y*.7f,-.50f,.58f))*root;
            if (mob.Kind==MobKind.EndCrystal)
                return Matrix.CreateScale(-2,-2,2)*Matrix.CreateTranslation(0,2f,0)*root;
            if (mob.Kind==MobKind.Phantom)
                return basis*Matrix.CreateTranslation(0,-1.3125f,.1875f)*Matrix.CreateRotationX(state.Pitch)*root;
            if (mob.Kind is MobKind.Slime or MobKind.MagmaCube)
            {
                float stretch=1f+Math.Clamp(mob.Vel.Y*.85f,-.22f,.22f);
                return basis*Matrix.CreateScale(2f/stretch,2f*stretch,2f/stretch)*root;
            }
            if (mob.Kind==MobKind.Pufferfish)
                return basis*Matrix.CreateTranslation(0,MathF.Cos(state.Age*.05f)*.08f,0)*root;
            if (mob.Kind==MobKind.Wither)
            {
                float scale=2f-.5f*Math.Clamp(1f-mob.Age/220f,0f,1f);
                return basis*Matrix.CreateScale(scale)*root;
            }
            if (mob.Kind==MobKind.Bat && state.Resting)
                return basis*Matrix.CreateRotationZ(MathHelper.Pi)*Matrix.CreateTranslation(0,mob.Info.Height,0)*root;
            if (mob.Kind==MobKind.Drowned)
                return basis*DrownedTilt(mob,state)*root;
            if (mob.Info.Aquatic && state.Locomotion=="swim" && mob.Kind is not (MobKind.Turtle or MobKind.Drowned))
            {
                float horizontal=MathF.Sqrt(mob.Vel.X*mob.Vel.X+mob.Vel.Z*mob.Vel.Z);
                float trim=Math.Clamp(MathF.Atan2(mob.Vel.Y,horizontal),-.70f,.70f);
                var center=new Vector3(0,mob.Info.Height*.5f,0);
                return basis*Matrix.CreateTranslation(-center)*Matrix.CreateRotationX(trim)
                    *Matrix.CreateTranslation(center)*root;
            }
            if (state.Locomotion=="flop")
                return basis*Matrix.CreateRotationZ(.95f+MathF.Sin(state.Age*.8f)*.16f)*root;
            return basis*root;
        }

        private static Matrix DrownedTilt(Mob mob, MobVisualState state)
        {
            float center=mob.Info.Height*.5f;
            return Matrix.CreateTranslation(0,-center,0)*Matrix.CreateRotationX((-MathHelper.ToRadians(10f)-state.Pitch)*state.Swim)
                *Matrix.CreateTranslation(0,center,0);
        }

        private static float WardenDepth(MobVisualState state)
        {
            float progress=state.ActionProgress;
            float rise=progress*progress*(3f-2f*progress);
            return state.Action=="emerge" ? (1f-rise)*-2.6f : state.Action=="dig" ? rise*-2.6f : 0f;
        }

        private bool DrawJavaMob(Mob mob, FrameParams frame, string key, string texture=null,
            bool overlay=false, bool emissive=false, bool translucent=false, bool preferBase=true)
        {
            if (!_javaLayers.Models.TryGetValue(key,out var layer)) return false;
            var skin=texture==null ? null : Pack.JavaIfExists(texture);
            if (skin==null && (texture==null || preferBase)) skin=Pack.JavaIfExists(layer.Texture);
            if (skin==null) return false;
            var state=MobVisualState.Sample(mob,frame.Partial);
            var motion=_javaLayers.Clips.Find(key,state.Locomotion);
            if (motion==null && key!=mob.Kind.ToString()) motion=_javaLayers.Clips.Find(mob.Kind.ToString(),state.Locomotion);
            if (motion==null && state.Locomotion=="swim") motion=_javaLayers.Clips.Find(key,"walk");
            bool folded=mob.Kind is MobKind.Villager or MobKind.Witch ||
                mob.Kind is MobKind.Vindicator or MobKind.Evoker or MobKind.Pillager && state.Action is null && !mob.Targeting;
            var actionClip=_javaLayers.Clips.Find(key,state.Action);
            if (actionClip==null && key!=mob.Kind.ToString()) actionClip=_javaLayers.Clips.Find(mob.Kind.ToString(),state.Action);
            var anim=new JavaEntityLayers.Animation(state,motion,actionClip,folded,mob.Kind==MobKind.Shulker);
            Color light=emissive ? Color.White : LightColor(frame,mob);
            if (!emissive && mob.FreezeTicks>0) light=Color.Lerp(light,Color.LightBlue,Math.Clamp(mob.FreezeTicks/240f,0f,1f));
            if (!emissive && (mob.HurtTime>0 || mob.Dead)) light=new Color(light.R,(byte)(light.G*.62f),(byte)(light.B*.62f));
            var root=ImportedMobRoot(mob,frame.Partial,state);
            if (mob.Kind==MobKind.Warden && anim.Action==null)
                root=Matrix.CreateTranslation(0,WardenDepth(state),0)*root;
            if (mob.Kind==MobKind.Pufferfish && key==nameof(MobKind.Pufferfish))
                root=Matrix.CreateScale(1f+state.Open*.40f)*root;
            if (overlay) root=Matrix.CreateScale(1.001f)*root;
            JavaEntityLayers.Append(_dyn,layer.Root,root,light,anim);
            if (_dyn.Count==0) return false;

            if (translucent || emissive)
            {
                var blend=_device.BlendState;
                var depth=_device.DepthStencilState;
                _device.BlendState=emissive ? BlendState.Additive : BlendState.NonPremultiplied;
                _device.DepthStencilState=DepthStencilState.DepthRead;
                _plain.World=_skinFx.World; _plain.View=_skinFx.View; _plain.Projection=_skinFx.Projection;
                _plain.DiffuseColor=Vector3.One;
                DrawUser(_plain,skin);
                _device.BlendState=blend;
                _device.DepthStencilState=depth;
            }
            else DrawUser(_skinFx,skin);
            return true;
        }
    }
}
