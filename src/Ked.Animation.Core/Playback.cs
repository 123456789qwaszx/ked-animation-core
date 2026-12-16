#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    public enum PlaybackMode { Once, Loop, PingPong }

    public readonly struct MarkerHit
    {
        public Marker Marker { get; }
        public double Time { get; }
        public bool Reverse { get; }
        public int LayerIndex { get; }
        public int InstanceIndex { get; }
        internal int Sequence { get; }
        internal MarkerHit(Marker marker, double time, bool reverse, int layerIndex, int instanceIndex, int sequence)
        {
            Marker = marker;
            Time = time;
            Reverse = reverse;
            LayerIndex = layerIndex;
            InstanceIndex = instanceIndex;
            Sequence = sequence;
        }
    }

    public sealed class Playback
    {
        private double speed = 1;
        private double carry;
        public AnimationClip Clip { get; }
        public PlaybackMode Mode { get; }
        public double Time { get; private set; }
        public double LocalTime => Map(Time, Clip.Duration, Mode, speed < 0);
        public bool Paused { get; set; }
        public double Speed
        {
            get => speed;
            set => speed = Check.Finite(value, nameof(value));
        }

        public Playback(AnimationClip clip, PlaybackMode mode = PlaybackMode.Once)
        {
            Clip = clip ?? throw new ArgumentNullException(nameof(clip));
            Mode = Check.Mode(mode);
        }

        // Time is unwrapped for loops. Seeking never dispatches or queues a marker.
        public void Seek(double time)
        {
            Check.Finite(time, nameof(time));
            if (Mode != PlaybackMode.Once) Check.Finite(time / Clip.Duration, nameof(time));
            carry = 0;
            Time = Mode == PlaybackMode.Once ? Math.Clamp(time, 0, Clip.Duration) : time;
        }

        public void Sample(Pose output) => Clip.Sample(LocalTime, output);

        public void Advance(double deltaSeconds, List<MarkerHit>? appendTo = null)
        {
            Check.Finite(deltaSeconds, nameof(deltaSeconds));
            if (Paused || speed == 0 || deltaSeconds == 0) return;
            // Compensated addition keeps long sequences of small ticks close to a direct seek.
            double step = deltaSeconds * speed - carry;
            double next = Check.Finite(Time + step, nameof(deltaSeconds));
            double error = (next - Time) - step;
            if (Mode == PlaybackMode.Once)
            {
                if (Check.Compare(next, Clip.Duration) >= 0) next = Clip.Duration;
                else if (next <= 0) next = 0;
                if (next == 0 || next == Clip.Duration) error = 0;
            }
            if (appendTo != null && Clip.Markers.Count > 0 && Time != next)
                MarkerTraversal.Collect(Clip, Mode, Time, next, appendTo);
            Seek(next);
            carry = error;
        }

        internal static double Map(double time, double duration, PlaybackMode mode, bool reverse)
        {
            if (mode == PlaybackMode.Once) return Math.Clamp(time, 0, duration);
            double phase = Check.Finite(time / duration, nameof(time));
            double leg = Math.Floor(phase);
            if (Check.Compare(phase, leg + 1) == 0) leg++;
            double local = Check.Compare(phase, leg) == 0 ? 0 : Math.Clamp(time - leg * duration, 0, duration);
            // At an exact seam a reverse loop begins at the last key.
            if (mode == PlaybackMode.Loop && reverse && local == 0) return duration;
            return mode == PlaybackMode.PingPong && leg % 2 != 0 ? duration - local : local;
        }
    }
}
