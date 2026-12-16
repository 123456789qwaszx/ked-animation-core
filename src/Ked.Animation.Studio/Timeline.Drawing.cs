using Ked.Animation.Authoring;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Timeline
{
    private const string GridColor = "#303946", TextColor = "#D9E3F2";
    private static readonly SKTypeface Face = SKTypeface.FromFamilyName(
        OperatingSystem.IsWindows() ? "Malgun Gothic" : "Noto Sans CJK KR") ?? SKTypeface.Default;
    private static readonly Dictionary<string, SKColor> Colors = [];
    private SKCanvas canvas = null!;
    private SKPaint pen = null!;
    private SKFont font = null!;
    private SKPaint Color(string hex, float stroke = 1)
    {
        if (!Colors.TryGetValue(hex, out var color)) Colors[hex] = color = SKColor.Parse(hex);
        pen.Color = color;
        pen.StrokeWidth = stroke;
        return pen;
    }

    private void Text(string text, float x, float y, string color = Muted, SKTextAlign align = SKTextAlign.Left) =>
        canvas.DrawText(text, x, y, align, font, Color(color));

    private void Diamond(float x, float y, string color, bool selected)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.RotateDegrees(45);
        if (selected) canvas.DrawRoundRect(-6, -6, 12, 12, 1, 1, Color("#E9FFF9"));
        canvas.DrawRoundRect(-4.4f, -4.4f, 8.8f, 8.8f, 1, 1, Color(selected ? "#02987E" : color));
        canvas.Restore();
    }

    protected override void Paint(SKCanvas c, float w, float h)
    {
        canvas = c;
        using var paint = new SKPaint { IsAntialias = true };
        using var labels = new SKFont(Face, 12);
        pen = paint;
        font = labels;
        c.Clear(SKColor.Parse("#151B24"));
        targets.Clear();
        lanes.Clear();
        origin = Math.Clamp(origin, 0, Math.Max(0, S.Duration - Span));
        c.DrawRect(0, 0, Left - 10, h, Color("#1d2430"));
        c.DrawRect(0, 0, w, Top, Color("#242b39"));
        Text(Graph ? Motion.Label(S.Property) : "포즈와 채널", 14, 19, TextColor);
        Text(Graph ? "Ctrl + 휠   값 확대" : "채널명 클릭   행 선택", 14, 38);
        double desired = Span * S.Fps * 62 / (Right - Left);
        int step = 1;
        while (step < desired) step = step switch { 1 => 2, 2 => 5, _ => step * 2 };
        int minor = step % 5 == 0 ? step / 5 : 1;
        for (int f = (int)(origin * S.Fps / minor) * minor; f <= (origin + Span) * S.Fps + .001; f += minor)
        {
            float x = X(S.Document.Seconds(f));
            if (x < Left - 1) continue;
            bool major = f % step == 0;
            c.DrawLine(x, major ? 20 : 42, x, major ? h : Top, Color(major ? "#303A49" : "#55647a"));
            if (major) Text(f.ToString(), x, 16, Muted, SKTextAlign.Center);
        }
        c.Save();
        c.ClipRect(new(Left - 9, 0, w, h));
        float a = X(S.In), b = X(S.Out);
        c.DrawRect(a, Top - 3, b - a, 3, Color("#418777"));
        if (a > Left) c.DrawRect(Left, Top, a - Left, h, Color("#6E080D15"));
        if (b < Right) c.DrawRect(b, Top, w - b, h, Color("#6E080D15"));
        var markers = S.Display.Clips[0].Markers.Where(m => m.Name != "end").OrderBy(m => m.Time);
        double? startCover = null;
        float lastRight = float.NegativeInfinity;
        foreach (var m in markers)
        {
            float x = X(m.Time);
            if (m.Name == "covered") startCover = m.Time;
            if (m.Name == "release" && startCover is { } t)
            {
                c.DrawRect(X(t), Top, x - X(t), h, Color("#18EDB763"));
                startCover = null;
            }
            if (x < Left - 1 || x > Right + 1) continue;
            var warn = S.Warning != null && m.Name is "covered" or "release";
            string color = warn ? "#FF8C75" : "#FFCA7A";
            c.DrawLine(x, 22, x, h, Color(warn ? "#CE6358" : "#886E4B"));
            c.DrawCircle(x, 34, 3.2f, Color(color));
            string label = m.Name.Length > 15 ? m.Name[..14] + "…" : m.Name;
            float tw = font.MeasureText(label);
            float left = m.Name == "covered" || x + tw + 10 > w ? x - 7 - tw : x + 7;
            if (left > lastRight && left >= Left - 6)
            {
                Text(label, left, 38, color);
                lastRight = left + tw + 2;
            }
        }
        c.Restore();
        if (Graph) DrawCurve(h);
        else DrawSheet(w, h);

        float cursor = X(S.Time);
        if (cursor >= Left - 1 && cursor <= Right + 1)
        {
            c.DrawLine(cursor, 19, cursor, h, Color(Coral, 1.3f));
            string now = Math.Round(S.Time * S.Fps, 2).ToString("0.##");
            float width = Math.Max(32, font.MeasureText(now) + 10);
            cursor = Math.Min(cursor, w - width / 2);
            c.DrawRoundRect(cursor - width / 2, 0, width, 20, 3, 3, Color(Coral));
            Text(now, cursor, 15, "#211928", SKTextAlign.Center);
        }
        if (box)
        {
            var rect = new SKRect((float)Math.Min(start.X, current.X), (float)Math.Min(start.Y, current.Y),
                (float)Math.Max(start.X, current.X), (float)Math.Max(start.Y, current.Y));
            c.DrawRect(rect, Color("#354BD4B4"));
            pen.Style = SKPaintStyle.Stroke;
            c.DrawRect(rect, Color(Accent));
        }
    }

    private void DrawSheet(float w, float h)
    {
        var tracks = S.VisibleKeys.Clips[0].Tracks.Where(t => t.Channel.Node == S.NodeId).ToArray();
        var properties = tracks.Select(t => t.Channel.Property).Append(S.Property).Distinct().Where(k => k != "sprite").ToList();
        bool sprite = S.Selected.Rest.ContainsKey("sprite");
        int pinned = sprite ? 2 : 1;
        row = Math.Clamp((h - Top - 1) / (properties.Count + pinned), 18, 31);
        int capacity = Math.Max(1, (int)((h - Top) / row) - pinned);
        scroll = Math.Clamp(scroll, 0, Math.Max(0, properties.Count - capacity));
        var all = S.VisibleKeys.Clips[0].Tracks.Where(t => S.Includes(t.Channel.Node)).SelectMany(t => Motion.Keys(t)).GroupBy(k => k.Time).ToArray();
        float Lane(string property, string title, int count)
        {
            float y = Top + (lanes.Count + .5f) * row;
            lanes.Add(new(property, y));
            bool active = S.Property == property;
            if (active || property == "") canvas.DrawRect(0, y - row / 2, w, row, Color(active ? "#3736B49D" : "#184784AD"));
            canvas.DrawLine(0, y + row / 2, w, y + row / 2, Color("#2b3541"));
            Text(title, property == "" ? 14 : 28, y + 4, active ? Accent : TextColor);
            Text(count.ToString(), Left - 24, y + 4, Muted, SKTextAlign.Right);
            return y;
        }

        float summary = Lane("", S.Multi ? $"포즈 · {S.SelectedIds.Count}개" : "전체 포즈", all.Length);
        foreach (var g in all)
        {
            float x = X(g.Key);
            if (x < Left - 1 || x > Right + 1) continue;
            string[] ids = g.Select(k => k.Id).ToArray();
            targets.Add(new("", ids, g.Key, new(x, summary)));
            canvas.DrawRoundRect(x - 5, summary - 5, 10, 10, 2, 2, Color(ids.All(S.Selection.Contains) ? Accent : "#B1C8E4"));
            if (ids.Length > 1) canvas.DrawLine(x - 2, summary, x + 2, summary, Color("#233548", 1.5f));
        }
        if (sprite)
        {
            var tokens = tracks.FirstOrDefault(t => t.Channel.Property == "sprite")?.Keys.OrderBy(k => k.Time).ToArray() ?? [];
            float y = Lane("sprite", "이미지", tokens.Length);
            canvas.Save();
            canvas.ClipRect(new(Left - 7, y - row / 2, (float)Right + 6, y + row / 2));
            var ids = tokens.Select(k => k.Value.Token).Distinct().ToList();
            for (int i = 0; i < Math.Max(tokens.Length, 1); i++)
            {
                var key = tokens.Length == 0 ? null : tokens[i];
                var token = key?.Value.Token ?? S.Sprite;
                float x = X(key?.Time ?? 0);
                float left = Math.Max(Left, i == 0 ? Left : x);
                float right = Math.Min((float)Right, X(i + 1 < tokens.Length ? tokens[i + 1].Time : S.Duration));
                bool selected = key != null && S.Selection.Contains(key.Id);
                if (right > left)
                {
                    canvas.DrawRect(left, y - row / 2 + 2, right - left, row - 4, Color(selected ? "#237D70" : i % 2 == 0 ? "#30465D" : "#3F566E"));
                    if (right - left > 31)
                    {
                        string label = token == "" ? "숨김" : token == Motion.Solid ? "단색" : $"그림 {Math.Max(1, ids.IndexOf(token) + 1):00}";
                        float size = row - 6;
                        if (token is not ("" or Motion.Solid))
                        {
                            using var image = SKImage.FromBitmap(S.Bitmap(token));
                            float k = size / Math.Max(image.Width, image.Height);
                            canvas.DrawImage(image, SKRect.Create(left + 9, y - image.Height * k / 2, image.Width * k, image.Height * k),
                                new SKSamplingOptions(SKFilterMode.Linear));
                        }
                        if (right - left > size + 65) Text(label, left + size + 14, y + 4, TextColor);
                        double frames = ((i + 1 < tokens.Length ? tokens[i + 1].Time : S.Duration) - (key?.Time ?? 0)) * S.Fps;
                        if (right - left > size + 118) Text($"{frames:0.##} f", right - 10, y + 4, "#B8CBDD", SKTextAlign.Right);
                    }
                }
                if (key != null && x >= Left - 1 && x <= Right + 1)
                {
                    targets.Add(new("sprite", [key.Id], key.Time, new(x, y)));
                    canvas.DrawRect(x - 2, y - row / 2 + 2, 4, row - 4, Color(selected ? Accent : "#B1C8E4"));
                }
            }
            canvas.Restore();
        }

        foreach (string prop in properties.Skip(scroll).Take(capacity))
        {
            var keys = Motion.Keys(S.VisibleKeys.Track(S.NodeId, prop)).ToArray();
            float y = Lane(prop, Motion.Label(prop), keys.Length);
            if (keys.Length > 1)
            {
                float left = Math.Max(Left, X(keys.Min(k => k.Time))), right = Math.Min((float)Right, X(keys.Max(k => k.Time)));
                if (right >= left) canvas.DrawLine(left, y, right, y, Color(prop == S.Property ? "#468375" : "#42526A", 2));
            }
            foreach (var key in keys)
            {
                float x = X(key.Time);
                if (x < Left - 1 || x > Right + 1) continue;
                targets.Add(new(prop, [key.Id], key.Time, new(x, y)));
                Diamond(x, y, prop == S.Property ? Accent : "#9CAFD2", S.Selection.Contains(key.Id));
            }
        }
        if (properties.Count > capacity)
            canvas.DrawRect(Left - 13, Top + (pinned + scroll * capacity / (float)properties.Count) * row, 3,
                row * capacity * capacity / properties.Count, Color("#71839B"));
    }
}
