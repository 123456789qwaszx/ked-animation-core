#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    public enum Interpolation { Step, Linear, Cubic }
    public enum InfinityMode { Hold, Linear, Cycle, CycleOffset, Oscillate }

    /// <summary>Slopes are value per input unit. Weights are fractions of the adjacent input interval.</summary>
    public readonly struct CurveKey
    {
        public double Input { get; }
        public float Value { get; }
        public Interpolation Mode { get; }
        public double InSlope { get; }
        public double OutSlope { get; }
        public double InWeight { get; }
        public double OutWeight { get; }

        internal CurveKey At(double input) =>
            new CurveKey(input, Value, Mode, InSlope, OutSlope, InWeight, OutWeight);

        public CurveKey(double input, float value, Interpolation mode = Interpolation.Linear,
            double inSlope = 0, double outSlope = 0, double inWeight = 1d / 3, double outWeight = 1d / 3)
        {
            Input = Check.Finite(input, nameof(input));
            Check.Finite(value, nameof(value));
            Value = value;
            Mode = Check.Mode(mode);
            InSlope = Check.Finite(inSlope, nameof(inSlope));
            OutSlope = Check.Finite(outSlope, nameof(outSlope));
            Check.Unit(inWeight, nameof(inWeight));
            Check.Unit(outWeight, nameof(outWeight));
            InWeight = inWeight;
            OutWeight = outWeight;
        }
    }

    public sealed class FloatCurve
    {
        private readonly CurveKey[] keys;
        public IReadOnlyList<CurveKey> Keys { get; }
        public InfinityMode Before { get; }
        public InfinityMode After { get; }
        public double First => keys[0].Input;
        public double Last => keys[keys.Length - 1].Input;

        public FloatCurve(IEnumerable<CurveKey> keys, InfinityMode before = InfinityMode.Hold,
            InfinityMode after = InfinityMode.Hold)
        {
            this.keys = Check.Copy(keys);
            if (this.keys.Length == 0) throw new ArgumentException("Empty curve.", nameof(keys));
            for (int i = 1; i < this.keys.Length; i++)
            {
                if (this.keys[i].Input <= this.keys[i - 1].Input)
                    throw new ArgumentException("Key inputs must increase strictly.", nameof(keys));
            }
            Check.Finite(Last - First, nameof(keys));
            Keys = Array.AsReadOnly(this.keys);
            Before = Check.Mode(before);
            After = Check.Mode(after);
        }

        public float Evaluate(double input)
        {
            Check.Finite(input, nameof(input));
            if (keys.Length == 1) return keys[0].Value;
            double offset = 0;
            if (Check.Compare(input, First) == 0) return keys[0].Value;
            if (Check.Compare(input, Last) == 0) return keys[keys.Length - 1].Value;
            if (input < First || input > Last)
            {
                bool left = input < First;
                var end = left ? keys[0] : keys[keys.Length - 1];
                var mode = left ? Before : After;
                if (mode == InfinityMode.Hold) return end.Value;
                if (mode == InfinityMode.Linear)
                    return Check.Single(end.Value + (input - end.Input) * (left ? end.InSlope : end.OutSlope));

                double length = Last - First;
                double phase = Check.Finite((input - First) / length, nameof(input));
                if (Check.Compare(phase, Math.Round(phase)) == 0) phase = Math.Round(phase);
                double cycle = Math.Floor(phase);
                double fraction = phase - cycle;
                if (mode == InfinityMode.Oscillate && cycle % 2 != 0) fraction = 1 - fraction;
                if (mode == InfinityMode.CycleOffset)
                    offset = cycle * ((double)keys[keys.Length - 1].Value - keys[0].Value);
                input = First + length * fraction;
            }
            if (input <= First) return Check.Single(keys[0].Value + offset);
            if (input >= Last) return Check.Single(keys[keys.Length - 1].Value + offset);

            int lo = 0, hi = keys.Length - 1;
            while (lo + 1 < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (Check.Compare(keys[mid].Input, input) <= 0) lo = mid;
                else hi = mid;
            }
            return Check.Single(Segment(keys[lo], keys[hi], input) + offset);
        }

        private static double Segment(in CurveKey a, in CurveKey b, double x)
        {
            if (a.Mode == Interpolation.Step || x <= a.Input) return a.Value;
            double dt = b.Input - a.Input;
            double t = (x - a.Input) / dt;
            if (a.Mode == Interpolation.Linear) return a.Value + ((double)b.Value - a.Value) * t;

            t = SolveParameter(t, a.OutWeight, b.InWeight);
            return Bezier(a.Value, a.Value + dt * a.OutWeight * a.OutSlope,
                b.Value - dt * b.InWeight * b.InSlope, b.Value, t);
        }

        // Both the evaluator and shape-preserving editor must invert the same time polynomial.
        internal static double SolveParameter(double t, double outWeight, double inWeight)
        {
            if (outWeight == 1d / 3 && inWeight == 1d / 3) return t;
            double low = 0, high = 1;
            for (int i = 0; i < 48; i++)
            {
                double u = (low + high) * 0.5;
                double bx = Bezier(0, outWeight, 1 - inWeight, 1, u);
                if (bx == t) return u;
                if (bx < t) low = u;
                else high = u;
            }
            return (low + high) * 0.5;
        }

        private static double Bezier(double a, double b, double c, double d, double t)
        {
            double s = 1 - t;
            return s * s * (s * a + 3 * t * b) + t * t * (3 * s * c + t * d);
        }
    }
}
