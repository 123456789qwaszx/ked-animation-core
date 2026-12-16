using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;
using Ked.Animation.Presentation;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

internal sealed class NestedEditingTests
{
    [Test]
    public void MissingSubcompositionCannotSilentlyOpenAsAnOrdinaryShot()
    {
        using var s = new Session(Motion.New(), new());
        s.CreatePair();
        var file = JsonNode.Parse(MotionFile.Save(s.Document, s.Pictures, s.Data))!;
        file["format"] = "ked-motion-project/10";
        file["studio"]!["Arrangement"]!["Shots"]![0]!["CompositionId"] = Guid.NewGuid().ToString("N");
        Assert.Throws<InvalidDataException>(() => MotionFile.Read(System.Text.Encoding.UTF8.GetBytes(file.ToJsonString())));
    }
    [Test]
    public void SharedEditsReturnToTheSameOccurrenceAndRejectCyclesWithoutTouchingRedo()
    {
        using var s = Demo.Relay();
        var root = s.CurrentShot;
        s.EnterComposition();
        Assert.That(s.Time * s.Fps, Is.EqualTo(22).Within(1e-8));
        s.Nest(1, "한 쌍");
        s.EnterComposition();
        var child = s.CurrentShot;
        s.UpdateShot(child with { X = 42 });
        s.LeaveComposition();
        s.LeaveComposition();
        Assert.That(s.CurrentShot.Id, Is.EqualTo(root.Id));
        Assert.That(s.Time * s.Fps, Is.EqualTo(18).Within(1e-8));
        Assert.That(s.Data.Occurrences().Count(p => p.Shot.X == 42), Is.EqualTo(2));
        s.Undo();
        Assert.That(s.CurrentShot.Id, Is.EqualTo(child.Id));
        var state = s.Data.Save();
        Assert.Throws<InvalidDataException>(() => s.InsertComposition(root.CompositionId));
        Assert.Throws<InvalidDataException>(() => s.InsertComposition(s.ScopeSource.Id));
        Assert.That(s.Data.Save(), Is.EqualTo(state));
        Assert.That(s.CanRedo, Is.True);
        s.Undo(true);
        Assert.That(s.Nested, Is.False);
        s.DetachComposition();
        s.EnterComposition();
        s.EnterComposition();
        s.UpdateShot(s.CurrentShot with { X = 80 });
        Assert.That(s.Data.Occurrences().Count(p => p.Shot.X == 42), Is.EqualTo(1));
        Assert.That(s.Data.Occurrences().Count(p => p.Shot.X == 80), Is.EqualTo(1));
    }

    [Test]
    public void GroupingAndTrimmingDoNotRephaseCyclesOrChangeCompositedPixels()
    {
        using var s = Demo.Composite(sequence: true);
        s.SelectShot(s.Plan.Shots[0].Id);
        s.Seek(52d / 30);
        var pixels = Render(s);
        s.Nest(2, "연속");
        Assert.That(Render(s).AsSpan().SequenceEqual(pixels), Is.True);
        s.UpdateShot(s.CurrentShot.Trim(true, 9).Trim(false, 12));
        Assert.That(Render(s).AsSpan().SequenceEqual(pixels), Is.True);
        var before = s.CurrentShot;
        var events = s.Markers(before).ToArray();
        s.Seek(55d / 30);
        var later = Render(s);
        s.UpdateShot(before.Slip(3));
        s.Seek(52d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(later), Is.True);
        Assert.That(s.CurrentShot.Start, Is.EqualTo(before.Start));
        Assert.That(s.CurrentShot.Length, Is.EqualTo(before.Length));
        Assert.That(s.Markers(s.CurrentShot).First().Frame, Is.EqualTo(events.First(e => e.Frame >= before.Start + 3).Frame - 3).Within(1e-7));
        Assert.Throws<InvalidOperationException>(() => before.Slip(13));
        Assert.Throws<InvalidOperationException>(() => before.Slip(-10));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RippleUsesOriginalOutPointAndOneHistoryEntry(bool linked)
    {
        using var s = Demo.Relay();
        s.SetScreen(s.Plan.Screen! with { Linked = linked });
        var before = s.Data.Save();
        s.Ripple = true;
        s.UpdateShot(s.CurrentShot.Trim(true, 3));
        Assert.That(s.CurrentShot.Start, Is.Zero);
        Assert.That(s.Plan.Shots[1].Start, Is.EqualTo(49));
        Assert.That(s.Plan.Screen!.Start, Is.EqualTo(43));
        Assert.That(s.Plan.Screen.Cut, Is.EqualTo(linked ? 55 : 58));
        s.Undo();
        Assert.That(s.Data.Save(), Is.EqualTo(before));
        s.RemoveShot();
        Assert.That(s.CurrentShot.Start, Is.EqualTo(6));
        Assert.That(s.Plan.Screen!.Start, Is.Zero);
        s.Undo();
        s.EnterComposition();
        s.UpdateShot(s.CurrentShot.Trim(false, 7));
        Assert.That(s.Plan.Shots[1].Start, Is.EqualTo(6));
        s.LeaveComposition();
        Assert.That(s.Plan.Shots[1].Start, Is.EqualTo(52));
    }

    [Test]
    public void InactiveBandPreservesAdditiveBlendingWithEarlierShots()
    {
        var d = Motion.New();
        var light = d.Nodes[0];
        light.Rest["opacity"] = .5f;
        light.Rest["color.r"] = .6f;
        var data = StudioData.Import(d);
        data.SetMix(d, light.Id, new() { Additive = true });
        using var s = new Session(d, new(), data: data);
        s.CreatePair();
        s.SelectShot(s.Plan.Shots[1].Id);
        s.UpdateShot(s.CurrentShot with { Start = 0 });
        var pixels = Render(s);
        s.ApplyPreset(null);
        var band = s.CurrentShot.Bands![0] with { Start = 20, Length = 10, FadeIn = 2, FadeOut = 2 };
        s.EditBand(0, band);
        foreach (int frame in new[] { 19, 25, 30, 20 })
        {
            s.Seek(frame / 30d);
            Assert.That(Render(s).AsSpan().SequenceEqual(pixels), Is.EqualTo(frame != 25), $"frame {frame}");
        }
    }

    [Test]
    public void SnapshotOfAnimatedEffectStackCanBeReusedWithoutCopyingSourceKeys()
    {
        using var s = Demo.Composite();
        s.ShowSource();
        s.Seek(9d / 30);
        string original = s.Document.Save();
        s.CapturePreset();
        var preset = s.Data.Presets.Single();
        Assert.That(preset.Steps.Select(x => x.Kind), Is.EqualTo(new[] { "tint", "flash", "wipe" }));
        Assert.That(preset.Steps[1].Amount, Is.EqualTo(.72f).Within(.001));
        s.ShowArrangement();
        s.ApplyPreset(preset.Id);
        Assert.That(s.CurrentShot.Bands!.Single().PresetId, Is.EqualTo(preset.Id));
        Assert.That(s.Document.Save(), Is.EqualTo(original));
    }

    [Test]
    public void DeepCompositionAndUnreferencedCyclesAreRejected()
    {
        using var s = new Session(Motion.New(), new());
        s.CreatePair();
        for (int i = 0; i < 12; ++i) s.Nest(0, $"단계 {i}");
        Assert.Throws<InvalidDataException>(() => s.Nest(0, "초과"));
        s.RemoveShot();
        var data = StudioData.Parse(s.Data.Save());
        var last = data.Compositions[^1];
        data.Compositions[0] = data.Compositions[0] with { Shots = [last.Instance(0)] };
        Assert.Throws<InvalidDataException>(() => MotionFile.Save(s.Document, s.Pictures, data));
    }

    private static int[] Render(Session s)
    {
        var canvas = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)));
        canvas.Render(s.Player.Frame);
        return canvas.Output.Pixels;
    }

    [Test]
    public void PresetEditsAffectOnlyLinkedInstancesAndRespectExclusiveOut()
    {
        using var s = Demo.Relay();
        var band = s.CurrentShot.Bands!.Single();
        var preset = s.Data.Preset(band.PresetId);
        Assert.That(s.PresetUses(preset.Id), Is.EqualTo(2));
        var pixels = Render(s);
        s.Seek(32d / 30);
        var end = Render(s);
        s.Seek(72d / 30);
        var second = Render(s);
        s.EditPreset(preset with { Steps = [new("flash", "#15EF00", 1)] });
        Assert.That(Render(s).AsSpan().SequenceEqual(second), Is.False);
        Assert.That(s.Plan.Shots[1].Bands![0].Gain, Is.EqualTo(1.25f));
        s.Seek(18d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(pixels), Is.False);
        s.ForkPreset(0);
        s.EditPreset(preset);
        s.Seek(72d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(second), Is.True);
        s.EditBand(0, s.CurrentShot.Bands![0] with { FadeOut = 0 });
        s.Seek(32d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(end), Is.True);
        s.Seek(31.5 / 30);
        var active = Render(s);
        s.EditBand(0, null);
        Assert.That(Render(s).AsSpan().SequenceEqual(active), Is.False);
        s.Seek(32d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(end), Is.True);
    }

    [Test]
    public void LayerEffectLeavesItsSiblingAloneAndRejectsInvalidEdits()
    {
        var d = Motion.New();
        var a = d.Nodes[0];
        var b = Motion.Node("오른쪽", Motion.Solid);
        d.Nodes.Add(b);
        a.Rest["position.x"] = -300;
        b.Rest["position.x"] = 300;
        using var s = new Session(d, new());
        s.CreatePair();
        s.Seek(10d / 30);
        var pixels = Render(s);
        s.ApplyPreset(null, [new("tint", "#F65522", 1)]);
        var band = s.CurrentShot.Bands![0] with { Target = a.Id, Start = 7, Length = 8, FadeIn = 2, FadeOut = 3 };
        s.EditBand(0, band);
        var after = Render(s);
        Assert.That(after[450 * 1600 + 500], Is.Not.EqualTo(pixels[450 * 1600 + 500]));
        Assert.That(after[450 * 1600 + 1100], Is.EqualTo(pixels[450 * 1600 + 1100]));
        Assert.Throws<InvalidDataException>(() => s.EditBand(0, band with { FadeIn = 6 }));
        Assert.Throws<InvalidDataException>(() => s.EditBand(0, band with { Target = "missing" }));
        Assert.Throws<InvalidDataException>(() => s.EditBand(0, band with { PresetId = "missing" }));
        Assert.Throws<InvalidOperationException>(() => s.RemovePreset(band.PresetId));
        s.Seek(15d / 30);
        Assert.That(Render(s).AsSpan().SequenceEqual(pixels), Is.True);
    }

    [Test]
    public void ExportMatchesReopenedDocumentAcrossSeekPlayAndReverseOrder()
    {
        using var initial = Demo.Relay();
        var file = MotionFile.Save(initial.Document, initial.Pictures, initial.Data);
        Assert.That(JsonNode.Parse(file)!["format"]!.ToString(), Is.EqualTo("ked-motion-project/10"));
        var (d, bank, data) = MotionFile.Read(file);
        using var s = new Session(d, bank, data: data);
        using var export = JsonDocument.Parse(MotionFile.Export(d, bank, data));
        var json = export.RootElement;
        Assert.That(json.GetProperty("format").GetString(), Is.EqualTo("ked-motion/3"));
        var options = new JsonSerializerOptions { IncludeFields = true };
        var player = new TimelinePlayer(AnimationJson.Deserialize(json.GetProperty("animation").GetString()!));
        var layout = new SceneLayout(player.Asset.Rig.Nodes, json.GetProperty("layout").Deserialize<VisualLink[]>(options)!,
            json.GetProperty("composition").Deserialize<CompositeLayer[]>(options)!);
        var images = new Dictionary<string, PixelPlane>();
        foreach (var entry in json.GetProperty("images").EnumerateArray())
        {
            using var bitmap = SKBitmap.Decode(entry.GetProperty("png").GetBytesFromBase64());
            images.Add(entry.GetProperty("id").GetString()!, Stage.Pixels(bitmap));
        }
        var runtime = new CompositeCanvas(layout, id => images[id]);
        var events = new List<MarkerHit>();
        player.Play();
        player.Advance(player.Duration, events);
        Assert.That(events.Count(m => m.Marker.Name == "impact"), Is.EqualTo(4));
        Assert.That(events.Count(m => m.Marker.Name == ScreenEdit.Swap), Is.EqualTo(1));
        foreach (int f in new[] { 0, 7, 8, 10, 12, 18, 32, 45, 46, 58, 74, 105, 106, 12, 73, 8 })
        {
            s.Seek(f / 30d);
            player.Seek(Math.Max(0, f - 2) / 30d);
            player.Play();
            player.Advance(Math.Min(f, 2) / 30d);
            runtime.Render(player.Frame);
            Assert.That(runtime.Output.Pixels.AsSpan().SequenceEqual(Render(s)), Is.True, $"frame {f}");
        }
    }
}
