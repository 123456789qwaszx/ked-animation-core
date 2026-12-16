using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public static Session Create(bool rig = false)
    {
        var d = Motion.New();
        var pictures = new PictureBank();
        string Picture(int width, int height, Action<SKCanvas> paint)
        {
            using var bitmap = new SKBitmap(width, height);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            paint(canvas);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return pictures.Add(data.ToArray());
        }

        var sky = Motion.Node("별이 뜨는 밤", Picture(1600, 900, Stars), 1600, 900);
        var card = Motion.Node("여행 엽서", Motion.Solid, 1176, 626);
        Tint(card, "#FFF1D5");
        var frame = Motion.Node("컷인 창", null, 1128, 494);
        frame.Rest["position.y"] = 42;
        frame.Rest["mask"] = 1;
        frame.ParentId = card.Id;
        var scene = Motion.Node("노을 풍경", Picture(1440, 520, Sunset), 1440, 520);
        scene.ParentId = frame.Id;
        var caption = Motion.Node("우편 소인", Picture(1128, 80, Caption), 1128, 80);
        caption.ParentId = card.Id;
        caption.Rest["position.y"] = -250;
        var smile = Picture(280, 280, c => Fox(c, false));
        var wink = Picture(280, 280, c => Fox(c, true));
        var cat = Motion.Node("여우 이모지", smile, 290, 290);
        cat.ParentId = card.Id;
        cat.Rest["position.x"] = 510;
        var wipe = Motion.Node("대각선 전환", Motion.Solid, 1600, 900);
        Tint(wipe, "#332556");
        wipe.Rest["shader.wipe"] = 0;
        d.Nodes = [sky, card, frame, scene, caption, cat, wipe];
        Motion.SetLength(d, 4);
        void Curve(NodeDocument n, string property, params (int Frame, float Value)[] points)
        {
            foreach (var (f, value) in points) Motion.Set(d, n.Id, property, d.Seconds(f), value, true);
        }

        foreach (string axis in new[] { "scale.x", "scale.y" })
        {
            Curve(card, axis, (0, .05f), (12, 1.06f), (19, 1), (95, 1), (118, .7f));
            Curve(cat, axis, (0, 0), (10, 0), (18, 1.12f), (24, 1), (82, 1), (90, 0));
        }
        Curve(card, "rotation.z", (0, -15), (12, 5), (20, 2), (94, 2), (115, -6));
        Curve(card, "opacity", (0, 0), (8, 1), (98, 1), (109, 0));
        Curve(scene, "position.x", (0, 145), (105, -140));
        Curve(cat, "position.y", (0, -375), (18, -118), (24, -205), (40, -138), (56, -205), (72, -138), (90, -245));
        Curve(cat, "rotation.z", (0, 20), (18, -22), (24, -10), (56, -20), (82, 6));
        Motion.Set(d, cat.Id, "sprite", 0, smile, true);
        Motion.Set(d, cat.Id, "sprite", d.Seconds(22), wink, true);
        Motion.Set(d, cat.Id, "sprite", d.Seconds(38), smile, true);
        Curve(wipe, "shader.wipe", (0, 0), (88, 0), (103, 1), (111, 1), (120, 0));
        d.Clips[0].Markers.Add(new() { Time = d.Seconds(103), Name = "covered" });
        d.Clips[0].Markers.Add(new() { Time = d.Seconds(111), Name = "release" });
        var data = StudioData.Import(d);
        if (rig)
        {
            // Insert a neutral offset control while retaining the fox's original draw group.
            var control = Motion.Node("여우 컨트롤");
            control.ParentId = card.Id;
            control.Rest["pivot.x"] = 510;
            control.Rest["pivot.y"] = -205;
            var point = Motion.Node("목표점");
            point.Rest["position.x"] = 186;
            point.Rest["position.y"] = 90;
            d.Nodes.Add(control);
            d.Nodes.Add(point);
            cat.ParentId = control.Id;
            scene.ParentId = card.Id;
            scene.Rest["position.y"] = 42;
            data.Sync(d);
            data.Guides.Add(control.Id, new(Symbol.Circle, 82, "#6ED7FF"));
            data.Guides.Add(point.Id, new(Symbol.Cross, 18, "#FFC366"));
            data.Sets.Add(new("여우 반동", [cat.Id], ["position.y", "rotation.z", "scale.x", "scale.y"]));
            data.Sets.Add(new("창과 풍경", [frame.Id, scene.Id], ["position.x", "position.y"]));
            data.Sets.Add(new("목표에 맞추기", [cat.Id, point.Id], ["position.x", "position.y"]));
        }
        var session = new Session(d, pictures, data: data) { Property = "position.y" };
        session.Select(cat.Id);
        session.Seek(d.Seconds(24));
        return session;
    }

    private static void Tint(NodeDocument n, string hex)
    {
        var color = SKColor.Parse(hex);
        n.Rest["color.r"] = color.Red / 255f;
        n.Rest["color.g"] = color.Green / 255f;
        n.Rest["color.b"] = color.Blue / 255f;
    }

    private static SKPaint Paint(string hex) => new() { Color = SKColor.Parse(hex), IsAntialias = true };

    private static void Gradient(SKCanvas c, int height, params string[] colors)
    {
        using var shader = SKShader.CreateLinearGradient(new(0, 0), new(0, height),
            colors.Select(SKColor.Parse).ToArray(), SKShaderTileMode.Clamp);
        using var fill = new SKPaint { Shader = shader };
        c.DrawPaint(fill);
    }

    private static void Polygon(SKCanvas c, SKPaint ink, params float[] points)
    {
        using var path = new SKPath();
        path.MoveTo(points[0], points[1]);
        for (int i = 2; i < points.Length; i += 2) path.LineTo(points[i], points[i + 1]);
        path.Close();
        c.DrawPath(path, ink);
    }

    private static void Stars(SKCanvas c)
    {
        Gradient(c, 900, "#191d46", "#503877", "#a95678");
        var random = new Random(272);
        using var ink = Paint("#fdead6");
        for (int i = 0; i < 290; i++)
        {
            float x = random.Next(1600), y = random.Next(900);
            if (i % 11 != 0) c.DrawCircle(x, y, random.Next(1, 4) * .72f, ink);
            else
                Polygon(c, ink, x - 10, y, x - 2, y - 2, x, y - 14, x + 2, y - 2, x + 10, y, x + 2, y + 2, x, y + 14, x - 2, y + 2);
        }
        ink.Color = SKColor.Parse("#e699ae");
        ink.StrokeWidth = 2;
        foreach (int x in new[] { 340, 358, 1440 }) c.DrawLine(x, 24, x - 219, 168, ink);
    }

    private static void Sunset(SKCanvas c)
    {
        Gradient(c, 520, "#905085", "#f87468", "#ffcd80", "#e6807a", "#764277");
        using var ink = Paint("#ffefb8");
        c.DrawCircle(837, 212, 139, ink);
        var random = new Random(41);
        for (int i = 0; i < 74; i++)
            c.DrawRoundRect(837 + random.Next(-108, 96), random.Next(282, 475), random.Next(12, 124), 4, 2, 2, ink);
        ink.Color = SKColor.Parse("#ffd39b");
        for (int i = 0; i < 23; i++)
            c.DrawRoundRect(random.Next(1400), random.Next(28, 177), random.Next(35, 280), random.Next(2, 8), 4, 4, ink);
        ink.Color = SKColor.Parse("#c85b68");
        Polygon(c, ink, 0, 308, 0, 208, 240, 115, 293, 153, 376, 97, 480, 194, 540, 173, 735, 290, 857, 306, 958, 245, 1042, 193, 1137, 221, 1292, 93, 1440, 168, 1440, 308);
        ink.Color = SKColor.Parse("#824375");
        Polygon(c, ink, 0, 335, 0, 154, 200, 132, 348, 233, 402, 209, 506, 247, 637, 316, 734, 335);
        Polygon(c, ink, 906, 315, 1060, 258, 1108, 264, 1160, 213, 1230, 225, 1440, 146, 1440, 315);
        ink.Color = SKColor.Parse("#472e61");
        Polygon(c, ink, 0, 424, 0, 192, 298, 300, 396, 319, 562, 359, 322, 364);
        Polygon(c, ink, 971, 361, 1254, 280, 1440, 276, 1440, 437, 1262, 374);
        ink.Color = SKColor.Parse("#251d45");
        for (int i = 0; i < 145; i++)
        {
            float x = random.Next(1440), floor = 552 - Math.Abs(x - 805) * .25f;
            float h = random.Next(22, 175) * Math.Abs(x - 805) / 596;
            for (int b = 0; b < 3; b++)
            {
                float y = floor - h * (1 - b * .26f), w = h * (.10f + .035f * b);
                Polygon(c, ink, x, y, x + w, y + h * .61f, x - w, y + h * .61f);
            }
        }
        Polygon(c, ink, 0, 350, 805, 543, 1440, 376, 1440, 520, 0, 520);
        foreach (var (x, y) in new[] { (625, 97), (661, 115), (697, 79), (708, 137) })
            Polygon(c, ink, x - 15, y - 7, x, y - 1, x + 14, y - 12, x, y + 5);
    }

    private static void Caption(SKCanvas c)
    {
        using var ink = Paint("#33254b");
        using var face = SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Georgia" : "DejaVu Serif", SKFontStyle.BoldItalic);
        using var font = new SKFont(face, 54);
        c.DrawText("Golden Hour", 16, 57, SKTextAlign.Left, font, ink);
        using var mono = new SKFont(SKTypeface.Default, 20);
        c.DrawText("A I R   M A I L     /     0 7", 665, 49, SKTextAlign.Center, mono, ink);
        for (int i = 0; i < 8; i++)
        {
            ink.Color = SKColor.Parse(i % 2 == 0 ? "#df694d" : "#3c416a");
            int x = 881 + i * 30;
            Polygon(c, ink, x, 51, x + 13, 22, x + 31, 22, x + 18, 51);
        }
    }

    private static void Fox(SKCanvas c, bool wink, bool eyes = true)
    {
        using var ink = Paint("#fff4d6");
        c.DrawCircle(140, 140, 135, ink);
        ink.Color = SKColor.Parse("#224461");
        c.DrawCircle(140, 140, 124, ink);
        ink.Color = SKColor.Parse("#64ccc4");
        c.DrawCircle(140, 140, 117, ink);
        ink.Color = SKColor.Parse("#ff903f");
        Polygon(c, ink, 37, 154, 52, 33, 117, 80, 162, 80, 227, 33, 243, 154);
        c.DrawOval(140, 154, 104, 82, ink);
        ink.Color = SKColor.Parse("#fff2d6");
        Polygon(c, ink, 33, 150, 84, 154, 140, 183, 195, 154, 247, 150, 221, 211, 140, 248, 59, 211);
        ink.Color = SKColor.Parse("#64314a");
        Polygon(c, ink, 63, 90, 65, 59, 90, 83);
        Polygon(c, ink, 215, 90, 213, 59, 189, 83);
        c.DrawOval(140, 166, 14, 10, ink);
        if (eyes) FoxEyes(c, wink, ink);
        ink.Style = SKPaintStyle.Stroke;
        ink.StrokeCap = SKStrokeCap.Round;
        ink.StrokeWidth = 6;
        using var path = new SKPath();
        path.MoveTo(119, 180);
        path.QuadTo(126, 198, 140, 179);
        path.QuadTo(154, 198, 161, 180);
        c.DrawPath(path, ink);
        ink.Style = SKPaintStyle.Fill;
        ink.Color = SKColor.Parse("#f47764");
        c.DrawOval(77, 155, 16, 8, ink);
        c.DrawOval(203, 155, 16, 8, ink);
    }

    private static void FoxEyes(SKCanvas c, bool wink, SKPaint ink)
    {
        c.DrawOval(97, 132, 10, 15, ink);
        if (!wink) c.DrawOval(183, 132, 10, 15, ink);
        else Polygon(c, ink, 166, 134, 197, 118, 197, 129, 182, 133, 197, 139, 197, 147);
    }
}
