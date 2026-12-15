using System.Runtime.InteropServices;
using System.Text.Json;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;
using SkiaSharp;

namespace Ked.Animation.Studio.Tests;

public sealed partial class ProductionTests
{
    private static string Snapshot(Session s) => s.Document.Save() + s.Data.Save();

    private static void Revise(Session s, string example)
    {
        switch (example)
        {
            case "Popup":
                var portrait = s.Data.Art.Single().Key;
                s.ApplyPicture(portrait, PictureEdit.Shot);
                s.UpdateShot(s.CurrentShot with { Sizing = SlotSizing.Fit, X = 80, Length = 84 });
                s.UpdateShot(s.CurrentShot with { Sizing = SlotSizing.Fill });
                break;
            case "Surprise":
                s.Select(s.Document.Nodes.Single(n => n.Name == "부착점").Id);
                s.AutoKey = false;
                s.Set("scale.x", -1);
                s.Set("position.x", -100);
                break;
            case "CounterStrike":
                var shot = s.Data.Arrangement!.Shots[1];
                s.SelectShot(shot.Id);
                s.ShowSource();
                var rig = s.Document.Nodes.Single(n => n.Name == "창 컨트롤");
                s.Select(rig.Id);
                s.Seek(.2);
                s.Set("position.x", 66);
                s.ShowArrangement();
                s.UpdateShot(s.CurrentShot with { DetailPicture = null });
                var group = s.Document.Nodes.Single(n => n.Name == "얼굴과 빛").Id;
                s.OverrideEffect(group, "flash", new(group, "flash", "#5AB7FF", .84f));
                break;
            case "Diagonal":
                s.SetScreen(s.Data.Arrangement!.Screen! with { Cut = 14, Color = "#164550" });
                break;
            case "Damage":
                s.Seek(2d / 30);
                s.Set("fx.flash", .42f);
                s.ScaleDuration(36);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(example));
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public void ProductionEditsUndoRedoReloadAndMatchEveryExportedFrame(int index)
    {
        var ex = Demo.Examples[index];
        using var s = ex.Create();
        var initial = Snapshot(s);
        CheckOutput(s, ex.Id, ex.Frame);
        Revise(s, ex.Id);
        var revised = Snapshot(s);
        Assert.That(revised, Is.Not.EqualTo(initial));
        Assert.That(s.Dirty, Is.True);
        while (s.CanUndo) s.Undo();
        Assert.That(Snapshot(s), Is.EqualTo(initial));
        Assert.That(s.Dirty, Is.False);
        while (s.CanRedo) s.Undo(true);
        Assert.That(Snapshot(s), Is.EqualTo(revised));
        CheckOutput(s, ex.Id + "-Edit", ex.Frame);
    }

    private static void CheckOutput(Session s, string id, int reference)
    {
        var original = MotionFile.Save(s.Document, s.Pictures, s.Data);
        var (d, bank, data) = MotionFile.Read(original);
        using var reopened = new Session(d, bank, data: data);
        Assert.That(Snapshot(reopened), Is.EqualTo(Snapshot(s)));
        var bytes = MotionFile.Export(d, bank, data);
        using var file = JsonDocument.Parse(bytes);
        var bundle = file.RootElement;
        var p = new TimelinePlayer(AnimationJson.Deserialize(bundle.GetProperty("animation").GetString()!));
        Assert.That(p.Duration, Is.EqualTo(s.Duration).Within(1e-8));
        using var images = new PictureBank();
        var hashes = bundle.GetProperty("images").EnumerateArray().ToDictionary(
            e => e.GetProperty("id").GetString()!, e => images.Add(e.GetProperty("png").GetBytesFromBase64()));
        var options = new JsonSerializerOptions { IncludeFields = true };
        var links = bundle.TryGetProperty("layout", out var layout) ? layout.Deserialize<VisualLink[]>(options)! : data.RenderLinks(d);
        var effects = bundle.TryGetProperty("composition", out var composition) ? composition.Deserialize<CompositeLayer[]>(options) : null;
        var runtime = new SceneLayout(p.Asset.Rig.Nodes, links, effects);
        var a = new CompositeCanvas(reopened.Layout, key => Stage.Pixels(reopened.Bitmap(key)));
        var b = new CompositeCanvas(runtime, key => Stage.Pixels(images[hashes[key]].Bitmap));
        int end = (int)Math.Round(s.Duration * s.Fps);
        var frames = Enumerable.Range(0, end + 1);
        var random = new Random(93);
        var hits = new List<MarkerHit>();
        p.Play();
        int from = 0;
        foreach (var f in frames.Concat(frames.Reverse()).Concat(frames.OrderBy(_ => random.Next())))
        {
            if (from++ <= end) p.Advance(1d / s.Fps * (f == 0 ? 0 : 1), hits);
            else p.Seek(d.Seconds(f));
            reopened.Seek(d.Seconds(f));
            var source = reopened.Player.Frame;
            Assert.That(p.Time, Is.EqualTo(reopened.Time).Within(1e-8));
            foreach (var item in source.Pose)
            {
                var other = p.Frame.Pose[item.Key];
                if (item.Value.Kind == ValueKind.Number)
                {
                    if (Math.Abs(item.Value.Number - other.Number) > .0001)
                        Assert.Fail($"{id} {f}f {item.Key.Property}: {item.Value.Number} != {other.Number}");
                }
                else Assert.That(other, Is.EqualTo(item.Value));
            }
            var expected = reopened.Layout.Evaluate(source);
            var actual = runtime.Evaluate(p.Frame);
            for (int i = 0; i < actual.Count; i++)
            {
                var x = expected[i]; var y = actual[i];
                Assert.That(y.Id, Is.EqualTo(x.Id));
                Assert.That(y.Alpha, Is.EqualTo(x.Alpha).Within(.0001));
                Assert.That(y.Clip, Is.EqualTo(x.Clip));
                var m = source[x.Id].World;
                var n = p.Frame[y.Id].World;
                Assert.That(n.Translation.X, Is.EqualTo(m.Translation.X).Within(.001));
                Assert.That(n.Translation.Y, Is.EqualTo(m.Translation.Y).Within(.001));
            }
        }
        if (id.StartsWith("Diagonal"))
            Assert.That(hits.Single(h => h.Marker.Name == "screen.swap").Time * 30, Is.EqualTo(id == "Diagonal" ? 12 : 14).Within(.0001));
        string? output = Environment.GetEnvironmentVariable("KED_CAPTURE");
        string? folder = output == null ? null : Path.Combine(output, "Production");
        if (folder != null)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, id + ".kedmotion"), original);
            File.WriteAllBytes(Path.Combine(folder, id + ".motion.json"), bytes);
            if (id == "Popup") File.WriteAllBytes(Path.Combine(folder, "Portrait.png"), bank[data.Art.Single().Value.Hash].Png);
        }
        foreach (int frame in new[] { 0, reference, end })
        {
            p.Seek(d.Seconds(frame));
            reopened.Seek(p.Time);
            a.Render(reopened.Player.Frame);
            b.Render(p.Frame);
            Assert.That(b.Output.Pixels.AsSpan().SequenceEqual(a.Output.Pixels), Is.True, id + " " + frame);
            if (folder == null) continue;
            using var bmp = new SKBitmap(1600, 900, SKColorType.Rgba8888, SKAlphaType.Premul);
            Marshal.Copy(a.Output.Pixels, 0, bmp.GetPixels(), a.Output.Pixels.Length);
            using var png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(folder, $"{id}-{frame:D2}f.png"), png.ToArray());
        }
    }
}
