using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class PlaybackTests
{
    private static Playback Make(PlaybackMode mode) => new(new AnimationClip("transition", 1, Array.Empty<Track>(),
        new Marker[] { new(0, "start"), new(.2, "covered", "scene"), new(.7, "release"), new(1, "end") }), mode);

    [Test]
    public void MarkersAreCrossingsAndSeekHasNoSideEffects()
    {
        var p = Make(PlaybackMode.Once);
        var hits = new List<MarkerHit>();
        p.Advance(.2, hits);
        p.Advance(.01, hits);
        p.Seek(.9);
        p.Paused = true;
        p.Advance(.4, hits);
        Assert.That(hits.Single().Marker.Payload, Is.EqualTo("scene"));
        p.Paused = false;
        p.Speed = -2;
        p.Advance(.1, hits);
        p.Advance(5, hits);
        p.Advance(5, hits);
        Assert.That(hits.Select(x => x.Marker.Name), Is.EqualTo(new[] { "covered", "release", "covered", "start" }));
        Assert.That(hits.Skip(1).All(x => x.Reverse), Is.True);
        Near(p.LocalTime, 0);
        p.Speed = 1;
        p.Advance(3);
        Near(p.LocalTime, 1);
    }

    [TestCase(PlaybackMode.Loop, "release,end,start,covered,release,end,start,covered")]
    [TestCase(PlaybackMode.PingPong, "release,end,release,covered,start,covered")]
    public void LargeStepsRespectEverySeam(PlaybackMode mode, string expected)
    {
        var p = Make(mode);
        var hits = new List<MarkerHit>();
        p.Seek(.4);
        p.Advance(1.6, hits);
        p.Advance(.4, hits);
        Assert.That(string.Join(",", hits.Select(x => x.Marker.Name)), Is.EqualTo(expected));
        Near(p.LocalTime, .4);
        var forward = hits.ToArray();
        hits.Clear();
        p.Advance(-2, hits);
        Assert.That(hits.Select(x => x.Marker.Name), Is.EqualTo(forward.Reverse().Select(x => x.Marker.Name)));
        Near(p.LocalTime, .4);
        p.Seek(-.2);
        Near(p.LocalTime, mode == PlaybackMode.Loop ? .8 : .2);
    }

    [Test]
    public void ExcessiveMarkerRequestLeavesClockAndBufferIntact()
    {
        var p = Make(PlaybackMode.Loop);
        var hits = new List<MarkerHit>();
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Advance(1e9, hits));
        Assert.That(hits, Is.Empty);
        Near(p.Time, 0);
        p.Seek(1e9);
        Near(p.LocalTime, 0);
    }

    [Test]
    public void FrameTicksAndJumpAgreeAtDiscreteKeys()
    {
        var clip = new AnimationClip("emoji", .1, new[] { new Track(Sprite,
            new ValueKey[] { new(0, "first"), new(.05, "next") }) }, new[] { new Marker(.05, "switch") });
        var p = new Playback(clip, PlaybackMode.Loop);
        var hits = new List<MarkerHit>();
        var output = new Pose();
        for (int i = 1; i <= 1000; i++)
        {
            p.Advance(.01, hits);
            p.Sample(output);
            if (i % 10 == 5) Assert.That(output[Sprite].Token, Is.EqualTo("next"), $"tick {i}");
            if (i % 10 == 0) Assert.That(output[Sprite].Token, Is.EqualTo("first"));
        }
        Assert.That(hits.Count, Is.EqualTo(100));
    }

    [Test]
    public void SharedClipPreservesEachObjectsPlacement()
    {
        var clip = PopIn();
        var popup = new Playback(clip);
        var cutIn = new Playback(clip);
        float a = 0, b = 0, angle = 0;
        var targetA = new PoseBinding().Bind(Scale, 2, x => a = x.Number).Bind(Angle, 20, x => angle = x.Number);
        var targetB = new PoseBinding().Bind(Scale, 3, x => b = x.Number).Bind(Angle, -5, _ => { });
        popup.Advance(.12);
        cutIn.Seek(.06);
        for (int i = 0; i < 50; i++)
        {
            targetA.Apply(popup);
            targetB.Apply(cutIn);
        }
        Near(a, 2.16);
        Near(angle, 22);
        Near(b, 2.82);
        targetA.Restore();
        Near(a, 2);
        Near(angle, 20);
    }

    [Test]
    public void BindingPreflightsAllWrites()
    {
        var output = new Pose { [Scale] = 1, [Angle] = "missing" };
        int count = 0;
        var binding = new PoseBinding().Bind(Scale, 1, _ => count++);
        Assert.Throws<ArgumentException>(() => binding.Apply(output));
        binding.Bind(Angle, 1, _ => count++);
        Assert.Throws<ArgumentException>(() => binding.Apply(output));
        Assert.That(count, Is.Zero);
    }

    [Test]
    public void BaselineIsNeverAccumulatedAndLayerOrderIsExplicit()
    {
        var a = new AnimationLayer(new AnimationClip("a", 1, new[] { Constant(Angle, 20) }), weight: .5);
        var b = new AnimationLayer(new AnimationClip("b", 1, new[] { Constant(Angle, 4) }), mode: MixMode.Add);
        var rest = new Pose { [Angle] = 10 };
        var dst = new Pose();
        AnimationMixer.Evaluate(rest, new[] { a, b }, .5, dst);
        Near(dst[Angle].Number, 19);
        AnimationMixer.Evaluate(rest, new[] { b, a }, .5, dst);
        Near(dst[Angle].Number, 17);
        Assert.Throws<ArgumentException>(() => AnimationMixer.Evaluate(rest, new[] { a }, 0, rest));
        Assert.Throws<ArgumentException>(() => AnimationMixer.Evaluate(new Pose(), new[] { a }, 0, dst));
    }

    [Test]
    public void TimelineUsesHostSecondsForFadesAndMask()
    {
        var rest = new Pose { [Scale] = 2, [Angle] = 45 };
        var dst = new Pose();
        var layers = new[] { new AnimationLayer(PopIn(), start: 1, speed: 2, fadeIn: .06, fadeOut: .06,
            weightCurve: new FloatCurve(new[] { new CurveKey(0, .5f) }), mask: new[] { Scale }) };
        foreach (var t in new[] { .5, 1, 1.12, 2 })
        {
            AnimationMixer.Evaluate(rest, layers, t, dst);
            Near(dst[Scale].Number, 2);
        }
        AnimationMixer.Evaluate(rest, layers, 1.03, dst);
        Near(dst[Scale].Number, 1.97);
        Near(dst[Angle].Number, 45);
        AnimationMixer.Evaluate(rest, layers, 1.06, dst);
        Near(dst[Scale].Number, 2.08);
        var backwards = new[] { new AnimationLayer(PopIn(), speed: -1, holdEnd: true) };
        AnimationMixer.Evaluate(rest, backwards, 3, dst);
        Near(dst[Scale].Number, 1.6);
        Assert.Throws<ArgumentException>(() => new AnimationLayer(PopIn(), mask: new[] { Sprite }));
    }

    [Test]
    public void DiscreteSwitchAndLocalRotationDeltaAreWeighted()
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1);
        var rest = new Pose { [Sprite] = "a", [Orientation] = q };
        var dst = new Pose();
        var clip = new AnimationClip("emoji", 1, new[]
        {
            new Track(Sprite, new[] { new ValueKey(0, "b") }),
            new Track(Orientation, new[] { new ValueKey(0, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 2)) }, MixMode.Add)
        });
        var layers = new[] { new AnimationLayer(clip, fadeIn: 1) };
        AnimationMixer.Evaluate(rest, layers, .49, dst);
        Assert.That(dst[Sprite].Token, Is.EqualTo("a"));
        AnimationMixer.Evaluate(rest, layers, .5, dst);
        Assert.That(dst[Sprite].Token, Is.EqualTo("b"));
        Near(Quaternion.Dot(dst[Orientation].Rotation, q * Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1)), 1);
        Assert.Throws<ArgumentException>(() => new AnimationLayer(clip, mode: MixMode.Add));
    }
}
