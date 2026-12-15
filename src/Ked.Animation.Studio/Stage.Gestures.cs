using Vector = Avalonia.Vector;
using System.Numerics;
using Avalonia;
using Avalonia.Input;
using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    internal enum Tool { Move, Rotate, Scale, Pivot, Pan }
    private readonly List<(Tool Tool, Point Position)> handles = [];
    private Point start, pivot;
    private Vector pan, panStart;
    private Matrix3x2 inverse, localInverse;
    private Matrix4x4 local;
    private Tool tool;
    private IPointer? pointer;
    public bool Busy => pointer != null;
    public bool PivotMode { get; set; }
    public bool ParentAxes { get; set; }
    public bool Ghosts { get; set; }
    public bool Trail { get; set; }
    public float Zoom => zoom;
    internal Point HandleAt(Tool kind) => handles.First(h => h.Tool == kind).Position;
    private Point Center => new Point(Bounds.Width / 2, Bounds.Height / 2) + pan;

    public void Fit() { zoom = 1; pan = default; InvalidateVisual(); }

    public void Cancel()
    {
        var old = pointer;
        pointer = null;
        S.CancelPreview();
        old?.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (Busy || (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed)) return;
        Focus();
        start = e.GetPosition(this);
        if (props.IsMiddleButtonPressed)
        {
            tool = Tool.Pan;
            panStart = pan;
        }
        else
        {
            var picked = handles.Where(h => ((Vector)(h.Position - start)).Length < 10).OrderBy(h => ((Vector)(h.Position - start)).Length).FirstOrDefault();
            tool = picked.Tool;
            if (tool == Tool.Move)
            {
                var point = (start - Center) / scale;
                var stack = hits.Where(h => Contains(h, new((float)point.X, (float)point.Y))).Reverse().ToArray();
                if (stack.Length == 0) return;
                int index = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? (Array.FindIndex(stack, h => h.Id == S.NodeId) + 1) % stack.Length : 0;
                S.Select(stack[index].Id);
            }
            if (S.Player.Playing) S.Seek(S.Snap(S.Time));
            Host.Refresh();
            local = S.Player.Frame[S.NodeId].Local;
            var localPlane = new Matrix3x2(local.M11, local.M12, local.M21, local.M22, 0, 0);
            if (!Matrix3x2.Invert(ParentPlane(), out inverse) ||
                tool == Tool.Pivot && !Matrix3x2.Invert(localPlane, out localInverse))
            {
                Host.Notify("축이 겹쳐 화면 좌표를 변환할 수 없습니다. 배율과 회전을 확인하세요.", true);
                return;
            }
        }
        pointer = e.Pointer;
        pointer.Capture(this);
        e.Handled = true;
    }

    private Action<AnimationDocument>? ChangeAt(Point end, KeyModifiers modifiers)
    {
        if (tool == Tool.Pan || ((Vector)(end - start)).Length < 2) return null;
        bool snap = modifiers.HasFlag(KeyModifiers.Shift);
        static Vector2 Axis(Vector2 v) => Math.Abs(v.X) > Math.Abs(v.Y) ? new(v.X, 0) : new(0, v.Y);
        Vector2 Plane(Vector d) => new((float)d.X / scale, (float)-d.Y / scale);
        Vector2 Parent(Vector2 d) => Vector2.TransformNormal(d, inverse);
        var values = new Dictionary<string, float>();
        void Add(string key, float delta) => values[key] = S.Original(key) + delta;
        if (tool is Tool.Rotate or Tool.Scale)
        {
            Vector2 a = Parent(Plane(start - pivot)), b = Parent(Plane(end - pivot));
            if (a.Length() < .001f || b.Length() < .001f) return null;
            if (tool == Tool.Rotate)
            {
                float angle = MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)) * 180 / MathF.PI;
                Add("rotation.z", snap ? MathF.Round(angle / 15) * 15 : angle);
            }
            else
            {
                float ratio = b.Length() / a.Length();
                if (snap) ratio = Math.Max(.1f, MathF.Round(ratio * 10) / 10);
                values["scale.x"] = S.Original("scale.x") * ratio;
                values["scale.y"] = S.Original("scale.y") * ratio;
            }
        }
        else
        {
            var raw = Plane(end - start);
            var delta = Parent(snap && !ParentAxes ? Axis(raw) : raw);
            if (snap && ParentAxes) delta = Axis(delta);
            if (tool == Tool.Pivot)
            {
                var shift = Vector2.TransformNormal(delta, localInverse);
                Add("pivot.x", shift.X); Add("pivot.y", shift.Y);
                // Keep T(-pivot) * A * T(pivot + position) invariant, including tilted nodes.
                var compensation = Vector3.TransformNormal(new Vector3(shift, 0), local) - new Vector3(shift, 0);
                delta = new(compensation.X, compensation.Y);
                Add("position.z", compensation.Z);
            }
            Add("position.x", delta.X); Add("position.y", delta.Y);
        }
        return d => S.Transform(d, values);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer != e.Pointer) return;
        var end = e.GetPosition(this);
        if (tool == Tool.Pan) { pan = panStart + (end - start); InvalidateVisual(); }
        else Host.Preview(ChangeAt(end, e.KeyModifiers));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        var change = ChangeAt(e.GetPosition(this), e.KeyModifiers);
        Cancel();
        if (change != null) Host.Change(() => S.Edit(change));
        else Host.Refresh();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (!Busy) return;
        pointer = null;
        Cancel();
        Host.Sample();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Busy) return;
        float next = Math.Clamp(zoom * (e.Delta.Y > 0 ? 1.15f : 1 / 1.15f), .3f, 6);
        pan += (e.GetPosition(this) - Center) * (1 - next / zoom);
        zoom = next;
        Host.Sample();
        e.Handled = true;
    }
}
