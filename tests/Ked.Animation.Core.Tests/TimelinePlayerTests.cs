using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class TimelinePlayerTests
{
    private static TimelinePlayer Open()
    {
        var json = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "samples", "effects.json"));
        return new TimelinePlayer(AnimationJson.Deserialize(json));
    }

    [Test]
    public void FrameSpanningBothMarkersCanHoldAndResumeWithoutRepeating()
    {
        var p = Open();
        var hits = new List<MarkerHit>();
        p.PauseAt = "covered";
        p.Play();
        p.Advance(2.5, hits);
        Near(p.Time, 1.4);
        Near(p.Frame.Pose[new("overlay", "shader.wipe")].Number, 1);
        Assert.That(p.Playing, Is.False);
        Assert.That(hits.Single().Marker.Name, Is.EqualTo("covered"));
        Assert.That(p.Advance(10, hits), Is.False);
        p.Play();
        p.Advance(.25, hits);
        Near(p.Time, 1.65);
        Assert.That(hits.Select(h => h.Marker.Name), Is.EqualTo(new[] { "covered", "release" }));
    }

    [Test]
    public void BoundaryHoldIncludesEverySimultaneousMarkerAndNothingAfter()
    {
        var clip = new AnimationClip("events", 1, Array.Empty<Track>(),
            new[] { new Marker(.2, "before"), new Marker(.3, "covered"), new Marker(.3, "sound"), new Marker(.4, "tail") });
        var rig = new Rig(new[] { new RigNode("root") }, new Pose());
        var asset = new AnimationAsset(rig, new[] { clip }, new[] { new AnimationLayer(clip) });
        var p = new TimelinePlayer(asset) { PauseAt = "covered" };
        var hits = new List<MarkerHit>();
        p.Restart();
        p.Advance(1, hits);
        Assert.That(hits.Select(h => h.Marker.Name), Is.EqualTo(new[] { "before", "covered", "sound" }));
        p.Play();
        p.Advance(1, hits);
        Assert.That(hits.Last().Marker.Name, Is.EqualTo("tail"));
        Assert.That(hits.Count, Is.EqualTo(4));
    }

    [Test]
    public void SeekIsSilentResumeUsesDestinationReverseStopsAtZero()
    {
        var p = Open();
        var hits = new List<MarkerHit>();
        p.Play();
        p.Seek(1.5);
        p.Advance(1, hits);
        Assert.That(hits.Single().Marker.Name, Is.EqualTo("release"));
        p.Speed = -2;
        p.PauseAt = "covered";
        p.Restart();
        Near(p.Time, 3);
        hits.Clear();
        p.Advance(5, hits);
        Assert.That(hits.All(h => h.Reverse), Is.True);
        Assert.That(hits.Select(h => h.Marker.Name), Is.EqualTo(new[] { "release", "covered" }));
        Near(p.Time, 0);
        Assert.That(p.Playing, Is.False);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Advance(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.Seek(double.NaN));
    }

    [Test]
    public void BufferedTransportMatchesRandomSeeksAndClamps()
    {
        var live = Open();
        var seek = new TimelinePlayer(live.Asset);
        live.Play();
        for (int i = 1; i <= 180; i++)
        {
            live.Advance(1d / 60);
            seek.Seek(i / 60d);
            foreach (var channel in live.Frame.Pose)
                if (channel.Value.Kind == ValueKind.Number)
                    Near(channel.Value.Number, seek.Frame.Pose[channel.Key].Number);
                else
                    Assert.That(channel.Value, Is.EqualTo(seek.Frame.Pose[channel.Key]));
        }
        Assert.That(live.Playing, Is.False);
        seek.Seek(-2);
        Near(seek.Time, 0);
        seek.Seek(100);
        Near(seek.Time, 3);
    }

    [TestCase(-2, 1)]
    [TestCase(0, 3)]
    public void UnityLocalComponentsReconstructPivotMirrorsAndCollapsedAxes(float sx, float sy)
    {
        var rest = new Pose
        {
            [Scale] = sx,
            [new("root", "scale.y")] = sy,
            [Angle] = 73,
            [new("root", "rotation.x")] = 25,
            [new("root", "position.y")] = 3,
            [new("root", "pivot.x")] = 15
        };
        var rig = new Rig(new[] { new RigNode("root") }, rest);
        var frame = rig.CreateFrame();
        rig.Evaluate(Array.Empty<AnimationLayer>(), 0, frame);
        var n = frame["root"];
        var trs = Matrix4x4.CreateScale(n.LocalScale) * Matrix4x4.CreateFromQuaternion(n.LocalRotation)
            * Matrix4x4.CreateTranslation(n.Local.Translation);
        foreach (var point in new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ })
            Near(Vector3.Distance(Vector3.Transform(point, n.Local), Vector3.Transform(point, trs)), 0);
    }
}
