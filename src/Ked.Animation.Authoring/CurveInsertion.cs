using Ked.Animation.Core;

namespace Ked.Animation.Authoring;

public sealed partial class CurveDocument
{
    private readonly record struct Point(double X, double Y)
    {
        public Point Lerp(Point b, double t) => new(X + (b.X - X) * t, Y + (b.Y - Y) * t);
    }

    /// <summary>Split an existing segment without smoothing adjacent automatic handles again.</summary>
    public EditableKey InsertPreserving(double input)
    {
        var curve = Build();
        if (!(input > curve.First && input < curve.Last) || Keys.Any(k => k.Input == input))
            throw new ArgumentException("Insert between two distinct keys.", nameof(input));
        var sorted = Keys.OrderBy(k => k.Input).ToArray();
        int i = Array.FindIndex(sorted, k => k.Input > input) - 1;
        var left = curve.Keys[i];
        var right = curve.Keys[i + 1];
        var key = new EditableKey { Input = input, Value = curve.Evaluate(input), Interpolation = left.Mode };
        double outWeight = left.OutWeight, inWeight = right.InWeight;
        if (left.Mode == Interpolation.Cubic)
        {
            double span = right.Input - left.Input;
            double x = (input - left.Input) / span;
            var p0 = new Point(0, left.Value);
            var p1 = new Point(left.OutWeight, left.Value + span * left.OutWeight * left.OutSlope);
            var p2 = new Point(1 - right.InWeight, right.Value - span * right.InWeight * right.InSlope);
            var p3 = new Point(1, right.Value);
            // Subdivide the time coordinate as well as the value coordinate.
            double u = FloatCurve.SolveParameter(x, left.OutWeight, right.InWeight);
            var a = p0.Lerp(p1, u);
            var b = p1.Lerp(p2, u);
            var c = p2.Lerp(p3, u);
            var d = a.Lerp(b, u);
            var e = b.Lerp(c, u);
            var split = d.Lerp(e, u);
            outWeight = Ratio(a.X, x);
            inWeight = Ratio(1 - c.X, 1 - x);
            key.InWeight = Ratio(split.X - d.X, x);
            key.OutWeight = Ratio(e.X - split.X, 1 - x);
            key.InSlope = SlopeBetween(d, split, span);
            key.OutSlope = SlopeBetween(split, e, span);
        }
        // All representability checks finish before the first mutation.
        Freeze(sorted[i], left);
        Freeze(sorted[i + 1], right);
        sorted[i].OutWeight = outWeight;
        sorted[i + 1].InWeight = inWeight;
        Keys.Add(key);
        Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
        return key;
    }

    private static double Ratio(double length, double width)
    {
        double ratio = length / width;
        if (!(ratio >= -1e-12 && ratio <= 1 + 1e-12))
            throw new InvalidOperationException("The split would require handles outside the segment.");
        return Math.Clamp(ratio, 0, 1);
    }

    private static double SlopeBetween(Point a, Point b, double width)
    {
        if (a == b) return 0;
        double slope = (b.Y - a.Y) / ((b.X - a.X) * width);
        if (!double.IsFinite(slope))
            throw new InvalidOperationException("A vertical handle cannot be represented as a finite slope.");
        return slope;
    }

    private static void Freeze(EditableKey edit, CurveKey key)
    {
        edit.InMode = edit.OutMode = TangentMode.Manual;
        edit.InSlope = key.InSlope;
        edit.OutSlope = key.OutSlope;
        if (edit.InSlope != edit.OutSlope) edit.Linked = false;
    }
}
