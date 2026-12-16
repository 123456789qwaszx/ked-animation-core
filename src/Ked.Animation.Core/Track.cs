#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ked.Animation.Core
{
    public enum MixMode { Override, Add, Multiply }

    public readonly struct ValueKey
    {
        public double Time { get; }
        public AnimationValue Value { get; }
        public ValueKey(double time, AnimationValue value)
        {
            Time = Check.Finite(time, nameof(time));
            Value = value;
        }
    }

    /// <summary>A single typed curve connected to an asset-local attribute.</summary>
    public sealed class Track
    {
        private readonly ValueKey[] keys;
        public ChannelId Id { get; }
        public MixMode Mode { get; }
        public ValueKind Kind { get; }
        public FloatCurve? Curve { get; }
        public IReadOnlyList<ValueKey> Keys { get; }
        public double First => Curve?.First ?? keys[0].Time;
        public double Last => Curve?.Last ?? keys[keys.Length - 1].Time;

        public Track(ChannelId id, FloatCurve curve, MixMode mode = MixMode.Override)
        {
            id.Validate();
            Id = id;
            Mode = Check.Mode(mode);
            Curve = curve ?? throw new ArgumentNullException(nameof(curve));
            keys = Array.Empty<ValueKey>();
            Keys = Array.AsReadOnly(keys);
        }

        /// <summary>Tokens hold the preceding key. Rotations take the shortest spherical arc.</summary>
        public Track(ChannelId id, IEnumerable<ValueKey> keys, MixMode mode = MixMode.Override)
        {
            id.Validate();
            Id = id;
            Mode = Check.Mode(mode);
            this.keys = Check.Copy(keys);
            Keys = Array.AsReadOnly(this.keys);
            if (this.keys.Length == 0) throw new ArgumentException("Empty track.", nameof(keys));
            Kind = this.keys[0].Value.Kind;
            if (Kind == ValueKind.Number) throw new ArgumentException("Use a FloatCurve for numbers.");
            if (mode == MixMode.Multiply || (Kind == ValueKind.Token && mode != MixMode.Override))
                throw new ArgumentException("Unsupported composition for " + id);
            for (int i = 0; i < this.keys.Length; i++)
            {
                if (this.keys[i].Value.Kind != Kind || (i > 0 && this.keys[i].Time <= this.keys[i - 1].Time))
                    throw new ArgumentException("Mixed types or unordered key times for " + id);
            }
        }

        internal Track SnapEndpoints(double duration)
        {
            if (Check.SnapEnd(First, duration) == First && Check.SnapEnd(Last, duration) == Last)
                return this;
            if (Curve != null)
            {
                var copy = Check.Copy(Curve.Keys);
                for (int i = 0; i < copy.Length; i++)
                    copy[i] = copy[i].At(Check.SnapEnd(copy[i].Input, duration));
                return new Track(Id, new FloatCurve(copy, Curve.Before, Curve.After), Mode);
            }
            var values = new ValueKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                values[i] = new ValueKey(Check.SnapEnd(keys[i].Time, duration), keys[i].Value);
            return new Track(Id, values, Mode);
        }

        public AnimationValue Evaluate(double time)
        {
            if (Curve != null) return Curve.Evaluate(time);
            Check.Finite(time, nameof(time));
            if (time <= First) return keys[0].Value;
            if (Check.Compare(time, Last) >= 0) return keys[keys.Length - 1].Value;
            int left = 0, right = keys.Length - 1;
            while (left + 1 < right)
            {
                int mid = left + ((right - left) >> 1);
                if (Check.Compare(keys[mid].Time, time) <= 0) left = mid;
                else right = mid;
            }
            ValueKey a = keys[left], b = keys[right];
            if (Kind == ValueKind.Token || time <= a.Time) return a.Value;
            float fraction = (float)((time - a.Time) / (b.Time - a.Time));
            return Quaternion.Slerp(a.Value.Rotation, b.Value.Rotation, fraction);
        }
    }
}
