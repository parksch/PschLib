using System;
using System.Collections.Generic;

namespace PschLib.Scheduling
{
    /// <summary>
    /// Reusable timeline of callbacks in seconds. Scheduling captures a snapshot.
    /// Edits affect future runs only. Equal timestamps preserve registration order.
    /// </summary>
    public sealed class Sequence
    {
        private readonly struct Step
        {
            internal readonly float Time;
            internal readonly Action Callback;

            internal Step(float time, Action callback)
            {
                Time = time;
                Callback = callback;
            }
        }

        private readonly List<Step> steps = new List<Step>();
        private Step[] snapshot;

        public int Count => steps.Count;
        public float Duration { get; private set; }

        /// <summary>Appends a callback at the current end. It runs on a tick, never during registration.</summary>
        public Sequence Append(Action callback) => Insert(Duration, callback);

        /// <summary>Extends the timeline, including any wait after the last callback.</summary>
        public Sequence Delay(float seconds)
        {
            ValidateTime(seconds, nameof(seconds));
            Duration = AddTime(Duration, seconds);
            return this;
        }

        /// <summary>Inserts at an absolute offset from the start, extending the end if necessary.</summary>
        public Sequence Insert(float atSeconds, Action callback)
        {
            ValidateTime(atSeconds, nameof(atSeconds));
            if (callback == null)
                throw new ArgumentNullException(nameof(callback));

            int index = steps.Count;
            while (index > 0 && steps[index - 1].Time > atSeconds)
                index--;

            steps.Insert(index, new Step(atSeconds, callback));
            Duration = Math.Max(Duration, atSeconds);
            snapshot = null;
            return this;
        }

        /// <summary>Copies another timeline at the current end, including its trailing delay.</summary>
        public Sequence AppendSequence(Sequence other)
        {
            if (other == null)
                throw new ArgumentNullException(nameof(other));

            float end = AddTime(Duration, other.Duration);
            // Capture the input count so that appending a sequence to itself is finite.
            int count = other.Count;
            for (int i = 0; i < count; i++)
            {
                var step = other.steps[i];
                steps.Add(new Step(Duration + step.Time, step.Callback));
            }

            Duration = end;
            snapshot = null;
            return this;
        }

        private static void ValidateTime(float seconds, string name)
        {
            if (seconds < 0f || float.IsNaN(seconds) || float.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(name, "Time must be finite and non-negative.");
        }

        private static float AddTime(float from, float duration)
        {
            float end = from + duration;
            if (float.IsInfinity(end))
                throw new OverflowException("Sequence duration exceeds the supported time range.");
            return end;
        }

        internal TimerEntry CreateEntry(Action onComplete, TimerTimeMode timeMode, bool startPaused)
        {
            snapshot ??= steps.ToArray();
            return new SequenceEntry(snapshot, Duration, onComplete, timeMode, startPaused);
        }

        // One scheduler slot per run. Only the immutable step array is shared across runs.
        private sealed class SequenceEntry : TimerEntry
        {
            private readonly Step[] timeline;
            private int next;

            internal SequenceEntry(Step[] timeline, float duration, Action onComplete,
                TimerTimeMode timeMode, bool startPaused)
                : base(duration, timeMode, onComplete, startPaused, false, 0, TimerOverflowMode.Discard)
            {
                this.timeline = timeline;
            }

            protected override void Advance(float deltaTime)
            {
                float end = Math.Min(Handle.Duration, Handle.ElapsedTime + deltaTime);
                while (next < timeline.Length && timeline[next].Time <= end)
                {
                    var step = timeline[next++];
                    // A pause inside a callback freezes at its own offset, not the end of the frame.
                    Handle.AdvanceTo(step.Time);
                    try
                    {
                        step.Callback();
                    }
                    catch
                    {
                        Handle.Cancel();
                        throw;
                    }

                    if (!Handle.IsRunning)
                        return;
                }

                Handle.AdvanceTo(end);
            }
        }
    }
}
