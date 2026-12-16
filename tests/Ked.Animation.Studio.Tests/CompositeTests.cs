using System.Text.Json;
using System.Diagnostics;
using Ked.Animation.Core;
using SkiaSharp;
using Ked.Animation.Studio;
using Ked.Animation.Authoring;
using Ked.Animation.Presentation;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class CompositeTests
{
    private static AnimationDocument Two()
    {
        var d = Motion.New();
        var group = Motion.Node("묶음");
        var a = Motion.Node("첫 그림", Motion.Solid, 60, 30);
        var b = Motion.Node("둘째 그림", Motion.Solid, 60, 30);
        a.ParentId = b.ParentId = group.Id;
        group.Rest["opacity"] = .5f;
        d.Nodes = [group, a, b];
        return d;
    }

    [Test]
    public void HalfOpacityOnTheCombinedResultIsNotAppliedTwice()
    {
        using var s = new Session(Two(), new());
        static int Center(Session session)
        {
            var canvas = new CompositeCanvas(session.Layout, _ => throw new Exception(), 96, 64);
            canvas.Render(session.Player.Frame);
            return (int)((uint)canvas.Output.Pixels[32 * 96 + 48] >> 24);
        }
        Assert.That(Center(s), Is.EqualTo(192));
        s.SetMix(new() { Isolate = true });
        Assert.That(Center(s), Is.EqualTo(128));
        s.Undo();
        Assert.That(Center(s), Is.EqualTo(192));
        s.Undo(true);
        Assert.That(Center(s), Is.EqualTo(128));
    }

    [Test]
    public void BilinearSampleClampsAtTheLastColumnAndAlphaReturnsToStraight()
    {
        var image = new PixelPlane(2, 2);
        image.Pixels[1] = 0xff;
        Assert.That(image.Sample(1, .5f), Is.EqualTo(128));
        var d = Two();
        d.Nodes[2].Rest["color.g"] = 0f;
        using var s = new Session(d, new());
        s.SetMix(new() { Isolate = true });
        var canvas = new CompositeCanvas(s.Layout, _ => throw new Exception(), 1, 1);
        canvas.Render(s.Player.Frame, straight: true);
        Assert.That((uint)canvas.Output.Pixels[0], Is.EqualTo(0x80ff00ffu));
    }

    [Test]
    public void ATransformedMatteUsesItsOwnAlphaAndNeverPaintsOrReceivesClicks()
    {
        var d = Two();
        var bank = new PictureBank();
        using var image = new SKBitmap(4, 2);
        image.Erase(SKColors.Transparent);
        image.SetPixel(0, 0, SKColors.White);
        image.SetPixel(1, 0, new SKColor(0, 0, 0, 64));
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        var matte = Motion.Node("매트", bank.Add(png.ToArray()), 4, 2);
        matte.Rest["position.x"] = 2;
        d.Nodes.Add(matte);
        d.Nodes[0].Rest["opacity"] = 1;
        using var s = new Session(d, bank);
        foreach (bool invert in new[] { false, true })
        {
            s.SetMix(new() { Matte = matte.Id, Inverted = invert, Isolate = true });
            var canvas = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)), 8, 2);
            canvas.Render(s.Player.Frame);
            int[] alphas = canvas.Output.Pixels.Select(p => (int)((uint)p >> 24)).ToArray();
            int[] expected = [0, 0, 0, 0, 255, 64, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
            Assert.That(alphas, Is.EqualTo(expected.Select(a => invert ? 255 - a : a)));
            Assert.That(canvas.Allows(d.Nodes[1].Id, .5f, -.5f), Is.EqualTo(!invert));
            Assert.That(canvas.Allows(matte.Id, .5f, -.5f), Is.False);
        }
        var state = s.Data.Save();
        Assert.Throws<ArgumentException>(() => s.SetMix(new() { Matte = s.NodeId }));
        Assert.Throws<ArgumentException>(() => s.Edit(doc => Motion.RemoveNode(doc, matte.Id)));
        Assert.That(s.Data.Save(), Is.EqualTo(state));
    }

    [Test]
    public void StackOrderBypassAndWipeUseTheSameKeys()
    {
        var d = Two();
        d.Nodes[0].Rest["opacity"] = 1;
        d.Nodes[0].Rest["size.x"] = 60;
        d.Nodes[0].Rest["size.y"] = 30;
        using var s = new Session(d, new());
        var flash = new EffectSetting("flash", "#FF0000");
        var tint = new EffectSetting("tint", "#0000FF");
        var wipe = new EffectSetting("wipe", "#00FF00");
        s.SetMix(new() { Stack = [flash, tint, wipe] });
        s.AutoKey = true;
        s.Set("fx.flash", 1);
        s.Set("fx.tint", 1);
        s.Set("fx.wipe", .5f);
        var before = s.Document.Save();
        uint Pixel(int x)
        {
            var canvas = new CompositeCanvas(s.Layout, _ => throw new Exception(), 60, 30);
            canvas.Render(s.Player.Frame);
            return (uint)canvas.Output.Pixels[15 * 60 + x];
        }
        Assert.That(Pixel(10), Is.EqualTo(0xff000000u));
        Assert.That(Pixel(52), Is.Zero);
        Assert.That(Pixel(30), Is.EqualTo(0xff00ff00u));
        s.SetMix(new() { Stack = [tint, wipe, flash] });
        Assert.That(Pixel(10), Is.EqualTo(0xff0000ffu));
        Assert.That(Pixel(30), Is.EqualTo(0xff0000ffu));
        s.SetMix(new() { Stack = [tint, wipe, flash with { Bypass = true }] });
        Assert.That(Pixel(10), Is.EqualTo(0xffff0000u));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Assert.Throws<InvalidOperationException>(() => s.SetMix(new() { Stack = [tint, wipe] }));
        s.Data.Mixing[s.NodeId] = new() { Stack = [new("blur", "#000000")] };
        Assert.Throws<ArgumentException>(() => MotionFile.Export(s.Document, s.Pictures, s.Data));
    }

    [Test]
    public void NestedAdditiveLayerAddsToTheGroupBeforeItsOpacityIsApplied()
    {
        var d = Two();
        d.Nodes[1].Rest["color.b"] = 0f;
        d.Nodes[2].Rest["color.r"] = 0f;
        using var s = new Session(d, new());
        s.SetMix(new() { Isolate = true });
        s.Select(d.Nodes[2].Id);
        s.SetMix(new() { Additive = true, Isolate = true });
        var canvas = new CompositeCanvas(s.Layout, _ => throw new Exception(), 2, 1);
        canvas.Render(s.Player.Frame);
        Assert.That((uint)canvas.Output.Pixels[0], Is.EqualTo(0x80808080u));
        Assert.That(canvas.ScratchBytes, Is.EqualTo(2 * 2 * sizeof(int) * Math.Min(Environment.ProcessorCount, 8)));
    }

    [Test]
    public void EyeAndPortraitOverridesStayIndependentOfEachOtherAndOfSpriteKeys()
    {
        using var s = Demo.Composite();
        var pair = s.Data.Arrangement!;
        var boss = pair.Shots[1];
        s.SelectShot(boss.Id);
        s.ShowSource();
        var eye = pair.DetailSlot!;
        var original = s.Document.Nodes.Single(n => n.Id == eye).Rest["sprite"].Token;
        s.Edit(d => Motion.Set(d, eye, "sprite", d.Seconds(8), "", true));
        s.ShowArrangement();
        string Read(Shot shot, string id) => s.Player.Frame.Pose[new(shot.Target(id), "sprite")].Token;
        Assert.That(Read(pair.Shots[0], eye), Is.Empty);
        Assert.That(Read(boss, eye), Is.EqualTo(boss.DetailPicture));
        s.UpdateShot(boss with { DetailPicture = null });
        Assert.That(Read(boss, eye), Is.Empty);
        Assert.That(Read(boss, pair.Slot), Is.EqualTo(boss.Picture));
        s.ApplyPicture(original!, PictureEdit.Detail);
        Assert.That(Read(boss, eye), Is.EqualTo(original));
        s.Undo();
        Assert.That(Read(boss, eye), Is.Empty);
        s.Undo();
        Assert.That(Read(boss, eye), Is.EqualTo(boss.DetailPicture));
    }

    [Test]
    public void ReopenedProjectAndRuntimeBundleMatchThroughSeeksAndKeepTheRimGold()
    {
        using var original = Demo.Composite();
        var file = MotionFile.Save(original.Document, original.Pictures, original.Data);
        var (d, bank, data) = MotionFile.Read(file);
        using var s = new Session(d, bank, data: data);
        using var bundle = JsonDocument.Parse(MotionFile.Export(d, bank, data));
        var json = bundle.RootElement;
        Assert.That(json.GetProperty("format").GetString(), Is.EqualTo("ked-motion/3"));
        var player = new TimelinePlayer(AnimationJson.Deserialize(json.GetProperty("animation").GetString()!));
        var options = new JsonSerializerOptions { IncludeFields = true };
        var layout = new SceneLayout(player.Asset.Rig.Nodes, json.GetProperty("layout").Deserialize<VisualLink[]>(options)!,
            json.GetProperty("composition").Deserialize<CompositeLayer[]>(options)!);
        var images = new Dictionary<string, PixelPlane>();
        foreach (var entry in json.GetProperty("images").EnumerateArray())
        {
            using var decoded = SKBitmap.Decode(entry.GetProperty("png").GetBytesFromBase64());
            images.Add(entry.GetProperty("id").GetString()!, Stage.Pixels(decoded));
        }
        var runtime = new CompositeCanvas(layout, id => images[id]);
        var studio = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)));
        var golden = new Dictionary<int, int[]>();
        foreach (int f in new[] { 0, 5, 8, 9, 14, 42, 47, 48, 84, 89, 90, 14, 8, 48, 9, 42, 14 })
        {
            s.Seek(f / 30d);
            player.Seek(f / 30d);
            studio.Render(s.Player.Frame);
            runtime.Render(player.Frame);
            var pixels = studio.Output.Pixels;
            Assert.That(runtime.Output.Pixels.AsSpan().SequenceEqual(pixels), Is.True, $"frame {f}");
            if (f == 90) Assert.That(pixels.All(p => p == 0), Is.True);
            if (f is 8 or 9 or 14 or 42)
            {
                Assert.That(pixels[275 * 1600 + 182], Is.Zero, "outside slanted left edge");
                Assert.That((uint)pixels[135 * 1600 + 732], Is.EqualTo(0xffaae5ffu), "gold rim");
                Assert.That((uint)pixels[275 * 1600 + 732] >> 24, Is.EqualTo(255));
                if (golden.TryGetValue(f, out var prior)) Assert.That(prior.AsSpan().SequenceEqual(pixels), Is.True);
                else golden.Add(f, pixels.ToArray());
            }
        }
        Assert.That(golden[14].AsSpan().SequenceEqual(golden[9]), Is.False);
        if (Environment.GetEnvironmentVariable("KED_CAPTURE") is not { } folder) return;
        // Timing is observational. Keep machine load out of the correctness assertions.
        var samples = new List<double>();
        for (int frame = 8; frame <= 42; ++frame)
        {
            s.Seek(frame / 30d);
            var start = Stopwatch.GetTimestamp();
            studio.Render(s.Player.Frame);
            samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        samples.Sort();
        string report = FormattableString.Invariant(
            $"Workers {Math.Min(8, Environment.ProcessorCount)}, rows {studio.ScratchBytes} B, output {studio.Output.Pixels.Length * 4} B, sources {images.Values.Sum(i => i.Pixels.Length * 4)} B, 35 frames (8-42), median {samples[17]:F2} ms, p95 {samples[33]:F2} ms");
        TestContext.Progress.WriteLine(report);
        File.WriteAllText(Path.Combine(folder, "Composite-metrics.txt"), report);
    }
}
