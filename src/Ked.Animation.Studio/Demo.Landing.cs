using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    // The left eye is (400,300) in the untrimmed file and (260,250) in the cropped revision.
    public static byte[] Portrait(bool trimmed, bool wink = false)
    {
        using var bitmap = new SKBitmap(trimmed ? 660 : 800, trimmed ? 430 : 480);
        using var c = new SKCanvas(bitmap);
        c.Clear(SKColors.Transparent);
        if (trimmed) c.Translate(-140, -50);
        c.Save();
        c.Translate(206, 36);
        c.Scale(2);
        Fox(c, wink);
        c.Restore();
        using var ink = Paint(trimmed ? "#ffe487" : "#fff5de");
        foreach (int x in new[] { 230, 699 })
            Polygon(c, ink, x, 167, x + 7, 200, x + 31, 208, x + 7, 216, x, 249,
                x - 7, 216, x - 31, 208, x - 7, 200);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    public static Session Landing()
    {
        var d = Motion.New();
        Motion.SetLength(d, d.Seconds(48));
        var bank = new PictureBank();
        var id = "art-" + Guid.NewGuid().ToString("N");
        var hash = bank.Add(Portrait(false));
        var wink = bank.Add(Portrait(false, true));
        var rig = Motion.Node("착지 로케이터");
        rig.Rest["position.y"] = 105;
        var border = Motion.Node("컷인 프레임", Motion.Solid, 950, 352);
        Tint(border, "#FFDE9A");
        var window = Motion.Node("컷인 창", Motion.Solid, 930, 332);
        Tint(window, "#24586D");
        window.Rest["mask"] = 1;
        var face = Motion.Node("얼굴", id, 800, 480);
        face.ParentId = rig.Id;
        face.Rest["pivot.x"] = 40;
        face.Rest["pivot.y"] = -60;
        var flash = Motion.Node("섬광", Motion.Solid, 930, 332);
        d.Nodes = [border, window, rig, face, flash];
        void Keys(NodeDocument node, string channel, params (int Frame, float Value)[] points)
        {
            foreach (var (f, v) in points) Motion.Set(d, node.Id, channel, d.Seconds(f), v, true);
        }
        Keys(rig, "position.x", (0, -1350), (6, 0), (8, -45), (42, -45), (48, 1350));
        Keys(face, "position.y", (0, -340), (10, 43), (16, -88), (21, -24), (24, -55), (30, -55), (42, -55), (48, -230));
        Keys(face, "rotation.z", (0, -15), (10, 8), (16, -8), (24, 0), (42, 0), (48, 16));
        Keys(face, "scale.y", (0, 1), (16, .9f), (21, 1.07f), (24, 1));
        Keys(flash, "opacity", (0, 0), (23, 0), (24, .36f), (28, 0));
        Motion.Set(d, face.Id, "sprite", d.Seconds(24), wink, true);
        Motion.Set(d, face.Id, "sprite", d.Seconds(27), id, true);
        var clip = d.Clips[0];
        clip.Name = "착지 컷인";
        clip.Markers.Add(new() { Name = "flash", Time = d.Seconds(24) });
        var data = StudioData.Import(d);
        data.Links[face.Id] = new("", window.Id);
        data.Links[flash.Id] = new("", window.Id);
        data.Guides[rig.Id] = new(Symbol.Cross, 25, "#66E2C6");
        data.Art[id] = Artwork.Original(bank, hash) with { RegisterX = 400, RegisterY = 300 };
        data.Arrangement = new(clip.Id, face.Id, [
            Shot.Create("일반 착지", 48) with { Y = 195 },
            Shot.Create("보스 착지", 90) with { Y = -195, Picture = wink }
        ]);
        var s = new Session(d, bank, data: data);
        s.Select(face.Id);
        s.Property = "position.y";
        s.Seek(d.Seconds(20));
        return s;
    }
}
