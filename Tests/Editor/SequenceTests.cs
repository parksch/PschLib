using System;
using System.Collections.Generic;
using NUnit.Framework;
using PschLib.Scheduling;

namespace PschLib.Tests
{
    public sealed class SequenceTests
    {
        [Test]
        public void LongTick_RunsEveryDueStepOnceInTimestampThenRegistrationOrder()
        {
            var scheduler = new TimerScheduler();
            var calls = new List<string>();
            var sequence = new Sequence()
                .Append(() => calls.Add("start"))
                .Delay(1f).Append(() => calls.Add("first"))
                .Insert(0.25f, () => calls.Add("early"))
                .Insert(1f, () => calls.Add("second"))
                .Insert(0.5f, () => calls.Add("middle"))
                .Insert(1.5f, () => calls.Add("late"))
                .Append(() => calls.Add("last"))
                .Delay(0.5f);

            var handle = scheduler.ScheduleSequence(sequence, () => calls.Add("done"));
            Assert.That(sequence.Count, Is.EqualTo(7));
            Assert.That(handle.Duration, Is.EqualTo(2f));
            Assert.That(scheduler.Count, Is.EqualTo(1));
            Assert.That(calls, Is.Empty);
            scheduler.Tick(1.75f, 0f);
            CollectionAssert.AreEqual(new[] { "start", "early", "middle", "first", "second", "late", "last" }, calls);
            Assert.That(handle.RemainingTime, Is.EqualTo(0.25f));
            Assert.That(handle.Progress, Is.EqualTo(0.875f));
            scheduler.Tick(1f, 0f);
            scheduler.Tick(1f, 0f);
            Assert.That(calls.Count, Is.EqualTo(8));
            Assert.That(calls[7], Is.EqualTo("done"));
            Assert.That(handle.IsCompleted, Is.True);
            Assert.That(handle.CompletedCount, Is.EqualTo(1));
            Assert.That(scheduler.Count, Is.Zero);
        }

        [Test]
        public void ConcurrentRuns_HaveIndependentClocksAndSnapshots()
        {
            var scheduler = new TimerScheduler();
            var calls = 0;
            var sequence = new Sequence().Delay(1f).Append(() => calls++);
            var first = scheduler.ScheduleSequence(sequence);
            var second = scheduler.ScheduleSequence(sequence, timeMode: TimerTimeMode.Unscaled, startPaused: true);
            sequence.Insert(0.5f, () => calls += 10).Delay(1f);
            var third = scheduler.ScheduleSequence(sequence);

            scheduler.Tick(0.5f, 1f);
            Assert.That(calls, Is.EqualTo(10));
            Assert.That(first.Duration, Is.EqualTo(1f));
            Assert.That(third.Duration, Is.EqualTo(2f));
            Assert.That(second.ElapsedTime, Is.Zero);
            Assert.That(second.Resume(), Is.True);
            scheduler.Tick(0f, 1f);
            Assert.That(second.IsCompleted, Is.True);
            Assert.That(first.IsCompleted, Is.False);
            scheduler.Tick(0.5f, 0f);
            Assert.That(calls, Is.EqualTo(13));
            Assert.That(first.IsCompleted, Is.True);
            Assert.That(third.IsRunning, Is.True);
        }

        [Test]
        public void PauseInCallback_StopsAtOffsetAndDefersEvenSameTimeSteps()
        {
            var scheduler = new TimerScheduler();
            var calls = 0;
            TimerHandle handle = null;
            var sequence = new Sequence()
                .Delay(0.25f)
                .Append(() => handle.Pause())
                .Append(() => calls++)
                .Delay(0.5f)
                .Append(() => calls++);
            handle = scheduler.ScheduleSequence(sequence);
            scheduler.Tick(10f, 10f);
            scheduler.Tick(1f, 1f);
            Assert.That(handle.IsPaused, Is.True);
            Assert.That(handle.ElapsedTime, Is.EqualTo(0.25f));
            Assert.That(calls, Is.Zero);
            handle.Resume();
            scheduler.Tick(0f, 0f);
            Assert.That(calls, Is.EqualTo(1));
            scheduler.Tick(0.5f, 0f);
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(handle.IsCompleted, Is.True);
        }

        [Test]
        public void CancelFromStep_SuppressesRemainingStepsAndCompletion()
        {
            var scheduler = new TimerScheduler();
            TimerHandle handle = null;
            var sequence = new Sequence()
                .Append(() => handle.Cancel())
                .Append(() => Assert.Fail("Same-time step ran after cancellation."));
            handle = scheduler.ScheduleSequence(sequence, () => Assert.Fail("Cancelled sequence completed."));
            scheduler.Tick(0f, 0f);
            Assert.That(handle.IsCancelled, Is.True);
            Assert.That(handle.Cancel(), Is.False);
            Assert.That(scheduler.Count, Is.Zero);
        }

        [Test]
        public void ClearDuringStep_CancelsActiveAndPendingButKeepsLaterRegistrations()
        {
            var scheduler = new TimerScheduler();
            TimerHandle pending = null;
            var calls = 0;
            var next = new Sequence().Append(() => calls++);
            var run = scheduler.ScheduleSequence(new Sequence().Append(() =>
            {
                pending = scheduler.ScheduleSequence(next);
                scheduler.Clear();
                scheduler.ScheduleSequence(next);
            }).Append(() => Assert.Fail("Executed after clear.")));
            var peer = scheduler.Schedule(0f, () => Assert.Fail("Timer survived clear."));
            scheduler.Tick(1f, 1f);
            Assert.That(run.IsCancelled && pending.IsCancelled && peer.IsCancelled, Is.True);
            Assert.That(calls, Is.Zero);
            Assert.That(scheduler.Count, Is.EqualTo(1));
            scheduler.Tick(0f, 0f);
            Assert.That(calls, Is.EqualTo(1));
        }

        [Test]
        public void StepException_CancelsOnlyThatRunAndPreservesSchedulerErrorHandling()
        {
            var scheduler = new TimerScheduler();
            var error = new InvalidOperationException("Step failed");
            var sequence = new Sequence()
                .Append(() => throw error)
                .Append(() => Assert.Fail("Failed sequence continued."));
            var run = scheduler.ScheduleSequence(sequence, () => Assert.Fail("Failed sequence completed."));
            var other = scheduler.ScheduleSequence(new Sequence().Delay(1f));
            var timer = scheduler.Schedule(0.5f);

            Assert.That(Assert.Throws<InvalidOperationException>(() => scheduler.Tick(1f, 0f)), Is.SameAs(error));
            Assert.That(run.IsCancelled, Is.True);
            Assert.That(other.IsCompleted && timer.IsCompleted, Is.True);
            scheduler.Tick(1f, 0f);
            Assert.That(scheduler.Count, Is.Zero);
        }

        [Test]
        public void AppendSequence_CopiesStepsWithOffsetsAndTrailingDelays()
        {
            var scheduler = new TimerScheduler();
            var times = new List<float>();
            TimerHandle handle = null;
            var part = new Sequence().Delay(1f).Append(() => times.Add(handle.ElapsedTime)).Delay(0.5f);
            var combined = new Sequence().Delay(0.5f).AppendSequence(part);
            part.Append(() => Assert.Fail("New callback leaked into the copy."));
            combined.AppendSequence(combined);
            handle = scheduler.ScheduleSequence(combined);
            scheduler.Tick(5f, 0f);
            CollectionAssert.AreEqual(new[] { 1.5f, 3.5f }, times);
            Assert.That(handle.Duration, Is.EqualTo(4f));
            Assert.That(handle.IsCompleted, Is.True);
        }

        [Test]
        public void EmptyAndImmediateRuns_CompleteOnTheNextActiveTick()
        {
            var scheduler = new TimerScheduler();
            var calls = 0;
            var empty = scheduler.ScheduleSequence(new Sequence(), () => calls++);
            TimerHandle paused = null;
            paused = scheduler.ScheduleSequence(new Sequence().Append(() => paused.Pause()), () => calls++);
            scheduler.Tick(0f, 0f);
            Assert.That(empty.IsCompleted, Is.True);
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(paused.IsPaused, Is.True);
            paused.Resume();
            scheduler.Tick(0f, 0f);
            Assert.That(paused.IsCompleted, Is.True);
            Assert.That(calls, Is.EqualTo(2));
        }

        [Test]
        public void InvalidInputs_LeaveDefinitionAndSchedulerUsable()
        {
            var scheduler = new TimerScheduler();
            var sequence = new Sequence();
            Assert.Throws<ArgumentNullException>(() => scheduler.ScheduleSequence(null));
            Assert.Throws<ArgumentNullException>(() => sequence.Append(null));
            Assert.Throws<ArgumentNullException>(() => sequence.AppendSequence(null));
            Assert.Throws<ArgumentOutOfRangeException>(() => scheduler.ScheduleSequence(sequence, timeMode: (TimerTimeMode)9));
            foreach (float invalid in new[] { -1f, float.NaN, float.PositiveInfinity })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => sequence.Delay(invalid));
                Assert.Throws<ArgumentOutOfRangeException>(() => sequence.Insert(invalid, () => { }));
            }

            sequence.Delay(float.MaxValue);
            Assert.Throws<OverflowException>(() => sequence.Delay(float.MaxValue));
            Assert.Throws<OverflowException>(() => sequence.AppendSequence(sequence));
            Assert.That(sequence.Duration, Is.EqualTo(float.MaxValue));
            Assert.That(sequence.Count, Is.Zero);
            Assert.That(scheduler.Count, Is.Zero);
        }
    }
}
