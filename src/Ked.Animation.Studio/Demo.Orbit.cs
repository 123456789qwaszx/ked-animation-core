using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public const string OrbitTitle = "별빛 점프";

    public static Session Orbit()
    {
        var (d, bank, data) = JumpScene();
        var s = new Session(d, bank, data: data) { Property = MotionPath.Progress };
        s.Seek(d.Seconds(18));
        return s;
    }

    private static (AnimationDocument, PictureBank, StudioData) JumpScene()
    {
        var d = Motion.New();
        var bank = new PictureBank();
        string Add(int w, int h, Action<SKCanvas> draw)
        {
            using var bitmap = new SKBitmap(w, h);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Transparent);
            draw(canvas);
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            return bank.Add(png.ToArray());
        }
        var sky = Motion.Node("밤하늘", Add(1600, 900, c =>
        {
            Stars(c);
            using var ink = Paint("#58427B");
            c.DrawOval(840, 1040, 930, 350, ink);
            ink.Color = SKColor.Parse("#332E5D");
            c.DrawOval(20, 1080, 1080, 443, ink);
            ink.Color = SKColor.Parse("#242145");
            c.DrawOval(1560, 1100, 1450, 393, ink);
        }), 1600, 900);
        sky.Rest["drawOrder"] = -1;
        var fox = Motion.Node("여우", Add(280, 280, c => Fox(c, false)), 220, 220);
        var star = Add(120, 120, c =>
        {
            using var ink = Paint("#FFD48A");
            Polygon(c, ink, 0, 60, 43, 43, 60, 0, 77, 43, 120, 60, 77, 77, 60, 120, 43, 77);
            ink.Color = SKColor.Parse("#FFF9CF");
            c.DrawCircle(60, 60, 19, ink);
        });
        var left = Motion.Node("왼쪽 별", star, 92, 92);
        var right = Motion.Node("오른쪽 별", star, 105, 105);
        left.Rest["position.x"] = -560;
        right.Rest["position.x"] = 560;
        left.Rest["position.y"] = right.Rest["position.y"] = 150;
        d.Nodes = [fox, left, right, sky];
        d.Clips[0].Name = OrbitTitle;
        Motion.SetLength(d, d.Seconds(36));
        foreach (var (f, x, y) in new[] { (0, -570, -188), (18, 0, 164), (36, 570, -188) })
        {
            Motion.Set(d, fox.Id, "position.x", d.Seconds(f), x, true);
            Motion.Set(d, fox.Id, "position.y", d.Seconds(f), y, true);
        }
        foreach (var (f, turn, sx, sy) in new[] { (0, -12f, 1.18f, .8f), (9, 16, .92f, 1.08f),
            (18, 0, 1, 1), (30, -18, .9f, 1.1f), (36, 7, 1.25f, .75f) })
        {
            Motion.Set(d, fox.Id, "rotation.z", d.Seconds(f), turn, true);
            Motion.Set(d, fox.Id, "scale.x", d.Seconds(f), sx, true);
            Motion.Set(d, fox.Id, "scale.y", d.Seconds(f), sy, true);
        }
        MotionPath.Convert(d, fox.Id);
        var data = StudioData.Import(d);
        data.Picker = [
            new(0, "왼쪽 별", [left.Id]), new(2, "오른쪽 별", [right.Id]),
            new(1, "별 둘", [left.Id, right.Id]), new(4, "여우", [fox.Id]),
            new(7, "전체", [left.Id, right.Id, fox.Id])
        ];
        SavedPose Pose(string name, float angle, float sx, float sy, float flare) => new(name, [
            new(fox.Id, "rotation.z", angle), new(fox.Id, "scale.x", sx), new(fox.Id, "scale.y", sy),
            new(left.Id, "rotation.z", -angle), new(right.Id, "rotation.z", angle),
            new(left.Id, "scale.x", flare), new(left.Id, "scale.y", flare),
            new(right.Id, "scale.x", flare), new(right.Id, "scale.y", flare)
        ]);
        data.Poses = [Pose("도약", 25, .8f, 1.25f, .65f), Pose("착지", -12, 1.28f, .72f, 1.6f), Pose("기본", 0, 1, 1, 1)];
        return (d, bank, data);
    }
}
