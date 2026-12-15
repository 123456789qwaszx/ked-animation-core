using Avalonia;
using SkiaSharp;
using Vector = Avalonia.Vector;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    private const float Arm = 66, Radius = 58;
    private readonly List<(Tool Tool, Point Position)> handles = [];
    private Point handleCenter;
    internal Point HandleAt(Tool kind) => handles.First(h => h.Tool == kind).Position;

    private Tool? PickHandle(Point p)
    {
        if (!Guides || S.ReadOnly || Mode == Tool.Select || S.Player.Playing) return null;
        Tool? nearest = null;
        double best = 10;
        foreach (var (kind, end) in handles)
        {
            double distance = ((Vector)(p - end)).Length;
            if (kind == Tool.Rotate && Mode == Tool.Rotate)
                distance = Math.Abs(((Vector)(p - handleCenter)).Length - Radius);
            if (kind is Tool.MoveX or Tool.MoveY or Tool.ScaleX or Tool.ScaleY)
            {
                var axis = (Vector)(end - handleCenter);
                var v = (Vector)(p - handleCenter);
                double t = Math.Clamp((v.X * axis.X + v.Y * axis.Y) / (Arm * Arm), .25, 1);
                distance = (v - axis * t).Length;
            }
            if (distance < best) { best = distance; nearest = kind; }
        }
        return nearest;
    }

    private static Vector Direction(float x, float y, Vector fallback)
    {
        var v = new Vector(x, -y);
        return v.Length < .0001 ? fallback : v / v.Length;
    }

    // Draw and hit-test in logical pixels so a small emoji has the same usable handles as a backdrop.
    private void DrawManipulator(SKCanvas c)
    {
        var m = S.Player.Frame[S.NodeId].World;
        var world = System.Numerics.Vector3.Transform(new System.Numerics.Vector3(S.Number("pivot.x"), S.Number("pivot.y"), S.Number("pivot.z")), m);
        handleCenter = Center + new Vector(world.X * scale, -world.Y * scale);
        c.Save();
        c.Translate(world.X, -world.Y);
        c.Scale(1 / scale);
        using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
        var shadow = SKColor.Parse("#E3111725");
        var gold = SKColor.Parse("#FFCE70");
        void Line(float a, float b, float x, float y, SKColor color, float width)
        {
            paint.Style = SKPaintStyle.Stroke;
            paint.Color = shadow;
            paint.StrokeWidth = width + 3;
            c.DrawLine(a, b, x, y, paint);
            paint.Color = color;
            paint.StrokeWidth = width;
            c.DrawLine(a, b, x, y, paint);
        }
        void ArmHandle(Tool kind, Vector direction, string label, SKColor color)
        {
            handles.Add((kind, handleCenter + direction * Arm));
            float x = (float)direction.X, y = (float)direction.Y;
            if (Busy && tool == kind) color = gold;
            Line(8*x, 8*y, Arm*x, Arm*y, color, 2.5f);
            c.Save();
            c.RotateRadians(MathF.Atan2(y, x));
            using var shape = new SKPath();
            if (Mode == Tool.Move)
            {
                shape.MoveTo(Arm + 6, 0);
                shape.LineTo(Arm - 9, -6);
                shape.LineTo(Arm - 9, 6);
                shape.Close();
            }
            else shape.AddRect(SKRect.Create(Arm - 5, -5, 10, 10));
            paint.Color = shadow;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 3;
            c.DrawPath(shape, paint);
            paint.Color = color;
            paint.Style = SKPaintStyle.Fill;
            c.DrawPath(shape, paint);
            c.Restore();
            using var font = new SKFont(GuideFace, 12);
            paint.Color = shadow;
            c.DrawCircle(84*x, 84*y, 9, paint);
            paint.Color = color;
            c.DrawText(label, 84*x, 84*y+4, SKTextAlign.Center, font, paint);
        }

        if (Mode is Tool.Move or Tool.Scale)
        {
            var parent = ParentPlane();
            bool scaling = Mode == Tool.Scale;
            Vector x = new(1, 0), y = new(0, -1);
            if (scaling || ParentAxes)
            {
                x = scaling ? Direction(m.M11, m.M12, x) : Direction(parent.M11, parent.M12, x);
                y = scaling ? Direction(m.M21, m.M22, y) : Direction(parent.M21, parent.M22, y);
            }
            ArmHandle(scaling ? Tool.ScaleX : Tool.MoveX, x, "X", SKColor.Parse("#FF737D"));
            ArmHandle(scaling ? Tool.ScaleY : Tool.MoveY, y, "Y", SKColor.Parse("#6CE2B2"));
        }
        else if (Mode == Tool.Rotate)
        {
            paint.Color = shadow;
            paint.StrokeWidth = 5;
            paint.Style = SKPaintStyle.Stroke;
            c.DrawCircle(0, 0, Radius, paint);
            paint.Color = gold;
            paint.StrokeWidth = 2;
            c.DrawCircle(0, 0, Radius, paint);
            var v = Direction(m.M11, m.M12, new(1, 0));
            Line(0, 0, (float)v.X * Radius, (float)v.Y * Radius, gold, 1.5f);
            handles.Add((Tool.Rotate, handleCenter + new Vector(Radius, 0)));
        }
        else
        {
            Line(-18, 0, 18, 0, gold, 2);
            Line(0, -18, 0, 18, gold, 2);
        }
        paint.Style = SKPaintStyle.Fill;
        paint.Color = shadow;
        c.DrawCircle(0, 0, 8, paint);
        paint.Color = gold;
        if (Mode == Tool.Scale) c.DrawRect(-5, -5, 10, 10, paint);
        else c.DrawCircle(0, 0, 4.5f, paint);
        handles.Add((Mode == Tool.Scale ? Tool.Uniform : Mode == Tool.Rotate ? Tool.Turn : Mode, handleCenter));
        c.Restore();
    }
}
