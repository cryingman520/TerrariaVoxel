using System;
using System.Collections.Generic;
using System.Text.Json;
using System.IO;
using NVorbis;
using Microsoft.Xna.Framework.Audio;
using Terraria.Audio;
using ReLogic.Utilities;
using Terraria.ModLoader;

namespace TerrariaVoxel_Dev.Integration
{
    /// <summary>Java 26.2 OGG event bank. Event variants are selected from the original sounds.json mapping.</summary>
    internal static class JavaSoundBank
    {
        private static readonly Random Rng = new Random();
        private static Mod _mod;
        private static readonly Dictionary<string, SoundEffect> LocalEffects = new();
        private static readonly Dictionary<string, string[]> Events = new Dictionary<string, string[]>(StringComparer.Ordinal);

        public static void Load(Mod mod)
        {
            Events.Clear();
            _mod = mod;
            try
            {
                byte[] bytes = mod.GetFileBytes("Assets/JavaSounds/events.json");
                if (bytes == null) return;
                using (JsonDocument doc = JsonDocument.Parse(bytes))
                {
                    foreach (JsonProperty p in doc.RootElement.EnumerateObject())
                    {
                        if (p.Value.ValueKind != JsonValueKind.Array) continue;
                        var paths = new List<string>();
                        foreach (JsonElement e in p.Value.EnumerateArray())
                            if (e.ValueKind == JsonValueKind.String) paths.Add(e.GetString());
                        if (paths.Count > 0) Events[p.Name] = paths.ToArray();
                    }
                }
                mod.Logger.Info($"Java 26.2 sound events loaded: {Events.Count}.");
            }
            catch (Exception e) { mod.Logger.Warn("Java sound bank unavailable: " + e.Message); }
        }

        private const string BundledPrefix = "TerrariaVoxel_Dev/Assets/JavaSounds/";
        private static readonly Dictionary<string, SoundEffect> Imported = new(StringComparer.Ordinal);
        private static readonly Dictionary<string, string[]> Available = new(StringComparer.Ordinal);
        private static readonly List<SlotId> UnderwaterDetails = new();
        private static readonly List<SoundEffectInstance> ImportedDetails = new();
        private static SlotId _underwaterLoop = SlotId.Invalid;
        private static SoundEffectInstance _importedLoop;
        private static float _immersionGain;

        private static string LocalPath(string name) => Path.Combine(VoxelModSystem.PackRoot,"audio",name+".ogg");

        private static string[] AvailablePaths(string eventName)
        {
            if (Available.TryGetValue(eventName, out var paths)) return paths;
            if (!Events.TryGetValue(eventName, out var variants)) return Array.Empty<string>();
            var found = new List<string>();
            foreach (var variant in variants)
                if (File.Exists(LocalPath(variant)) || ModContent.HasAsset(BundledPrefix+variant)) found.Add(variant);
            return Available[eventName] = found.ToArray();
        }

        private static SoundEffect Import(string name)
        {
            if (Imported.TryGetValue(name, out var effect)) return effect;
            string path = LocalPath(name);
            if (!File.Exists(path)) return null;
            try
            {
                using var reader = new VorbisReader(path);
                using var pcm = new MemoryStream();
                using var output = new BinaryWriter(pcm);
                if (reader.Channels is < 1 or > 2) throw new InvalidDataException("Only mono and stereo are supported.");
                var buffer = new float[4096];
                int count;
                while ((count = reader.ReadSamples(buffer, 0, buffer.Length)) > 0)
                    for (int i = 0; i < count; i++) output.Write((short)Math.Clamp(buffer[i]*32767f,short.MinValue,short.MaxValue));
                effect = new SoundEffect(pcm.ToArray(),reader.SampleRate,(AudioChannels)reader.Channels);
            }
            catch (Exception error) { _mod?.Logger.Warn($"Could not read local audio {name}: {error.Message}"); }
            Imported[name] = effect;
            return effect;
        }

        public static void UnderwaterAmbience(bool active, float seconds)
        {
            _immersionGain = Math.Clamp(_immersionGain + seconds * (active ? .5f : -1f), 0f, 1f);
            for (int i=UnderwaterDetails.Count-1;i>=0;i--)
            {
                bool playing = SoundEngine.TryGetActiveSound(UnderwaterDetails[i],out var detail);
                if (playing && !active) detail.Stop();
                if (!playing || !active) UnderwaterDetails.RemoveAt(i);
            }
            for (int i=ImportedDetails.Count-1;i>=0;i--)
            {
                var detail=ImportedDetails[i];
                if (active && detail.State!=SoundState.Stopped) continue;
                detail.Dispose();
                ImportedDetails.RemoveAt(i);
            }

            if (_immersionGain<=0f)
            {
                _importedLoop?.Dispose();
                _importedLoop=null;
                if (SoundEngine.TryGetActiveSound(_underwaterLoop,out var fading)) fading.Stop();
                _underwaterLoop=SlotId.Invalid;
                return;
            }
            if (_importedLoop!=null)
            {
                _importedLoop.Volume=.65f*_immersionGain*Terraria.Main.soundVolume;
                return;
            }
            if (SoundEngine.TryGetActiveSound(_underwaterLoop,out var sound))
            {
                sound.Volume=_immersionGain;
                return;
            }
            var paths=AvailablePaths("ambient.underwater.loop");
            if (!active || paths.Length==0) return;
            if (Import(paths[0]) is SoundEffect clip)
            {
                _importedLoop=clip.CreateInstance();
                _importedLoop.IsLooped=true;
                _importedLoop.Volume=.65f*_immersionGain*Terraria.Main.soundVolume;
                _importedLoop.Play();
            }
            else if (ModContent.HasAsset(BundledPrefix+paths[0]))
            {
                _underwaterLoop=SoundEngine.PlaySound(new SoundStyle(BundledPrefix+paths[0])
                    { IsLooped = true, Volume = .65f, MaxInstances = 1 });
            }
        }

        public static void UnderwaterDetail(string name)
        {
            var paths=AvailablePaths(name);
            if (paths.Length==0 || UnderwaterDetails.Count+ImportedDetails.Count>=4) return;
            string path=paths[Rng.Next(paths.Length)];
            string leaf=path[(path.LastIndexOf('/')+1)..];
            float gain=leaf switch { "bass_whale1"=>.45f, "bass_whale2" or "driplets1" or "driplets2"=>.5f,
                "crackles1" or "dark2"=>.7f, _=>1f };
            if (Import(path) is SoundEffect clip)
            {
                var detail=clip.CreateInstance();
                detail.Volume=gain*Terraria.Main.soundVolume;
                detail.Play();
                ImportedDetails.Add(detail);
            }
            else if (ModContent.HasAsset(BundledPrefix+path))
            {
                var slot=SoundEngine.PlaySound(new SoundStyle(BundledPrefix+path){Volume=gain});
                if (slot.IsValid) UnderwaterDetails.Add(slot);
            }
        }

        public static void Unload()
        {
            if (!Terraria.Main.dedServ) UnderwaterAmbience(false,1f);
            Events.Clear();
            Available.Clear();
            foreach (var sound in Imported.Values) sound?.Dispose();
            Imported.Clear();
            foreach (var sound in LocalEffects.Values) sound.Dispose();
            LocalEffects.Clear();
            _mod = null;
        }

        public static void PlayFoot(string group, bool landing, bool quiet)
        {
            if (group == "cloth") group = "wool";
            string ev = "block." + group + ".step";
            if (!Events.ContainsKey(ev)) ev = "block.stone.step";
            // In Java 26.2's sound table these surface groups share the same recordings for step and fall.
            float volume = landing ? quiet ? 0.25f : 0.5f : quiet ? 0.05f : 0.15f;
            Play(ev, volume, landing ? -0.25f : quiet ? -0.2f : 0f);
        }

        private static void PlayLocalEffect(string name, float volume, float pitch)
        {
            (float length, float start, float end, float noise, float gain) = name switch
            {
                "entity.ender_pearl.throw" => (0.25f, 440f, 205f, 0.42f, 0.25f),
                "entity.endermite.hurt" or "entity.endermite.death" => (0.27f, 440f, 230f, 0.26f, 0.18f),
                "entity.experience_orb.pickup" => (0.17f, 710f, 1160f, 0.015f, 0.27f),
                "entity.enderman.teleport" => (0.43f, 320f, 65f, 0.27f, 0.36f),
                "entity.enderman.ambient" => (0.48f, 110f, 85f, 0.18f, 0.19f),
                "entity.enderman.stare" or "entity.enderman.scream" => (0.68f, 95f, 255f, 0.32f, 0.37f),
                "entity.enderman.hurt" => (0.34f, 190f, 85f, 0.37f, 0.28f),
                "entity.enderman.death" => (0.69f, 154f, 41f, 0.37f, 0.30f),
                "entity.lightning_bolt.thunder" => (1.35f, 74f, 36f, 1f, 0.48f),
                "event.raid.horn" => (1.26f, 162f, 98f, 0.17f, 0.49f),
                "entity.ender_dragon.shoot" or "entity.enderdragon.hurt" => (0.68f, 72f, 45f, 0.32f, 0.47f),
                "entity.warden.emerge" or "entity.warden.sonic_boom" => (0.69f, 122f, 38f, 0.62f, 0.53f),
                "block.sculk_shrieker.shriek" => (0.57f, 85f, 248f, 0.39f, 0.39f),
                "entity.shulker.shoot" or "entity.evoker.cast_spell" => (0.34f, 476f, 174f, 0.22f, 0.27f),
                "item.crossbow.loading_end" or "item.crossbow.shoot" => (0.19f, 320f, 114f, 0.69f, 0.29f),
                "block.enchantment_table.use" or "item.totem.use" => (0.53f, 310f, 778f, 0.20f, 0.33f),
                "block.anvil.use" => (0.24f, 610f, 141f, 0.56f, 0.37f),
                "weather.rain" => (1.05f, 0f, 0f, 1f, 0.20f),
                _ => default
            };
            if (length == 0f) return;
            try
            {
                if (!LocalEffects.TryGetValue(name, out var effect))
                {
                    const int rate = 22050;
                    int count = (int)(length * rate);
                    var pcm = new byte[count * 2];
                    double phase = 0, rough = 0;
                    var random = new Random(427 + count);
                    for (int i = 0; i < count; i++)
                    {
                        float t = i / (float)count;
                        double white = random.NextDouble() * 2d - 1d;
                        rough += (white - rough) * (name == "weather.rain" ? 0.43 : 0.13);
                        phase += (start + (end - start) * t) * (1f + 0.08f * MathF.Sin(t * 29f)) * (2d * Math.PI / rate);
                        float envelope = MathF.Min(1f, t * 28f) * MathF.Pow(1f - t, name == "weather.rain" ? 0.4f : 1.45f);
                        double carrier = Math.Sin(phase) * 0.58 + Math.Sin(phase * 1.53 - t * 23d) * 0.26;
                        short sample = (short)(32767d * gain * envelope * (carrier * (1f - noise) + rough * noise));
                        pcm[i * 2] = (byte)sample;
                        pcm[i * 2 + 1] = (byte)(sample >> 8);
                    }
                    LocalEffects[name] = effect = new SoundEffect(pcm, rate, AudioChannels.Mono);
                }
                effect.Play(Math.Clamp(volume*Terraria.Main.soundVolume, 0f, 1f), Math.Clamp(pitch, -1f, 1f), 0f);
            }
            catch (Exception error) { _mod?.Logger.Warn($"Voxel effect {name}: {error.Message}"); }
        }

        public static void Play(string eventName, float volume = 1f, float pitch = 0f)
        {
            if (volume <= 0f) return;
            try
            {
                var paths = AvailablePaths(eventName);
                if (paths.Length == 0 && eventName == "entity.player.splash.high_speed")
                    paths = AvailablePaths("entity.player.splash");
                if (paths.Length == 0)
                {
                    PlayLocalEffect(eventName, volume, pitch);
                    return;
                }
                string path = paths[Rng.Next(paths.Length)];
                if (Import(path) is SoundEffect clip)
                    clip.Play(Math.Clamp(volume*Terraria.Main.soundVolume,0f,1f),Math.Clamp(pitch,-1f,1f),0f);
                else if (ModContent.HasAsset(BundledPrefix+path))
                    SoundEngine.PlaySound(new SoundStyle(BundledPrefix+path) { Volume=volume, Pitch=pitch, MaxInstances=4 });
            }
            catch (Exception e) { _mod?.Logger.Warn($"Voxel sound {eventName}: {e.Message}"); }
        }
    }
}
