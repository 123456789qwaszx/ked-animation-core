using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Captures rest values once. Create a new binding to deliberately rebase the motion.</summary>
    public sealed class PoseBinding
    {
        private readonly Pose baseline = new Pose();
        private readonly Pose scratch = new Pose();
        private readonly Dictionary<ChannelId, Action<AnimationValue>> writers =
            new Dictionary<ChannelId, Action<AnimationValue>>();

        public PoseBinding Bind(ChannelId id, AnimationValue initial, Action<AnimationValue> write)
        {
            id.Validate();
            if (write == null) throw new ArgumentNullException(nameof(write));
            writers.Add(id, write);
            baseline[id] = initial;
            return this;
        }

        public Pose CaptureBaseline() => baseline.Snapshot();

        public void Apply(Playback playback)
        {
            if (playback == null) throw new ArgumentNullException(nameof(playback));
            AnimationMixer.Evaluate(baseline, playback.Clip, playback.LocalTime, scratch);
            Apply(scratch);
        }

        public void Apply(IReadOnlyList<AnimationLayer> layers, double time)
        {
            AnimationMixer.Evaluate(baseline, layers, time, scratch);
            Apply(scratch);
        }

        public void Apply(Pose pose)
        {
            if (pose == null) throw new ArgumentNullException(nameof(pose));
            // Reject incompatible targets before any writes. Host callbacks own their own side effects.
            foreach (var pair in pose)
                if (!baseline.TryGet(pair.Key, out var value) || value.Kind != pair.Value.Kind)
                    throw new ArgumentException("Missing or incompatible binding for " + pair.Key);
            foreach (var pair in pose) writers[pair.Key](pair.Value);
        }

        public void Restore() => Apply(baseline);
    }
}
