using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class TimelineTests
{
    private static AnimationAsset MakeAsset(params AnimationLayer[] layers)
    {
        var rig = new Rig(new[] { new RigNode("root") }, new Pose());
        return new AnimationAsset(rig, layers.Select(l => l.Clip).Distinct(), layers);
    }

    private static readonly AnimationClip Wipe = new("Wipe", 1, Array.Empty<Track>(),
        new Marker[] { new(0, "begin"), new(.25, "covered"), new(.75, "release"), new(1, "end") });

    [Test]
    public void IndependentPlacementsMergeInHostTimeWithStableTies()
    {
        var asset = MakeAsset(new AnimationLayer(Wipe, start: 1),
            new AnimationLayer(Wipe, start: .5, speed: -2), new AnimationLayer(Wipe, start: 1, length: .5));
        var hits = new List<MarkerHit>();
        asset.CollectMarkers(0, 1, hits);
        asset.CollectMarkers(1, 3, hits);
        Assert.That(hits.Select(x => x.Time), Is.EqualTo(new[] { .5, .625, .875, 1, 1, 1, 1.25, 1.25, 1.75, 2 }));
        Assert.That(hits.Select(x => x.LayerIndex), Is.EqualTo(new[] { 1, 1, 1, 0, 1, 2, 0, 2, 0, 0 }));
        Assert.That(hits[1].Reverse, Is.True);
        Assert.That(hits[1].Marker.Name, Is.EqualTo("release"));
        asset.CollectMarkers(3, 1.5, hits);
        Assert.That(hits.Skip(10).Select(x => x.Time), Is.EqualTo(new[] { 2, 1.75 }));
    }

    [TestCase(PlaybackMode.Once, 4)]
    [TestCase(PlaybackMode.Loop, 7)]
    [TestCase(PlaybackMode.PingPong, 6)]
    public void PlacedClipHasNoPhantomPreviousLeg(PlaybackMode mode, int count)
    {
        var layer = new AnimationLayer(Wipe, 3, 1.95, playbackMode: mode, holdEnd: true);
        var asset = MakeAsset(layer);
        var hits = new List<MarkerHit>();
        asset.CollectMarkers(0, 7, hits);
        Assert.That(hits[0].Marker.Name, Is.EqualTo("begin"));
        Assert.That(hits.Count, Is.EqualTo(count));
        Assert.That(hits.Last().Time, Is.LessThanOrEqualTo(4.95));
        hits.Clear();
        asset.CollectMarkers(7, 0, hits);
        Assert.That(hits.Count, Is.EqualTo(count));
    }

    [Test]
    public void InvalidRangeDoesNotPartiallyAppendEvents()
    {
        var asset = MakeAsset(new AnimationLayer(Wipe), new AnimationLayer(Wipe, length: 1e8, playbackMode: PlaybackMode.Loop));
        var hits = new List<MarkerHit>();
        Assert.Throws<ArgumentOutOfRangeException>(() => asset.CollectMarkers(0, 1e8, hits));
        Assert.That(hits, Is.Empty);
    }
}
