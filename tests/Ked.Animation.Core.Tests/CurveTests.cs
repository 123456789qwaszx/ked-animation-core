using System;
using System.Numerics;
using NUnit.Framework;

namespace Ked.Animation.Core.Tests;

internal static class Fixtures
{
    public static readonly ChannelId Scale = new("root", "scale.x");
    public static readonly ChannelId Angle = new("root", "rotation.z");
    public static readonly ChannelId Sprite = new("image", "sprite");
    public static readonly ChannelId Orientation = new("root", "orientation");
    public static AnimationClip PopIn(float peak = 1.08f) =>
        new("PopIn", .24, new[]
        {
            new Track(Scale, new FloatCurve(new CurveKey[] { new(0, .8f), new(.12, peak), new(.24, 1) }), MixMode.Multiply),
            new Track(Angle, new FloatCurve(new CurveKey[] { new(0, -8), new(.12, 2), new(.24, 0) }), MixMode.Add)
        });

    public static Track Constant(ChannelId id, float x, MixMode mode = MixMode.Override) =>
        new(id, new FloatCurve(new[] { new CurveKey(0, x) }), mode);

    public static void Near(double actual, double expected) =>
        Assert.That(actual, Is.EqualTo(expected).Within(.00001));
}

[TestFixture]
public class CurveTests
{
    [Test]
    public void PopInSamplingIsIndependentOfPreviousReads()
    {
        var clip = Fixtures.PopIn();
        var pose = new Pose();
        foreach (var i in new[] { 0, 1, 2, 3, 4, 4, 1, 3, 1, 1, 0 })
        {
            clip.Sample(.06 * i, pose);
            Fixtures.Near(pose[Fixtures.Scale].Number, new[] { .8, .94, 1.08, 1.04, 1 }[i]);
            Fixtures.Near(pose[Fixtures.Angle].Number, new[] { -8, -3, 2, 1, 0 }[i]);
        }
        clip.Sample(-123, pose);
        Fixtures.Near(pose[Fixtures.Scale].Number, .8);
        clip.Sample(999, pose);
        Fixtures.Near(pose[Fixtures.Scale].Number, 1);
    }

    [Test]
    public void ChangingOneChannelDoesNotCreateKeysOnAnother()
    {
        var clip = new AnimationClip("Offset", .24, new[]
        {
            Fixtures.PopIn()[Fixtures.Scale],
            new Track(Fixtures.Angle, new FloatCurve(new CurveKey[] {new(0,-8),new(.09,2),new(.24,0)}))
        });
        Fixtures.Near(clip[Fixtures.Scale].Evaluate(.09).Number, 1.01);
        Fixtures.Near(clip[Fixtures.Angle].Evaluate(.12).Number, 1.6);
        Assert.That(clip[Fixtures.Scale].Curve!.Keys[1].Input, Is.EqualTo(.12));
    }

    [Test]
    public void KeysAreOwnedAndSingletonsAreConstant()
    {
        CurveKey[] keys = { new(1, 3) };
        var curve = new FloatCurve(keys);
        keys[0] = new(1, 7);
        foreach (var x in new[] { -100, 0, 1, 999 }) Fixtures.Near(curve.Evaluate(x), 3);
    }

    [Test]
    public void IndependentHandlesAndWeightedTime()
    {
        var hermite = new FloatCurve(new CurveKey[] { new(0, 0, Interpolation.Cubic), new(2, 4) });
        Fixtures.Near(hermite.Evaluate(.5), .625);
        // Bezier at u = 1/2, with x controls 0, .1, .6, 1 and y controls 0, 1, 1, 1.
        var weighted = new FloatCurve(new CurveKey[]
        {
            new(0,0,Interpolation.Cubic,outSlope:10,outWeight:.1), new(1,1,inWeight:.4)
        });
        Fixtures.Near(weighted.Evaluate(.3875), .875);
        var stepped = new FloatCurve(new CurveKey[] { new(0, 1, Interpolation.Step), new(.5, 3), new(1, 7) });
        Fixtures.Near(stepped.Evaluate(.49999), 1);
        Fixtures.Near(stepped.Evaluate(.5), 3);
        Fixtures.Near(stepped.Evaluate(.75), 5);
    }

    [TestCase(InfinityMode.Hold, 2, 4)]
    [TestCase(InfinityMode.Linear, 1, 5)]
    [TestCase(InfinityMode.Cycle, 3.5, 2.5)]
    [TestCase(InfinityMode.CycleOffset, 1.5, 4.5)]
    [TestCase(InfinityMode.Oscillate, 2.5, 3.5)]
    public void Infinity(InfinityMode mode, double before, double after)
    {
        var c = new FloatCurve(new CurveKey[] { new(1, 2, inSlope: 4), new(2, 4, outSlope: 4) }, mode, mode);
        Fixtures.Near(c.Evaluate(.75), before);
        Fixtures.Near(c.Evaluate(2.25), after);
        Fixtures.Near(c.Evaluate(2), 4);
    }

    [Test]
    public void SpriteAndRotationHaveDistinctRules()
    {
        var sprite = new Track(Fixtures.Sprite, new ValueKey[] { new(0, "a"), new(.12, "b") });
        Assert.That(sprite.Evaluate(.119).Token, Is.EqualTo("a"));
        Assert.That(sprite.Evaluate(.12).Token, Is.EqualTo("b"));
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var arc = new Track(Fixtures.Orientation, new ValueKey[] { new(0, Quaternion.Identity), new(1, -q) });
        Fixtures.Near(Vector3.Transform(Vector3.UnitX, arc.Evaluate(.5).Rotation).X, Math.Sqrt(.5));
    }

    [Test]
    public void InvalidDataIsRejectedOnConstruction()
    {
        Assert.Throws<ArgumentException>(() => new FloatCurve(Array.Empty<CurveKey>()));
        Assert.Throws<ArgumentException>(() => new FloatCurve(new CurveKey[] { new(0, 1), new(0, 2) }));
        Assert.Throws<ArgumentException>(() => new FloatCurve(new CurveKey[] { new(2, 1), new(1, 2) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveKey(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveKey(0, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => new CurveKey(0, 1, outWeight: 1.01));
        Assert.Throws<ArgumentException>(() => new AnimationClip("a", .23, Fixtures.PopIn().Tracks));
        var track = Fixtures.Constant(Fixtures.Angle, 0);
        Assert.Throws<ArgumentException>(() => new AnimationClip("a", 1, new[] { track, track }));
        Assert.Throws<ArgumentException>(() => new Track(Fixtures.Angle, new ValueKey[] { new(0, "a"), new(1, Quaternion.Identity) }));
        Assert.Throws<ArgumentException>(() => new Track(Fixtures.Sprite, new ValueKey[] { new(1, "a") }, MixMode.Add));
        Assert.Throws<ArgumentException>(() => new AnimationClip("a", 1, new[] { track }, new Marker[] { new(1.1, "after") }));
        Assert.Throws<ArgumentException>(() => new AnimationClip("a", 1, new[] { track }, new Marker[] { new(.8, "a"), new(.1, "b") }));
        Assert.Throws<ArgumentException>(() => new ValueKey(0, default(Quaternion)));
    }
}
