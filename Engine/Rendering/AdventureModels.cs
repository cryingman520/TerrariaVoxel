using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TerrariaVoxel_Dev.Engine.World;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    // Import hierarchical meshes and UV coordinates from a local model pack.
    internal sealed class JavaEntityLayers
    {
        internal sealed class Part
        {
            public string Name;
            public float[][] Poses;
            public VertexPositionColorTexture[] Triangles;
            public Part[] Children;
        }

        internal readonly record struct Layer(string Texture, Part Root);
        internal readonly Dictionary<string,Layer> Models = new(StringComparer.Ordinal);
        internal readonly EntityPoseClips Clips;

        internal string ImportStatus { get; private set; } = "mesh file absent";

        internal JavaEntityLayers(string root)
        {
            using var pack=new LocalCreaturePack(root);
            Clips=new EntityPoseClips(pack);
            if (pack.ArchiveError!=null) ImportStatus="archive rejected: "+pack.ArchiveError;
            const string nameOfFile="entity_layers_26_2.bin.gz";
            try
            {
                using var file=pack.Open(nameOfFile,8*1024*1024);
                if (file==null) return;
                using var gzip = new GZipStream(file,CompressionMode.Decompress);
                using var input = new BinaryReader(gzip);
                if (Encoding.ASCII.GetString(input.ReadBytes(4)) != "TVM1") throw new InvalidDataException("Invalid TVM1 model header.");
                int count = input.ReadUInt16();
                if (count>1024) throw new InvalidDataException("Too many model layers.");
                int remainingParts=32768, remainingQuads=100000;
                for (int i=0;i<count;i++)
                {
                    string name=Text(input), texture="entity/"+Text(input);
                    if (texture.StartsWith("entity//",StringComparison.Ordinal) || texture.Contains("..",StringComparison.Ordinal) || texture.Contains('\\') || texture.Contains(':'))
                        throw new InvalidDataException("Invalid local entity texture path.");
                    Models.Add(name,new Layer(texture,ReadPart(input,ref remainingParts,ref remainingQuads)));
                }
                if (input.BaseStream.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing model data.");
                ImportStatus=$"{count} mesh layers read";
            }
            catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or UnauthorizedAccessException)
            {
                Models.Clear();
                ImportStatus="mesh import failed: "+e.Message;
            }
        }

        private static string Text(BinaryReader reader)
        {
            int length=reader.ReadUInt16();
            if (length>512) throw new InvalidDataException("Entity model name is too long.");
            byte[] bytes=reader.ReadBytes(length);
            if (bytes.Length!=length) throw new EndOfStreamException();
            return Encoding.UTF8.GetString(bytes);
        }

        private static float Number(BinaryReader reader)
        {
            float value=reader.ReadSingle();
            return float.IsFinite(value) && MathF.Abs(value)<=32768f ? value : throw new InvalidDataException("Invalid model coordinate.");
        }
        private static Part ReadPart(BinaryReader r,ref int remainingParts,ref int remainingQuads,int depth=0)
        {
            if (depth>96 || --remainingParts<0) throw new InvalidDataException("Entity model hierarchy is too deep.");
            var part = new Part { Name=Text(r), Poses=new float[ReadPoseCount(r)][] };
            for (int i=0;i<part.Poses.Length;i++)
            {
                var pose = part.Poses[i] = new float[10];
                for (int j=0;j<pose.Length;j++) pose[j]=Number(r);
            }
            int points=r.ReadUInt16();
            int quads=points/4;
            if ((points&3)!=0 || (remainingQuads-=quads)<0) throw new InvalidDataException("Invalid entity mesh size.");
            part.Triangles = new VertexPositionColorTexture[quads*6];
            Span<VertexPositionColorTexture> v = stackalloc VertexPositionColorTexture[4];
            for (int i=0;i<quads;i++)
            {
                for(int k=0;k<4;k++)
                    v[k]=new VertexPositionColorTexture(new Vector3(Number(r),Number(r),Number(r))/16f,
                        Color.White,new Vector2(Number(r),Number(r)));
                int n=i*6;
                part.Triangles[n]=v[0]; part.Triangles[n+1]=v[1]; part.Triangles[n+2]=v[2];
                part.Triangles[n+3]=v[0]; part.Triangles[n+4]=v[2]; part.Triangles[n+5]=v[3];
            }
            int children=r.ReadUInt16();
            if (children>remainingParts) throw new InvalidDataException("Invalid entity hierarchy.");
            part.Children = new Part[children];
            for(int i=0;i<part.Children.Length;i++) part.Children[i]=ReadPart(r,ref remainingParts,ref remainingQuads,depth+1);
            return part;
        }

        private static int ReadPoseCount(BinaryReader reader)
        {
            int count=reader.ReadByte();
            return count is 1 or 24 ? count : throw new InvalidDataException("Unsupported entity pose count.");
        }

        internal readonly record struct Animation(MobVisualState State, EntityPoseClips.Clip Motion,
            EntityPoseClips.Clip Action, bool FoldArms, bool Shulker);

        internal static void Append(List<VertexPositionColorTexture> mesh, Part part, Matrix parent, Color light,
            in Animation motion, string path="root")
        {
            var state=motion.State;
            float idleFrame=state.Age*12/(3*MathHelper.TwoPi);
            float walkFrame=state.WalkCycle*12/MathHelper.TwoPi;
            Span<float> pose=stackalloc float[10];
            Span<float> other=stackalloc float[10];
            if (part.Poses.Length==1) part.Poses[0].AsSpan().CopyTo(pose);
            else
            {
                Sample(part.Poses,idleFrame,pose,0,12,true);
                Sample(part.Poses,walkFrame,other,12,12,true);
                Blend(pose,other,state.Stride);
            }
            bool hasMotionTrack=false, hasActionTrack=false;
            if (motion.Motion!=null && motion.Motion.Tracks.TryGetValue(path,out var frames))
            {
                float time=state.Locomotion=="walk" ? state.WalkCycle/MathHelper.TwoPi*motion.Motion.Ticks : state.Age;
                SampleClip(motion.Motion,frames,time/motion.Motion.Ticks,pose);
                hasMotionTrack=true;
            }
            if (motion.Action!=null && motion.Action.Tracks.TryGetValue(path,out var actionFrames))
            {
                SampleClip(motion.Action,actionFrames,state.ActionProgress,pose);
                hasActionTrack=true;
            }
            if (!hasMotionTrack && !hasActionTrack)
                AdjustProceduralPose(part.Name,state,pose);

            bool arm=part.Name is "right_arm" or "left_arm";
            if (pose[9]<.5f || !IsPartVisible(part.Name,state) || motion.FoldArms && arm ||
                !motion.FoldArms && part.Name=="arms") return;
            if (part.Name is "head" or "center_head") { pose[3]-=state.Pitch; pose[4]-=state.Look; }
            if (!hasMotionTrack && state.Locomotion=="sit")
            {
                if (part.Name.Contains("hind_leg",StringComparison.Ordinal)) pose[3]-=1.2f;
                if (part.Name is "body" or "upper_body") pose[3]-=.36f;
            }
            if (!hasActionTrack && !hasMotionTrack && motion.Shulker && part.Name=="lid") pose[1]-=8f*state.Open;
            if (!hasActionTrack && arm)
            {
                float side=part.Name=="right_arm" ? 1f : -1f;
                if (state.Action=="cast") { pose[3]-=1.3f; pose[5]+=side*.44f; }
                if (state.Action=="aim") { pose[3]-=1.25f; pose[4]+=side*.26f-state.Look; }
                if (state.Action=="attack" && state.Kind!=MobKind.IronGolem)
                    pose[3]-=1.15f*MathF.Sin(MathHelper.Pi*state.ActionProgress);
            }

            Matrix local=Matrix.CreateScale(pose[6],pose[7],pose[8])*Matrix.CreateRotationX(pose[3])
                *Matrix.CreateRotationY(pose[4])*Matrix.CreateRotationZ(pose[5])
                *Matrix.CreateTranslation(pose[0]/16f,pose[1]/16f,pose[2]/16f)*parent;
            foreach (var vertex in part.Triangles)
                mesh.Add(new VertexPositionColorTexture(Vector3.Transform(vertex.Position,local),light,vertex.TextureCoordinate));
            foreach (var child in part.Children)
                Append(mesh,child,local,light,motion,motion.Motion==null && motion.Action==null ? "" : path+"/"+child.Name);
        }

        internal static bool IsPartVisible(string part,MobVisualState state) => state.Kind switch
        {
            MobKind.Bogged when state.Sheared => part!="mushrooms",
            MobKind.Bee when state.Sheared => part!="stinger",
            MobKind.Llama or MobKind.Donkey when !state.CarryingChest => part is not ("left_chest" or "right_chest"),
            MobKind.EndCrystal when part=="base" => state.ShowingBase,
            MobKind.Turtle when part=="egg_belly" => state.EggBelly,
            MobKind.Frog when part=="tongue" => state.Action=="tongue",
            MobKind.Frog when part=="croaking_body" => state.Action=="croak",
            MobKind.Armadillo when part=="cube" => state.ArmadilloClosed,
            MobKind.Armadillo when part is "body" or "left_front_leg" or "right_front_leg" or "left_hind_leg" or "right_hind_leg"
                => !state.ArmadilloClosed,
            _=>true
        };

        private static void AdjustProceduralPose(string part,MobVisualState state,Span<float> pose)
        {
            ApplyMobSpecificMotion(part,state,pose);
            if (state.TailAngle!=0 && part=="tail")
            {
                pose[3]=state.TailAngle;
                pose[4]=state.TailWags ? MathF.Cos(state.WalkCycle)*state.Stride*1.4f : 0f;
            }
            if (state.Flight!=null)
            {
                float flap=state.Flight.Phase(state.Partial);
                if (part is "right_wing" or "left_wing")
                    pose[5]=(part=="right_wing" ? 1f : -1f)*(.16f+MathF.Sin(flap)*.40f);
                if (part=="jaw") pose[3]=.13f+.12f*MathF.Sin(flap);
                if (part.StartsWith("tail",StringComparison.Ordinal) && int.TryParse(part.AsSpan(4),out int tail))
                    CurveDragonJoint(state,pose,6+tail*2,-1f);
                else if (part.StartsWith("neck",StringComparison.Ordinal) && int.TryParse(part.AsSpan(4),out int neck))
                    CurveDragonJoint(state,pose,5-neck,1f);
                else if (part=="head") CurveDragonJoint(state,pose,0,1f);
            }
            if (state.Swim>0 && part is "right_arm" or "left_arm" or "right_leg" or "left_leg")
            {
                float side=part.StartsWith("right",StringComparison.Ordinal) ? 1f : -1f;
                float stroke=MathF.Sin(state.Age*.26f+side*.64f);
                float goal=part.EndsWith("arm",StringComparison.Ordinal) ? -2.25f+.38f*stroke : .48f*stroke;
                pose[3]=MathHelper.Lerp(pose[3],goal,state.Swim);
            }
            if (state.Action is "roar" or "sniff" or "sonic_boom")
            {
                float lift=MathF.Sin(state.ActionProgress*MathHelper.Pi);
                if (part=="head") pose[3]+=lift*(state.Action=="sniff" ? .46f : -.48f);
                if (part is "right_arm" or "left_arm" && state.Action!="sniff") pose[3]-=lift*.70f;
            }
        }

        private static void ApplyMobSpecificMotion(string part,MobVisualState state,Span<float> pose)
        {
            float age=state.Age;
            float impulse=MathF.Sin(MathHelper.Pi*state.ActionProgress);
            bool right=part.StartsWith("right",StringComparison.Ordinal);
            bool wing=part is "left_wing" or "right_wing";
            float side=right ? 1f : -1f;
            switch (state.Kind)
            {
                case MobKind.Fox:
                    if (state.Resting)
                    {
                        if (part=="body") { pose[1]+=3f; pose[3]=0f; pose[5]=1.54f; }
                        if (part=="head") { pose[1]+=2.1f; pose[4]=-.39f; pose[5]=.28f; }
                        if (part=="tail") pose[4]=-.99f;
                        if (part.EndsWith("_leg",StringComparison.Ordinal)) pose[3]=1.17f;
                    }
                    else if (state.Action=="pounce" && part.EndsWith("_leg",StringComparison.Ordinal))
                        pose[3]+=(part.Contains("_front_",StringComparison.Ordinal) ? -.62f : .60f)*impulse;
                    break;
                case MobKind.Camel:
                    float folded=MobVisualState.SitAmount(state);
                    if (part=="body") pose[1]+=9f*folded;
                    if (part=="head") pose[3]+=.16f*folded;
                    if (part.EndsWith("_leg",StringComparison.Ordinal))
                    {
                        pose[1]+=5f*folded;
                        pose[3]+=(part.Contains("_front_",StringComparison.Ordinal) ? -1.12f : .95f)*folded;
                    }
                    break;
                case MobKind.Panda:
                    if (state.Action=="eat")
                    {
                        if (part=="body") { pose[3]+=.48f; pose[1]+=2f; }
                        if (part=="head") pose[3]+=.12f*MathF.Sin(age*.49f);
                        if (part.Contains("_front_",StringComparison.Ordinal)) pose[3]-=1.06f;
                    }
                    break;
                case MobKind.Bat:
                case MobKind.Parrot:
                    if (wing && state.Locomotion=="fly")
                        pose[5]=side*MathF.Sin(age*(state.Kind==MobKind.Bat ? .54f : .77f))*.73f;
                    if (wing && state.Resting) pose[5]=side*.12f;
                    break;
                case MobKind.Bee:
                    if (wing) pose[4]=state.WalkingOnLand ? side*.20f : side*MathF.Sin(age*2.05f)*.62f;
                    if (part=="bone" && state.Locomotion=="fly") pose[3]+=(state.Targeting ? .28f : -.08f);
                    if (part.EndsWith("legs",StringComparison.Ordinal)) pose[3]=state.WalkingOnLand ? .06f : .68f;
                    break;
                case MobKind.IronGolem:
                    if (state.Action=="attack" && part is "right_arm" or "left_arm") pose[3]=-1.88f*impulse;
                    break;
                case MobKind.Hoglin:
                case MobKind.Zoglin:
                case MobKind.Ravager:
                    if (state.Action=="attack" && part is "head" or "neck")
                    {
                        pose[3]-=.43f*impulse;
                        if (part=="neck" || state.Kind!=MobKind.Ravager) pose[2]-=4f*impulse;
                    }
                    if (state.Action=="attack" && part=="mouth") pose[3]+=.78f*impulse;
                    break;
                case MobKind.Frog:
                    if (part=="tongue" && state.Action=="tongue") pose[8]*=Math.Max(.10f,impulse);
                    if (part=="croaking_body" && state.Action=="croak") pose[7]*=1f+.20f*impulse;
                    if (part is "right_leg" or "left_leg" && state.Action=="long_jump") pose[3]-=1.22f*impulse;
                    else if (part is "right_leg" or "left_leg" && state.Locomotion=="swim")
                        pose[3]+=.6f*MathF.Sin(age*.44f+side*.8f);
                    break;
                case MobKind.Breeze:
                    if (state.Action is "inhale" or "shoot")
                    {
                        if (part=="head") pose[3]+=(state.Action=="inhale" ? -.30f : .40f)*impulse;
                        if (part=="wind_body")
                        {
                            float scale=1f+impulse*(state.Action=="inhale" ? -.18f : .30f);
                            pose[6]*=scale; pose[8]*=scale;
                        }
                    }
                    break;
                case MobKind.CopperGolem:
                    if (state.Action=="sort" && part is "left_arm" or "right_arm") pose[3]-=1.2f*impulse;
                    break;
                case MobKind.Vex:
                case MobKind.Allay:
                    if (wing)
                    {
                        pose[4]=side*(.45f+.44f*MathF.Sin(age*.77f));
                        pose[5]=side*.35f;
                    }
                    if (part is "left_arm" or "right_arm" &&
                        (state.Kind==MobKind.Allay ? state.Holding : state.Targeting))
                        pose[3]=-1.03f;
                    break;
                case MobKind.Squid:
                case MobKind.GlowSquid:
                    if (part.StartsWith("tentacle",StringComparison.Ordinal))
                        pose[3]=(state.Locomotion=="swim" ? .43f+.39f*MathF.Sin(age*.32f) : .08f+.09f*MathF.Sin(age*.18f));
                    break;
                case MobKind.Cod:
                case MobKind.Salmon:
                case MobKind.TropicalFish:
                case MobKind.Tadpole:
                    if (part is "tail" or "tail_fin" or "body_back")
                        pose[4]=MathF.Sin(age*(state.Locomotion=="swim" ? .57f : .75f))*
                            (state.Locomotion=="swim" ? .31f : .52f);
                    break;
                case MobKind.Dolphin:
                    if (part is "body" or "tail" or "tail_fin" && state.Locomotion=="swim")
                        pose[3]+=.21f*MathF.Cos(age*.46f+(part=="body" ? 0f : .55f));
                    break;
                case MobKind.Axolotl:
                case MobKind.Turtle:
                    if (state.Locomotion=="swim" && part.Contains("leg",StringComparison.Ordinal))
                        pose[4]=side*.52f+MathF.Sin(age*.42f)*side*.40f;
                    if (state.Kind==MobKind.Axolotl && part is "left_gills" or "right_gills" or "tail")
                        pose[4]+=.15f*MathF.Sin(age*.44f);
                    break;
                case MobKind.Guardian:
                case MobKind.ElderGuardian:
                    if (part.Length==5 && part.StartsWith("tail",StringComparison.Ordinal))
                        pose[4]=MathF.Sin(age*.31f)*(.12f+(part[4]-'0')*.24f);
                    if (part=="eye") pose[0]+=Math.Clamp(state.Look*2f,-2f,2f);
                    if (part.StartsWith("spike",StringComparison.Ordinal) && !state.Targeting)
                    { pose[0]*=.82f; pose[1]*=.82f; pose[2]*=.82f; }
                    break;
                case MobKind.MagmaCube:
                    if (part.Length==5 && part.StartsWith("cube",StringComparison.Ordinal))
                        pose[1]-=Math.Max(0f,state.Squish)*((part[4]-'0')-5)*2.5f;
                    break;
                case MobKind.EndCrystal:
                    if (part=="outer_glass")
                    {
                        pose[4]=age*.07f;
                        pose[1]+=MathF.Sin(age*.2f)*2.1f;
                    }
                    if (part is "inner_glass" or "cube") pose[4]+=age*.07f;
                    break;
                case MobKind.Enderman:
                    if (part is "left_arm" or "right_arm" && state.Holding) pose[3]=-.58f;
                    if (part=="head" && state.Targeting) pose[1]-=2.0f;
                    break;
            }
        }

        private static void CurveDragonJoint(MobVisualState state,Span<float> pose,int delay,float direction)
        {
            var anchor=state.Flight.Sample(5,state.Partial);
            var at=state.Flight.Sample(delay,state.Partial);
            float change=MathHelper.WrapAngle(at.Y-anchor.Y);
            pose[0]+=Math.Clamp(change*pose[2]*.72f,-42f,42f);
            pose[1]-=Math.Clamp((at.X-anchor.X)*12f,-56f,56f);
            pose[3]+=Math.Clamp((anchor.X-at.X)*.22f,-.7f,.7f)*direction;
            pose[4]+=change*.8f;
        }

        private static void SampleClip(EntityPoseClips.Clip clip,float[][] frames,float progress,Span<float> result)
            => Sample(frames,progress*(frames.Length-(clip.Loop ? 0 : 1)),result,0,frames.Length,clip.Loop);

        private static void Sample(float[][] frames,float phase,Span<float> result,int offset,int count,bool loop)
        {
            phase=loop ? phase%count : Math.Clamp(phase,0f,count-1);
            if (phase<0f) phase+=count;
            int frame=(int)phase;
            var first=frames[offset+frame];
            var second=frames[offset+(loop ? (frame+1)%count : Math.Min(frame+1,count-1))];
            first.AsSpan().CopyTo(result);
            Blend(result,second,phase-frame);
        }

        private static void Blend(Span<float> first,ReadOnlySpan<float> next,float weight)
        {
            for (int i=0;i<9;i++)
                first[i]+=weight*(i>=3 && i<=5 ? MathHelper.WrapAngle(next[i]-first[i]) : next[i]-first[i]);
            if (weight>=.5f) first[9]=next[9];
        }
    }
}
