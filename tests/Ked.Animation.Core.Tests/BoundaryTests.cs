using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class BoundaryTests
{
    [TestCase(24)]
    [TestCase(30)]
    [TestCase(60)]
    public void EveryFadeMidpointChoosesTheNewSprite(int fps)
    {
        var clip = new AnimationClip("Emoji", 1,
            new[] { new Track(Sprite, new[] { new ValueKey(0, "new") }) });
        var rest = new Pose { [Sprite] = "old" };
        var result = new Pose();
        int errors = 0;
        for (int start = 0; start < 4 * fps; start++)
            for (int duration = 2; duration <= fps; duration += 2)
            {
                var layers = new[] { new AnimationLayer(clip, (double)start / fps, fadeIn: (double)duration / fps) };
                for (int offset = -1; offset <= 1; offset++)
                {
                    AnimationMixer.Evaluate(rest, layers, (double)(start + duration / 2 + offset) / fps, result);
                    if (result[Sprite].Token != (offset < 0 ? "old" : "new")) errors++;
                }
            }
        Assert.That(errors, Is.Zero);
    }

    [Test]
    public void CalculatedEndpointsAreNormalizedIncludingDiscreteKeysAndMarkers()
    {
        var x = .1 + .2;
        var clip = new AnimationClip("end", .3, new Track[] {
            new(Scale, new FloatCurve(new CurveKey[] { new(0, 0), new(x, 1) })),
            new(Sprite, new[] { new ValueKey(x, "done") })
        }, new[] { new Marker(x, "end") });
        Assert.That(clip[Scale].Last, Is.EqualTo(.3));
        Assert.That(clip[Sprite].First, Is.EqualTo(.3));
        Assert.That(clip.Markers.Single().Time, Is.EqualTo(.3));
        Assert.Throws<ArgumentException>(() => new AnimationClip("short", .29, clip.Tracks));
        Assert.Throws<ArgumentException>(() => new AnimationClip("overlap", .3, new[] {
            new Track(Sprite, new ValueKey[] { new(.3, "a"), new(x, "b") }) }));
    }

    [Test]
    public void DriverThresholdKeepsNeighbouringFloatValuesDistinct()
    {
        var mapping = new FloatCurve(new CurveKey[] { new(0, 0, Interpolation.Step),
            new(.7, 1, Interpolation.Step), new(1, 2) });
        var rig = new Rig(new[] { new RigNode("root") }, new Pose { [Scale] = 0, [Angle] = 0 },
            new[] { RigRule.DrivenKey(Scale, Angle, mapping) });
        var frame = rig.CreateFrame();
        foreach (float input in new[] { MathF.BitDecrement(.7f), .7f, MathF.BitIncrement(.7f) })
        {
            rig.Evaluate(Array.Empty<AnimationLayer>(), 0, frame, new Pose { [Scale] = input });
            Near(frame.Pose[Angle].Number, input < .7f ? 0 : 1);
        }
        Near(mapping.Evaluate(.69999999), 0);
    }

    [TestCase(PlaybackMode.Loop)]
    [TestCase(PlaybackMode.Once)]
    [TestCase(PlaybackMode.PingPong)]
    public void ReverseSeamsMatchIndependentPlaybackAndTimeline(PlaybackMode mode)
    {
        var clip = new AnimationClip("Loop", 1, new[] { new Track(Sprite,
            new ValueKey[] { new(0, "first"), new(.5, "last") }) });
        var p = new Playback(clip, mode) { Speed = -1 };
        var raw = new Pose();
        var mixed = new Pose();
        var layers = new[] { new AnimationLayer(clip, length: 4, speed: -1, playbackMode: mode) };
        p.Seek(1);
        foreach (var t in new[] { 0, .25, .999999, 1, 1.000001, 1.5, 2, 3, 4 })
        {
            p.Seek(1 - t);
            p.Sample(raw);
            AnimationMixer.Evaluate(new Pose { [Sprite] = "" }, layers, t, mixed);
            Assert.That(raw[Sprite], Is.EqualTo(mixed[Sprite]), $"at {t}");
        }
        p.Seek(1);
        for (int n = 0; n < 10; n++) p.Advance(.1);
        if (mode == PlaybackMode.Loop) Near(p.LocalTime, 1);
    }

    [Test]
    public void SimultaneousEventsUseLayerOrderInBothDirections()
    {
        AnimationClip Mark(double t, string name) =>
            new(name, 1, Array.Empty<Track>(), new[] { new Marker(t, name) });
        var a = Mark(.2, "covered");
        var b = Mark(.3, "release");
        var asset = new AnimationAsset(new Rig(new[] { new RigNode("root") }, new Pose()), new[] { a, b },
            new[] { new AnimationLayer(a, .1), new AnimationLayer(b) });
        var hits = new List<MarkerHit>();
        asset.CollectMarkers(0, .3, hits);
        asset.CollectMarkers(.3, 1, hits);
        asset.CollectMarkers(1, 0, hits);
        Assert.That(hits.Select(x => x.Time).Distinct().Single(), Is.EqualTo(.3));
        Assert.That(hits.Select(x => x.LayerIndex), Is.EqualTo(new[] { 0, 1, 0, 1 }));
    }
}
