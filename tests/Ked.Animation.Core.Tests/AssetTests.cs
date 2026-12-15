using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class AssetTests
{
    private static string Sample => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "samples", "effects.json"));

    [Test]
    public void ExampleReconstructsTheScreenAndSeparatesTransitionNotifications()
    {
        var asset = AnimationJson.Deserialize(Sample);
        var frame = asset.Rig.CreateFrame();
        var wipe = new ChannelId("overlay", "shader.wipe");
        var player = new Playback(asset["Wipe"]);
        var hits = new List<MarkerHit>();
        asset.Evaluate(1.5, frame);
        Near(frame.Pose[wipe].Number, 1);
        asset.Evaluate(.12, frame);
        Near(frame.Pose[Scale].Number, 1.08);
        Near(frame.Pose[new("root", "scale.y")].Number, 1.08);
        Near(frame.Pose[Angle].Number, 2);
        Near(frame.Pose[wipe].Number, 0);
        asset.Evaluate(.8, frame);
        Assert.That(frame.Pose[Sprite].Token, Is.EqualTo("웃음"));
        player.Advance(1, hits);
        Assert.That(hits.Select(x => x.Marker.Name), Is.EqualTo(new[] { "covered", "release" }));
        foreach (var hit in hits)
        {
            asset.Evaluate(1 + hit.Time, frame);
            Near(frame.Pose[wipe].Number, 1);
        }
        asset.Evaluate(1.8, frame);
        Near(frame.Pose[wipe].Number, .5);
        Assert.That(frame.Pose[Sprite].Token, Is.EqualTo("smile"));
    }

    [Test]
    public void RandomSeeksMatchAfterSavingAndReloading()
    {
        var original = AnimationJson.Deserialize(Sample);
        var json = AnimationJson.Serialize(original);
        var copy = AnimationJson.Deserialize(json);
        var a = original.Rig.CreateFrame();
        var b = copy.Rig.CreateFrame();
        Assert.That(copy.Layers[0].Clip, Is.SameAs(copy["PopIn"]));
        var random = new Random(42);
        for (int i = 0; i < 500; i++)
        {
            double t = random.NextDouble() * 4 - .5;
            original.Evaluate(t, a);
            copy.Evaluate(t, b);
            Assert.That(b.Pose.Count, Is.EqualTo(a.Pose.Count));
            foreach (var pair in a.Pose) Assert.That(b.Pose[pair.Key], Is.EqualTo(pair.Value));
            Assert.That(b["image"].World, Is.EqualTo(a["image"].World));
        }
    }

    [Test]
    public void AdvancedFieldsAndSharedClipReferencesSurviveRoundTrip()
    {
        var drive = new ChannelId("root", "controller");
        var shape = new ChannelId("root", "jaw");
        var breath = new ChannelId("root", "breath");
        var curve = new FloatCurve(new CurveKey[] { new(0, 0, Interpolation.Cubic, -1, 2, .3, .6),
            new(1, 2, Interpolation.Linear, -1, 0, .2) }, InfinityMode.Linear, InfinityMode.Oscillate);
        var rig = new Rig(new[] { new RigNode("root") },
            new Pose { [drive] = 0, [shape] = 0, [breath] = 0, [Orientation] = Quaternion.Identity },
            new[] { RigRule.Sine(breath, .1, .2, .4, .5), RigRule.Limit(shape, 0, 1.5), RigRule.DrivenKey(drive, shape, curve) });
        var clip = new AnimationClip("Test", 1, new[]
        {
            new Track(drive, curve),
            new Track(Orientation, new ValueKey[] { new(0, Quaternion.Identity), new(1, Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1)) })
        }, new[] { new Marker(.1, "signal", "줄\n\"payload\"") });
        var layers = new[]
        {
            new AnimationLayer(clip, -.5, 2, -2, PlaybackMode.PingPong, .8, .1, .2, true, MixMode.Add, curve, new[] { drive }),
            new AnimationLayer(clip, mask: new[] { Orientation })
        };
        var original = new AnimationAsset(rig, new[] { clip }, layers);
        var copy = AnimationJson.Deserialize(AnimationJson.Serialize(original));
        Assert.That(copy.Layers[0].Clip, Is.SameAs(copy.Layers[1].Clip));
        Assert.That(copy["Test"].Markers[0].Payload, Is.EqualTo(clip.Markers[0].Payload));
        Assert.That(copy["Test"][drive].Curve!.After, Is.EqualTo(InfinityMode.Oscillate));
        var frame = original.Rig.CreateFrame();
        var other = copy.Rig.CreateFrame();
        foreach (var time in new[] { .9, .1, 0, 1.4, -.49, .33 })
        {
            original.Evaluate(time, frame);
            copy.Evaluate(time, other);
            Near(other.Pose[shape].Number, frame.Pose[shape].Number);
            Near(other.Pose[breath].Number, frame.Pose[breath].Number);
            Near(Quaternion.Dot(other.Pose[Orientation].Rotation, frame.Pose[Orientation].Rotation), 1);
        }
    }

    [TestCase("ked-animation/1", "ked-animation/2")]
    [TestCase("Multiply", "5")]
    [TestCase("Multiply", "unknown")]
    [TestCase("Follow", "none")]
    [TestCase("\"clip\": \"PopIn\"", "\"clip\": \"missing\"")]
    [TestCase("\"token\": \"wink\"", "\"number\": 3, \"token\": \"wink\"")]
    [TestCase("\"value\": 1.08", "\"incorrect\": 1.08")]
    [TestCase("\"property\": \"pivot.y\"", "\"property\": \"scale.x\"")]
    [TestCase("\"time\": 0.6", "\"time\": 1.1")]
    public void InvalidDocumentRejectedAtLoad(string before, string after)
    {
        var modified = Sample.Replace(before, after);
        Assert.That(modified, Is.Not.EqualTo(Sample));
        Assert.Throws<FormatException>(() => AnimationJson.Deserialize(modified));
    }
}
