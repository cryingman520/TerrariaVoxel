using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    /// <summary>Optional authored pose tracks in model-local coordinates.</summary>
    internal sealed class EntityPoseClips
    {
        internal sealed class Clip
        {
            public float Ticks;
            public bool Loop;
            public Dictionary<string,float[][]> Tracks = new(StringComparer.Ordinal);
        }

        private readonly Dictionary<string,Dictionary<string,Clip>> _models = new(StringComparer.Ordinal);

        internal int ModelCount => _models.Count;
        internal int ClipCount
        {
            get
            {
                int count=0;
                foreach (var model in _models.Values) count+=model.Count;
                return count;
            }
        }
        internal string ImportStatus { get; private set; } = "pose file absent";

        public EntityPoseClips(LocalCreaturePack pack)
        {
            try
            {
                using var file=pack.Open("entity_animations.json",24*1024*1024);
                if (file==null) return;
                using var json=JsonDocument.Parse(file);
                foreach (var model in json.RootElement.EnumerateObject())
                {
                    var clips=new Dictionary<string,Clip>(StringComparer.Ordinal);
                    foreach (var entry in model.Value.EnumerateObject())
                    {
                        var value=entry.Value;
                        float ticks=value.GetProperty("ticks").GetSingle();
                        if (!float.IsFinite(ticks) || ticks<=0) continue;
                        var clip=new Clip { Ticks=ticks, Loop=value.GetProperty("loop").GetBoolean() };
                        foreach (var track in value.GetProperty("tracks").EnumerateObject())
                        {
                            var frames=track.Value;
                            int count=frames.GetArrayLength();
                            if (count is <1 or >256 || !track.Name.StartsWith("root",StringComparison.Ordinal)) continue;
                            var poses=new float[count][];
                            int i=0;
                            foreach (var array in frames.EnumerateArray())
                            {
                                if (array.GetArrayLength()!=10) break;
                                var pose=new float[10];
                                int axis=0;
                                foreach (var element in array.EnumerateArray()) pose[axis++]=element.GetSingle();
                                if (!Array.TrueForAll(pose,f=>float.IsFinite(f) && MathF.Abs(f)<=32768f)) break;
                                poses[i++]=pose;
                            }
                            if (i==count) clip.Tracks[track.Name]=poses;
                        }
                        if (clip.Tracks.Count>0) clips[entry.Name]=clip;
                    }
                    if (clips.Count>0) _models[model.Name]=clips;
                }
                ImportStatus=$"{ClipCount} clips for {ModelCount} model keys";
            }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or InvalidOperationException or
                KeyNotFoundException or FormatException or UnauthorizedAccessException)
            {
                _models.Clear();
                ImportStatus="pose import failed: "+error.Message;
            }
        }

        public Clip Find(string layer, string name) => name!=null && _models.TryGetValue(layer,out var clips)
            && clips.TryGetValue(name,out var clip) ? clip : null;
    }
}
