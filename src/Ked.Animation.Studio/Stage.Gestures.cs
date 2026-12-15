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
    private Matrix3x2 inverse, plane;
    public bool SnapEnabled { get; set; }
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
                var ids = controlHits.Where(h => h.Contains(start))
                    .OrderBy(h => ((Vector)(h.Point - start)).Length).Select(h => h.Id).Concat(stack.Select(h => h.Id)).Distinct().ToArray();
                if (ids.Length == 0) return;
                int index = e.KeyModifiers.HasFlag(KeyModifiers.Alt) ? (Array.IndexOf(ids, S.NodeId) + 1) % ids.Length : 0;
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
                {
                    S.Select(ids[index], true);
                    Host.Refresh();
                    e.Handled = true;
                    return;
                }
                if (!S.Includes(ids[index])) S.Select(ids[index]);
            }
            if (S.Player.Playing) S.Seek(S.Snap(S.Time));
            Host.Refresh();
            plane = ParentPlane();
            if (!Matrix3x2.Invert(plane, out inverse))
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
            var screen = Vector2.TransformNormal(delta, plane);
            if (tool == Tool.Pivot) return d => S.MovePivot(d, S.NodeId, screen);
            return d => S.MoveSelection(d, screen, SnapEnabled);
        }
        return d =>
        {
            S.RequireAllWritable();
            foreach (var id in S.SelectedIds.Where(id => !S.HasSelectedParent(id)))
            {
                var next = new Dictionary<string, float>();
                foreach (var (prop, value) in values)
                {
                    float old = S.Original(prop);
                    next[prop] = prop == "rotation.z" ? S.Original(id, prop) + (value - old)
                        : old == 0 ? S.Original(id, prop) : S.Original(id, prop) * (value / old);
                }
                S.ApplyValues(d, id, next);
            }
        };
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
