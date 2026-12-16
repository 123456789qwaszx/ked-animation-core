using Ked.Animation.Core;

namespace Ked.Animation.Authoring;

public enum TangentMode { Manual, Auto, Clamped, Linear, Flat }
public enum Handle { In, Out }

public sealed class EditableKey : DocumentItem
{
    public double Input { get; set; }
    public float Value { get; set; }
    public Interpolation Interpolation { get; set; } = Interpolation.Linear;
    public TangentMode InMode { get; set; }
    public TangentMode OutMode { get; set; }
    public double InSlope { get; set; }
    public double OutSlope { get; set; }
    public double InWeight { get; set; } = 1d / 3;
    public double OutWeight { get; set; } = 1d / 3;
    public bool Linked { get; set; }

    public void SetHandle(Handle side, double slope, double weight)
    {
        if (!Enum.IsDefined(side) || !double.IsFinite(slope) || !(weight >= 0 && weight <= 1))
            throw new ArgumentException("Invalid tangent handle.");
        if (Linked || side == Handle.In) { InMode = TangentMode.Manual; InSlope = slope; }
        if (Linked || side == Handle.Out) { OutMode = TangentMode.Manual; OutSlope = slope; }
        if (side == Handle.In) InWeight = weight;
        else OutWeight = weight;
    }
}

public sealed partial class CurveDocument
{
    public InfinityMode Before { get; set; }
    public InfinityMode After { get; set; }
    public List<EditableKey> Keys { get; set; } = [];

    public void Unify(string keyId, Handle master)
    {
        if (!Enum.IsDefined(master)) throw new ArgumentException("Unknown handle.");
        var key = Keys.Single(k => k.Id == keyId);
        var solved = Build().Keys.Single(k => k.Input == key.Input);
        key.Linked = true;
        key.SetHandle(master, master == Handle.In ? solved.InSlope : solved.OutSlope,
            master == Handle.In ? solved.InWeight : solved.OutWeight);
    }

    public FloatCurve Build()
    {
        var ordered = Keys.OrderBy(k => k.Input).ToArray();
        var output = new CurveKey[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
        {
            var key = ordered[i];
            var left = i == 0 ? null : ordered[i - 1];
            var right = i == ordered.Length - 1 ? null : ordered[i + 1];
            if (left != null && left.Input >= key.Input)
                throw new ArgumentException($"Duplicate input at {key.Id}");
            output[i] = new CurveKey(key.Input, key.Value, key.Interpolation,
                Slope(left, key, right, true), Slope(left, key, right, false), key.InWeight, key.OutWeight);
        }
        return new FloatCurve(output, Before, After);
    }

    private static double Slope(EditableKey? left, EditableKey key, EditableKey? right, bool incoming)
    {
        static double Secant(EditableKey a, EditableKey b) => ((double)b.Value - a.Value) / (b.Input - a.Input);
        var mode = incoming ? key.InMode : key.OutMode;
        if (mode == TangentMode.Manual) return incoming ? key.InSlope : key.OutSlope;
        if (mode == TangentMode.Flat || (left == null && right == null)) return 0;
        if (left == null) return Secant(key, right!);
        if (right == null) return Secant(left, key);
        double a = Secant(left, key), b = Secant(key, right);
        if (mode == TangentMode.Linear) return incoming ? a : b;
        if (mode == TangentMode.Auto) return Secant(left, right);
        if (mode != TangentMode.Clamped) throw new ArgumentException("Unknown tangent mode.");
        // Stop at extrema. Else keep both control points within the neighbouring value ranges.
        if (a * b <= 0) return 0;
        double limit = Math.Min(Math.Abs(a) / Math.Max(key.InWeight, double.Epsilon),
                                Math.Abs(b) / Math.Max(key.OutWeight, double.Epsilon));
        return Math.CopySign(Math.Min(Math.Abs(Secant(left, right)), limit), a);
    }

    public void Transform(IEnumerable<string> selection, double pivotInput = 0, float pivotValue = 0,
        double inputScale = 1, double valueScale = 1, double inputOffset = 0, double valueOffset = 0)
    {
        if (!(inputScale > 0) || !double.IsFinite(inputScale) || !double.IsFinite(valueScale))
            throw new ArgumentException("Input scale must be positive and both scales finite.");
        var ids = selection.ToHashSet(StringComparer.Ordinal);
        var changes = new List<(EditableKey key, double input, float value, double incoming, double outgoing)>();
        var inputs = new HashSet<double>();
        foreach (var key in Keys)
        {
            double input = key.Input;
            if (ids.Remove(key.Id))
            {
                input = pivotInput + (input - pivotInput) * inputScale + inputOffset;
                float value = (float)(pivotValue + ((double)key.Value - pivotValue) * valueScale + valueOffset);
                double factor = valueScale / inputScale;
                double incoming = key.InSlope * factor, outgoing = key.OutSlope * factor;
                if (!double.IsFinite(input) || !float.IsFinite(value) || !double.IsFinite(incoming) || !double.IsFinite(outgoing))
                    throw new ArgumentException($"Invalid transformed key {key.Id}");
                changes.Add((key, input, value, incoming, outgoing));
            }
            if (!inputs.Add(input)) throw new ArgumentException("The transform would merge keys.");
        }
        if (ids.Count != 0) throw new ArgumentException("Unknown selected key.");
        foreach (var (key, input, value, incoming, outgoing) in changes)
        {
            key.Input = input;
            key.Value = value;
            key.InSlope = incoming;
            key.OutSlope = outgoing;
        }
        Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
    }
}
