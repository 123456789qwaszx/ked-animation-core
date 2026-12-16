#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ked.Animation.Core
{
    /// <summary>Every evaluation starts with the caller's baseline, including reverse seeks.</summary>
    public static class AnimationMixer
    {
        public static void Evaluate(Pose baseline, AnimationTimeline timeline, double time, Pose output)
        {
            if (timeline == null) throw new ArgumentNullException(nameof(timeline));
            Reset(baseline, output, time);
            for (int i = 0; i < timeline.Layers.Count; i++)
            {
                var layer = timeline.Layers[i];
                if (!timeline.Enabled(layer) || layer.Weight == 0) continue;
                var items = layer.Instances;
                for (int j = 0; j < items.Count; j++)
                {
                    var a = items[j];
                    if (j + 1 < items.Count && layer.Pairs[j + 1] is int[] pairs &&
                        Check.Compare(time, items[j + 1].Start) >= 0 && Check.Compare(time, a.Start + a.Length) <= 0)
                    {
                        Crossfade(output, a, items[++j], pairs, time, layer.Weight);
                        continue;
                    }
                    Apply(output, a, time, layer.Weight);
                }
            }
        }

        public static void Evaluate(Pose baseline, IReadOnlyList<ClipInstance> layers, double time, Pose output)
        {
            if (layers == null) throw new ArgumentNullException(nameof(layers));
            Reset(baseline, output, time);
            for (int i = 0; i < layers.Count; i++)
                Apply(output, layers[i] ?? throw new ArgumentException("Null placement."), time, 1);
        }

        public static void Evaluate(Pose baseline, AnimationClip clip, double localTime, Pose output)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            Reset(baseline, output, localTime);
            for (int i = 0; i < clip.Tracks.Count; i++)
            {
                var track = clip.Tracks[i];
                Write(output, track.Id, track.Evaluate(localTime), track.Mode, 1);
            }
        }

        private static void Reset(Pose baseline, Pose output, double time)
        {
            Check.Finite(time, nameof(time));
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (ReferenceEquals(baseline, output)) throw new ArgumentException("Baseline aliases output.");
            output.CopyFrom(baseline);
        }

        private static void Apply(Pose output, ClipInstance instance, double time, double weight)
        {
            weight *= instance.WeightAt(time, out double local);
            if (weight <= 0) return;
            foreach (var track in instance.Tracks)
                Write(output, track.Target, track.Source.Evaluate(local), track.Mode, weight);
        }

        private static void Crossfade(Pose output, ClipInstance a, ClipInstance b, int[] pairs, double time, double weight)
        {
            a.WeightAt(time, out double left);
            b.WeightAt(time, out double right);
            double t = Math.Clamp((time - b.Start) / (a.Start + a.Length - b.Start), 0, 1);
            for (int i = 0; i < pairs.Length; i++)
            {
                var track = a.Tracks[i];
                var value = Blend(track.Source.Evaluate(left), b.Tracks[pairs[i]].Source.Evaluate(right), MixMode.Override, t);
                Write(output, track.Target, value, MixMode.Override, weight);
            }
        }

        private static void Write(Pose output, ChannelId id, AnimationValue value, MixMode mode, double weight)
        {
            if (!output.TryGet(id, out var current)) throw new ArgumentException("Missing baseline for " + id);
            if (current.Kind != value.Kind) throw new ArgumentException("Type mismatch on " + id);
            output[id] = Blend(current, value, mode, weight);
        }

        private static AnimationValue Blend(AnimationValue current, AnimationValue value, MixMode mode, double weight)
        {
            if (weight == 0) return current;
            if (weight == 1 && mode == MixMode.Override) return value;
            switch (value.Kind)
            {
                case ValueKind.Number:
                    double a = current.Number, b = value.Number;
                    double target = mode == MixMode.Add ? a + b : mode == MixMode.Multiply ? a * b : b;
                    return Check.Single((1 - weight) * a + weight * target);
                case ValueKind.Token:
                    return Check.Compare(weight, .5) >= 0 ? value : current;
                case ValueKind.Rotation:
                    var end = mode == MixMode.Add ? current.Rotation * value.Rotation : value.Rotation;
                    return Quaternion.Slerp(current.Rotation, end, (float)weight);
                default:
                    throw new InvalidOperationException("Unknown value kind.");
            }
        }
    }
}
