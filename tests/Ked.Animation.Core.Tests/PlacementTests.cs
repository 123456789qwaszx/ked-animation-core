using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class PlacementTests
{
    [Test]
    public void OneMotionTargetsTwoImagesWithIndependentRestAndTime()
    {
        var clip = PopIn();
        var a = new ChannelId("popup", "scale.x");
        var b = new ChannelId("cut", "scale.x");
        var rest = new Pose { [a] = 1, [b] = 2, [new("cut", "rotation.z")] = 10 };
        var rig = new Rig(new RigNode[] { new("popup"), new("cut") }, rest);
        var targets = new Dictionary<string, string> { ["root"] = "popup" };
        var left = new ClipInstance(clip, mask: new[] { Scale }, targets: targets);
        targets["root"] = "cut";
        var right = new ClipInstance(clip, .06, targets: targets);
        var timeline = new AnimationTimeline(new[] { new TimelineLayer("Images", new[] { left, right }) });
        var asset = AnimationAsset.FromTimeline(rig, new[] { clip }, timeline);
        foreach (var item in new[] { asset, AnimationJson.Deserialize(AnimationJson.Serialize(asset)) })
        {
            var frame = item.Rig.CreateFrame();
            item.Evaluate(.12, frame);
            Near(frame.Pose[a].Number, 1.08);
            Near(frame.Pose[b].Number, 1.88);
            Near(frame.Pose[new("cut", "rotation.z")].Number, 7);
            item.Evaluate(.01, frame);
            Near(frame.Pose[b].Number, 2);
            var items = item.Timeline.Layers[0].Instances;
            Assert.That(items[0].Clip, Is.SameAs(items[1].Clip));
            Assert.That(items[0].FollowsDuration, Is.True);
        }
    }

    [Test]
    public void InvalidRemapsFailBeforePlayback()
    {
        var clip = new AnimationClip("pair", 1, new[] { Constant(Scale, 1), Constant(new("cut", "scale.x"), 1) });
        Assert.Throws<ArgumentException>(() => new ClipInstance(clip, targets: new Dictionary<string, string> { { "root", "cut" } }));
        Assert.Throws<ArgumentException>(() => new ClipInstance(clip, targets: new Dictionary<string, string> { { "typo", "x" } }));
        Assert.Throws<ArgumentException>(() => new ClipInstance(clip, sourceIn: .6, sourceOut: .4));
    }

    [TestCase(1)]
    [TestCase(-1)]
    public void SourceTrimAppliesToBothSamplesAndMarkers(double sign)
    {
        var clip = new AnimationClip("trim", 1, new[] { new Track(Scale,
            new FloatCurve(new CurveKey[] {new(0,0),new(1,100)})) }, new Marker[] {
                new(.1,"outside"), new(.25,"left"), new(.5,"mid"), new(.75,"right"), new(1,"after") });
        var part = new ClipInstance(clip, start: 2, speed: 2 * sign, sourceIn: .25, sourceOut: .75);
        var timeline = new AnimationTimeline(new[] { new TimelineLayer("trim", new[] { part }) });
        var result = new Pose();
        AnimationMixer.Evaluate(new Pose { [Scale] = 0 }, timeline, 2.125, result);
        Near(result[Scale].Number, 50);
        Near(part.Length, .25);
        var hits = new List<MarkerHit>();
        timeline.CollectMarkers(0, 3, hits);
        Assert.That(hits.Select(h => h.Time), Is.EqualTo(new[] { 2, 2.125, 2.25 }));
        Assert.That(hits[0].Marker.Name, Is.EqualTo(sign > 0 ? "left" : "right"));
        Assert.That(hits.All(h => h.Reverse == (sign < 0)), Is.True);
    }

    [Test]
    public void CrossfadeInterpolatesPairOnceAndMatchesTracksByTarget()
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1);
        var a = new AnimationClip("A", 1, new[] { Constant(Scale,100),
            new Track(Sprite,new[]{new ValueKey(0,"A")}), new Track(Orientation,new[]{new ValueKey(0, Quaternion.Identity)}) });
        var b = new AnimationClip("B", 1, new[] { new Track(Orientation,new[]{new ValueKey(0,q)}),
            new Track(Sprite,new[]{new ValueKey(0,"B")}), Constant(Scale,200) });
        var pair = new[] { new ClipInstance(a, fadeOut: 1), new ClipInstance(b, fadeIn: 1) };
        var rest = new Pose { [Scale] = 0, [Sprite] = "rest", [Orientation] = Quaternion.Identity };
        var dst = new Pose();
        void Eval(bool crossfade, double weight, double time) => AnimationMixer.Evaluate(rest,
            new AnimationTimeline(new[] { new TimelineLayer("cross", pair, weight, crossfade: crossfade) }), time, dst);
        Eval(false, 1, .5);
        Near(dst[Scale].Number, 125);
        Eval(true, 1, .5);
        Near(dst[Scale].Number, 150);
        Assert.That(dst[Sprite].Token, Is.EqualTo("B"));
        Near(Quaternion.Dot(dst[Orientation].Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, .5f)), 1);
        Eval(true, .5, .5);
        Near(dst[Scale].Number, 75);
        Eval(true, 1, 0);
        Near(dst[Scale].Number, 100);
        Eval(true, 1, 1);
        Near(dst[Scale].Number, 200);
        Assert.Throws<ArgumentException>(() => new TimelineLayer("invalid", new[] { pair[0], new ClipInstance(PopIn()) }, crossfade: true));
    }

    [Test]
    public void SoloAndMuteGateBothMarkersAndValues()
    {
        var mark = new AnimationClip("emote", 1, new[] { Constant(Angle, 30) }, new[] { new Marker(.2, "mark") });
        var layer = new TimelineLayer("active", new[] { new ClipInstance(mark), new ClipInstance(mark, 1) }, solo: true);
        var timeline = new AnimationTimeline(new[]{new TimelineLayer("ignored",layer.Instances),layer,
            new TimelineLayer("muted",layer.Instances,mute:true,solo:true)});
        var hits = new List<MarkerHit>();
        timeline.CollectMarkers(0, 2, hits);
        Assert.That(hits.Select(h => (h.LayerIndex, h.InstanceIndex)), Is.EqualTo(new[] { (1, 0), (1, 1) }));
        var result = new Pose();
        AnimationMixer.Evaluate(new Pose { [Angle] = 0 }, timeline, 1.2, result);
        Near(result[Angle].Number, 30);
    }

    [Test]
    public void DriverIsReadOnlyAndLimitAloneIsEditable()
    {
        var rig = new Rig(new RigNode[] { new("root") }, new Pose { [Scale] = 1, [Angle] = 0 },
            new[] { RigRule.Limit(Scale, 0, 2), RigRule.Follow(Scale, Angle) });
        Assert.That(rig.CanKey(Scale), Is.True);
        Assert.That(rig.CanKey(Angle), Is.False);
        Assert.That(rig.DriverOf(Angle)!.Source, Is.EqualTo(Scale));
        var clip = PopIn();
        Assert.Throws<ArgumentException>(() => AnimationAsset.FromTimeline(rig, new[] { clip },
            new AnimationTimeline(new[] { new TimelineLayer("L", new[] { new ClipInstance(clip) }) })));
        rig.Validate(new ClipInstance(clip, mask: new[] { Scale }), true);
    }

    [Test]
    public void SharedBindingReleasesOnlyOwnedChannels()
    {
        float x = 2, y = 12;
        var binding = new PoseBinding().Bind(Scale, 2, v => x = v.Number).Bind(Angle, 0, v => y = v.Number);
        var clip = new AnimationClip("scale", 1, new[] { Constant(Scale, 3, MixMode.Multiply) });
        binding.ApplyChannels(new Playback(clip));
        Near(x, 6);
        Near(y, 12);
        binding.RestoreChannels(clip);
        Near(x, 2);
        Near(y, 12);
    }
}
