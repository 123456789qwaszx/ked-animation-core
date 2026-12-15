using Avalonia;
using Avalonia.Input;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class Timeline(MainWindow host) : Surface(host)
{
    private const float Left = 168, Top = 36, Row = 30;
    private const string Accent = "#65e4c7", Muted = "#9aa9c0", Coral = "#ff896e";
    private sealed record Target(string Property, string Id, double Time, SKPoint Point, Handle? Handle = null, double Interval = 0);
    private readonly List<Target> targets = [];
    private readonly List<string> rows = [];
    public bool Graph { get; set; }
    private int scroll;
    private double zoom = 1, origin;
    private double Span => S.Duration / zoom;
    private double Right => Bounds.Width - 28;
    private float X(double t) => Left + (float)((Right - Left) * (t - origin) / Span);
    private double Seconds(double x) => origin + (x - Left) / (Right - Left) * Span;
    private float high, low, bottom;
    private float Y(double value) => Top + 18 + (float)((high - value) / (high - low) * (bottom - Top - 18));
    private float Value(double y) => high - (float)((y - Top - 18) / (bottom - Top - 18) * (high - low));
    private Target? drag;
    private bool scrubbing;
    private Point? ghost;

    public void Fit() { zoom = 1; origin = 0; scroll = 0; InvalidateVisual(); }

    protected override void Paint(SKCanvas c, float w, float h)
    {
        c.Clear(SKColor.Parse("#161b24"));
        targets.Clear();
        rows.Clear();
        origin = Math.Clamp(origin, 0, S.Duration - Span);
        using var p = new SKPaint { IsAntialias = true };
        using var face = SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Malgun Gothic" : "Noto Sans CJK KR");
        using var font = new SKFont(face, 12);
        SKPaint Color(string hex, float stroke = 1)
        {
            p.Color = SKColor.Parse(hex);
            p.StrokeWidth = stroke;
            return p;
        }
        void Text(string text, float x, float y, string color = Muted, SKTextAlign align = SKTextAlign.Left) =>
            c.DrawText(text, x, y, align, font, Color(color));
        void Diamond(float x, float y, string color)
        {
            c.Save();
            c.Translate(x, y);
            c.RotateDegrees(45);
            c.DrawRoundRect(-4.7f, -4.7f, 9.4f, 9.4f, 1, 1, Color(color));
            c.Restore();
        }

        c.DrawRect(0, 0, Left - 10, h, Color("#1d2430"));
        c.DrawRect(0, 0, w, Top, Color("#242b39"));
        Text(Graph ? Motion.Labels[S.Property] : "애니메이션 채널", 16, 22, "#d9e3f2");
        double desired = Span * S.Fps * 64 / (Right - Left);
        int step = 1;
        while (step < desired) step = step switch { 1 => 2, 2 => 5, _ => step * 2 };
        int minor = step % 5 == 0 ? step / 5 : 1;
        for (int f = (int)(origin * S.Fps / minor) * minor; f <= (origin + Span) * S.Fps + .001; f += minor)
        {
            float x = X(S.Document.Seconds(f));
            if (x < Left - 1) continue;
            bool major = f % step == 0;
            c.DrawLine(x, major ? 23 : 30, x, major ? h : Top, Color(major ? "#343e4c" : "#55647a"));
            if (major) Text(f.ToString(), x, 18, Muted, SKTextAlign.Center);
        }
        foreach (var m in S.Document.Clips[0].Markers.Where(m => m.Name != "end"))
        {
            float x = X(m.Time);
            if (x < Left || x > Right) continue;
            c.DrawLine(x, 25, x, h, Color("#937342"));
            c.DrawCircle(x, 29, 4, Color("#f9c26a"));
        }

        if (!Graph)
        {
            var props = S.Document.Clips[0].Tracks.Where(t => t.Channel.Node == S.NodeId)
                .Select(t => t.Channel.Property).Append(S.Property).Distinct().ToList();
            scroll = Math.Clamp(scroll, 0, Math.Max(0, props.Count - Math.Max(1, (int)((h - Top) / Row))));
            foreach (string property in props.Skip(scroll))
            {
                float y = Top + (rows.Count + .5f) * Row;
                if (y >= h) break;
                rows.Add(property);
                var keys = Motion.Keys(S.Document.Track(S.NodeId, property)).ToArray();
                bool active = property == S.Property;
                if (active) c.DrawRect(0, y - Row / 2, w, Row, Color("#342db59d"));
                c.DrawLine(0, y + Row / 2, w, y + Row / 2, Color("#2a3340"));
                Text(Motion.Labels[property], 16, y + 4, active ? Accent : "#d4ddea");
                Text(keys.Length.ToString(), Left - 26, y + 4, Muted, SKTextAlign.Right);
                if (keys.Length > 1)
                {
                    float a = X(keys.Min(k => k.Time)), b = X(keys.Max(k => k.Time));
                    if (b >= Left && a <= Right)
                        c.DrawLine(Math.Max(Left, a), y, Math.Min((float)Right, b), y, Color(active ? "#478978" : "#455672", 2));
                }
                foreach (var k in keys)
                {
                    float x = X(k.Time);
                    if (x < Left - 1 || x > Right + 1) continue;
                    targets.Add(new(property, k.Id, k.Time, new(x, y)));
                    Diamond(x, y, active ? Motion.Same(k.Time, S.Time) ? Coral : Accent : "#99acd3");
                }
            }
        }
        else if (S.Track?.Curve is { } curve)
        {
            var solved = curve.Build();
            low = solved.Keys.Min(k => k.Value);
            high = solved.Keys.Max(k => k.Value);
            for (int i = 0; i < 200; i++)
            {
                float sample = solved.Evaluate(solved.Last * i / 200);
                low = Math.Min(sample, low);
                high = Math.Max(sample, high);
            }
            if (high == low) { high += 1; low -= 1; }
            bottom = h - 22;
            for (int i = 0; i <= 4; i++)
            {
                float value = low + (high - low) * i / 4;
                c.DrawLine(Left, Y(value), (float)Right, Y(value), Color("#303948"));
                Text(value.ToString("0.###"), Left - 30, Y(value) + 4, Muted, SKTextAlign.Right);
            }
            using var path = new SKPath();
            path.MoveTo(Left, Y(solved.Evaluate(origin)));
            for (float x = Left + 1; x <= Right; x++) path.LineTo(x, Y(solved.Evaluate(Seconds(x))));
            p.Style = SKPaintStyle.Stroke;
            c.DrawPath(path, Color(Accent, 2));
            p.Style = SKPaintStyle.Fill;
            for (int i = 0; i < solved.Keys.Count; i++)
            {
                var k = solved.Keys[i];
                var id = curve.Keys.Single(v => v.Input == k.Input).Id;
                float x = X(k.Input), y = Y(k.Value);
                if (x < Left - 1 || x > Right + 1) continue;
                bool selected = Motion.Same(S.Time, k.Input);
                void Lever(Handle side, double interval, double weight, double slope)
                {
                    var point = new SKPoint(X(k.Input + interval * weight), Y(k.Value + interval * weight * slope));
                    c.DrawLine(x, y, point.X, point.Y, Color("#f6c584", 1.3f));
                    c.DrawCircle(point, 4.5f, Color("#f6c584"));
                    targets.Add(new(S.Property, id, k.Input, point, side, interval));
                }
                if (selected && i > 0 && solved.Keys[i - 1].Mode == Interpolation.Cubic)
                    Lever(Handle.In, solved.Keys[i - 1].Input - k.Input, k.InWeight, k.InSlope);
                if (selected && i + 1 < solved.Keys.Count && k.Mode == Interpolation.Cubic)
                    Lever(Handle.Out, solved.Keys[i + 1].Input - k.Input, k.OutWeight, k.OutSlope);
                Diamond(x, y, selected ? Coral : Accent);
                targets.Add(new(S.Property, id, k.Input, new(x, y)));
            }
        }
        else Text("숫자 속성에 키를 추가한 뒤 곡선을 편집하세요.", Left + 20, Top + 44);

        float cursor = X(S.Time);
        if (cursor >= Left - 1 && cursor <= Right + 1)
        {
            c.DrawLine(cursor, 20, cursor, h, Color(Coral, 1.4f));
            c.DrawRoundRect(cursor - 19, 1, 38, 22, 4, 4, Color(Coral));
            Text(Math.Round(S.Time * S.Fps).ToString(), cursor, 17, "#211928", SKTextAlign.Center);
        }
        if (ghost is { } point && drag != null)
        {
            float x = drag.Handle == null ? X(S.Snap(Seconds(point.X))) : (float)point.X;
            float y = Graph ? (float)point.Y : drag.Point.Y;
            c.DrawLine(drag.Point.X, drag.Point.Y, x, y, Color("#fff3c7"));
            Diamond(x, y, "#fff3c7");
            Text($"{Math.Round(S.Snap(Seconds(x)) * S.Fps)} f" + (Graph ? $"   {Value(y):0.###}" : ""), x - 8, y - 14, "#fff3c7", SKTextAlign.Right);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(this);
        if (point.X < Left - 10)
        {
            int i = (int)Math.Floor((point.Y - Top) / Row);
            if (i >= 0 && i < rows.Count) { S.Property = rows[i]; Host.Refresh(); }
            return;
        }
        drag = targets.Where(k => Math.Abs(k.Point.X - point.X) <= 8 && Math.Abs(k.Point.Y - point.Y) <= 8)
            .MinBy(k => Math.Pow(k.Point.X - point.X, 2) + Math.Pow(k.Point.Y - point.Y, 2));
        scrubbing = drag == null;
        if (drag != null) S.Property = drag.Property;
        S.Seek(drag?.Time ?? S.Snap(Seconds(point.X)));
        e.Pointer.Capture(this);
        e.Handled = true;
        Host.Refresh();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var point = e.GetPosition(this);
        if (scrubbing)
        {
            S.Seek(S.Snap(Seconds(point.X)));
            Host.Sample();
        }
        if (drag != null && (Math.Abs(point.X - drag.Point.X) > 3 || Math.Abs(point.Y - drag.Point.Y) > 3))
        {
            ghost = point;
            InvalidateVisual();
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        var key = drag;
        var point = ghost;
        e.Pointer.Capture(null);
        if (key == null || point is not { } end) { Host.Refresh(); return; }
        Host.Change(() =>
        {
            if (key.Handle is { } handle)
            {
                double weight = Math.Clamp((Seconds(end.X) - key.Time) / key.Interval, .01, 1);
                S.EditKey(k => k.SetHandle(handle, (Value(end.Y) - k.Value) / (weight * key.Interval), weight));
            }
            else
            {
                var t = S.Snap(Seconds(end.X));
                S.Edit(d => Motion.MoveKey(d.Track(S.NodeId, key.Property)!, key.Id, t, Graph ? Value(end.Y) : null), t);
            }
        });
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        drag = null;
        ghost = null;
        scrubbing = false;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p.X < Left && !Graph) scroll += e.Delta.Y < 0 ? 1 : -1;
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
