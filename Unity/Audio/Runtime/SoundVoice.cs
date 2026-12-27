using UnityEngine;
using UnityEngine.Audio;

namespace PschLib.Unity.Audio
{
    // Fade multipliers are independent of user volume settings and mixer routing.
    internal struct SoundFade
    {
        private float start;
        private float target;
        private float duration;
        private float elapsed;

        internal float Value { get; private set; }
        internal bool Running => elapsed < duration;

        internal SoundFade(float value) : this()
        {
            Value = value;
        }

        internal void Start(float value, float seconds)
        {
            SoundManager.ValidateVolume(value);
            SoundManager.ValidateDuration(seconds);
            start = Value;
            target = value;
            duration = seconds;
            elapsed = 0f;
            if (seconds == 0f)
                Value = target;
        }

        internal bool Advance(float delta)
        {
            if (!Running)
                return false;

            elapsed += delta;
            Value = Running ? Mathf.Lerp(start, target, elapsed / duration) : target;
            return true;
        }
    }

    internal sealed class SoundGroup
    {
        internal float Volume = 1f;
        internal SoundFade Mix = new SoundFade(1f);
        internal bool Muted;
        internal bool Paused;
        internal AudioMixerGroup Output;
    }

    internal sealed class SoundVoice
    {
        private readonly SoundManager owner;
        private SoundFade gain;
        private bool paused;
        private bool stopping;

        internal AudioSource Source { get; }
        internal ulong Generation { get; private set; }
        internal SoundGroup Group { get; private set; }
        internal bool IsActive => Group != null && Source != null;
        internal bool IsPaused => paused || Group.Paused;

        internal SoundVoice(SoundManager owner, AudioSource source)
        {
            this.owner = owner;
            Source = source;
            Source.playOnAwake = false;
        }

        internal void Play(AudioClip clip, SoundGroup group, float volume, bool loop,
            float fadeInSeconds, float pitch, float pan, Vector3? position)
        {
            Generation++;
            Group = group;
            paused = false;
            stopping = false;
            gain = new SoundFade(0f);
            gain.Start(volume, fadeInSeconds);

            Source.clip = clip;
            Source.loop = loop;
            Source.pitch = pitch;
            Source.panStereo = pan;
            Source.spatialBlend = position.HasValue ? 1f : 0f;
            Source.transform.position = position ?? owner.transform.position;
            Source.outputAudioMixerGroup = group.Output;
            ApplyVolume();
            Source.Play();
            if (group.Paused)
                Source.Pause();
        }

        internal void ApplyVolume()
        {
            Source.volume = owner.MasterVolume * Group.Volume * Group.Mix.Value * gain.Value;
            Source.mute = owner.Muted || Group.Muted;
        }

        internal bool SetPaused(bool value)
        {
            if (paused == value)
                return false;

            paused = value;
            SyncPause();
            return true;
        }

        internal void SyncPause()
        {
            if (IsPaused)
                Source.Pause();
            else
                Source.UnPause();
        }

        internal bool FadeTo(float volume, float seconds)
        {
            if (stopping)
                return false;

            gain.Start(volume, seconds);
            ApplyVolume();
            return true;
        }

        internal void Stop(float seconds)
        {
            SoundManager.ValidateDuration(seconds);
            if (seconds == 0f || IsPaused || AudioListener.pause)
            {
                Release();
                return;
            }

            gain.Start(0f, seconds);
            stopping = true;
        }

        internal void Tick(float delta)
        {
            // Unity also reports isPlaying == false for paused sources.
            if (IsPaused || AudioListener.pause)
                return;

            if (!Source.isPlaying)
            {
                Release();
                return;
            }

            if (gain.Advance(delta))
            {
                if (stopping && !gain.Running)
                    Release();
                else
                    ApplyVolume();
            }
        }

        internal void Release()
        {
            Group = null;
            if (!Source)
                return;

            Source.Stop();
            Source.clip = null;
            Source.outputAudioMixerGroup = null;
        }
    }
}
