#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>A bounded timeline clock. Seek samples silently. Only Advance reports crossings.</summary>
    public sealed class TimelinePlayer
    {
        private double speed = 1;
        private double error;
        private readonly List<MarkerHit> pending = new List<MarkerHit>();

        public AnimationAsset Asset { get; }
        public RigFrame Frame { get; }
        public double Time { get; private set; }
        public double Duration { get; }
        public bool Playing { get; private set; }
        public double Speed
        {
            get => speed;
            set => speed = Check.Finite(value, nameof(value));
        }

        /// <summary>Stop at the first matching forward host-time crossing. Resume with Play().</summary>
        public string? PauseAt { get; set; }

        public TimelinePlayer(AnimationAsset asset, double? duration = null)
        {
            Asset = asset ?? throw new ArgumentNullException(nameof(asset));
            double end = 0;
            foreach (var layer in asset.Timeline.Layers)
                foreach (var item in layer.Instances)
                    end = Math.Max(end, item.Start + item.Length);
            Duration = Check.Finite(duration ?? end, nameof(duration));
            if (Duration < 0) throw new ArgumentOutOfRangeException(nameof(duration));
            Frame = asset.Rig.CreateFrame();
            Seek(0);
        }

        public void Play() => Playing = true;
        public void Pause() => Playing = false;

        public void Restart(Pose? controls = null)
        {
            Seek(speed < 0 ? Duration : 0, controls);
            Play();
        }

        public void Seek(double seconds, Pose? controls = null)
        {
            double next = Math.Clamp(Check.Finite(seconds, nameof(seconds)), 0, Duration);
            Asset.Evaluate(next, Frame, controls);
            Time = next;
            error = 0;
        }

        public bool Advance(double deltaSeconds, List<MarkerHit>? appendTo = null, Pose? controls = null)
        {
            if (Check.Finite(deltaSeconds, nameof(deltaSeconds)) < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "Set Speed to reverse playback.");
            if (!Playing || speed == 0 || deltaSeconds == 0) return false;

            double step = deltaSeconds * speed - error;
            double next = Check.Finite(Time + step, nameof(deltaSeconds));
            double carry = (next - Time) - step;
            next = Check.SnapEnd(Math.Clamp(next, 0, Duration), Duration);
            bool stop = next == 0 || next == Duration;
            pending.Clear();
            if (appendTo != null || !string.IsNullOrEmpty(PauseAt))
                Asset.CollectMarkers(Time, next, pending);

            if (speed > 0 && !string.IsNullOrEmpty(PauseAt))
                for (int i = 0; i < pending.Count; i++)
                {
                    if (pending[i].Marker.Name != PauseAt) continue;
                    next = Math.Clamp(pending[i].Time, Time, Duration);
                    while (i < pending.Count && Check.Compare(pending[i].Time, next) == 0) i++;
                    pending.RemoveRange(i, pending.Count - i);
                    stop = true;
                    break;
                }

            Asset.Evaluate(next, Frame, controls);
            Time = next;
            error = stop ? 0 : carry;
            if (stop) Playing = false;
            appendTo?.AddRange(pending);
            return true;
        }
    }
}
