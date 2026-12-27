using System;
using System.Collections;
using NUnit.Framework;
using PschLib.Management;
using PschLib.Scheduling;
using PschLib.Unity.Audio;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace PschLib.Tests.Audio
{
    [Category("Audio")]
    public sealed class SoundManagerTests
    {
        private GameObject root;
        private SoundManager sound;
        private AudioClip clip;
        private float previousTimeScale;
        private bool previousPause;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            previousPause = AudioListener.pause;
            AudioListener.pause = false;
            root = new GameObject("SoundManager test");
            sound = root.AddComponent<SoundManager>();
            // Silent PCM, so tests require neither imported assets nor audible output.
            clip = AudioClip.Create("Silent", 44100, 1, 44100, false);
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = previousTimeScale;
            AudioListener.pause = previousPause;
            if (root)
                Object.DestroyImmediate(root);
            Object.DestroyImmediate(clip);
        }

        private AudioSource Source => root.GetComponentInChildren<AudioSource>();

        [Test]
        public void Recycling_InvalidatesOldHandleAndResetsSource()
        {
            sound.Initialize(1);
            sound.SetGroupMuted("A", true);
            var first = sound.Play(clip, "A", 0.25f, true, pitch: 0.5f, pan: -1f, position: Vector3.up);
            var source = Source;
            Assert.That(source.spatialBlend, Is.EqualTo(1f));
            Assert.That(source.transform.position, Is.EqualTo(Vector3.up));
            Assert.That(source.mute, Is.True);
            Assert.That(sound.Play(clip).IsValid, Is.False);
            Assert.That(first.Stop(), Is.True);

            var second = sound.Play(clip);
            Assert.That(Source, Is.SameAs(source));
            Assert.That(source.spatialBlend, Is.Zero);
            Assert.That(source.panStereo, Is.Zero);
            Assert.That(source.pitch, Is.EqualTo(1f));
            Assert.That(source.loop, Is.False);
            Assert.That(source.mute, Is.False);
            Assert.That(first.IsValid, Is.False);
            Assert.That(first.Pause(), Is.False);
            Assert.That(first.FadeTo(0f, 0f), Is.False);
            Assert.That(first.Stop(), Is.False);
            Assert.That(second.IsValid, Is.True);
            Assert.That(source.volume, Is.EqualTo(1f));
            Assert.That(default(SoundHandle).Resume(), Is.False);
        }

        [Test]
        public void GroupMix_DoesNotOverwriteUserSettingsOrOtherGroups()
        {
            sound.Initialize();
            sound.MasterVolume = 0.8f;
            sound.SetGroupVolume("A", 0.5f);
            sound.FadeGroup("A", 0.25f, 0f);
            var a = sound.Play(clip, "A", 0.5f, true);
            var source = Source;
            var b = sound.Play(clip, "B");
            Assert.That(source.volume, Is.EqualTo(0.05f).Within(0.0001f));
            sound.SetGroupVolume("A", 0.4f);
            sound.FadeGroup("A", 1f, 0f);
            Assert.That(source.volume, Is.EqualTo(0.16f).Within(0.0001f));
            Assert.That(sound.GetGroupVolume("A"), Is.EqualTo(0.4f));

            sound.Muted = true;
            sound.SetGroupMuted("A", true);
            sound.Muted = false;
            Assert.That(source.mute, Is.True);
            sound.StopGroup("A");
            Assert.That(a.IsValid, Is.False);
            Assert.That(b.IsValid, Is.True);
            Assert.That(source.clip, Is.Null);
            sound.StopAll();
            Assert.That(sound.ActiveCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator PausingGroup_PreservesHandlePauseAndNewVoices()
        {
            sound.Initialize();
            var a = sound.Play(clip, "UI", loop: true);
            Assert.That(a.Pause(), Is.True);
            sound.SetGroupPaused("UI", true);
            var b = sound.Play(clip, "UI", loop: true);
            yield return null;
            Assert.That(b.IsPaused, Is.True);
            sound.SetGroupPaused("UI", false);
            Assert.That(a.IsPaused, Is.True);
            Assert.That(b.IsPaused, Is.False);
            Assert.That(a.Resume(), Is.True);
            AudioListener.pause = true;
            yield return null;
            Assert.That(sound.ActiveCount, Is.EqualTo(2));
            Assert.That(b.IsPaused, Is.True);
            AudioListener.pause = false;
            yield return null;
            Assert.That(a.IsPlaying, Is.True);
            Assert.That(b.IsPlaying, Is.True);
        }

        [UnityTest]
        public IEnumerator Fade_UsesUnscaledTimeAndReturnsVoiceAfterStop()
        {
            sound.Initialize(1);
            Time.timeScale = 0f;
            var handle = sound.Play(clip, loop: true, fadeInSeconds: 0.05f);
            Assert.That(Source.volume, Is.Zero);
            sound.FadeGroup(SoundManager.DefaultGroup, 0.5f, 0.05f);
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(handle.IsValid, Is.True);
            Assert.That(Source.volume, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(handle.FadeTo(0.4f, 0f), Is.True);
            Assert.That(Source.volume, Is.EqualTo(0.2f).Within(0.0001f));
            Assert.That(handle.Stop(0.05f), Is.True);
            Assert.That(handle.IsValid, Is.True);
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.That(handle.IsValid, Is.False);
            Assert.That(sound.ActiveCount, Is.Zero);
            Assert.That(Source.clip, Is.Null);
        }

        [UnityTest]
        public IEnumerator OneShot_ReleasesAfterNaturalCompletion()
        {
            sound.Initialize(1);
            var handle = sound.Play(clip, pitch: 3f);
            Assert.That(handle.IsValid, Is.True);
            float timeout = Time.realtimeSinceStartup + 5f;
            while (handle.IsValid && Time.realtimeSinceStartup < timeout)
                yield return null;
            Assert.That(handle.IsValid, Is.False);
            Assert.That(sound.ActiveCount, Is.Zero);
            Assert.That(Source.clip, Is.Null);
            Assert.That(sound.Play(clip).IsValid, Is.True);
        }

        [UnityTest]
        public IEnumerator ManagerGroup_RollbackShutdownAndRestartInvalidateHandles()
        {
            var failed = new ManagerGroup(sound, new FailingManager());
            Assert.Throws<InvalidOperationException>(() => failed.Initialize());
            Assert.That(sound.IsInitialized, Is.False);

            var group = new ManagerGroup(sound);
            group.Initialize();
            var handle = sound.Play(clip, loop: true);
            group.Shutdown();
            Assert.That(handle.IsValid, Is.False);
            sound.Shutdown();
            yield return null;
            Assert.That(root.GetComponentsInChildren<AudioSource>(), Is.Empty);
            group.Initialize();
            var next = sound.Play(clip);
            Assert.That(handle.Stop(), Is.False);
            Assert.That(next.IsValid, Is.True);
            sound.enabled = false;
            Assert.That(next.IsValid, Is.False);
            Assert.That(sound.Play(clip).IsValid, Is.False);
            sound.enabled = true;
            var final = sound.Play(clip);
            Assert.That(final.IsValid, Is.True);
            Object.Destroy(root);
            yield return null;
            Assert.That(final.IsValid, Is.False);
        }

        [Test]
        public void Sequence_CuesAnotherGroupAndRestoresTheLatestAmbientVolume()
        {
            sound.Initialize(2);
            var clock = new TimerScheduler();
            var ambient = sound.Play(clip, "Ambient", loop: true);
            var source = Source;
            SoundHandle cue = default;
            var sequence = new Sequence()
                .Append(() => sound.FadeGroup("Ambient", 0.25f, 0f))
                .Delay(1f).Append(() => cue = sound.Play(clip, "UI"))
                .Delay(2f).Append(() => cue.Stop())
                .Append(() => sound.FadeGroup("Ambient", 1f, 0f));

            var run = clock.ScheduleSequence(sequence, timeMode: TimerTimeMode.Unscaled);
            clock.Tick(0f, 1f);
            Assert.That(cue.IsValid, Is.True);
            Assert.That(source.volume, Is.EqualTo(0.25f));
            sound.SetGroupVolume("Ambient", 0.5f);
            clock.Tick(0f, 2f);
            Assert.That(run.IsCompleted, Is.True);
            Assert.That(cue.IsValid, Is.False);
            Assert.That(ambient.IsValid, Is.True);
            Assert.That(source.volume, Is.EqualTo(0.5f));
        }

        [Test]
        public void InvalidArguments_DoNotConsumeVoices()
        {
            Assert.Throws<InvalidOperationException>(() => sound.Play(clip));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.Initialize(0));
            sound.Initialize(1);
            Assert.Throws<InvalidOperationException>(() => sound.Initialize());
            Assert.Throws<ArgumentNullException>(() => sound.Play(null));
            Assert.Throws<ArgumentException>(() => sound.Play(clip, " "));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.Play(clip, volume: float.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.Play(clip, pitch: 0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.Play(clip, pan: 2f));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.Play(clip, fadeInSeconds: -1f));
            Assert.Throws<ArgumentOutOfRangeException>(() => sound.FadeGroup("A", 1f, float.PositiveInfinity));
            Assert.That(sound.ActiveCount, Is.Zero);
        }

        private sealed class FailingManager : IManager
        {
            public void Initialize() => throw new InvalidOperationException("Test failure");
            public void Shutdown() { }
        }
    }
}
