using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public static Session Composite(bool sequence = false, bool production = false)
    {
        var d = Motion.New();
        var bank = new PictureBank();
        Motion.SetLength(d, d.Seconds(48));
        var clip = d.Clips[0];
        clip.Name = "사선 컷인";
        string Make(Action<SKCanvas> draw, int w = 1200, int h = 300)
        {
            using var image = new SKBitmap(w, h);
            using var canvas = new SKCanvas(image);
            canvas.Clear(SKColors.Transparent);
            draw(canvas);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return bank.Add(png.ToArray());
        }
        string Silhouette(bool outline) => Make(c =>
        {
            using var ink = Paint(outline ? "#FFE5AA" : "#FFFFFF");
            if (outline) { ink.Style = SKPaintStyle.Stroke; ink.StrokeWidth = 8; }
            Polygon(c, ink, 150, 10, 1186, 10, 1050, 290, 14, 290);
        });
        string PortraitPlate(bool boss, bool memory = false) => Make(c =>
        {
            Gradient(c, 300, memory ? "#5E4188" : boss ? "#612044" : "#124063", boss ? "#2B1236" : "#0A1D3C");
            using var ink = Paint(memory ? "#7761A4" : boss ? "#D63458" : "#008895");
            Polygon(c, ink, 0, 0, 630, 0, 405, 300, 0, 300);
            ink.Color = SKColor.Parse(memory ? "#E1B7FF" : boss ? "#FF7851" : "#5BEBD4");
            for (int x = 100; x < 1350; x += 44)
                Polygon(c, ink, x, 0, x + 24, 0, x - 170, x < 605 ? 300 : 56);
            c.Save();
            c.Translate(142, -48);
            c.Scale(416f / 280);
            Fox(c, false, eyes: false);
            c.Restore();
            c.Skew(-.15f, 0);
            using var font = new SKFont(SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Arial" : "DejaVu Sans", SKFontStyle.Bold), 88);
            string caption = memory ? "RECALL" : "COUNTER";
            font.ScaleX = 476 / font.MeasureText(caption);
            c.DrawText(caption, 602, 191, SKTextAlign.Left, font, ink);
            ink.Color = SKColor.Parse("#FFF5DA");
            c.DrawText(caption, 600, 185, SKTextAlign.Left, font, ink);
            font.Size = 23;
            c.DrawText(memory ? "03   /   E C H O" : boss ? "02   /   B O S S" : "01   /   F O X", 606, 105, SKTextAlign.Left, font, ink);
        });
        string Eyes(bool wink) => Make(c =>
        {
            using var ink = Paint("#64314A");
            c.Translate(-70, -112);
            FoxEyes(c, wink, ink);
        }, 140, 40);
        var group = Motion.Node("얼굴과 빛", null, 1200, 300);
        var rig = Motion.Node("이동 기준");
        var face = Motion.Node("초상화", PortraitPlate(false), 1200, 300);
        var eyes = Motion.Node("눈", Eyes(false), 208, 40 * 416f / 280);
        var streak = Motion.Node("가산광", Motion.Solid, 80, 600);
        var mask = Motion.Node("사선 매트", Silhouette(false), 1200, 300);
        var rim = Motion.Node("금빛 테두리", Silhouette(true), 1200, 300);
        d.Nodes = [group, rig, face, eyes, streak, mask, rim];
        foreach (var node in d.Nodes.Where(n => n != rig)) node.ParentId = rig.Id;
        eyes.ParentId = face.Id;
        eyes.Rest["position.x"] = -250;
        eyes.Rest["position.y"] = 198 - 132 * 416f / 280;
        streak.Rest["rotation.z"] = -26;
        streak.Rest["opacity"] = .32f;
        Tint(streak, "#B9FFFF");
        var data = StudioData.Import(d);
        foreach (var node in new[] { face, eyes, streak }) data.Links[node.Id] = new(group.Id, "");
        data.SetMix(d, group.Id, new()
        {
            Isolate = true, Matte = mask.Id,
            Stack = [new("tint", "#73EBFF"), new("flash", "#FFCD74"), new("wipe", "#FFF5BC")]
        });
        data.SetMix(d, streak.Id, new() { Additive = true });
        void Keys(NodeDocument node, string property, params (int Frame, float Value)[] keys)
        {
            foreach (var key in keys) Motion.Set(d, node.Id, property, d.Seconds(key.Frame), key.Value, true);
        }
        Keys(rig, "position.x", (0, -1500), (6, 35), (8, 0), (42, 0), (48, 1500));
        Keys(streak, "position.x", (0, -740), (8, -580), (26, 750));
        Keys(group, "fx.tint", (0, 1), (8, .16f), (42, .16f), (48, 1));
        Keys(group, "fx.flash", (0, 0), (7, 0), (9, .72f), (15, 0));
        Keys(group, "fx.wipe", (0, 1), (8, 0), (42, 0), (48, 1));
        clip.Markers.Add(new() { Name = "impact", Time = d.Seconds(9) });
        data.Arrangement = new(clip.Id, face.Id, [
            Shot.Create("일반 반격", 48) with { X = -68, Y = 175 },
            Shot.Create("보스 반격", 90) with
            {
                X = 68, Y = -175, Picture = PortraitPlate(true), DetailPicture = Eyes(true),
                Effects = [new(group.Id, "flash", "#FF5874", .52f), new(group.Id, "tint", "#FF8361", 1.2f)]
            }
        ], eyes.Id);
        if (sequence)
        {
            rig.Rest["scale.x"] = rig.Rest["scale.y"] = .77f;
            Keys(streak, "position.x", (8, -690), (20, 690), (42, 690));
            var cycle = new ChannelRef(streak.Id, "position.x");
            var pair = data.Arrangement;
            var a = pair.Shots[0] with { Start = 24, X = -154, Y = 257, Cycle = cycle };
            var b = pair.Shots[1] with { Start = 30, X = 0, Y = 0, Cycle = cycle };
            var c = Shot.Create("회상", 72, 36) with
            {
                X = 154, Y = -257, Picture = PortraitPlate(false, true), Cycle = cycle,
                Effects = [new(group.Id, "tint", "#B7A3FF", 2), new(group.Id, "flash", "#B9BBFF", .75f)]
            };
            if (production)
            {
                clip.Name = "반격 컷인";
                rig.Name = "창 컨트롤";
                var offset = Motion.Node("얼굴 컨트롤");
                offset.ParentId = rig.Id;
                face.ParentId = offset.Id;
                d.Nodes.Add(offset);
                data.Sync(d);
                data.Guides.Add(rig.Id, new(Symbol.Box, 44, "#76FFD6"));
                data.Guides.Add(offset.Id, new(Symbol.Circle, 25, "#FFCE75"));
                offset.Rest["pivot.x"] = -242;
                Keys(offset, "position.y", (0, -42), (6, 9), (10, 0), (42, 0), (48, 12));
                data.Sets.Add(new("얼굴 반동", [offset.Id], ["position.y"]));
                data.Arrangement = pair with { Shots = [a with { Start = 0 }, b with { Start = 6 }, c with { Start = 12 }] };
                return new Session(d, bank, data: data);
            }
            string before = Make(canvas => { canvas.Scale(1600f / 1440, 900f / 520); Sunset(canvas); }, 1600, 900);
            string after = Make(Stars, 1600, 900);
            data.Arrangement = pair with { Shots = [a, b, c], Screen = new(0, 12, before, after) };
        }
        var session = new Session(d, bank, data: data);
        if (sequence) session.SelectShot(data.Arrangement.Shots[2].Id);
        session.Seek(d.Seconds(sequence ? 52 : 14));
        session.Property = "fx.flash";
        return session;
    }
}
