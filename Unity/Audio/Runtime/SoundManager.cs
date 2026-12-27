using System;
using System.Collections.Generic;
using PschLib.Management;
using UnityEngine;
using UnityEngine.Audio;

namespace PschLib.Unity.Audio
{
    /// <summary>
    /// Scene-owned audio playback. Initialize directly or with ManagerGroup.
    /// The caller owns clips and mixer assets. No global listener settings are changed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SoundManager : MonoBehaviour, IManager
    {
        public const string DefaultGroup = "Default";

        [SerializeField, Min(1)] private int voiceLimit = 32;
        [SerializeField, Range(0f, 1f)] private float masterVolume = 1f;
        [SerializeField] private bool muted;

        private readonly Dictionary<string, SoundGroup> groups = new(StringComparer.Ordinal);
        private SoundVoice[] voices;
        private bool refreshInspectorVolume;

        public bool IsInitialized => voices != null;

        /// <summary>Includes paused sounds and sounds fading out.</summary>
        public int ActiveCount
        {
            get
            {
                int count = 0;
                if (voices != null)
                    foreach (var voice in voices)
                        if (voice != null && voice.IsActive)
                            count++;
                return count;
            }
        }

        public float MasterVolume
        {
            get => masterVolume;
            set
            {
                ValidateVolume(value);
                masterVolume = value;
                RefreshVolumes();
            }
        }

        public bool Muted
        {
            get => muted;
            set
            {
                muted = value;
                RefreshVolumes();
            }
        }

        public void Initialize() => Initialize(voiceLimit);

        /// <summary>Sets the maximum simultaneous sounds. Sources are created only when needed.</summary>
        public void Initialize(int maxVoices)
        {
            if (IsInitialized)
                throw new InvalidOperationException("SoundManager is already initialized.");
            if (maxVoices < 1)
                throw new ArgumentOutOfRangeException(nameof(maxVoices));

            voices = new SoundVoice[maxVoices];
        }

        public void Shutdown()
        {
            if (!IsInitialized)
                return;

            foreach (var voice in voices)
            {
                if (voice == null || !voice.Source)
                    continue;

                voice.Release();
                if (Application.isPlaying)
                    Destroy(voice.Source.gameObject);
                else
                    DestroyImmediate(voice.Source.gameObject);
            }

            voices = null;
            groups.Clear();
        }

        /// <summary>
        /// Returns an invalid handle when disabled or full. Existing sounds are never stolen.
        /// Supply a world position for 3D sound. Omit it for 2D stereo.
        /// </summary>
        public SoundHandle Play(AudioClip clip, string group = DefaultGroup, float volume = 1f,
            bool loop = false, float fadeInSeconds = 0f, float pitch = 1f, float pan = 0f,
            Vector3? position = null)
        {
            if (!clip)
                throw new ArgumentNullException(nameof(clip));
            ValidateVolume(volume);
            ValidateDuration(fadeInSeconds);
            if (!(pitch > 0f && pitch <= 3f))
                throw new ArgumentOutOfRangeException(nameof(pitch));
            if (!(pan >= -1f && pan <= 1f))
                throw new ArgumentOutOfRangeException(nameof(pan));

            var bus = GetGroup(group);
            if (!isActiveAndEnabled)
                return default;

            for (int i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice != null && voice.IsActive)
                    continue;

                if (voice == null || !voice.Source)
                {
                    var child = new GameObject($"Sound {i}");
                    child.transform.SetParent(transform, false);
                    voice = voices[i] = new SoundVoice(this, child.AddComponent<AudioSource>());
                }

                voice.Play(clip, bus, volume, loop, fadeInSeconds, pitch, pan, position);
                return new SoundHandle(voice);
            }

            return default;
        }

        public float GetGroupVolume(string group) => GetGroup(group).Volume;

        public void SetGroupVolume(string group, float volume)
        {
            ValidateVolume(volume);
            var bus = GetGroup(group);
            bus.Volume = volume;
            RefreshVolumes(bus);
        }

        /// <summary>Applies an independent multiplier. Fade back to 1 to restore the user mix.</summary>
        public void FadeGroup(string group, float multiplier, float seconds)
        {
            var bus = GetGroup(group);
            bus.Mix.Start(multiplier, seconds);
            RefreshVolumes(bus);
        }

        public void SetGroupMuted(string group, bool value)
        {
            var bus = GetGroup(group);
            bus.Muted = value;
            RefreshVolumes(bus);
        }

        /// <summary>Pass null to return to Unity's default output.</summary>
        public void SetGroupOutput(string group, AudioMixerGroup output)
        {
            var bus = GetGroup(group);
            bus.Output = output;
            foreach (var voice in voices)
                if (voice != null && voice.IsActive && voice.Group == bus)
                    voice.Source.outputAudioMixerGroup = output;
        }

        /// <summary>Also applies to new sounds. Resuming a group preserves individual pauses.</summary>
        public void SetGroupPaused(string group, bool value)
        {
            var bus = GetGroup(group);
            if (bus.Paused == value)
                return;

            bus.Paused = value;
            foreach (var voice in voices)
                if (voice != null && voice.IsActive && voice.Group == bus)
                    voice.SyncPause();
        }

        public void StopGroup(string group, float fadeOutSeconds = 0f)
        {
            ValidateDuration(fadeOutSeconds);
            var bus = GetGroup(group);
            foreach (var voice in voices)
                if (voice != null && voice.IsActive && voice.Group == bus)
                    voice.Stop(fadeOutSeconds);
        }

        public void StopAll(float fadeOutSeconds = 0f)
        {
            ValidateDuration(fadeOutSeconds);
            if (voices == null)
                return;

            foreach (var voice in voices)
                if (voice != null && voice.IsActive)
                    voice.Stop(fadeOutSeconds);
        }

        private SoundGroup GetGroup(string name)
        {
            if (!IsInitialized)
                throw new InvalidOperationException("Initialize SoundManager before use.");
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("A group name is required.", nameof(name));

            if (!groups.TryGetValue(name, out var group))
                groups.Add(name, group = new SoundGroup());
            return group;
        }

        private void RefreshVolumes(SoundGroup group = null)
        {
            if (voices == null)
                return;

            foreach (var voice in voices)
                if (voice != null && voice.IsActive && (group == null || voice.Group == group))
                    voice.ApplyVolume();
        }

        private void OnValidate() => refreshInspectorVolume = true;

        private void Update()
        {
            if (voices == null || AudioListener.pause)
                return;

            if (refreshInspectorVolume)
            {
                refreshInspectorVolume = false;
                RefreshVolumes();
            }

            float delta = Time.unscaledDeltaTime;
            foreach (var group in groups.Values)
                if (!group.Paused && group.Mix.Advance(delta))
                    RefreshVolumes(group);

            foreach (var voice in voices)
                if (voice != null && voice.IsActive)
                    voice.Tick(delta);
        }

        private void OnDisable() => StopAll();
        private void OnDestroy() => Shutdown();

        internal static void ValidateVolume(float value)
        {
            if (!(value >= 0f && value <= 1f))
                throw new ArgumentOutOfRangeException(nameof(value), "Volume must be between 0 and 1.");
        }

        internal static void ValidateDuration(float seconds)
        {
            if (!(seconds >= 0f) || float.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds));
        }
    }
}
