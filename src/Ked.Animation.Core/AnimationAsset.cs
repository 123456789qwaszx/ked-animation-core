#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Immutable executable asset. Unplaced clips can address logical nodes in timeline assets.</summary>
    public sealed class AnimationAsset
    {
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        public Rig Rig { get; }
        public IReadOnlyList<AnimationClip> Clips { get; }
        /// <summary>Version 1 placements only. Use Timeline for both versions.</summary>
        public IReadOnlyList<AnimationLayer> Layers { get; }
        public AnimationTimeline Timeline { get; }
        internal bool IsLegacy { get; }
        public AnimationClip this[string clipName] => clips[clipName];

        public AnimationAsset(Rig rig, IEnumerable<AnimationClip> clips, IEnumerable<AnimationLayer>? layers = null)
            : this(rig, clips, layers, null) { }

        public static AnimationAsset FromTimeline(Rig rig, IEnumerable<AnimationClip> clips, AnimationTimeline timeline) =>
            new AnimationAsset(rig, clips, null, timeline ?? throw new ArgumentNullException(nameof(timeline)));

        private AnimationAsset(Rig rig, IEnumerable<AnimationClip> clips, IEnumerable<AnimationLayer>? layers,
            AnimationTimeline? timeline)
        {
            Rig = rig ?? throw new ArgumentNullException(nameof(rig));
            Clips = Array.AsReadOnly(Check.Copy(clips));
            Layers = Array.AsReadOnly(layers == null ? Array.Empty<AnimationLayer>() : Check.Copy(layers));
            IsLegacy = timeline == null;
            foreach (var clip in Clips)
            {
                if (clip == null) throw new ArgumentException("Null clip.");
                if (IsLegacy) Rig.Validate(clip);
                if (!this.clips.TryAdd(clip.Name, clip)) throw new ArgumentException("Duplicate clip " + clip.Name);
            }
            if (timeline == null)
            {
                var lanes = new List<TimelineLayer>();
                foreach (var item in Layers)
                {
                    if (item == null) throw new ArgumentException("Null layer.");
                    lanes.Add(new TimelineLayer(item.Clip.Name, new[] { item }));
                }
                timeline = new AnimationTimeline(lanes);
            }
            Timeline = timeline;
            foreach (var layer in Timeline.Layers)
                foreach (var item in layer.Instances)
                {
                    if (!this.clips.TryGetValue(item.Clip.Name, out var clip) || clip != item.Clip)
                        throw new ArgumentException("Placement must reference a clip from the same asset.");
                    Rig.Validate(item, requireKeyable: !IsLegacy);
                }
        }

        public void Evaluate(double time, RigFrame output, Pose? controls = null) =>
            Rig.Evaluate(Timeline, time, output, controls);

        public void CollectMarkers(double from, double to, List<MarkerHit> appendTo) =>
            Timeline.CollectMarkers(from, to, appendTo);
    }
}
