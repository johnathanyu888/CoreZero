using System;
using UnityEngine;

namespace CoreZero
{
    /// <summary>
    /// Synthesised sound effects (see the Audio table in ArtSource/REFERENCES.md), played from pooled
    /// 3D sources. shortcut: Unity's stereo panning, no HRTF; add a spatializer plugin for elevation cues.
    /// </summary>
    public class GameAudio
    {
        const int Rate = 24000;
        readonly AudioSource[] sources = new AudioSource[20];
        readonly AudioClip[] clips;
        readonly float[] lastPlayed;
        int next;

        public GameAudio(Transform parent)
        {
            var random = new System.Random(3);
            float Noise() => (float)random.NextDouble() * 2f - 1f;
            float low = 0f;
            float Rumble(float k) => low += (Noise() - low) * k;
            float Sine(float hz, float t) => Mathf.Sin(2f * Mathf.PI * hz * t);
            float Sweep(float from, float to, float t, float length) => Sine(from + (to - from) * t / (2f * length), t);

            clips = new AudioClip[Enum.GetValues(typeof(FxKind)).Length];
            void Make(FxKind kind, float length, Func<float, float> wave) => clips[(int)kind] = Clip(kind.ToString(), length, wave);
            Make(FxKind.Tracer, 0.09f, t => (Noise() * Mathf.Exp(-60f * t) + Sine(90f, t) * Mathf.Exp(-30f * t) + Noise() * Mathf.Exp(-900f * (t - 0.06f) * (t - 0.06f) * 8f) * 0.3f) * 0.45f);
            Make(FxKind.Bolt, 0.18f, t => Sweep(1500f, 300f, t, 0.18f) * Mathf.Exp(-18f * t) * 0.5f);
            Make(FxKind.Arc, 0.2f, t => Noise() * (Sine(150f, t) > 0.3f ? 1f : 0.15f) * Mathf.Exp(-12f * t) * 0.5f);
            Make(FxKind.Beam, 0.55f, t => (Noise() * Mathf.Exp(-30f * t) + Sweep(2600f, 500f, t, 0.55f) * 0.4f + Sine(60f, t) * 0.5f) * Mathf.Exp(-6f * t) * 0.7f);
            Make(FxKind.Burst, 0.6f, t => (Rumble(0.12f) * 2.5f + Noise() * Mathf.Exp(-40f * t)) * Mathf.Exp(-6f * t) * 0.6f);
            Make(FxKind.Alarm, 0.9f, t => Mathf.Sign(Sine(t % 0.45f < 0.22f ? 740f : 555f, t)) * 0.18f);
            Make(FxKind.Deploy, 0.35f, t => (Sine(110f, t) * Mathf.Exp(-14f * t) + Noise() * Mathf.Exp(-60f * t) * 0.5f + Sine(880f, t) * Mathf.Exp(-22f * (t - 0.18f) * (t - 0.18f) * 30f) * 0.25f) * 0.7f);
            Make(FxKind.Pickup, 0.2f, t => Sine(t < 0.07f ? 1320f : 1760f, t) * Mathf.Exp(-14f * t) * 0.35f);
            Make(FxKind.Hurt, 0.5f, t => (Sine(55f, t) + Rumble(0.05f) * 3f) * Mathf.Exp(-7f * t) * 0.6f);
            Make(FxKind.Shift, 1.6f, t => (Sweep(70f, 40f, t, 1.6f) * 0.6f + Sine(143f, t) * 0.2f * Sine(7f, t) + Rumble(0.03f) * 2f) * Mathf.Sin(Mathf.PI * t / 1.6f) * 0.6f);
            Make(FxKind.Breach, 1f, t => Mathf.Sign(Sine(220f, t)) * (Sine(3f, t) > 0f ? 0.18f : 0f));
            lastPlayed = new float[clips.Length];

            for (int i = 0; i < sources.Length; i++) sources[i] = Source(parent, "Sound " + i, 6f);

            // Reactor hum: a whole number of cycles per second, so the loop is seamless.
            var hum = Source(parent, "Reactor Hum", 8f);
            hum.clip = Clip("Hum", 2f, t => (Sine(120f, t) + Sine(240f, t) * 0.4f + Sine(360f, t) * 0.2f) * (0.8f + 0.2f * Sine(1f, t)) * 0.25f);
            hum.loop = true;
            hum.volume = 0.6f;
            if (Application.isPlaying) hum.Play();
        }

        static AudioClip Clip(string name, float length, Func<float, float> wave)
        {
            var data = new float[(int)(length * Rate)];
            for (int i = 0; i < data.Length; i++) data[i] = Mathf.Clamp(wave(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static AudioSource Source(Transform parent, string name, float fullVolumeDistance)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.transform.SetParent(parent, false);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = fullVolumeDistance;
            source.maxDistance = 70f;
            source.dopplerLevel = 0f;
            return source;
        }

        public void Play(Fx fx)
        {
            int kind = (int)fx.Kind;
            // Fences and the overdriven beam fire every tick, so give them a longer gap.
            float gap = fx.Kind == FxKind.Beam ? 0.45f : fx.Kind == FxKind.Arc ? 0.15f : 0.07f;
            if (!Application.isPlaying || Time.time - lastPlayed[kind] < gap) return;
            lastPlayed[kind] = Time.time;
            var source = sources[next];
            next = (next + 1) % sources.Length;
            source.transform.position = fx.From;
            // Station-wide alarms are heard everywhere.
            source.spatialBlend = fx.Kind == FxKind.Alarm || fx.Kind == FxKind.Hurt || fx.Kind == FxKind.Shift ? 0f : 1f;
            source.clip = clips[kind];
            source.Play();
        }
    }
}
