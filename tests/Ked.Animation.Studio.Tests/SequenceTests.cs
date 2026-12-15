using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class SequenceTests
{
    [Test]
    public void AThirdPlacementKeepsItsOwnClockAndTheSharedSource()
    {
        using var s = Demo.Counter();
        var pair = s.Data.Arrangement!;
        var c = Shot.Create("회상", 72, 36);
        var timeline = ArrangementCompiler.Build(s.Document, s.Data, pair with { Shots = [.. pair.Shots, c] });
        var lanes = timeline.Asset.Timeline.Layers;
        Assert.That(lanes, Has.Count.EqualTo(3));
        Assert.That(lanes[2].Instances[0].Clip, Is.SameAs(lanes[0].Instances[0].Clip));
        var player = new TimelinePlayer(timeline.Asset);
        player.Seek(102d / 30);
        Assert.That(player.Frame[c.Id].Opacity, Is.EqualTo(1));
        Assert.That(c.Timing(s.Document).ToSource(player.Time) * 30, Is.EqualTo(42).Within(1e-7));
    }

    [Test]
    public void TrimCutsOnlyTheVisibleWindowEvenAcrossTheProtectedBoundaries()
    {
        using var s = Demo.Counter();
        var source = s.Document.Save();
        var b = s.Data.Arrangement!.Shots[1];
        s.SelectShot(b.Id);
        var original = new TimelinePlayer(s.Player.Asset);
        s.UpdateShot(b.Trim(true, 10).Trim(false, 7));
        Assert.That(s.CurrentShot.Length, Is.EqualTo(73));
        Assert.That(s.CurrentShot.FullLength, Is.EqualTo(90));
        for (int f = 0; f <= 90; ++f)
        {
            s.Seek(f / 30d);
            original.Seek(f / 30d);
            Assert.That(s.Player.Frame[b.Id].Opacity, Is.EqualTo(f >= 10 && f < 83 ? 1 : 0));
            if (f < 10 || f >= 83) continue;
            Assert.That(s.SourceTime, Is.EqualTo(b.Timing(s.Document).ToSource(f / 30d)).Within(1e-8));
            var frame = b.Target(s.NodeId);
            Assert.That(s.Player.Frame[frame].World.M41, Is.EqualTo(original.Frame[frame].World.M41).Within(.001));
        }
        var hits = new List<MarkerHit>();
        s.Player.Asset.CollectMarkers(0, 5, hits);
        Assert.That(hits.Any(h => h.LayerIndex == 1), Is.False);
        Assert.That(s.Document.Save(), Is.EqualTo(source));
        s.Undo();
        Assert.That(s.CurrentShot, Is.EqualTo(b));
        Assert.Throws<InvalidDataException>(() => s.UpdateShot(b.Trim(true, 90)));
        Assert.That(s.CanRedo, Is.True);
    }

    [Test]
    public void MarkerOnTheFirstTrimmedOutFrameIsExcludedWhileTheInPointIsKept()
    {
        using var s = Demo.Counter();
        s.UpdateShot(s.CurrentShot.Trim(true, 8).Trim(false, 6));
        var hits = new List<MarkerHit>();
        Export(s).Asset.CollectMarkers(0, 5, hits);
        Assert.That(hits.Where(h => h.LayerIndex == 0).Select(h => h.Marker.Name), Is.EqualTo(new[] { "impact" }));
    }

    [TestCase(12)]
    [TestCase(72)]
    public void UniformSpeedScalesAllMarkersAndTheRuntimeMatchesTheEditorClock(int length)
    {
        using var s = Demo.Counter();
        var shot = s.CurrentShot with { Length = length, Uniform = true };
        s.UpdateShot(shot);
        var hits = new List<MarkerHit>();
        s.Player.Asset.CollectMarkers(0, 4, hits);
        Assert.That(hits.Single(h => h.LayerIndex == 0 && h.Marker.Name == "impact").Time * 30,
            Is.EqualTo(length / 6d).Within(.0001));
        var source = new TimelinePlayer(s.Document.Compile());
        for (double f = 0; f < length; f += .5)
        {
            s.Seek(f / 30);
            source.Seek(f * 48 / length / 30);
            Assert.That(s.SourceTime, Is.EqualTo(source.Time).Within(1e-8));
            Assert.That(s.Player.Frame[shot.Target(s.NodeId)].World.M41, Is.EqualTo(shot.X + source.Frame[s.NodeId].World.M41).Within(.002));
        }
    }

    [Test]
    public void EveryTwelveFramesTheLightRepeatsUntilTheExitPoseTakesOver()
    {
        using var s = Demo.Composite(true);
        var a = s.Data.Arrangement!;
        Assert.That(a.Shots.Select(shot => shot.Length), Is.EqualTo(new[] { 48, 90, 72 }));
        var source = new TimelinePlayer(s.Document.Compile());
        foreach (var shot in a.Shots)
        {
            s.SelectShot(shot.Id);
            var c = shot.Cycle!;
            var id = new ChannelId(shot.Target(c.Node), c.Property);
            int exit = shot.Length - 6;
            foreach (int f in Enumerable.Range(0, shot.Length).Reverse())
            {
                s.Seek((shot.Start + f) / 30d);
                double expected = f < 8 ? f : f >= exit ? 42 + f - exit : 8 + (f - 8) % 12;
                source.Seek(expected / 30);
                Assert.That(s.Player.Frame.Pose[id].Number, Is.EqualTo(source.Frame.Pose[new(c.Node, c.Property)].Number).Within(.002), shot.Name + f);
            }
            s.UpdateShot(shot.Trim(true, 23));
            s.Seek((shot.Start + 24) / 30d);
            source.Seek(12 / 30d);
            Assert.That(s.Player.Frame.Pose[id].Number, Is.EqualTo(source.Frame.Pose[new(c.Node, c.Property)].Number).Within(.002));
            s.Undo();
        }
    }

    private static TimelinePlayer Export(Session s)
    {
        using var file = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        return new TimelinePlayer(AnimationJson.Deserialize(file.RootElement.GetProperty("animation").GetString()!));
    }

    [Test]
    public void ExportedScreenRestoresSideAndPausesOnceWithNoEventFromSeek()
    {
        using var s = Demo.Composite(true);
        var screen = s.Data.Arrangement!.Screen!;
        var p = Export(s);
        var hits = new List<MarkerHit>();
        foreach (var f in new[] { 20, 11, 12, 8, 15, 16, 24, 70, 0 })
        {
            p.Seek(f / 30d);
            Assert.That(p.Frame.Pose[new(ScreenEdit.Stage, "screen.side")].Number, Is.EqualTo(f < 12 ? 0 : 1));
            Assert.That(p.Frame.Pose[new(ScreenEdit.Plate, "sprite")].Token, Is.EqualTo(f < 12 ? screen.Before : screen.After));
            if (f is >= 8 and <= 16) Assert.That(p.Frame.Pose[new(ScreenEdit.Cover, "shader.wipe")].Number, Is.EqualTo(1));
        }
        p.PauseAt = ScreenEdit.Swap;
        p.Play();
        p.Advance(1, hits);
        Assert.That(p.Playing, Is.False);
        Assert.That(p.Time * 30, Is.EqualTo(12).Within(1e-8));
        Assert.That(p.Frame.Pose[new(ScreenEdit.Cover, "shader.wipe")].Number, Is.EqualTo(1));
        Assert.That(p.Advance(2, hits), Is.False);
        p.Play();
        p.Advance(1, hits);
        Assert.That(hits.Count(h => h.Marker.Name == ScreenEdit.Swap), Is.EqualTo(1));
        hits.Clear();
        foreach (int f in new[] { 20, 11, 12 })
        {
            p.Seek(f / 30d);
            p.Advance(.1 / 30, hits);
        }
        Assert.That(hits, Is.Empty);
        p.Restart();
        p.PauseAt = null;
        p.Advance(4, hits);
        Assert.That(hits.Count(h => h.Marker.Name == ScreenEdit.Swap), Is.EqualTo(1));
    }

    [Test]
    public void EveryPixelIsCoveredWhileSwappingPlates()
    {
        using var s = Demo.Composite(true);
        var canvas = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)));
        foreach (int f in new[] { 8, 11, 12, 15 })
        {
            s.Seek(f / 30d);
            canvas.Render(s.Player.Frame);
            var pixels = canvas.Output.Pixels;
            Assert.That(pixels.All(pixel => (uint)pixel == 0xff602b35), Is.True, $"{f}f, {pixels[0]:x8}");
        }
    }

    [TestCase(7, false)]
    [TestCase(8, true)]
    [TestCase(15, true)]
    [TestCase(16, false)]
    public void InvalidCutsStayEditableButCannotBeExported(int cut, bool valid)
    {
        using var s = Demo.Counter();
        var screen = new ScreenEdit(0, cut);
        Assert.That(screen.Move(9).Cut, Is.EqualTo(cut + 9));
        Assert.That((screen with { Linked = false }).Move(9).Cut, Is.EqualTo(cut));
        s.SetScreen(screen);
        var (d, bank, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var copy = new Session(d, bank, data: data);
        Assert.That(copy.Data.Arrangement!.Screen, Is.EqualTo(screen));
        if (valid) Assert.DoesNotThrow(() => Export(copy));
        else Assert.Throws<InvalidDataException>(() => Export(copy));
    }

    [TestCase(1)]
    [TestCase(2)]
    public void SingleInputEffectRestoresTheSamePlateWithoutIssuingASwap(int mode)
    {
        using var s = Demo.Composite(true);
        var screen = s.Data.Arrangement!.Screen! with { Mode = (ScreenMode)mode, Color = "#F24438" };
        s.SetScreen(screen);
        var p = Export(s);
        var canvas = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)));
        int Center(int f)
        {
            s.Seek(f / 30d);
            canvas.Render(s.Player.Frame);
            return canvas.Output.Pixels[450 * 1600 + 800];
        }
        int original = Center(0);
        Assert.That(Center(6), Is.Not.EqualTo(original));
        Assert.That(Center(24), Is.EqualTo(original));
        var hits = new List<MarkerHit>();
        p.Play();
        p.Advance(1, hits);
        Assert.That(p.Frame.Pose[new(ScreenEdit.Plate, "sprite")].Token, Is.EqualTo(screen.Before));
        Assert.That(hits.Any(h => h.Marker.Name == ScreenEdit.Swap), Is.False);
    }

    [Test]
    public void OpenCycleKeepsTheSelectedRepetitionThroughUndoAndRedo()
    {
        using var s = Demo.Composite(true);
        var c = s.CurrentShot;
        s.Seek(s.Document.Seconds(71));
        s.OpenCycle();
        Assert.That(s.Time * s.Fps, Is.EqualTo(11).Within(1e-7));
        Assert.That(s.NodeId, Is.EqualTo(c.Cycle!.Node));
        s.Set(c.Cycle.Property, 42f);
        s.ShowArrangement();
        Assert.That(s.Time * s.Fps, Is.EqualTo(71).Within(1e-7));
        Assert.That(s.Player.Frame.Pose[new(c.Target(c.Cycle.Node), c.Cycle.Property)].Number, Is.EqualTo(42).Within(.001));
        s.Undo();
        Assert.That(s.Arranging, Is.False);
        s.ShowArrangement();
        Assert.That(s.Time * s.Fps, Is.EqualTo(71).Within(1e-7));
        s.Undo(true);
        Assert.That(s.Time * s.Fps, Is.EqualTo(71).Within(1e-7));
    }

    [Test]
    public void StandaloneWipeUsesLocalTimeAndKeepsOnlyItsTwoPlates()
    {
        using var s = Demo.Composite(true);
        s.SetScreen(s.Data.Arrangement!.Screen! with { Start = 53, Cut = 66 });
        using var doc = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data, screenOnly: true));
        var file = doc.RootElement;
        Assert.That(file.GetProperty("format").GetString(), Is.EqualTo("ked-motion/2"));
        Assert.That(file.GetProperty("images").GetArrayLength(), Is.EqualTo(2));
        var p = new TimelinePlayer(AnimationJson.Deserialize(file.GetProperty("animation").GetString()!));
        Assert.That(p.Duration, Is.EqualTo(.8).Within(1e-8));
        var hits = new List<MarkerHit>();
        p.Play();
        p.Advance(1, hits);
        Assert.That(hits.Single().Time * 30, Is.EqualTo(13).Within(1e-7));
        s.SetScreen(s.Data.Arrangement.Screen! with { Mode = ScreenMode.Flash });
        using var flash = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data, screenOnly: true));
        Assert.That(flash.RootElement.GetProperty("images").GetArrayLength(), Is.EqualTo(1));
    }

    [Test]
    public void SavedSequenceAndRuntimeMatchAtEveryFrameWithPartialCycles()
    {
        using var s = Demo.Composite(true);
        s.UpdateShot(s.CurrentShot.Trim(true, 23).Trim(false, 4));
        var raw = MotionFile.Save(s.Document, s.Pictures, s.Data);
        var (d, bank, data) = MotionFile.Read(raw);
        using var copy = new Session(d, bank, data: data);
        var runtime = Export(s);
        var frames = Enumerable.Range(0, 121);
        var random = new Random(123);
        foreach (int frame in frames.Concat(frames.Reverse()).Concat(frames.OrderBy(_ => random.Next())))
        {
            runtime.Seek(frame / 30d);
            copy.Seek(frame / 30d);
            foreach (var node in runtime.Asset.Rig.Nodes)
                Assert.That(runtime.Frame[node.Name].World, Is.EqualTo(copy.Player.Frame[node.Name].World));
            foreach (var channel in runtime.Frame.Pose)
                Assert.That(copy.Player.Frame.Pose[channel.Key], Is.EqualTo(channel.Value));
        }
    }

    [Test]
    public void StaticPlateDissolveProbeChecksOpaqueEndpointsAndMidpoint()
    {
        // Probe only. A live dissolve would require both scenes to be available on the same clock.
        using var s = Demo.Composite(true);
        var screen = s.Data.Arrangement!.Screen!;
        var a = Stage.Pixels(s.Bitmap(screen.Before));
        var b = Stage.Pixels(s.Bitmap(screen.After));
        const int center = 450 * 1600 + 800;
        uint from = (uint)a.Pixels[center], to = (uint)b.Pixels[center];
        Assert.That(from, Is.Not.EqualTo(to));
        uint Sample(uint amount) => PixelPlane.Blend(PixelPlane.Scale(to, amount), from, false);
        Assert.That(Sample(0), Is.EqualTo(from));
        Assert.That(Sample(255), Is.EqualTo(to));
        foreach (int shift in new[] { 0, 8, 16 })
            Assert.That(Sample(128) >> shift & 255, Is.EqualTo(((from >> shift & 255) + (to >> shift & 255)) / 2d).Within(1));
    }
}
