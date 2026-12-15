using Avalonia;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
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
        if (S.ReadOnly) return;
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
        if (PivotMode)
        {
            pen.Color = SKColor.Parse("#ffcb72");
            handles.Add((Tool.Pivot, Screen(center)));
        }
        if (!Busy) pivot = Screen(center);
        pen.Style = SKPaintStyle.Stroke;
        c.DrawCircle(center, (PivotMode ? 8 : 5) / scale, pen);
        c.DrawLine(center.X - 9 / scale, center.Y, center.X + 9 / scale, center.Y, pen);
        c.DrawLine(center.X, center.Y - 9 / scale, center.X, center.Y + 9 / scale, pen);
    }

    private void DrawReference(SKCanvas canvas, SKRect clip)
    {
        var asset = S.Player.Asset;
        var frame = asset.Rig.CreateFrame();
        var times = S.Display.Clips[0].Tracks.Where(t => t.Channel.Node == S.NodeId && t.Channel.Property != "sprite")
            .SelectMany(Motion.Keys).Select(k => k.Time).Distinct().OrderBy(t => t).ToList();
        canvas.Save();
        canvas.ClipRect(clip);
        using var pen = new SKPaint { IsAntialias = true, StrokeWidth = 1.3f / scale, Color = SKColor.Parse("#dffff0b2") };
        if (Trail)
        {
            using var path = new SKPath();
            int samples = (int)Math.Clamp((S.Out - S.In) * S.Fps, 2, 180);
            for (int i = 0; i <= samples; i++)
            {
                asset.Evaluate(S.In + (S.Out - S.In) * i / samples, frame);
                var p = Project(frame[S.NodeId].World).MapPoint(0, 0);
                if (i == 0) path.MoveTo(p); else path.LineTo(p);
                if (i % 3 == 0) canvas.DrawCircle(p, 2.5f / scale, pen);
            }
            pen.Style = SKPaintStyle.Stroke;
            canvas.DrawPath(path, pen);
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
                    using var ghost = SKImage.FromBitmap(S.Pictures[image.Token].Bitmap);
                    canvas.DrawImage(ghost, bounds, new SKSamplingOptions(SKFilterMode.Linear), pen);
                }
                canvas.Restore();
            }
            Ghost(times.LastOrDefault(t => t < S.Time - 1e-8, -1), "#bf7dd7ff");
            Ghost(times.FirstOrDefault(t => t > S.Time + 1e-8, -1), "#bfffae83");
        }
        canvas.Restore();
    }
}
