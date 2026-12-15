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
        internal MarkerHit(Marker marker, double time, bool reverse)
        {
            Marker = marker;
            Time = time;
            Reverse = reverse;
        }
    }

    public sealed class Playback
    {
        private double speed = 1;
        private double carry;
        public AnimationClip Clip { get; }
        public PlaybackMode Mode { get; }
        public double Time { get; private set; }
        public double LocalTime => Map(Time, Clip.Duration, Mode);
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
                Collect(Time, next, appendTo);
            Seek(next);
            carry = error;
        }

        internal static double Map(double time, double duration, PlaybackMode mode)
        {
            if (mode == PlaybackMode.Once) return Math.Clamp(time, 0, duration);
            double phase = Check.Finite(time / duration, nameof(time));
            double leg = Math.Floor(phase);
            if (Check.Compare(phase, leg + 1) == 0) leg++;
            double local = Check.Compare(phase, leg) == 0 ? 0 : Math.Clamp(time - leg * duration, 0, duration);
            return mode == PlaybackMode.PingPong && leg % 2 != 0 ? duration - local : local;
        }

        private void Collect(double from, double to, List<MarkerHit> output)
        {
            bool backwards = to < from;
            double d = Clip.Duration;
            double lower = Mode == PlaybackMode.Once ? 0 : Math.Floor(Math.Min(from, to) / d) - 1;
            double upper = Mode == PlaybackMode.Once ? 0 : Math.Floor(Math.Max(from, to) / d) + 1;
            // Refuse unbounded event materialization before changing either the clock or the caller's list.
            if (lower < -9e14 || upper > 9e14 || upper - lower > 1000000 / Clip.Markers.Count + 3)
                throw new ArgumentOutOfRangeException(nameof(to), "Advance in smaller steps or use Seek.");
            long first = (long)(backwards ? upper : lower);
            long last = (long)(backwards ? lower : upper);
            for (long leg = first; ; leg += backwards ? -1 : 1)
            {
                bool reflected = Mode == PlaybackMode.PingPong && leg % 2 != 0;
                bool reverse = backwards != reflected;
                for (int n = 0; n < Clip.Markers.Count; n++)
                {
                    var marker = Clip.Markers[reverse ? Clip.Markers.Count - 1 - n : n];
                    double offset = reflected ? d - marker.Time : marker.Time;
                    // A ping-pong endpoint belongs only to the arriving leg.
                    if (Mode == PlaybackMode.PingPong && offset == (backwards ? d : 0)) continue;
                    double hit = leg * d + offset;
                    int a = Check.Compare(hit, from), b = Check.Compare(hit, to);
                    if (backwards ? a < 0 && b >= 0 : a > 0 && b <= 0)
                        output.Add(new MarkerHit(marker, hit, reverse));
                }
                if (leg == last) break;
            }
        }
    }
}
