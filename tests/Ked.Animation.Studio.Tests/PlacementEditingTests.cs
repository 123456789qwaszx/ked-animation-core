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
}
