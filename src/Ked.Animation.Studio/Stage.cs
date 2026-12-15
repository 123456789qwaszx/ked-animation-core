using System.Numerics;
using Avalonia;
using Ked.Animation.Presentation;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage(MainWindow host) : Surface(host)
{
    private sealed record Hit(string Id, SKMatrix Inverse, SKRect Local, SKRect Clip, SKBitmap? Bitmap, float Wipe);
    private readonly List<Hit> hits = [];
    private float scale;
    public bool Guides { get; set; } = true;
    private float zoom = 1;

    private float Value(string id, string property, float fallback = 0) =>
        S.Player.Frame.Pose.TryGet(new(id, property), out var v) ? v.Number : fallback;

    private static bool InsideWipe(SKPoint p, SKRect r, float wipe) =>
        .81f * (p.X - r.Left) / r.Width + .19f * (r.Bottom - p.Y) / r.Height < 1.09f * wipe - .03f;

    private bool Contains(Hit hit, SKPoint p)
    {
        if (!hit.Clip.Contains(p) || composite?.Allows(hit.Id, p.X, p.Y) == false) return false;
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
        c.Translate(width / 2 + (float)pan.X, height / 2 + (float)pan.Y);
        c.Scale(scale);
        var stage = new SKRect(-800, -450, 800, 450);
        using var pen = new SKPaint { Color = SKColor.Parse("#212732"), IsAntialias = true };
        c.DrawRect(stage, pen);
        pen.Color = SKColor.Parse("#2c3341");
        for (int row = -450; row < 450; row += 28)
            for (int x = -800; x < 800; x += 28) c.DrawCircle(x, row, 1.6f, pen);

        c.Save();
        c.ClipRect(stage);
        var layers = S.Layout.Evaluate(S.Player.Frame);
        bool Visible(SceneLayout.Layer layer)
        {
            if (S.Arranging) return true;
            bool visible = S.Solo == null;
            for (SceneLayout.Layer? p = layer; p != null; p = p.Group)
            {
                if (S.Hidden.Contains(p.Id)) return false;
                visible |= S.Solo == p.Id;
            }
            return visible;
        }
        DrawComposition(c, stage, Visible);
        SKMatrix? selected = null;
        SKRect parentClip = stage;
        handles.Clear();
        var bounds = SKRect.Empty;
        foreach (var layer in layers)
        {
            if (!Visible(layer)) continue;
            string id = layer.Id;
            var clip = layer.Clip is ClipBounds r ? SKRect.Intersect(stage, new SKRect(r.Left, -r.Top, r.Right, -r.Bottom)) : stage;
            var state = S.Player.Frame[id];
            var m = Project(state.World);
            float w = Math.Max(0, Value(id, "size.x")), h = Math.Max(0, Value(id, "size.y"));
            var rect = new SKRect(-w / 2, -h / 2, w / 2, h / 2);
            if (id == S.NodeId) { selected = m; bounds = rect; parentClip = clip; }
            float alpha = layer.Alpha * Math.Clamp(Value(id, "color.a", 1), 0, 1);
            float wipe = Math.Clamp(Value(id, "shader.wipe", 1), 0, 1);
            if (w > 0 && h > 0 && alpha > 0 && wipe > 0 && S.Player.Frame.Pose.TryGet(new(id, "sprite"), out var sprite)
                && sprite.Token.Length != 0 && m.TryInvert(out var inv))
            {
                var bitmap = sprite.Token == Motion.Solid ? null : S.Bitmap(sprite.Token);
                if (!S.Locked.Contains(id)) hits.Add(new(id, inv, rect, clip, bitmap, wipe));
                if (composite != null) continue;
                c.Save();
                c.ClipRect(clip);
                c.Concat(in m);
                if (wipe < 1)
                {
                    using var path = Wipe(rect, wipe);
                    c.ClipPath(path, SKClipOperation.Intersect, true);
                }
                byte Channel(string k) => (byte)Math.Round(255 * Math.Clamp(Value(id, k, 1), 0, 1));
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
        }
        c.Restore();
        controlHits.Clear();
        if (S.Arranging || S.Player.Playing) return;
        var nodes = S.Display.Nodes.ToDictionary(n => n.Id);
        if (Guides)
            foreach (var layer in layers)
            {
                if (!Visible(layer)) continue;
                if (S.Data.Guides.TryGetValue(layer.Id, out var guide)) DrawControl(c, layer.Id, guide, nodes[layer.Id].Name);
                else if (S.Includes(layer.Id) && layer.Id != S.NodeId)
                {
                    float w = Value(layer.Id, "size.x"), h = Value(layer.Id, "size.y");
                    using var edge = new SKPaint { Color = SKColor.Parse("#8AB7FF"), Style = SKPaintStyle.Stroke, StrokeWidth = 1.4f / scale, IsAntialias = true };
                    using var outline = new SKPath();
                    outline.AddRect(SKRect.Create(-w / 2, -h / 2, w, h));
                    outline.Transform(Project(S.Player.Frame[layer.Id].World));
                    c.DrawPath(outline, edge);
                }
            }
        if (selected is not { } matrix) return;
        if (Ghosts || Trail) DrawReference(c, parentClip);
        if (Guides && !S.Data.Guides.ContainsKey(S.NodeId)) DrawHandles(c, matrix, bounds, parentClip, stage);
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

}