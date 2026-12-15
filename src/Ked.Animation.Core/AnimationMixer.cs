using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ked.Animation.Core
{
    /// <summary>Ordered layers are evaluated against the original pose on every call.</summary>
    public static class AnimationMixer
    {
        public static void Evaluate(Pose baseline, IReadOnlyList<AnimationLayer> layers, double time, Pose output)
        {
            if (layers == null) throw new ArgumentNullException(nameof(layers));
            Check.Finite(time, nameof(time));
            Reset(baseline, output);
            for (int i = 0; i < layers.Count; i++)
            {
                var layer = layers[i] ?? throw new ArgumentException("Null layer.");
                double weight = layer.WeightAt(time, out double localTime);
                if (weight <= 0) continue;
                var tracks = layer.Clip.Tracks;
                for (int k = 0; k < tracks.Count; k++)
                {
                    var track = tracks[k];
                    if (layer.Includes(track.Id))
                        Write(output, track, localTime, layer.Mode ?? track.Mode, weight);
                }
            }
        }

        public static void Evaluate(Pose baseline, AnimationClip clip, double localTime, Pose output)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            Check.Finite(localTime, nameof(localTime));
            Reset(baseline, output);
            for (int i = 0; i < clip.Tracks.Count; i++)
            {
                var track = clip.Tracks[i];
                Write(output, track, localTime, track.Mode, 1);
            }
        }

        private static void Reset(Pose baseline, Pose output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (ReferenceEquals(baseline, output))
                throw new ArgumentException("The baseline must be distinct from the output.");
            output.CopyFrom(baseline);
        }

        private static void Write(Pose output, Track track, double time, MixMode mode, double weight)
        {
            if (!output.TryGet(track.Id, out var current))
                throw new ArgumentException("Missing baseline for " + track.Id);
            if (current.Kind != track.Kind) throw new ArgumentException("Type mismatch on " + track.Id);
            var value = track.Evaluate(time);
            switch (track.Kind)
            {
                case ValueKind.Number:
                    double a = current.Number, b = value.Number;
                    double target = mode == MixMode.Add ? a + b : mode == MixMode.Multiply ? a * b : b;
                    output[track.Id] = Check.Single(weight >= 1 ? target : (1 - weight) * a + weight * target);
                    break;
                case ValueKind.Token:
                    if (Check.Compare(weight, .5) >= 0) output[track.Id] = value;
                    break;
                case ValueKind.Rotation:
                    var end = mode == MixMode.Add ? current.Rotation * value.Rotation : value.Rotation;
                    output[track.Id] = Quaternion.Slerp(current.Rotation, end, (float)weight);
                    break;
            }
        }
    }
}
