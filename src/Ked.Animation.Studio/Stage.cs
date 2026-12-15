using System.Numerics;
using Avalonia;
using Avalonia.Input;
using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class Stage(MainWindow host) : Surface(host)
{
    private sealed record Hit(string Id, SKMatrix Inverse, SKRect Local, SKRect Clip, SKBitmap? Bitmap, float Wipe);
    private readonly List<Hit> hits = [];
    private Point? start;
    private Matrix3x2 inverse;
    private Vector2 delta;
    private float scale;
    public bool Guides { get; set; } = true;
    private float zoom = 1;

    private float Value(string id, string property, float fallback = 0) =>
        S.Player.Frame.Pose.TryGet(new(id, property), out var v) ? v.Number : fallback;

    private static bool InsideWipe(SKPoint p, SKRect r, float wipe) =>
        .81f * (p.X - r.Left) / r.Width + .19f * (r.Bottom - p.Y) / r.Height < 1.09f * wipe - .03f;

    private static bool Contains(Hit hit, SKPoint p)
    {
        if (!hit.Clip.Contains(p)) return false;
        var local = hit.Inverse.MapPoint(p);
        var r = hit.Local;
        if (!r.Contains(local) || !InsideWipe(local, r, hit.Wipe)) return false;
        if (hit.Bitmap is not { } image) return true;
        int x = Math.Clamp((int)((local.X - r.Left) / r.Width * image.Width), 0, image.Width - 1);
        int y = Math.Clamp((int)((local.Y - r.Top) / r.Height * image.Height), 0, image.Height - 1);
        return image.GetPixel(x, y).Alpha > 4;
    }

    private static SKMatrix Project(Matrix4x4 world) => new(world.M11, -world.M21, world.M41,
        -world.M12, world.M22, -world.M42, 0, 0, 1);

    protected override void Paint(SKCanvas c, float width, float height)
    {
        hits.Clear();
        c.Clear(SKColor.Parse("#10131a"));
        scale = Math.Max(.001f, Math.Min((width - 36) / Motion.Width, (height - 28) / Motion.Height)) * zoom;
        c.Translate(width / 2, height / 2);
        c.Scale(scale);
        var stage = new SKRect(-800, -450, 800, 450);
        using var pen = new SKPaint { Color = SKColor.Parse("#212732"), IsAntialias = true };
        c.DrawRect(stage, pen);
        pen.Color = SKColor.Parse("#2c3341");
        for (int row = -450; row < 450; row += 28)
            for (int x = -800; x < 800; x += 28) c.DrawCircle(x, row, 1.6f, pen);

        c.Save();
        c.ClipRect(stage);
        var children = S.Document.Nodes.ToLookup(n => n.ParentId);
        var selected = SKMatrix.Identity;
        var bounds = SKRect.Empty;
        void Draw(string? parent, SKRect clip, bool moving)
        {
            foreach (var n in children[parent].OrderBy(n => Value(n.Id, "drawOrder")))
            {
                var state = S.Player.Frame[n.Id];
                var m = Project(state.World);
                bool drag = moving || n.Id == S.NodeId;
                if (drag && start != null)
                {
                    var plane = ParentPlane();
                    var offset = Vector2.TransformNormal(delta, plane);
                    m.TransX += offset.X;
                    m.TransY -= offset.Y;
                }
                float w = Math.Max(0, Value(n.Id, "size.x")), h = Math.Max(0, Value(n.Id, "size.y"));
                var rect = new SKRect(-w / 2, -h / 2, w / 2, h / 2);
                if (n.Id == S.NodeId) { selected = m; bounds = rect; }
                float alpha = state.WorldOpacity * Math.Clamp(Value(n.Id, "color.a", 1), 0, 1);
                float wipe = Math.Clamp(Value(n.Id, "shader.wipe", 1), 0, 1);
                if (w > 0 && h > 0 && alpha > 0 && wipe > 0 && S.Player.Frame.Pose.TryGet(new(n.Id, "sprite"), out var sprite)
                    && sprite.Token.Length != 0 && m.TryInvert(out var inv))
                {
                    var bitmap = sprite.Token == Motion.Solid ? null : S.Pictures[sprite.Token].Bitmap;
                    hits.Add(new(n.Id, inv, rect, clip, bitmap, wipe));
                    c.Save();
                    c.ClipRect(clip);
                    c.Concat(in m);
                    if (wipe < 1)
                    {
                        using var path = Wipe(rect, wipe);
                        c.ClipPath(path, SKClipOperation.Intersect, true);
                    }
                    byte Channel(string k) => (byte)Math.Round(255 * Math.Clamp(Value(n.Id, k, 1), 0, 1));
                    var color = new SKColor(Channel("color.r"), Channel("color.g"), Channel("color.b"), (byte)(alpha * 255));
                    using var fill = new SKPaint { Color = color, IsAntialias = true };
                    if (bitmap == null) c.DrawRect(rect, fill);
                    else
                    {
                        using var tint = SKColorFilter.CreateBlendMode(color.WithAlpha(255), SKBlendMode.Modulate);
                        fill.ColorFilter = tint;
                        using var image = SKImage.FromBitmap(bitmap);
                        c.DrawImage(image, rect, new SKSamplingOptions(SKFilterMode.Linear), fill);
                    }
                    if (wipe < 1)
                    {
                        c.ClipRect(rect);
                        using var edge = Wipe(rect, wipe - .025f / 1.09f);
                        c.ClipPath(edge, SKClipOperation.Difference, true);
                        fill.ColorFilter = null;
                        fill.Color = new SKColor(255, 163, 54, color.Alpha);
                        c.DrawRect(rect, fill);
                    }
                    c.Restore();
                }
                var childClip = Value(n.Id, "mask") >= .5f ? SKRect.Intersect(clip, m.MapRect(rect)) : clip;
                Draw(n.Id, childClip, drag);
            }
        }
        Draw(null, stage, false);
        c.Restore();
        if (!Guides || S.Player.Playing) return;
        pen.Color = SKColor.Parse("#68f0d1");
        pen.Style = SKPaintStyle.Stroke;
        pen.StrokeWidth = 1.25f / scale;
        using var path = new SKPath();
        path.AddRect(bounds);
        path.Transform(selected);
        c.DrawPath(path, pen);
        pen.Style = SKPaintStyle.Fill;
        foreach (var corner in selected.MapPoints([new(bounds.Left,bounds.Top),new(bounds.Right,bounds.Top),
            new(bounds.Right,bounds.Bottom),new(bounds.Left,bounds.Bottom)]))
            c.DrawRect(corner.X - 3 / scale, corner.Y - 3 / scale, 6 / scale, 6 / scale, pen);
        var pivot = selected.MapPoint(S.Number("pivot.x"), -S.Number("pivot.y"));
        pen.Style = SKPaintStyle.Stroke;
        c.DrawCircle(pivot, 5 / scale, pen);
        c.DrawLine(pivot.X - 8 / scale, pivot.Y, pivot.X + 8 / scale, pivot.Y, pen);
        c.DrawLine(pivot.X, pivot.Y - 8 / scale, pivot.X, pivot.Y + 8 / scale, pen);
    }

    private static SKPath Wipe(SKRect r, float coverage)
    {
        float edge = (1.09f * coverage - .03f) / .81f;
        var path = new SKPath();
        path.MoveTo(r.Left - r.Width, r.Top);
        path.LineTo(r.Left + (edge - .19f / .81f) * r.Width, r.Top);
        path.LineTo(r.Left + edge * r.Width, r.Bottom);
        path.LineTo(r.Left - r.Width, r.Bottom);
        path.Close();
        return path;
    }

    private Matrix3x2 ParentPlane()
    {
        if (S.Selected.ParentId is not { } parent) return Matrix3x2.Identity;
        var world = S.Player.Frame[parent].World;
        return new(world.M11, world.M12, world.M21, world.M22, 0, 0);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        var local = (p - new Point(Bounds.Width / 2, Bounds.Height / 2)) / scale;
        var hit = hits.FindLast(h => Contains(h, new((float)local.X, (float)local.Y)));
        if (hit == null) return;
        if (S.Player.Playing) S.Seek(S.Snap(S.Time));
        S.Select(hit.Id);
        Host.Refresh();
        if (!Matrix3x2.Invert(ParentPlane(), out inverse)) return;
        start = p;
        delta = default;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (start is not { } p) return;
        var d = (e.GetPosition(this) - p) / scale;
        delta = Vector2.TransformNormal(new((float)d.X, (float)-d.Y), inverse);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (start == null) return;
        var offset = delta;
        e.Pointer.Capture(null);
        if (offset != default)
            Host.Change(() => S.Translate(S.Number("position.x") + offset.X, S.Number("position.y") + offset.Y));
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        start = null;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        zoom = Math.Clamp(zoom * (e.Delta.Y > 0 ? 1.15f : 1 / 1.15f), .3f, 4);
        InvalidateVisual();
    }

    public void Fit() { zoom = 1; InvalidateVisual(); }
}
