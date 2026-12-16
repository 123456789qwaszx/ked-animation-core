using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public static readonly (string Id, string Title, int Frame, Func<Session> Create)[] Examples =
    [
        ("Popup", "사진 팝업", 16, Popup),
        ("Surprise", "놀람 이모지", 12, Surprise),
        ("CounterStrike", "반격 컷인", 30, () => Composite(sequence: true, production: true)),
        ("Diagonal", "사선 전환", 5, Diagonal),
        ("Damage", "피격 효과", 3, Damage)
    ];

    private static string Image(PictureBank bank, int width, int height, Action<SKCanvas> draw)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        draw(canvas);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return bank.Add(encoded.ToArray());
    }

    private static void Keys(AnimationDocument d, NodeDocument node, string channel, params (int Frame, float Value)[] keys)
    {
        foreach (var (frame, value) in keys) Motion.Set(d, node.Id, channel, d.Seconds(frame), value, true);
    }

    private static Session Popup()
    {
        var d = Motion.New();
        var bank = new PictureBank();
        var root = Motion.Node("액자 컨트롤");
        root.Rest["pivot.y"] = -220;
        var shadow = Motion.Node("그림자", Motion.Solid, 1040, 668);
        Tint(shadow, "#130E31");
        shadow.Rest["opacity"] = .54f;
        shadow.Rest["position.x"] = 20;
        shadow.Rest["position.y"] = -26;
        var paper = Motion.Node("인화지", Motion.Solid, 1040, 668);
        Tint(paper, "#FFF2D6");
        var well = Motion.Node("사진 바탕", Motion.Solid, 984, 514);
        Tint(well, "#231B45");
        well.Rest["position.y"] = 48;
        var photo = Motion.Node("사진", Image(bank, 984, 514, c =>
        {
            c.Translate(-217, -3);
            Sunset(c);
        }), 984, 514);
        photo.Rest["position.y"] = 48;
        var title = Motion.Node("소인", Image(bank, 1128, 80, Caption), 968, 69);
        title.Rest["position.y"] = -270;
        foreach (var child in new[] { shadow, paper, well, photo, title }) child.ParentId = root.Id;
        d.Nodes = [root, shadow, paper, well, photo, title];
        Motion.SetLength(d, d.Seconds(48));
        var clip = d.Clips[0];
        clip.Name = "사진 팝업";
        foreach (var axis in new[] { "scale.x", "scale.y" })
            Keys(d, root, axis, (0, .6f), (5, 1.08f), (8, 1), (42, 1), (48, .82f));
        Keys(d, root, "rotation.z", (0, -12), (6, 5), (8, 2), (42, 2), (48, -6));
        Keys(d, root, "opacity", (0, 0), (4, 1), (42, 1), (48, 0));
        var data = StudioData.Import(d);
        data.Guides.Add(root.Id, new(Symbol.Box, 32, "#63F3CF"));
        var portrait = Image(bank, 600, 900, c =>
        {
            c.Translate(-490, 0);
            Stars(c);
            c.Translate(510, 158);
            c.Scale(2);
            Fox(c, true);
        });
        data.Art.Add(portrait, Artwork.Original(bank, portrait));
        data.Arrangement = new(clip.Id, photo.Id, [Shot.Create("엽서", 60)]);
        return new Session(d, bank, data: data);
    }

    private static Session Surprise()
    {
        var d = Motion.New();
        var bank = new PictureBank();
        var target = Motion.Node("이동 대상");
        var anchor = Motion.Node("부착점");
        anchor.ParentId = target.Id;
        anchor.Rest["position.x"] = 74;
        anchor.Rest["position.y"] = 56;
        var mark = Motion.Node("느낌표", Image(bank, 380, 420, c =>
        {
            using var p = Paint("#35244B");
            Polygon(c, p, 14, 213, 86, 172, 51, 57, 137, 94, 222, 8, 244, 97, 344, 70,
                309, 182, 371, 227, 284, 264, 290, 354, 205, 323, 87, 405, 103, 297, 15, 322, 58, 244);
            p.Color = SKColor.Parse("#FF7951");
            Polygon(c, p, 42, 213, 108, 179, 76, 87, 145, 113, 214, 38, 232, 119, 320, 93,
                285, 188, 345, 223, 265, 251, 275, 332, 202, 302, 110, 373, 122, 273, 43, 300, 80, 240);
            p.Color = SKColor.Parse("#FFBF48");
            c.DrawCircle(189, 200, 114, p);
            p.Color = SKColor.Parse("#35244B");
            Polygon(c, p, 148, 84, 244, 84, 211, 234, 155, 234);
            c.DrawCircle(177, 276, 36, p);
            p.Color = SKColor.Parse("#FFF7CE");
            Polygon(c, p, 160, 96, 228, 96, 201, 220, 167, 220);
            c.DrawCircle(177, 274, 24, p);
        }), 304, 336);
        mark.ParentId = anchor.Id;
        mark.Rest["pivot.y"] = -138;
        mark.Rest["position.y"] = 138;
        d.Nodes = [target, anchor, mark];
        Motion.SetLength(d, d.Seconds(36));
        d.Clips[0].Name = "놀람 이모지";
        Keys(d, target, "position.x", (0, -255), (36, 230));
        Keys(d, target, "position.y", (0, -215), (18, -145), (36, -215));
        Keys(d, mark, "position.y", (0, 108), (5, 196), (9, 138), (13, 154), (17, 138), (29, 138), (36, 80));
        Keys(d, mark, "rotation.z", (0, -16), (6, 13), (10, -10), (14, 8), (18, -4), (22, 2), (26, 0));
        foreach (var axis in new[] { "scale.x", "scale.y" })
            Keys(d, mark, axis, (0, 0), (5, 1.22f), (9, .91f), (13, 1), (30, 1), (36, 0));
        var data = StudioData.Import(d);
        data.Guides.Add(anchor.Id, new(Symbol.Cross, 20, "#FFCE70"));
        data.Guides.Add(target.Id, new(Symbol.Circle, 18, "#63F3CF"));
        data.Sets.Add(new("반동", [mark.Id], ["position.y", "rotation.z", "scale.x", "scale.y"], "rotation.z"));
        var result = new Session(d, bank, data: data);
        result.Select(mark.Id);
        result.Property = "rotation.z";
        return result;
    }

    private static Session Diagonal()
    {
        var bank = new PictureBank();
        var d = Motion.New();
        Motion.SetLength(d, d.Seconds(24));
        var clip = d.Clips[0];
        clip.Name = "사선 전환";
        var sparkle = Motion.Node("경계 섬광", Image(bank, 180, 180, c =>
        {
            using var p = Paint("#FFEDB7");
            Polygon(c, p, 90, 0, 107, 73, 180, 90, 107, 107, 90, 180, 73, 107, 0, 90, 73, 73);
        }), 124, 124);
        d.Nodes = [sparkle];
        Keys(d, sparkle, "position.x", (0, -650), (8, 930), (16, -940), (24, 595));
        Keys(d, sparkle, "opacity", (0, 0), (3, 1), (7, 0), (17, 0), (21, 1), (24, 0));
        var data = StudioData.Import(d);
        var a = Image(bank, 1600, 900, c => { c.Scale(900f / 520); c.Translate(-340, 0); Sunset(c); });
        var b = Image(bank, 1600, 900, Stars);
        data.Arrangement = new(clip.Id, sparkle.Id, [Shot.Create("섬광", 24)], Screen: new(0, 12, a, b));
        return new Session(d, bank, data: data);
    }

    private static Session Damage()
    {
        var bank = new PictureBank();
        var d = Motion.New();
        Motion.SetLength(d, d.Seconds(24));
        d.Clips[0].Name = "피격 효과";
        var scene = Motion.Node("피격 대상");
        var bg = Motion.Node("배경", Image(bank, 1600, 900, Stars), 1600, 900);
        var subject = Motion.Node("대상", Image(bank, 280, 280, c => Fox(c, false)), 480, 480);
        bg.ParentId = subject.ParentId = scene.Id;
        var ui = Motion.Node("상태 표시 · 효과 제외", Image(bank, 466, 72, c =>
        {
            using var ink = Paint("#211D3A");
            c.DrawRoundRect(0, 0, 466, 72, 20, 20, ink);
            ink.Color = SKColor.Parse("#8FF1D4");
            for (int i = 0; i < 8; i++) c.DrawRoundRect(88 + i * 39, 24, 34, 24, 4, 4, ink);
            c.DrawRect(34, 16, 12, 40, ink);
            c.DrawRect(20, 30, 40, 12, ink);
        }), 466, 72);
        ui.Rest["position.x"] = -508;
        ui.Rest["position.y"] = 360;
        d.Nodes = [scene, bg, subject, ui];
        var data = StudioData.Import(d);
        data.SetMix(d, scene.Id, new() { Isolate = true, Stack = [new("tint", "#FF3255"), new("flash", "#FFE9BE")] });
        Keys(d, scene, "fx.tint", (0, 0), (4, .9f), (10, .32f), (24, 0));
        Keys(d, scene, "fx.flash", (0, 0), (2, .74f), (5, 0), (7, .14f), (11, 0));
        var result = new Session(d, bank, data: data);
        result.Select(scene.Id);
        result.Property = "fx.flash";
        return result;
    }
}
