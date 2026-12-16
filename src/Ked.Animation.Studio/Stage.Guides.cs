using Avalonia;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    // Only the drawn contour and center should steal a click from artwork inside a control.
    internal readonly record struct ControlHit(string Id, Point Point, float Size, Symbol Shape, float Angle)
    {
        public bool Contains(Point cursor)
        {
            var offset = (Vector)(cursor - Point);
            if (offset.Length <= 7) return true;
            double c = Math.Cos(Angle), s = Math.Sin(Angle);
            double x = offset.X * c + offset.Y * s, y = Math.Abs(offset.Y * c - offset.X * s);
            const double tolerance = 5;
            return Shape switch
            {
                Symbol.Circle => Math.Abs(offset.Length - Size) <= tolerance,
                Symbol.Box => Math.Abs(Math.Max(Math.Abs(x), y) - Size) <= tolerance,
                Symbol.Arrow => Math.Abs(x) <= Size + tolerance && (y <= tolerance ||
                    x >= .4 * Size - tolerance && Math.Abs(x + 1.2 * y - Size) <= tolerance * 1.56),
                _ => Math.Min(Math.Abs(x), y) <= tolerance && Math.Max(Math.Abs(x), y) <= Size + tolerance
            };
        }
    }

    private readonly List<ControlHit> controlHits = [];
    private static readonly SKTypeface GuideFace = SKTypeface.FromFamilyName(
        OperatingSystem.IsWindows() ? "Malgun Gothic" : "Noto Sans CJK KR") ?? SKTypeface.Default;

    private void DrawControl(SKCanvas canvas, string id, Guide guide, string name)
    {
        var world = S.Player.Frame[id].World;
        var v = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(Value(id, "pivot.x"), Value(id, "pivot.y"), Value(id, "pivot.z")), world);
        var center = Center + new Vector(v.X * scale, -v.Y * scale);
        var ink = SKColor.Parse(S.Locked.Contains(id) ? "#9BAABB" : S.Includes(id) ? "#66E2C6" : guide.Color);
        using var paint = new SKPaint { IsAntialias = true, Color = ink, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
        float size = guide.Size;
        canvas.Save();
        canvas.Translate(v.X, -v.Y);
        canvas.Scale(1 / scale);
        canvas.Save();
        float angle = -MathF.Atan2(world.M12, world.M11);
        canvas.RotateRadians(angle);
        switch (guide.Shape)
        {
            case Symbol.Circle: canvas.DrawCircle(0, 0, size, paint); break;
            case Symbol.Box: canvas.DrawRect(-size, -size, size * 2, size * 2, paint); break;
            case Symbol.Arrow:
                canvas.DrawLine(-size, 0, size, 0, paint);
                canvas.DrawLine(size, 0, size * .4f, -size * .5f, paint);
                canvas.DrawLine(size, 0, size * .4f, size * .5f, paint);
                break;
            default: canvas.DrawLine(-size, 0, size, 0, paint); canvas.DrawLine(0, -size, 0, size, paint); break;
        }
        canvas.Restore();
        paint.Style = SKPaintStyle.Fill;
        canvas.DrawCircle(0, 0, 3, paint);
        if (guide.ShowName)
        {
            using var font = new SKFont(GuideFace, 12);
            var label = name.Length > 26 ? name[..25] + "…" : name;
            paint.Color = SKColor.Parse("#DF121C29");
            float width = font.MeasureText(label) + 14;
            float left = center.X + size + 6 + width <= Bounds.Width ? size + 6 : -size - 6 - width;
            canvas.DrawRoundRect(left, -11, width, 22, 4, 4, paint);
            paint.Color = ink;
            canvas.DrawText(label, left + 7, 4, SKTextAlign.Left, font, paint);
        }
        if (!S.Locked.Contains(id))
        {
            controlHits.Add(new(id, center, size, guide.Shape, angle));
            if (id == S.NodeId && Mode == Tool.Free)
            {
                canvas.DrawLine(0, -size, 0, -size - 19, paint);
                canvas.DrawCircle(0, -size - 19, 4.5f, paint);
                canvas.DrawRect(size - 3, size - 3, 7, 7, paint);
                handles.Add((Tool.Rotate, center + new Vector(0, -size - 19)));
                handles.Add((Tool.Scale, center + new Vector(size, size)));
            }
        }
        canvas.Restore();
    }

    private void DrawHandles(SKCanvas c, SKMatrix matrix, SKRect bounds, SKRect parentClip, SKRect stage)
    {
        using var pen = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.3f / scale };
        if (parentClip != stage || S.Number("mask") >= .5f)
        {
            pen.Color = SKColor.Parse("#ffcb72");
            using var dash = SKPathEffect.CreateDash([6 / scale, 4 / scale], 0);
            pen.PathEffect = dash;
            c.DrawRect(S.Number("mask") >= .5f ? SKRect.Intersect(matrix.MapRect(bounds), parentClip) : parentClip, pen);
            pen.PathEffect = null;
        }
        pen.Color = SKColor.Parse(S.ReadOnly ? "#94A4B8" : "#68f0d1");
        using var path = new SKPath();
        path.AddRect(bounds);
        path.Transform(matrix);
        c.DrawPath(path, pen);
        if (S.ReadOnly || Mode != Tool.Free) return;
        Point Screen(SKPoint point) => Center + new Vector(point.X * scale, point.Y * scale);
        pen.Style = SKPaintStyle.Fill;
        foreach (var corner in matrix.MapPoints([new(bounds.Left,bounds.Top),new(bounds.Right,bounds.Top),
            new(bounds.Right,bounds.Bottom),new(bounds.Left,bounds.Bottom)]))
        {
            c.DrawRect(corner.X - 3 / scale, corner.Y - 3 / scale, 6 / scale, 6 / scale, pen);
            handles.Add((Tool.Scale, Screen(corner)));
        }
        var middle = matrix.MapPoint(0, bounds.Top);
        var origin = matrix.MapPoint(0, 0);
        float length = SKPoint.Distance(middle, origin);
        if (length > .001f)
        {
            float k = 23 / scale / length;
            var knob = new SKPoint(middle.X + (middle.X - origin.X) * k, middle.Y + (middle.Y - origin.Y) * k);
            var screen = Screen(knob);
            if (screen.X < 7 || screen.X > Bounds.Width - 7 || screen.Y < 7 || screen.Y > Bounds.Height - 7)
                knob = new SKPoint(middle.X - (middle.X - origin.X) * k, middle.Y - (middle.Y - origin.Y) * k);
            c.DrawLine(middle, knob, pen);
            c.DrawCircle(knob, 4.5f / scale, pen);
            handles.Add((Tool.Rotate, Screen(knob)));
        }
        var center = matrix.MapPoint(S.Number("pivot.x"), -S.Number("pivot.y"));
        pen.Style = SKPaintStyle.Stroke;
        c.DrawCircle(center, 5 / scale, pen);
        c.DrawLine(center.X - 9 / scale, center.Y, center.X + 9 / scale, center.Y, pen);
        c.DrawLine(center.X, center.Y - 9 / scale, center.X, center.Y + 9 / scale, pen);
    }

    internal static readonly int[] GhostSteps = [0, 1, 3, 6, 12];
    internal int GhostFrames { get; set; }
    private (string Node, AnimationAsset Asset)? reference;
    internal bool HasReference => reference?.Node == S.NodeId;

    internal void ResetReferences()
    {
        reference = null;
        GhostFrames = 0;
    }

    // The committed asset is immutable, so the old path remains stable even during a handle drag.
    internal void ToggleReference() => reference = HasReference ? null : (S.NodeId, S.Player.Asset);

    internal (double? Previous, double? Next) GhostTimes()
    {
        if (GhostFrames > 0)
        {
            double delta = S.Document.Seconds(GhostFrames);
            return (S.Time >= delta - 1e-8 ? Math.Max(0, S.Time - delta) : null,
                S.Time + delta <= S.Duration + 1e-8 ? Math.Min(S.Duration, S.Time + delta) : null);
        }
        var hierarchy = new HashSet<string>();
        for (string? id = S.NodeId; id != null; id = S.Display.Nodes.Single(n => n.Id == id).ParentId)
            hierarchy.Add(id);
        var times = S.Display.Clips[0].Tracks.Concat(S.Data.Adjustments.Where(a => !a.Mute && a.Weight > 0)
            .SelectMany(a => a.Id == S.AdjustmentId ? S.VisibleKeys.Clips[0].Tracks : a.Tracks)).Where(t => hierarchy.Contains(t.Channel.Node))
            .SelectMany(Motion.Keys).Select(k => (double?)k.Time).ToList();
        return (times.Where(t => t < S.Time - 1e-8).Max(), times.Where(t => t > S.Time + 1e-8).Min());
    }

    private void DrawReference(SKCanvas canvas, SKRect clip)
    {
        var asset = S.ReferenceAsset;
        var frame = asset.Rig.CreateFrame();
        canvas.Save();
        canvas.ClipRect(clip);
        using var pen = new SKPaint { IsAntialias = true, StrokeWidth = 1.3f / scale, Color = SKColor.Parse("#dffff0b2") };
        if (Trail)
        {
            void Trace(AnimationAsset source, bool previous)
            {
                var sample = source.Rig.CreateFrame();
                SKPoint At(double t)
                {
                    source.Evaluate(t, sample);
                    return Project(sample[S.NodeId].World).MapPoint(0, 0);
                }
                using var path = new SKPath();
                int samples = (int)Math.Clamp(Math.Round((S.Out - S.In) * S.Fps), 2, 180);
                pen.Style = previous ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
                pen.Color = SKColor.Parse(previous ? "#E5C0A6FF" : "#F6FFF0B2");
                for (int i = 0; i <= samples; i++)
                {
                    var p = At(S.In + (S.Out - S.In) * i / samples);
                    if (i == 0) path.MoveTo(p); else path.LineTo(p);
                    if (i % (samples <= 30 ? 1 : 3) == 0) canvas.DrawCircle(p, (previous ? 4.4f : 2.5f) / scale, pen);
                }
                pen.Style = SKPaintStyle.Stroke;
                canvas.DrawPath(path, pen);
                if (previous)
                {
                    var p = At(S.Time);
                    pen.StrokeWidth = 2 / scale;
                    canvas.DrawCircle(p, 8 / scale, pen);
                    canvas.DrawLine(p, Project(S.Player.Frame[S.NodeId].World).MapPoint(0, 0), pen);
                    pen.Style = SKPaintStyle.Fill;
                    using var font = new SKFont(GuideFace, 12 / scale);
                    canvas.DrawText("기준", p.X + 10 / scale, p.Y - 8 / scale, SKTextAlign.Left, font, pen);
                    pen.StrokeWidth = 1.3f / scale;
                }
            }
            if (reference is { } held && HasReference) Trace(held.Asset, true);
            Trace(asset, false);
        }
        if (Ghosts)
        {
            void Ghost(double t, string color)
            {
                if (t < 0) return;
                asset.Evaluate(t, frame);
                var transform = Project(frame[S.NodeId].World);
                float w = frame.Pose[new(S.NodeId, "size.x")].Number, h = frame.Pose[new(S.NodeId, "size.y")].Number;
                var bounds = SKRect.Create(-w / 2, -h / 2, w, h);
                canvas.Save();
                canvas.Concat(in transform);
                pen.Color = SKColor.Parse(color);
                pen.Style = SKPaintStyle.Stroke;
                canvas.DrawRect(bounds, pen);
                if (frame.Pose.TryGet(new(S.NodeId, "sprite"), out var image) && image.Token is not ("" or Motion.Solid))
                {
                    pen.Style = SKPaintStyle.Fill;
                    pen.Color = pen.Color.WithAlpha(72);
                    using var ghost = SKImage.FromBitmap(S.Bitmap(image.Token));
                    canvas.DrawImage(ghost, bounds, new SKSamplingOptions(SKFilterMode.Linear), pen);
                }
                canvas.Restore();
            }
            var (previous, next) = GhostTimes();
            if (previous.HasValue) Ghost(previous.Value, "#bf7dd7ff");
            if (next.HasValue) Ghost(next.Value, "#bfffae83");
        }
        canvas.Restore();
    }
}
