using System;
using UnityEngine;

namespace CoreZero
{
    /// <summary>
    /// Every sound, played from pooled 3D sources. The recordings are Kenney's sci-fi and interface packs (CC0, see CREDITS.md);
    /// each effect has its own recording, pitch and loudness.
    /// shortcut: Unity's stereo panning, no HRTF; add a spatializer plugin for elevation cues.
    /// </summary>
    public class GameAudio
    {
        readonly struct Voice
        {
            public readonly string File;
            public readonly float Pitch, Wander, Volume, Gap;
            public readonly bool Everywhere;
            public Voice(string file, float pitch = 1f, float volume = 1f, float wander = 0.05f, float gap = 0.07f, bool everywhere = false)
            { File = file; Pitch = pitch; Volume = volume; Wander = wander; Gap = gap; Everywhere = everywhere; }
        }

        static Voice Of(FxKind kind)
        {
            switch (kind)
            {
                case FxKind.Tracer: return new Voice("laser_small_002", 1.15f, 0.35f, 0.12f);
                case FxKind.Bolt: return new Voice("laser_small_000", 0.95f, 0.8f, 0.06f, 0.05f);
                case FxKind.Arc: return new Voice("laser_retro_002", 0.8f, 0.4f, 0.15f, 0.15f);
                case FxKind.Beam: return new Voice("laser_retro_000", 0.6f, 0.3f, 0.05f, 0.45f);
                case FxKind.Burst: return new Voice("explosion_crunch_000", 1.05f, 0.55f, 0.15f);
                case FxKind.Alarm: return new Voice("error_005", 0.9f, 0.7f, 0f, 0.5f, true);
                case FxKind.Deploy: return new Voice("impact_metal_002", 0.8f, 0.9f);
                case FxKind.Pickup: return new Voice("confirmation_001", 1.3f, 0.45f, 0.08f);
                case FxKind.Hurt: return new Voice("low_frequency_explosion_001", 1f, 1f, 0.05f, 0.2f, true);
                case FxKind.Breach: return new Voice("bong_001", 0.5f, 0.9f, 0f);
                case FxKind.Click: return new Voice("click_001", 1f, 0.8f, 0.03f);
                case FxKind.Shatter: return new Voice("glass_004", 0.9f, 0.9f, 0.12f);
                case FxKind.Overload: return new Voice("force_field_004", 1.5f, 0.9f, 0.08f);
                case FxKind.Crush: return new Voice("low_frequency_explosion_000", 1.2f, 1f, 0.08f);
                case FxKind.Emp: return new Voice("force_field_000", 0.6f, 1f);
                case FxKind.Deflect: return new Voice("impact_metal_000", 1.5f, 0.9f, 0.15f);
                case FxKind.Slash: return new Voice("force_field_002", 1.6f, 1f);
                case FxKind.Rail: return new Voice("laser_large_000", 0.8f, 1f);
                case FxKind.Repulse: return new Voice("force_field_002", 1.1f, 0.7f);
                case FxKind.Surge: return new Voice("maximize_005", 0.7f, 1f, 0f, 0.3f, true);
                case FxKind.Siren: return new Voice("bong_001", 0.28f, 1f, 0f, 1f, true);
                case FxKind.Alert: return new Voice("computer_noise_000", 0.7f, 0.7f, 0f, 1f, true);
                case FxKind.Lock: return new Voice("toggle_001", 1.4f, 0.3f, 0.1f, 0.12f);
                case FxKind.Hit: return new Voice("tick_001", 1.2f, 0.8f, 0.08f, 0.04f, true);
                case FxKind.Lob: return new Voice("laser_large_003", 0.5f, 0.9f);
                case FxKind.Nova: return new Voice("explosion_crunch_003", 0.75f, 1f);
                case FxKind.Purge: return new Voice("thruster_fire_000", 0.9f, 1f, 0f, 1f, true);
                case FxKind.Jam: return new Voice("error_005", 0.5f, 0.8f, 0f, 1f, true);
                case FxKind.Pick: return new Voice("confirmation_003", 0.9f, 0.9f, 0f, 0.1f, true);
                case FxKind.Critical: return new Voice("error_005", 1.25f, 0.9f, 0f, 2f, true);
                case FxKind.Fall: return new Voice("explosion_crunch_003", 0.5f, 1f, 0f, 1f, true);
                case FxKind.Shatterfield: return new Voice("glass_004", 0.6f, 1f);
                case FxKind.Rifle: return new Voice("laser_small_000", 1.45f, 0.6f, 0.08f, 0.04f);
                case FxKind.Scatter: return new Voice("laser_large_003", 1.1f, 1f, 0.05f);
                case FxKind.Pump: return new Voice("impact_metal_004", 1.2f, 0.9f, 0.05f, 0.03f);
                default: throw new ArgumentOutOfRangeException(nameof(kind), kind, "no sound");
            }
        }

        readonly AudioSource[] sources = new AudioSource[20];
        readonly AudioClip[] clips;
        readonly Voice[] voices;
        readonly float[] lastPlayed;
        readonly AudioSource blade, well, beam, hum;
        int next;

        public static AudioClip Clip(string name) => Resources.Load<AudioClip>("Sounds/" + name);
        public static (string, float) Sounds(FxKind kind) => (Of(kind).File, Of(kind).Pitch);

        public GameAudio(Transform parent)
        {
            var kinds = (FxKind[])Enum.GetValues(typeof(FxKind));
            voices = Array.ConvertAll(kinds, Of);
            clips = Array.ConvertAll(voices, v => Clip(v.File));
            lastPlayed = new float[kinds.Length];
            for (int i = 0; i < sources.Length; i++) sources[i] = Source(parent, "Sound " + i, 6f);
            AudioSource Loop(string name, string file, float pitch, float full)
            {
                var source = Source(parent, name, full);
                source.clip = Clip(file);
                source.loop = true;
                source.pitch = pitch;
                source.volume = 0f;
                if (Application.isPlaying) source.Play();
                return source;
            }
            hum = Loop("Reactor Hum", "space_engine_low_000", 0.8f, 5f);
            blade = Loop("Blade Hum", "engine_circular_000", 1.7f, 1f);
            well = Loop("Stasis Hum", "engine_circular_000", 0.55f, 3f);
            beam = Loop("Boss Beam", "space_engine_low_000", 1.9f, 10f);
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

        /// <summary>The sounds that go on for as long as something does. Swing is the blade's, in metres a second.</summary>
        public void Humming(float dt, Vector3? bladeAt, float swing, Vector3? wellAt, Vector3? beamAt)
        {
            void Ease(AudioSource source, Vector3? at, float volume)
            {
                if (at.HasValue) source.transform.position = at.Value;
                source.volume = Mathf.MoveTowards(source.volume, at.HasValue ? volume : 0f, dt * 4f);
            }
            Ease(hum, Vector3.zero, 0.35f);
            Ease(blade, bladeAt, 0.3f + 0.1f * Mathf.Min(swing, 6f));
            blade.pitch = Mathf.Lerp(blade.pitch, 1.7f + 0.12f * Mathf.Min(swing, 8f), dt * 12f);
            Ease(well, wellAt, 0.5f);
            Ease(beam, beamAt, 0.9f);
        }

        /// <summary>A menu is open.</summary>
        public void Hush() { foreach (var source in new[] { hum, blade, well, beam }) source.volume = 0f; }

        public void Play(Fx fx)
        {
            int kind = (int)fx.Kind;
            var voice = voices[kind];
            if (!Application.isPlaying || Time.time - lastPlayed[kind] < voice.Gap) return;
            lastPlayed[kind] = Time.time;
            var source = sources[next];
            next = (next + 1) % sources.Length;
            source.transform.position = fx.From;
            source.spatialBlend = voice.Everywhere ? 0f : 1f; // station-wide ones are heard everywhere
            source.clip = clips[kind];
            source.volume = voice.Volume;
            source.pitch = voice.Pitch * (1f + UnityEngine.Random.Range(-voice.Wander, voice.Wander));
            source.Play();
        }
    }
}
