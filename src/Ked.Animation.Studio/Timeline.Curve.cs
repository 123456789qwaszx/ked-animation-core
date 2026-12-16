using Ked.Animation.Authoring;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Timeline
{
    internal sealed record CurveSnapshot(string Label, string Node, string Property, FloatCurve Curve);
    internal CurveSnapshot? Reference { get; private set; }
    internal void ClearReference() => Reference = null;
    internal void ToggleReference()
    {
        if (Reference != null) { ClearReference(); return; }
        if (S.Track?.Curve is not { } curve) throw new InvalidOperationException("숫자 곡선을 선택하세요.");
        Reference = new(S.Selected.Name + " / " + Motion.Label(S.Property), S.NodeId, S.Property, curve.Build());
    }

    internal IEnumerable<TrackDocument> Comparisons() => S.VisibleKeys.Clips[0].Tracks.Where(t =>
        t.Channel.Node == S.NodeId && t.Channel.Property != S.Property && t.Curve != null &&
        (S.Channels.Count == 0 || S.Channels.Contains(t.Channel.Property)));

    private static (double min, double span) Extent(FloatCurve curve)
    {
        double min = curve.Keys.Min(k => k.Value), max = curve.Keys.Max(k => k.Value);
        for (int i = 0; i <= 200; i++)
        {
            double value = curve.Evaluate(curve.Last * i / 200);
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }
        return max == min ? (min - 1, 2) : (min, max - min);
    }

    private void DrawCurve(float h)
    {
        bottom = h - 18;
        if (S.Track?.Curve is not { } original)
        {
            Text(S.Property == "sprite" ? "이미지 노출 길이는 키 시트에서 변경하세요." : "K로 이 속성에 키를 추가하세요.", Left + 12, Top + 35);
            return;
        }
        string channel = S.NodeId + ":" + S.Property;
        if (viewChannel != channel) { viewChannel = channel; valueZoom = 1; valuePan = 0; }
        // The pointer-to-value mapping stays fixed until the edit is committed.
        var (min, span) = Extent(original.Build());
        bool same = Reference?.Node == S.NodeId && Reference.Property == S.Property;
        if (same)
        {
            var baseline = Extent(Reference!.Curve);
            var max = Math.Max(min + span, baseline.min + baseline.span);
            min = Math.Min(min, baseline.min);
            span = max - min;
        }
        double center = min + (.5 + valuePan) * span;
        low = (float)(center - .55 * span / valueZoom);
        high = (float)(center + .55 * span / valueZoom);
        if (high <= low) { low = MathF.BitDecrement(low); high = MathF.BitIncrement(high); }
        for (int i = 0; i <= 4; i++)
        {
            float v = low + (high - low) * i / 4;
            canvas.DrawLine(Left, Y(v), (float)Right, Y(v), Color(GridColor));
            Text(v.ToString("0.###"), Left - 24, Y(v) + 4, Muted, SKTextAlign.Right);
        }
        void Trace(FloatCurve curve, double from, double range, string color, float weight)
        {
            float Sample(float x) => Y(min + (curve.Evaluate(Seconds(x)) - from) * span / range);
            using var path = new SKPath();
            path.MoveTo(Left, Sample(Left));
            for (float x = Left + 1; x <= Right; x++) path.LineTo(x, Sample(x));
            pen.Style = SKPaintStyle.Stroke;
            canvas.DrawPath(path, Color(color, weight));
            pen.Style = SKPaintStyle.Fill;
        }
        canvas.Save();
        canvas.ClipRect(new(Left - 8, Top, (float)Right + 8, h));
        if (Reference != null)
        {
            var basis = same ? (min, span) : Extent(Reference.Curve);
            using var dash = SKPathEffect.CreateDash([7, 5], 0);
            pen.PathEffect = dash;
            Trace(Reference.Curve, basis.min, basis.span, "#F8CE77", 1.8f);
            pen.PathEffect = null;
        }
        var doc = S.VisibleKeys.Track(S.NodeId, S.Property)!.Curve!;
        var solved = doc.Build();
        var legend = new List<(string label, string color)>();
        if (Compare)
        {
            string[] palette = ["#d29afa", "#88baff", "#efaa75", "#f58ca1"];
            foreach (var t in Comparisons())
            {
                var other = t.Curve!.Build();
                var (from, range) = Extent(S.KeyDocument.Track(S.NodeId, t.Channel.Property)!.Curve!.Build());
                var color = palette[legend.Count % palette.Length];
                legend.Add((Motion.Label(t.Channel.Property), color));
                Trace(other, from, range, color, 1.35f);
                foreach (var key in t.Curve.Keys)
                {
                    float x = X(key.Input), y = Y(min + (key.Value - from) * span / range);
                    if (x < Left || x > Right || y < Top || y > h) continue;
                    canvas.DrawCircle(x, y, S.Selection.Contains(key.Id) ? 5 : 3.5f, Color(color));
                    if (S.Selection.Contains(key.Id)) canvas.DrawCircle(x, y, 2, Color("#FFFFFF"));
                    targets.Add(new(t.Channel.Property, [key.Id], key.Input, new(x, y)));
                }
            }
        }
        Trace(solved, min, span, Accent, 2);
        for (int i = 0; i < solved.Keys.Count; i++)
        {
            var k = solved.Keys[i];
            string id = doc.Keys.First(key => key.Input == k.Input).Id;
            float x = X(k.Input), y = Y(k.Value);
            bool selected = S.Selection.Contains(id);
            void Lever(Handle side, double interval, double weight, double slope)
            {
                var point = new SKPoint(X(k.Input + interval * weight), Y(k.Value + interval * weight * slope));
                canvas.DrawLine(x, y, point.X, point.Y, Color("#f6c584", 1.4f));
                canvas.DrawCircle(point, 4.5f, Color("#f6c584"));
                targets.Add(new(S.Property, [id], k.Input, point, side, interval));
            }
            if (selected && i > 0 && solved.Keys[i - 1].Mode == Interpolation.Cubic)
                Lever(Handle.In, solved.Keys[i - 1].Input - k.Input, k.InWeight, k.InSlope);
            if (selected && i + 1 < solved.Keys.Count && k.Mode == Interpolation.Cubic)
                Lever(Handle.Out, solved.Keys[i + 1].Input - k.Input, k.OutWeight, k.OutSlope);
            if (x < Left - 1 || x > Right + 1 || y < Top || y > h) continue;
            Diamond(x, y, Accent, selected);
            targets.Add(new(S.Property, [id], k.Input, new(x, y)));
        }
        canvas.Restore();
        Text(Compare ? "비교 · 정규화" : "선택 키", 12, Top + 19, Muted);
        if (Compare)
        {
            for (int i = 0; i < legend.Count && Top + 42 + i * 18 < h; i++)
                Text(legend[i].label, 12, Top + 42 + i * 18, legend[i].color);
        }
        else if (doc.Keys.Find(k => S.Selection.Contains(k.Id)) is { } key)
        {
            Text($"{key.Input * S.Fps:0.##} f", 12, Top + 43, Accent);
            Text($"{key.Value:0.###}", 12, Top + 63, TextColor);
        }
    }
}
