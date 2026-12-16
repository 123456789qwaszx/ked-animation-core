#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Ked.Animation.Core
{
    /// <summary>Placement of a shared clip on the host's timeline. All durations are seconds.</summary>
    public class ClipInstance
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

        public double SourceIn { get; }
        public double SourceOut { get; }
        public double Duration => SourceOut - SourceIn;
        public bool FollowsDuration { get; }
        public bool FollowsSourceEnd { get; }
        public IReadOnlyDictionary<string, string> Targets { get; }
        internal BoundTrack[] Tracks { get; }

        public ClipInstance(AnimationClip clip, double start = 0, double? length = null, double speed = 1,
            PlaybackMode playbackMode = PlaybackMode.Once, double weight = 1, double fadeIn = 0, double fadeOut = 0,
            bool holdEnd = false, MixMode? mode = null, FloatCurve? weightCurve = null,
            IEnumerable<ChannelId>? mask = null, IReadOnlyDictionary<string, string>? targets = null,
            double sourceIn = 0, double? sourceOut = null)
        {
            Clip = clip ?? throw new ArgumentNullException(nameof(clip));
            Start = Check.Finite(start, nameof(start));
            Speed = Check.Finite(speed, nameof(speed));
            if (speed == 0) throw new ArgumentOutOfRangeException(nameof(speed));
            SourceIn = Check.SnapEnd(Check.Finite(sourceIn, nameof(sourceIn)), clip.Duration);
            SourceOut = Check.SnapEnd(Check.Finite(sourceOut ?? clip.Duration, nameof(sourceOut)), clip.Duration);
            if (SourceIn < 0 || SourceOut > clip.Duration || Check.Compare(SourceIn, SourceOut) >= 0)
                throw new ArgumentException("Expected a nonempty source range inside " + clip.Name);
            FollowsDuration = !length.HasValue;
            FollowsSourceEnd = !sourceOut.HasValue;
            Length = Check.Finite(length ?? Duration / Math.Abs(speed), nameof(length));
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
            var destinations = new Dictionary<string, string>(StringComparer.Ordinal);
            if (targets != null && targets.Count > 0)
            {
                var sources = new HashSet<string>(StringComparer.Ordinal);
                foreach (var track in clip.Tracks) sources.Add(track.Id.Node);
                foreach (var pair in targets)
                {
                    if (!sources.Contains(pair.Key)) throw new ArgumentException("Unknown source node " + pair.Key);
                    destinations.Add(pair.Key, Check.Name(pair.Value, nameof(targets)));
                }
            }
            Targets = new ReadOnlyDictionary<string, string>(destinations);
            var tracks = new List<BoundTrack>();
            var occupied = new HashSet<ChannelId>();
            foreach (var track in clip.Tracks)
            {
                if (!Includes(track.Id)) continue;
                var id = track.Id;
                if (destinations.TryGetValue(id.Node, out var node)) id = new ChannelId(node, id.Property);
                if (!occupied.Add(id)) throw new ArgumentException("Conflicting target " + id);
                var op = Mode ?? track.Mode;
                tracks.Add(new BoundTrack(track, id, op));
                if ((track.Kind == ValueKind.Token && op != MixMode.Override) ||
                    (track.Kind == ValueKind.Rotation && op == MixMode.Multiply))
                    throw new ArgumentException("Unsupported layer operation for " + track.Id);
            }
            Tracks = tracks.ToArray();
        }

        public bool Includes(ChannelId id) => mask == null || mask.Contains(id);

        internal double WeightAt(double time, out double local)
        {
            local = 0;
            if (Check.Compare(time, Start) < 0 || (!HoldEnd && Check.Compare(time, Start + Length) > 0)) return 0;
            double elapsed = Check.Compare(time, Start + Length) >= 0 ? Length : Math.Max(0, time - Start);
            double cursor = (Speed < 0 ? Duration : 0) + elapsed * Speed;
            local = SourceIn + Playback.Map(cursor, Duration, PlaybackMode, Speed < 0);
            double fade = 1;
            if (FadeIn > 0) fade = Math.Min(fade, elapsed / FadeIn);
            if (FadeOut > 0) fade = Math.Min(fade, (Length - elapsed) / FadeOut);
            double envelope = WeightCurve == null ? 1 : Math.Clamp(WeightCurve.Evaluate(elapsed), 0, 1);
            return Weight * envelope * fade;
        }
    }

    internal readonly struct BoundTrack
    {
        public Track Source { get; }
        public ChannelId Target { get; }
        public MixMode Mode { get; }
        public BoundTrack(Track source, ChannelId target, MixMode mode)
        {
            Source = source;
            Target = target;
            Mode = mode;
        }
    }
}
