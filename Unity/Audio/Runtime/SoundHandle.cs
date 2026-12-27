namespace PschLib.Unity.Audio
{
    /// <summary>
    /// Controls a single playback. Default and expired handles are safe to use.
    /// Reusing an AudioSource never gives a previous handle control of the new sound.
    /// </summary>
    public readonly struct SoundHandle
    {
        private readonly SoundVoice voice;
        private readonly ulong generation;

        internal SoundHandle(SoundVoice voice)
        {
            this.voice = voice;
            generation = voice.Generation;
        }

        public bool IsValid => voice != null && voice.IsActive && voice.Generation == generation;
        public bool IsPaused => IsValid && (voice.IsPaused || UnityEngine.AudioListener.pause);
        public bool IsPlaying => IsValid && !voice.IsPaused && !UnityEngine.AudioListener.pause && voice.Source.isPlaying;

        public bool Pause() => IsValid && voice.SetPaused(true);

        public bool Resume() => IsValid && voice.SetPaused(false);

        /// <summary>Changes this sound's gain. Fading to zero keeps it alive.</summary>
        public bool FadeTo(float volume, float seconds) => IsValid && voice.FadeTo(volume, seconds);

        /// <summary>Releases the voice at the end of the fade. Paused sounds stop immediately.</summary>
        public bool Stop(float fadeOutSeconds = 0f)
        {
            if (!IsValid)
                return false;

            voice.Stop(fadeOutSeconds);
            return true;
        }
    }
}
