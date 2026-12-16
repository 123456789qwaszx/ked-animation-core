using Avalonia;
using Avalonia.Input;
using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Timeline(MainWindow host) : Surface(host)
{
    private const float Left = 166, Top = 47;
    private const string Accent = "#62e4c6", Muted = "#a7b6ca", Coral = "#ff997d";
    private sealed record Target(string Property, string[] Ids, double Time, SKPoint Point, Handle? Side = null, double Interval = 0);
    private sealed record Lane(string Property, float Center);
    private readonly List<Target> targets = [];
    private readonly List<Lane> lanes = [];
    public bool Graph { get; set; }
    public bool Compare { get; set; }
    public bool PinTime { get; set; } = true;
    private float row = 28;
    private int scroll;
    private double zoom = 1, origin;
    private double Span => S.Duration / zoom;
    private double Right => Bounds.Width - 28;
    private float X(double t) => Left + (float)((Right - Left) * (t - origin) / Span);
    private double Seconds(double x) => origin + (x - Left) / (Right - Left) * Span;
    private float high, low, bottom, valueZoom = 1, valuePan;
    private float Y(double value) => Top + 16 + (float)((high - value) / (high - low) * (bottom - Top - 16));
    private float Value(double y) => high - (float)((y - Top - 16) / (bottom - Top - 16) * (high - low));
    private Target? drag;
    private IPointer? pointer;
    private Point start, current;
    private bool scrub, box, pan, extend;
    private double startOrigin;
    private float startPan;
    private string? viewChannel;
    public bool Busy => pointer != null;
    internal float RowY(string property) => lanes.Single(l => l.Property == property).Center;
    internal Point At(double seconds, double y) => new(X(seconds), y);
    internal Point HandlePoint(Handle side)
    {
        var t = targets.First(t => t.Side == side);
        return new(t.Point.X, t.Point.Y);
    }

    public void Fit()
    {
        zoom = 1; origin = 0; scroll = 0;
        valueZoom = 1; valuePan = 0;
        InvalidateVisual();
    }

    public void FrameSelection()
    {
        var keys = S.Keys().Where(k => S.Selection.Contains(k.Id)).ToArray();
        if (keys.Length == 0) { Fit(); return; }
        double a = keys.Min(k => k.Time), b = keys.Max(k => k.Time);
        zoom = Math.Max(1, S.Duration / Math.Max(10d / S.Fps, (b - a) * 1.25));
        origin = (a + b - Span) / 2;
        valueZoom = 1; valuePan = 0;
        InvalidateVisual();
    }

    public void Cancel()
    {
        var p = pointer;
        pointer = null;
        drag = null;
        scrub = box = pan = false;
        S.CancelPreview();
        p?.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var props = e.GetCurrentPoint(this).Properties;
        if (Busy || (!props.IsLeftButtonPressed && !props.IsMiddleButtonPressed)) return;
        Focus();
        if (S.Player.Playing) S.Seek(S.Snap(S.Time));
        start = current = e.GetPosition(this);
        extend = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (props.IsMiddleButtonPressed)
        {
            pan = true;
            startOrigin = origin;
            startPan = valuePan;
        }
        else if (start.X < Left - 10)
        {
            var lane = lanes.FirstOrDefault(l => Math.Abs(l.Center - start.Y) <= row / 2);
            if (lane != null)
            {
                if (lane.Property.Length != 0) S.ActivateProperty(lane.Property);
                S.SelectKeys(S.Keys().Where(k => lane.Property == "" || k.Property == lane.Property).Select(k => k.Id), extend);
                Host.Refresh();
            }
            return;
        }
        else if (start.Y < Top)
        {
            scrub = true;
            S.Seek(S.Snap(Seconds(start.X)));
        }
        else
        {
            drag = targets.AsEnumerable().Reverse().Where(t => Math.Abs(t.Point.X - start.X) <= 8 && Math.Abs(t.Point.Y - start.Y) <= (t.Property == "sprite" ? row / 2 : 8))
                .MinBy(t => Math.Pow(t.Point.X - start.X, 2) + Math.Pow(t.Point.Y - start.Y, 2));
            if (drag == null && lanes.Any(l => l.Property == "sprite" && Math.Abs(l.Center - start.Y) < row / 2)
                && start.X >= Left && start.X <= Right)
            {
                var cell = S.KeyDocument.Track(S.NodeId, "sprite")?.Keys.LastOrDefault(k => k.Time <= Seconds(start.X));
                if (cell != null) drag = new("sprite", [cell.Id], cell.Time, new((float)start.X, (float)start.Y));
            }
            if (drag != null)
            {
                if (drag.Property != "") S.ActivateProperty(drag.Property);
                if (drag.Side == null && (extend || !drag.Ids.All(S.Selection.Contains)))
                    S.SelectKeys(drag.Ids, extend);
                if (!PinTime || e.ClickCount >= 2) S.Seek(drag.Time);
                if (!drag.Ids.All(S.Selection.Contains)) { drag = null; Host.Refresh(); return; }
            }
            else box = true;
        }
        pointer = e.Pointer;
        pointer.Capture(this);
        e.Handled = true;
        Host.Refresh();
    }

    private Action<AnimationDocument>? ChangeAt(Point end, KeyModifiers modifiers)
    {
        if (drag is not { } key || ((Vector)(end - start)).Length < 3) return null;
        if (key.Side is { } side)
        {
            double weight = Math.Clamp((Seconds(end.X) - key.Time) / key.Interval, .01, 1);
            float value = Value(end.Y);
            string id = key.Ids[0];
            return d =>
            {
                S.RequireWritable();
                var k = d.Track(S.NodeId, key.Property)!.Curve!.Keys.Single(k => k.Id == id);
                k.SetHandle(side, (value - k.Value) / (weight * key.Interval), weight);
            };
        }

        double dx = end.X - start.X, dy = end.Y - start.Y;
        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            if (Math.Abs(dx) > Math.Abs(dy)) dy = 0;
            else dx = 0;
        }
        double offset = Math.Round(dx * Span * S.Fps / (Right - Left)) / S.Fps;
        double valueOffset = Graph && Math.Abs(dy) >= 2 ? Value(start.Y + dy) - Value(start.Y) : 0;
        if (offset == 0 && valueOffset == 0) return null;
        return d => S.Adjust(d, offset, valueDelta: valueOffset);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer != e.Pointer) return;
        current = e.GetPosition(this);
        if (pan)
        {
            origin = startOrigin - (current.X - start.X) * Span / (Right - Left);
            if (Graph && S.Track?.Curve != null) valuePan = startPan + (float)(current.Y - start.Y) / (bottom - Top - 16) / valueZoom;
        }
        else if (scrub) { S.Seek(S.Snap(Seconds(current.X))); Host.Sample(); }
        else if (drag != null) Host.Preview(ChangeAt(current, e.KeyModifiers));
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        var end = e.GetPosition(this);
        var change = ChangeAt(end, e.KeyModifiers);
        if (scrub) S.Seek(S.Snap(Seconds(end.X)));
        if (box)
        {
            var rect = new Rect(start, end).Normalize();
            var picked = targets.Where(t => t.Side == null && rect.Contains(new Point(t.Point.X, t.Point.Y))).ToArray();
            S.SelectKeys(picked.SelectMany(t => t.Ids), extend);
            if (picked.Length == 0 && ((Vector)(end - start)).Length < 3)
            {
                var lane = lanes.FirstOrDefault(l => Math.Abs(l.Center - end.Y) <= row / 2);
                if (lane != null && lane.Property != "") S.ActivateProperty(lane.Property);
                S.Seek(S.Snap(Seconds(end.X)));
            }
        }
        // A drag keeps the group. A plain click on one of its keys isolates that key.
        if (!extend && drag is { Side: null } clicked && ((Vector)(end - start)).Length < 3)
            S.SelectKeys(clicked.Ids);
        Cancel();
        if (change != null) Host.Change(() => S.EditMotion(change));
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
        var p = e.GetPosition(this);
        if (Graph && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            valueZoom = Math.Clamp(valueZoom * (e.Delta.Y > 0 ? 1.25f : .8f), .25f, 30);
        else if (p.X < Left && !Graph) scroll += e.Delta.Y < 0 ? 1 : -1;
        else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) origin -= e.Delta.Y * Span * .15;
        else
        {
            double time = Seconds(p.X);
            zoom = Math.Clamp(zoom * Math.Pow(1.3, e.Delta.Y), 1, Math.Max(1, S.Duration * S.Fps / 4));
            origin += time - Seconds(p.X);
        }
        InvalidateVisual();
        e.Handled = true;
    }
}
