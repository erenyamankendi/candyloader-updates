#if CANDY_AUDIO
using CandyLoader.Logic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
#endif

namespace CandyLoader;

/// <summary>Board-owned effects and loop. Call on Unity's main thread.</summary>
internal static class StudioSound
{
    internal static bool MusicAvailable
    {
        get
        {
#if CANDY_AUDIO
            return !_disabled && !_trackFailed;
#else
            return false;
#endif
        }
    }

    internal static void MusicFrame(bool enabled, double secondsLeft, double hitTime, double now)
    {
#if CANDY_AUDIO
        if (!MusicAvailable) return;
        try { Mixer.MusicFrame(enabled, secondsLeft, hitTime, now); }
        catch (Exception e)
        {
            // A missing track, stripped API or failed upload must never cost the player their effects.
            _trackFailed = true;
            try { Mixer.ReleaseMusic(); } catch (Exception) { }
            try { MelonLogger.Warning("Plinko music disabled. " + e.GetType().Name); } catch (Exception) { }
        }
#endif
    }

    // Called only after a complete Studio frame. Preparing clips must never play them.
    internal static void Prepare()
    {
#if CANDY_AUDIO
        if (_disabled) return;
        try { Mixer.Prepare(); }
        catch (Exception e) { Disable(e); }
#endif
    }

    internal static void Play(string cue, float pan = 0f)
    {
#if CANDY_AUDIO
        if (_disabled || _gain <= 0 || string.IsNullOrEmpty(cue)) return;
        try { Mixer.Play(cue, float.IsFinite(pan) ? Math.Clamp(pan, -1f, 1f) : 0f); }
        catch (Exception e) { Disable(e); }
#endif
    }

    internal static void SetVolume(float gain)
    {
#if CANDY_AUDIO
        if (_disabled) return;
        float next = float.IsFinite(gain) ? Math.Clamp(gain, 0f, 1f) : 0f;
        if (_gain == next) return;
        _gain = next;
        try { Mixer.ApplyVolume(); }
        catch (Exception e) { Disable(e); }
#endif
    }

    internal static void Stop()
    {
#if CANDY_AUDIO
        try { Mixer.Release(); }
        catch (Exception e) { Disable(e); }
#endif
    }

#if CANDY_AUDIO
    private static bool _disabled;
    private static bool _trackFailed = typeof(StudioSound).Assembly.GetManifestResourceInfo(StudioTrack.Resource) == null;
    private static float _gain = 0.7f;

    private static void Disable(Exception e)
    {
        if (_disabled) return;
        _disabled = true;
        try { Mixer.Release(); } catch (Exception) { }
        try { MelonLogger.Warning("Plinko sound disabled. " + e.GetType().Name); } catch (Exception) { }
    }

    // Keep Unity audio types out of the public call path. No mixer, listener or player state is changed.
    private static class Mixer
    {
        private static readonly string[] Names =
            { "open", "click", "launch", "peg1", "peg2", "peg3", "peg4", "land", "lift" };
        private static readonly AudioSource?[] Voices = new AudioSource?[5];
        private static readonly Dictionary<string, AudioClip> Clips = new(Names.Length, StringComparer.Ordinal);
        private static GameObject? _root;
        private static int _next;
        private static AudioClip? _track;
        private static AudioSource? _music;
        private static bool _playing;
        private static double _lastHit = double.NegativeInfinity;
        private static float _musicLevel = -1;

        // Some IL2CPP builds omit the optional stereo pan property. Center playback still works.
        private static readonly Action<AudioSource, float>? Pan = typeof(AudioSource)
            .GetProperty("panStereo")?.GetSetMethod()?.CreateDelegate<Action<AudioSource, float>>();

        // Resolve the IL2CPP wrappers once, outside the collision/landing path.
        private static readonly System.Reflection.MethodInfo? CreateClip = typeof(AudioClip).GetMethod("Create",
            new[] { typeof(string), typeof(int), typeof(int), typeof(int), typeof(bool) });
        private static readonly System.Reflection.MethodInfo? SetSamples = typeof(AudioClip).GetMethod("SetData",
            new[] { typeof(Il2CppStructArray<float>), typeof(int) });

        internal static void Prepare()
        {
            if (_root != null || CreateClip == null || SetSamples == null) return;
            Release();
            _root = new GameObject("CandyLoader Plinko SFX");
            for (int i = 0; i < Voices.Length; ++i)
            {
                var source = Voices[i] = _root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                source.loop = false;
            }
            foreach (string cue in Names)
            {
                var clip = Load(cue);
                if (clip != null) Clips.Add(cue, clip);
            }
            // An absent or unsupported bonus sample must leave ordinary playback intact.
            try
            {
                var jackpot = Load("jackpot");
                if (jackpot != null) Clips.Add("jackpot", jackpot);
            }
            catch (Exception) { }
        }

        internal static void Play(string cue, float pan)
        {
            if (cue == "jackpot" && !Clips.ContainsKey(cue)) cue = "lift";
            if (_root == null || !Clips.TryGetValue(cue, out var clip) || clip == null) return;
            int index = _next;
            _next = (_next + 1) % Voices.Length;
            var source = Voices[index];
            if (source == null) return;
            source.volume = _gain;
            Pan?.Invoke(source, pan);
            source.clip = clip;
            source.Play();
        }

        private static AudioClip? Load(string cue)
        {
            using var stream = typeof(StudioSound).Assembly.GetManifestResourceStream(
                "CandyStudio.Sounds." + cue + ".wav");
            if (stream == null || stream.Length is < 44 or > StudioPcm.MaxBytes) return null;
            var bytes = new byte[(int)stream.Length];
            for (int offset = 0; offset < bytes.Length;)
            {
                int read = stream.Read(bytes, offset, bytes.Length - offset);
                if (read <= 0) return null;
                offset += read;
            }
            if (!StudioPcm.TryDecode(bytes, out var samples)) return null;

            var clip = CreateClip!.Invoke(null, new object[] { "CandyStudio." + cue, samples.Length / StudioPcm.Channels,
                StudioPcm.Channels, StudioPcm.Rate, false }) as AudioClip;
            if (clip == null) return null;
            bool ready = false;
            try
            {
                ready = SetSamples!.Invoke(clip, new object[] { new Il2CppStructArray<float>(samples), 0 }) is true;
                return ready ? clip : null;
            }
            finally
            {
                if (!ready) UnityEngine.Object.Destroy(clip);
            }
        }

        internal static void ApplyVolume()
        {
            foreach (var source in Voices)
                if (source != null) source.volume = _gain;
        }

        internal static void MusicFrame(bool enabled, double secondsLeft, double hitTime, double now)
        {
            if (_root == null || CreateClip == null || SetSamples == null) throw new NotSupportedException();
            if (_music == null)
            {
                using var stream = typeof(StudioSound).Assembly.GetManifestResourceStream(StudioTrack.Resource)
                    ?? throw new InvalidDataException();
                StudioTrack.Verify(stream);
                _track = CreateClip.Invoke(null, new object[] { "CandyStudio.Orbit", StudioTrack.Frames,
                    StudioPcm.Channels, StudioPcm.Rate, false }) as AudioClip;
                if (_track == null) throw new InvalidOperationException();
                StudioTrack.Upload(stream, (block, frame) =>
                    SetSamples.Invoke(_track, new object[] { new Il2CppStructArray<float>(block), frame }) is true);
                _music = _root.AddComponent<AudioSource>();
                _music.playOnAwake = false;
                _music.spatialBlend = 0f;
                _music.loop = true;
                _music.clip = _track;
            }

            // Use the final ball's actual arrival, independent of audio lead and payout.
            // Preserve the tail through a rapid second drop, even if Timeline has already reset.
            if (double.IsFinite(hitTime)) _lastHit = hitTime;
            double u = Math.Clamp(Math.Min(secondsLeft / .52, (now - _lastHit - .07) / .72), 0, 1);
            float level = enabled ? .34f * (_gain / .7f) * (float)(.44 + .56*u*u*(3-2*u)) : 0;
            if (level != _musicLevel)
            {
                _music.volume = level;
                _musicLevel = level;
            }
            if (!enabled && _playing)
            {
                _music.Stop();
                _playing = false;
            }
            else if (!_playing && level > 0)
            {
                _music.Play();
                _playing = true;
            }
        }

        internal static void ReleaseMusic()
        {
            var source = _music;
            var clip = _track;
            _music = null;
            _track = null;
            _playing = false;
            _musicLevel = -1;
            _lastHit = double.NegativeInfinity;
            try { if (source != null) source.Stop(); } catch (Exception) { }
            try { if (source != null) UnityEngine.Object.Destroy(source); } catch (Exception) { }
            try { if (clip != null) UnityEngine.Object.Destroy(clip); } catch (Exception) { }
        }

        internal static void Release()
        {
            ReleaseMusic();
            foreach (var source in Voices)
                try { if (source != null) source.Stop(); } catch (Exception) { }
            Array.Clear(Voices, 0, Voices.Length);
            _next = 0;
            if (_root != null) UnityEngine.Object.Destroy(_root);
            _root = null;
            foreach (var clip in Clips.Values)
                if (clip != null) UnityEngine.Object.Destroy(clip);
            Clips.Clear();
        }
    }
#endif
}
