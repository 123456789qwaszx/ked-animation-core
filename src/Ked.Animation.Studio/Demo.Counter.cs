using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public static Session Counter()
    {
        var d = Motion.New();
        var images = new PictureBank();
        var frame = Motion.Node("반격 프레임", Motion.Solid, 1176, 296);
        Tint(frame, "#FFF3D8");
        var window = Motion.Node("컷인 창", null, 1160, 280);
        window.ParentId = frame.Id;
        window.Rest["mask"] = 1;
        var portrait = Motion.Node("초상화", Banner(images, false), 1200, 280);
        portrait.ParentId = window.Id;
        d.Nodes = [frame, window, portrait];
        Motion.SetLength(d, d.Seconds(48));
        var clip = d.Clips[0];
        clip.Name = "반격 컷인";
        foreach (var (f, x) in new[] { (0, -1420), (5, 72), (8, 0), (42, 0), (48, 1420) })
            Motion.Set(d, frame.Id, "position.x", d.Seconds(f), (float)x, true);
        clip.Markers.Add(new() { Time = d.Seconds(8), Name = "impact" });
        clip.Markers.Add(new() { Time = d.Seconds(42), Name = "exit" });
        var data = StudioData.Import(d);
        data.Arrangement = new(clip.Id, portrait.Id, [
            Shot.Create("일반 반격", 48) with { X = -68, Y = 174 },
            Shot.Create("보스 반격", 90) with { X = 68, Y = -174, Picture = Banner(images, true) }
        ]);
        var session = new Session(d, images, data: data);
        session.Seek(d.Seconds(12));
        return session;
    }

    private static string Banner(PictureBank images, bool boss)
    {
        using var bitmap = new SKBitmap(1200, 280);
        using var c = new SKCanvas(bitmap);
        c.Clear(SKColor.Parse(boss ? "#511F47" : "#153652"));
        using var ink = Paint(boss ? "#DF4648" : "#008D96");
        Polygon(c, ink, 0, 0, 550, 0, 290, 280, 0, 280);
        Polygon(c, ink, 320, 280, 1200, 218, 1200, 280);
        ink.Color = SKColor.Parse(boss ? "#FFBB53" : "#69E3D1");
        for (int x = 0; x < 520; x += 44)
            Polygon(c, ink, x, 0, x + 32, 0, x - 250, 280);
        for (int x = 1050; x < 1350; x += 53)
            Polygon(c, ink, x, 0, x + 35, 0, x - 130, 140);
        c.Save();
        c.Translate(15, -76);
        c.Scale(1.64f);
        Fox(c, boss);
        c.Restore();
        using var type = SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Arial" : "DejaVu Sans", SKFontStyle.Bold);
        using var sub = new SKFont(type, 26);
        c.DrawText(boss ? "02    /    B O S S" : "01    /    F O X", 512, 84, SKTextAlign.Left, sub, ink);
        using var font = new SKFont(type, 110);
        const string title = "COUNTER";
        font.ScaleX = 615 / font.MeasureText(title);
        c.Skew(-.18f, 0);
        c.DrawText(title, 512, 205, SKTextAlign.Left, font, ink);
        ink.Color = SKColor.Parse("#FFF3D8");
        c.DrawText(title, 510, 197, SKTextAlign.Left, font, ink);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return images.Add(png.ToArray());
    }
}
