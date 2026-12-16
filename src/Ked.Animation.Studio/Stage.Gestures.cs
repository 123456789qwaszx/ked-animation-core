using Vector = Avalonia.Vector;
using System.Numerics;
using Avalonia;
using Avalonia.Input;
using Ked.Animation.Authoring;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    internal enum Tool { Free, Select, Move, Rotate, Scale, Pivot, Pan, MoveX, MoveY, ScaleX, ScaleY, Uniform, Turn }
    internal Tool Mode
    {
        get;
        set
        {
            if (field != value) handles.Clear();
            field = value;
        }
    }
    private Point start, pivot;
    private Vector pan, panStart, dragAxis;
    private Matrix3x2 inverse, plane;
    public bool SnapEnabled { get; set; }
    private Tool tool;
    private IPointer? pointer;
    public bool Busy => pointer != null;
    public bool ParentAxes { get; set; }
    public bool Ghosts { get; set; }
    public bool Trail { get; set; }
    public float Zoom => zoom;
    private Point Center => new Point(Bounds.Width / 2, Bounds.Height / 2) + pan;
    private float lastAngle;
    private int turns;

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
        if (Busy || S.Arranging) return;
        var props = e.GetCurrentPoint(this).Properties;
        Focus();
        start = e.GetPosition(this);
        if (props.IsRightButtonPressed)
        {
            OpenStack(start);
            e.Handled = true;
            return;
        }
        if (props.IsMiddleButtonPressed)
        {
            tool = Tool.Pan;
            panStart = pan;
        }
        else if (props.IsLeftButtonPressed)
        {
            e.Handled = true;
            if (!BeginTransform(e.KeyModifiers)) return;
            if (S.Player.Playing) S.Seek(S.Snap(S.Time));
            Host.Refresh();
            if (S.SelectedIds.Any(S.Locked.Contains))
            {
                Host.Notify("잠긴 대상을 선택에서 빼거나 잠금을 해제하세요.", true);
                return;
            }
            plane = ParentPlane();
            if (!Matrix3x2.Invert(plane, out inverse))
            {
                Host.Notify("축이 겹쳐 화면 좌표를 변환할 수 없습니다. 배율과 회전을 확인하세요.", true);
                return;
            }
            var origin = S.Pivot(S.NodeId);
            pivot = Center + new Vector(origin.X * scale, -origin.Y * scale);
            if (tool is Tool.ScaleX or Tool.ScaleY) dragAxis = (HandleAt(tool) - handleCenter) / Arm;
            if (((Vector)(start - pivot)).Length < 8)
            {
                if (tool == Tool.Rotate) tool = Tool.Turn;
                if (tool == Tool.Scale) tool = Tool.Uniform;
            }
            lastAngle = 0;
            turns = 0;
        }
        else return;
        pointer = e.Pointer;
        pointer.Capture(this);
        e.Handled = true;
    }

    private Vector2 Plane(Vector d) => new((float)d.X / scale, (float)-d.Y / scale);
    private Vector2 InParent(Vector2 d) => Vector2.TransformNormal(d, inverse);

    private float Rotation(Point end)
    {
        if (tool == Tool.Turn) return (float)(end.X - start.X);
        Vector2 a = InParent(Plane(start - pivot)), b = InParent(Plane(end - pivot));
        if (b.Length() < .001f) return lastAngle + turns * 360;
        float angle = MathF.Atan2(a.X * b.Y - a.Y * b.X, Vector2.Dot(a, b)) * 180 / MathF.PI;
        if (angle - lastAngle > 180) turns--;
        if (angle - lastAngle < -180) turns++;
        lastAngle = angle;
        return angle + turns * 360;
    }

    private Action<AnimationDocument>? ChangeAt(Point end, KeyModifiers modifiers)
    {
        var delta = (Vector)(end - start);
        if (tool == Tool.Pan || (delta.Length < 2 && turns == 0)) return null;
        bool shift = modifiers.HasFlag(KeyModifiers.Shift);
        if (tool is Tool.Rotate or Tool.Turn)
        {
            float angle = Rotation(end);
            if (shift) angle = MathF.Round(angle / 15) * 15;
            return d => S.RotateSelection(d, angle);
        }
        if (tool is Tool.Scale or Tool.ScaleX or Tool.ScaleY or Tool.Uniform)
        {
            float ratio = tool switch
            {
                Tool.ScaleX or Tool.ScaleY => 1 + (float)(delta.X * dragAxis.X + delta.Y * dragAxis.Y) / Arm,
                Tool.Uniform => 1 + (float)(delta.X - delta.Y) / 120,
                _ => InParent(Plane(end - pivot)).Length() / InParent(Plane(start - pivot)).Length()
            };
            if (shift) ratio = MathF.Round(ratio * 10) / 10;
            ratio = Math.Max(shift ? .1f : .001f, ratio);
            return d => S.ScaleSelection(d, tool == Tool.ScaleY ? 1 : ratio, tool == Tool.ScaleX ? 1 : ratio);
        }

        var screen = Plane(delta);
        bool constrained = shift || tool is Tool.MoveX or Tool.MoveY;
        if (constrained)
        {
            var v = ParentAxes ? InParent(screen) : screen;
            bool x = tool == Tool.MoveX || tool != Tool.MoveY && Math.Abs(v.X) > Math.Abs(v.Y);
            var axis = x ? new Vector2(v.X, 0) : new Vector2(0, v.Y);
            screen = ParentAxes ? Vector2.TransformNormal(axis, plane) : axis;
        }
        if (tool == Tool.Pivot) return d => S.MovePivot(d, S.NodeId, screen);
        return d => S.MoveSelection(d, screen, SnapEnabled, constrainToDrag: constrained);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer != e.Pointer) return;
        var end = e.GetPosition(this);
        if (tool == Tool.Pan) { pan = panStart + (end - start); InvalidateVisual(); }
        else
        {
            Host.Preview(ChangeAt(end, e.KeyModifiers), poseOnly: true);
            if (S.Previewing)
            {
                float Diff(string name) => S.Number(name) - S.Original(name);
                string delta = tool switch
                {
                    Tool.Rotate or Tool.Turn => $"회전 Z   {Diff("rotation.z"):+0.##;-0.##;0}°",
                    Tool.Scale or Tool.ScaleX or Tool.ScaleY or Tool.Uniform =>
                        $"배율   X {S.Number("scale.x"):0.#%}   Y {S.Number("scale.y"):0.#%}",
                    Tool.Pivot => $"피벗   ΔX {Diff("pivot.x"):0.##}   ΔY {Diff("pivot.y"):0.##}",
                    _ => $"위치   ΔX {Diff("position.x"):0.##}   ΔY {Diff("position.y"):0.##}"
                };
                Host.Notify($"{S.Selected.Name}   ·   {delta}   ·   Esc 취소");
            }
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        var change = ChangeAt(e.GetPosition(this), e.KeyModifiers);
        Cancel();
        if (change != null) Host.Change(() => S.EditMotion(change));
        else Host.Refresh();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (!Busy) return;
        pointer = null;
        S.CancelPreview();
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
