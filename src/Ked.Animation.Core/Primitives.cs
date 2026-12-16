#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace Ked.Animation.Core
{
    internal static class Check
    {
        // Treat arithmetic noise at a loop seam as the seam itself.
        internal static int Compare(double a, double b)
        {
            if (a == b) return 0;
            double tolerance = Math.Max(1e-12, Math.Max(Math.Abs(a), Math.Abs(b)) * 1e-15);
            return Math.Abs(a - b) <= tolerance ? 0 : a.CompareTo(b);
        }

        internal static double SnapEnd(double time, double duration)
        {
            if (Compare(time, 0) == 0) return 0;
            if (Compare(time, duration) == 0) return duration;
            return time;
        }

        public static string Name(string s, string argument)
        {
            if (string.IsNullOrWhiteSpace(s)) throw new ArgumentException("Expected a nonempty name.", argument);
            return s;
        }

        public static double Finite(double x, string argument)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) throw new ArgumentOutOfRangeException(argument);
            return x;
        }

        public static float Single(double x)
        {
            if (double.IsNaN(x) || x < -float.MaxValue || x > float.MaxValue)
                throw new ArithmeticException("The animation result cannot be represented as a finite float.");
            return (float)x;
        }

        public static void Unit(double x, string argument)
        {
            if (!(x >= 0 && x <= 1)) throw new ArgumentOutOfRangeException(argument);
        }

        public static T Mode<T>(T value) where T : struct, Enum
        {
            if (!Enum.IsDefined(typeof(T), value)) throw new ArgumentOutOfRangeException(typeof(T).Name);
            return value;
        }

        public static Quaternion Rotation(Quaternion q)
        {
            float length = q.LengthSquared();
            if (!(length > 1e-20f && length < float.PositiveInfinity))
                throw new ArgumentException("Expected a finite, nonzero rotation.", nameof(q));
            return Quaternion.Normalize(q);
        }

        public static T[] Copy<T>(IEnumerable<T> source) =>
            new List<T>(source ?? throw new ArgumentNullException(nameof(source))).ToArray();
    }

    /// <summary>Stable asset-local node and attribute names. No scene references.</summary>
    public readonly struct ChannelId : IEquatable<ChannelId>
    {
        public string Node { get; }
        public string Property { get; }

        public ChannelId(string node, string property)
        {
            Node = Check.Name(node, nameof(node));
            Property = Check.Name(property, nameof(property));
        }

        internal void Validate()
        {
            if (Node == null || Property == null) throw new ArgumentException("Uninitialized channel id.");
        }

        public bool Equals(ChannelId other) => Node == other.Node && Property == other.Property;
        public override bool Equals(object? obj) => obj is ChannelId other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Node, Property);
        public override string ToString() => Node + "." + Property;
        public static bool operator ==(ChannelId a, ChannelId b) => a.Equals(b);
        public static bool operator !=(ChannelId a, ChannelId b) => !a.Equals(b);
    }

    public enum ValueKind { Number, Token, Rotation }

    public readonly struct AnimationValue : IEquatable<AnimationValue>
    {
        private readonly float number;
        private readonly string? token;
        private readonly Quaternion rotation;
        public ValueKind Kind { get; }
        public float Number => Kind == ValueKind.Number ? number : throw WrongKind();
        public string Token => Kind == ValueKind.Token ? token! : throw WrongKind();
        public Quaternion Rotation => Kind == ValueKind.Rotation ? rotation : throw WrongKind();

        private AnimationValue(float value) : this()
        {
            Check.Finite(value, nameof(value));
            number = value;
        }

        private AnimationValue(string value) : this()
        {
            Kind = ValueKind.Token;
            token = value ?? throw new ArgumentNullException(nameof(value));
        }

        private AnimationValue(Quaternion value) : this()
        {
            Kind = ValueKind.Rotation;
            rotation = Check.Rotation(value);
        }

        private InvalidOperationException WrongKind() => new InvalidOperationException("Actual value type is " + Kind);
        public static implicit operator AnimationValue(float value) => new AnimationValue(value);
        public static implicit operator AnimationValue(string value) => new AnimationValue(value);
        public static implicit operator AnimationValue(Quaternion value) => new AnimationValue(value);
        public bool Equals(AnimationValue other) =>
            Kind == other.Kind && number == other.number && token == other.token && rotation == other.rotation;
        public override bool Equals(object? obj) => obj is AnimationValue other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Kind, number, token, rotation);
    }
}
