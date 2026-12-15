using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Placement of a shared clip on the host's timeline. All durations are seconds.</summary>
    public sealed class AnimationLayer
    {
        private readonly HashSet<ChannelId>? mask;
        public AnimationClip Clip { get; }
        public double Start { get; }
        public double Length { get; }
        public double Speed { get; }
        public PlaybackMode PlaybackMode { get; }
        public double Weight { get; }
        public double FadeIn { get; }
        public double FadeOut { get; }
        public bool HoldEnd { get; }
        public MixMode? Mode { get; }
        public FloatCurve? WeightCurve { get; }
        public IReadOnlyList<ChannelId>? Mask { get; }

        public AnimationLayer(AnimationClip clip, double start = 0, double? length = null, double speed = 1,
            PlaybackMode playbackMode = PlaybackMode.Once, double weight = 1, double fadeIn = 0, double fadeOut = 0,
            bool holdEnd = false, MixMode? mode = null, FloatCurve? weightCurve = null,
            IEnumerable<ChannelId>? mask = null)
        {
            Clip = clip ?? throw new ArgumentNullException(nameof(clip));
            Start = Check.Finite(start, nameof(start));
            Speed = Check.Finite(speed, nameof(speed));
            if (speed == 0) throw new ArgumentOutOfRangeException(nameof(speed));
            Length = Check.Finite(length ?? clip.Duration / Math.Abs(speed), nameof(length));
            if (Length <= 0 || Check.Finite(Start + Length, nameof(length)) <= Start)
                throw new ArgumentOutOfRangeException(nameof(length));
            Check.Finite(Length * speed, nameof(length));
            PlaybackMode = Check.Mode(playbackMode);
            Check.Unit(weight, nameof(weight));
            Weight = weight;
            FadeIn = Check.Finite(fadeIn, nameof(fadeIn));
            FadeOut = Check.Finite(fadeOut, nameof(fadeOut));
            if (fadeIn < 0 || fadeIn > Length) throw new ArgumentOutOfRangeException(nameof(fadeIn));
            if (fadeOut < 0 || fadeOut > Length) throw new ArgumentOutOfRangeException(nameof(fadeOut));
            HoldEnd = holdEnd;
            if (mode.HasValue) Mode = Check.Mode(mode.Value);
            WeightCurve = weightCurve;
            if (mask != null)
            {
                var ids = Check.Copy(mask);
                this.mask = new HashSet<ChannelId>();
                foreach (var id in ids)
                    if (!clip.HasChannel(id) || !this.mask.Add(id))
                        throw new ArgumentException("Unknown or duplicate mask entry " + id);
                Mask = Array.AsReadOnly(ids);
            }
            foreach (var track in clip.Tracks)
            {
                if (!Includes(track.Id)) continue;
                var op = Mode ?? track.Mode;
                if ((track.Kind == ValueKind.Token && op != MixMode.Override) ||
                    (track.Kind == ValueKind.Rotation && op == MixMode.Multiply))
                    throw new ArgumentException("Unsupported layer operation for " + track.Id);
            }
        }

        public bool Includes(ChannelId id) => mask == null || mask.Contains(id);

        internal double WeightAt(double time, out double local)
        {
            local = 0;
            if (Check.Compare(time, Start) < 0 || (!HoldEnd && Check.Compare(time, Start + Length) > 0)) return 0;
            double elapsed = Check.Compare(time, Start + Length) >= 0 ? Length : Math.Max(0, time - Start);
            double distance = elapsed * Math.Abs(Speed);
            local = Playback.Map(distance, Clip.Duration, PlaybackMode);
            if (Speed < 0) local = Clip.Duration - local;
            double fade = 1;
            if (FadeIn > 0) fade = Math.Min(fade, elapsed / FadeIn);
            if (FadeOut > 0) fade = Math.Min(fade, (Length - elapsed) / FadeOut);
            double envelope = WeightCurve == null ? 1 : Math.Clamp(WeightCurve.Evaluate(elapsed), 0, 1);
            return Weight * envelope * fade;
        }
    }
}
