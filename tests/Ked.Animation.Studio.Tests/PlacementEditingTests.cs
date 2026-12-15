using System.Text;
using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class PlacementEditingTests
{
    [Test]
    public void RawSplitWouldEmitBothSidesOfTheSameMarker()
    {
        var doc = Motion.New();
        var clip = doc.Clips.Single();
        clip.Markers.Add(new() { Time = doc.Seconds(8), Name = "impact" });
        var lane = doc.Layers.Single();
        lane.Placements[0].SourceOut = doc.Seconds(8);
        lane.Placements.Add(new() { ClipId = clip.Id, Start = doc.Seconds(8), SourceIn = doc.Seconds(8) });
        var hits = new List<MarkerHit>();
        doc.Compile().CollectMarkers(0, doc.Seconds(9), hits);
        Assert.That(hits.Select(h => h.Marker.Name), Is.EqualTo(new[] { "impact", "impact" }));
    }
    private static (AnimationDocument Source, StudioData Data, Shot A, Shot B) Pair(int length = 90)
    {
        var d = Motion.New();
        Motion.SetLength(d, d.Seconds(48));
        var id = d.Nodes[0].Id;
        foreach (int f in new[] { 0, 8, 42, 48 })
            Motion.Set(d, id, "position.x", d.Seconds(f), f, true);
        foreach (var key in d.Track(id, "position.x")!.Curve!.Keys)
            key.Interpolation = Interpolation.Linear;
        foreach (int f in new[] { 8, 25, 42 })
            d.Clips[0].Markers.Add(new() { Name = "event" + f, Time = d.Seconds(f) });
        var a = Shot.Create("A", 48);
        var b = Shot.Create("B", length, 3) with { X = 200, Y = -50 };
        var data = StudioData.Import(d);
        data.Arrangement = new(d.Clips.Single().Id, id, [a, b]);
        return (d, data, a, b);
    }

    [TestCase(14)]
    [TestCase(15)]
    [TestCase(48)]
    [TestCase(90)]
    public void ProtectedEndsUseTheSameCurveAndOneMarkerPerShot(int length)
    {
        var (d, data, a, b) = Pair(length);
        var preview = ArrangementCompiler.Build(d, data, data.Arrangement!);
        var clock = new TimelinePlayer(preview.Asset);
        var layers = preview.Asset.Timeline.Layers;
        Assert.That(layers[0].Instances[0].Clip, Is.SameAs(layers[1].Instances[0].Clip));
        var slot = data.Arrangement!.Slot;
        double exit = b.Start + length - 6;
        double end = b.Start + length;
        foreach (double f in new[] { exit, 3.0, end, 7.5, end - .5, 11, 2, exit, 0, 48, 13, end })
        {
            clock.Seek(d.Seconds(f));
            var shown = preview.Layout.Evaluate(clock.Frame).Where(l => l.Alpha > 0).Select(l => l.Id).ToArray();
            Assert.That(shown.Contains(a.Target(slot)), Is.EqualTo(f < 48));
            Assert.That(shown.Contains(b.Target(slot)), Is.EqualTo(f >= 3 && f < end));
            if (f < 48) Assert.That(clock.Frame[a.Target(slot)].World.M41, Is.EqualTo(f).Within(.001));
            if (f < 3 || f >= end) continue;
            double source = f < 11 ? f - 3 : f >= exit ? 42 + f - exit : 8 + 34 * (f - 11) / (length - 14);
            Assert.That(clock.Frame[b.Target(slot)].World.M41, Is.EqualTo(200 + source).Within(.001));
            Assert.That(b.Timing(d).ToSource(d.Seconds(f)), Is.EqualTo(d.Seconds(source)).Within(1e-8));
            Assert.That(b.Timing(d).ToHost(d.Seconds(source)), Is.EqualTo(d.Seconds(f)).Within(1e-8));
        }
        var hits = new List<MarkerHit>();
        foreach (bool reverse in new[] { false, true })
        {
            hits.Clear();
            preview.Asset.CollectMarkers(reverse ? 5 : 0, reverse ? 0 : 5, hits);
            Assert.That(hits, Has.Count.EqualTo(8));
            var events = hits.Where(h => h.LayerIndex == 1).OrderBy(h => h.Time).ToArray();
            Assert.That(events.Select(e => e.Time * 30), Is.EqualTo(new[] { 11, (11 + exit) / 2, exit, end }).Within(1e-7));
            Assert.That(events.Select(e => e.Marker.Name), Is.EquivalentTo(new[] { "event8", "event25", "event42", "end" }));
        }
    }

    [Test]
    public void PictureOverrideMasksOnlyTheSlotAndResetFollowsTheNewDefault()
    {
        var (d, data, a, b) = Pair();
        var slot = data.Arrangement!.Slot;
        Motion.Set(d, slot, "sprite", 0, "original", true);
        var changed = data.Arrangement.Replace(b with { Picture = "custom" });
        void Check(Arrangement current, string first, string second, float x)
        {
            var p = new TimelinePlayer(ArrangementCompiler.Build(d, data, current).Asset);
            p.Seek(d.Seconds(4));
            Assert.That(p.Frame.Pose[new(a.Target(slot), "sprite")].Token, Is.EqualTo(first));
            Assert.That(p.Frame.Pose[new(b.Target(slot), "sprite")].Token, Is.EqualTo(second));
            Assert.That(p.Frame[a.Target(slot)].World.M41, Is.EqualTo(4 + x).Within(.001));
            Assert.That(p.Frame[b.Target(slot)].World.M41, Is.EqualTo(201 + x).Within(.001));
        }
        Check(changed, "original", "custom", 0);
        Motion.Set(d, slot, "sprite", 0, "revised", true);
        foreach (var key in d.Track(slot, "position.x")!.Curve!.Keys) key.Value += 20;
        Check(changed, "revised", "custom", 20);
        Check(changed.Replace(b), "revised", "revised", 20);
    }

    [Test]
    public void PairCreationAndRejectedChangesPreserveHistoryAndTheSelectedClock()
    {
        using var s = new Session(Motion.New(), new());
        s.CreatePair();
        var shots = s.Data.Arrangement!.Shots;
        Assert.That(s.Arranging, Is.True);
        Assert.That(shots[1].Start, Is.EqualTo(90));
        s.SelectShot(shots[1].Id);
        s.Seek(4);
        s.UpdateShot(s.CurrentShot with { Start = 3, Length = 14 });
        Assert.That(s.CurrentShot.Length, Is.EqualTo(14));
        s.Undo();
        Assert.That(s.Time, Is.EqualTo(4));
        Assert.Throws<InvalidDataException>(() => s.UpdateShot(s.CurrentShot with { Length = 13 }));
        Assert.Throws<InvalidDataException>(() => s.UpdateShot(s.CurrentShot with { Picture = "missing" }));
        Assert.Throws<InvalidOperationException>(() => s.UpdateShot(shots[0]));
        Assert.Throws<InvalidOperationException>(() => s.PutSelection());
        Assert.Throws<InvalidOperationException>(() => s.Set("position.x", 2f));
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => d.Nodes.Clear()));
        Assert.That(s.CanRedo, Is.True);
        s.Undo(true);
        Assert.That(s.CurrentShot.Length, Is.EqualTo(14));
        s.Undo();
        s.Undo();
        Assert.That(s.Arranging || s.Dirty, Is.False);
        s.Undo(true);
        Assert.That(s.CurrentShot, Is.EqualTo(shots[1]));
        Assert.That(s.Time, Is.EqualTo(4));
    }

    [Test]
    public void ShareAnEditedKeyAcrossTwoTargetsWithoutSharingOffsetsOrPictures()
    {
        using var s = Demo.Counter();
        var pair = s.Data.Arrangement!;
        var a = pair.Shots[0];
        var b = pair.Shots[1];
        s.SelectShot(b.Id);
        s.UpdateShot(b with { X = 121, Y = -200 });
        s.Seek(s.Document.Seconds(5));
        s.ShowSource();
        s.Set("position.x", 98f);
        s.ShowArrangement();
        Assert.That(s.Player.Frame[a.Target(s.NodeId)].World.M41, Is.EqualTo(98 + a.X).Within(.001));
        Assert.That(s.Player.Frame[b.Target(s.NodeId)].World.M41, Is.EqualTo(219).Within(.001));
        Assert.That(s.Player.Frame[b.Target(s.NodeId)].World.M42, Is.EqualTo(-200));
        Assert.That(s.Player.Frame.Pose[new(a.Target(pair.Slot), "sprite")].Token, Is.Not.EqualTo(b.Picture));
        Assert.That(s.ShotPicture, Is.EqualTo(b.Picture));
        s.Seek(s.Document.Seconds(84));
        s.ShowSource();
        Assert.That(s.Time * s.Fps, Is.EqualTo(42).Within(.00001));
        s.Set("position.x", 8f);
        Assert.That(s.Track!.Curve!.Keys, Has.Count.EqualTo(5));
        s.ShowArrangement();
        Assert.That(s.Time * s.Fps, Is.EqualTo(84).Within(.00001));
        s.Undo();
        Assert.That(s.Arranging, Is.False);
        Assert.That(s.Number("position.x"), Is.EqualTo(0).Within(.001));
        s.Undo(true);
        Assert.That(s.Arranging, Is.True);
        Assert.That(s.Player.Frame[b.Target(s.NodeId)].World.M41, Is.EqualTo(129).Within(.001));
    }

    [Test]
    public void ReopenAndDeserializeUnityOutputOverBothDirectionsAndRandomSeeks()
    {
        using var s = Demo.Counter();
        var shots = s.Data.Arrangement!.Shots;
        s.SelectShot(shots[1].Id);
        s.UpdateShot(shots[1] with { Start = 7, Length = 72, Y = -130 });
        s.ShowSource();
        s.Set("position.y", 25f);
        var raw = MotionFile.Save(s.Document, s.Pictures, s.Data);
        string json = Encoding.UTF8.GetString(raw);
        Assert.That(json, Does.Contain("ked-motion-project/3"));
        Assert.Throws<InvalidDataException>(() => MotionFile.Read(Encoding.UTF8.GetBytes(json.Replace("project/3", "project/2"))));
        var (d, bank, data) = MotionFile.Read(raw);
        using var restored = new Session(d, bank, data: data);
        Assert.That(restored.Arranging, Is.True);
        Assert.That(data.Arrangement!.Shots, Is.EqualTo(s.Data.Arrangement.Shots));
        Assert.That(d.Save(), Is.EqualTo(s.Document.Save()));
        Assert.That(bank.Ids, Is.EquivalentTo(s.Pictures.Ids));
        using var file = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        var root = file.RootElement;
        Assert.That(root.GetProperty("format").GetString(), Is.EqualTo("ked-motion/2"));
        Assert.That(root.GetProperty("images").GetArrayLength(), Is.EqualTo(2));
        var asset = AnimationJson.Deserialize(root.GetProperty("animation").GetString()!);
        var links = JsonSerializer.Deserialize<VisualLink[]>(root.GetProperty("layout"), new JsonSerializerOptions { IncludeFields = true })!;
        var layout = new SceneLayout(asset.Rig.Nodes, links);
        var frame = asset.Rig.CreateFrame();
        var frames = Enumerable.Range(0, 80);
        var random = new Random(553);
        foreach (var f in frames.Concat(frames.Reverse()).Concat(frames.OrderBy(_ => random.Next())))
        {
            asset.Evaluate(d.Seconds(f), frame);
            restored.Seek(d.Seconds(f));
            var actual = layout.Evaluate(frame);
            var expected = restored.Layout.Evaluate(restored.Player.Frame);
            Assert.That(actual.Select(l => (l.Id, l.Alpha, l.Clip)), Is.EqualTo(expected.Select(l => (l.Id, l.Alpha, l.Clip))));
            foreach (var shot in shots)
            {
                var id = shot.Target(data.Arrangement.Slot);
                Assert.That(frame[id].World, Is.EqualTo(restored.Player.Frame[id].World));
                Assert.That(frame.Pose[new(id, "sprite")].Token, Is.EqualTo(restored.Player.Frame.Pose[new(id, "sprite")].Token));
                Assert.That(actual.Single(l => l.Id == id).Clip, Is.Not.Null);
            }
        }
    }

    [Test]
    public void CounterPlaybackAndSilentSeekAgreeAtEveryFrameInBothDirections()
    {
        using var s = Demo.Counter();
        var clock = new TimelinePlayer(s.Player.Asset);
        var hits = new List<MarkerHit>();
        var a = s.Data.Arrangement!.Shots[0];
        var b = s.Data.Arrangement.Shots[1];
        foreach (var direction in new[] { 1, -1 })
        {
            hits.Clear();
            clock.Speed = direction;
            clock.Restart();
            for (int i = 0; i <= 90; i++)
            {
                int f = direction == 1 ? i : 90 - i;
                if (i > 0) clock.Advance(1d / 30, hits);
                s.Seek(f / 30d);
                Assert.That(clock.Time, Is.EqualTo(s.Time).Within(1e-8));
                foreach (var shot in new[] { a, b })
                {
                    var id = shot.Target(s.Data.Arrangement.Slot);
                    var world = clock.Frame[id].World;
                    Assert.That(world.M41, Is.EqualTo(s.Player.Frame[id].World.M41).Within(.001));
                    Assert.That(world.M42, Is.EqualTo(shot.Y).Within(.001));
                    Assert.That(clock.Frame.Pose[new(shot.Id, "opacity")].Number, Is.EqualTo(f < shot.Length ? 1 : 0));
                    if (f >= 8 && f <= shot.Length - 6) Assert.That(world.M41, Is.EqualTo(shot.X).Within(.001));
                }
            }
            Assert.That(hits.Count(h => h.Marker.Name == "impact"), Is.EqualTo(2));
            Assert.That(hits.Count(h => h.Marker.Name == "exit"), Is.EqualTo(2));
        }
    }
}
