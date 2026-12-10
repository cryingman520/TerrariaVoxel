using System;
using Microsoft.Xna.Framework;

namespace TerrariaVoxel_Dev.Engine.World
{
    internal sealed class DragonFlight
    {
        private readonly Vector2[] _samples=new Vector2[64];
        private int _latest=-1;
        private float _phase, _lastPhase;

        internal void Record(float height, float yaw, Vector3 velocity, bool resting)
        {
            var sample=new Vector2(height,MathHelper.WrapAngle(yaw));
            if (_latest<0) Array.Fill(_samples,sample);
            _latest=(_latest+1)%_samples.Length;
            _samples[_latest]=sample;
            float speed=MathF.Sqrt(velocity.X*velocity.X+velocity.Z*velocity.Z);
            float rate=resting ? .10f : .2f*MathF.Pow(2f,Math.Clamp(velocity.Y,-1f,1f))/(1f+speed*10f);
            _lastPhase=_phase;
            _phase+=rate;
            if (_phase>=1f) { _lastPhase-=1f; _phase-=1f; }
        }

        internal Vector2 Sample(int delay,float partial)
        {
            int i=(_latest-Math.Clamp(delay,0,_samples.Length-2)+_samples.Length)%_samples.Length;
            var newer=_samples[i];
            var older=_samples[(i+_samples.Length-1)%_samples.Length];
            return new Vector2(MathHelper.Lerp(older.X,newer.X,partial),
                older.Y+partial*MathHelper.WrapAngle(newer.Y-older.Y));
        }

        internal float Phase(float partial) => MathHelper.Lerp(_lastPhase,_phase,partial)*MathHelper.TwoPi;
    }

    internal enum WardenActivity : byte { Idle, Emerge, Sniff, Roar, SonicBoom, Dig }
}
