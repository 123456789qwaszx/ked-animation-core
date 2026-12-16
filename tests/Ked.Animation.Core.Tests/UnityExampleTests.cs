using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class UnityExampleTests
{
    private static AnimationAsset Open() => AnimationJson.Deserialize(File.ReadAllText(
        Path.Combine(TestContext.CurrentContext.TestDirectory, "samples", "KedRuntimeExample.json")));

    [Test]
    public void LargeFramesHoldAtTheActualSkyChange()
    {
        var player = new TimelinePlayer(Open()) { PauseAt = "covered" };
        Near(player.Duration, 6);
        var hits = new List<MarkerHit>();
        player.Play();
        player.Advance(5, hits);
        Near(player.Time, 2.85);
        Assert.That(hits.Single().Marker.Name, Is.EqualTo("covered"));
        Assert.That(player.Frame.Pose[new("sky", "sprite")].Token, Is.EqualTo("dawn"));
        Near(player.Frame.Pose[new("wipe", "shader.wipe")].Number, 1);
        player.Play();
        player.Advance(1, hits);
        Assert.That(hits.Last().Marker.Name, Is.EqualTo("release"));
        Near(player.Frame.Pose[new("wipe", "shader.wipe")].Number, 0);
        player.Seek(2.84);
        Assert.That(player.Frame.Pose[new("sky", "sprite")].Token, Is.EqualTo("night"));
        player.Seek(.5);
        Assert.That(player.Frame.Pose[new("mood", "sprite")].Token, Is.EqualTo("wink"));
        Assert.That(hits.Count, Is.EqualTo(2));
    }

    [TestCase(24)]
    [TestCase(60)]
    public void LocalTRSRebuildsTheWorldUnderEveryDemoNode(int fps)
    {
        var asset = Open();
        var live = new TimelinePlayer(asset);
        var seek = new TimelinePlayer(asset);
        var world = new Dictionary<string, Matrix4x4>();
        live.Play();
        for (int i = 0; i <= 6 * fps; i++)
        {
            if (i != 0) live.Advance(1d / fps);
            seek.Seek((double)i / fps);
            foreach (var node in asset.Rig.Nodes)
            {
                var n = live.Frame[node.Name];
                var parent = node.Parent == null ? Matrix4x4.Identity : world[node.Parent];
                var matrix = Matrix4x4.CreateScale(n.LocalScale) * Matrix4x4.CreateFromQuaternion(n.LocalRotation)
                    * Matrix4x4.CreateTranslation(n.Local.Translation) * parent;
                world[node.Name] = matrix;
                var expected = seek.Frame[node.Name].World;
                foreach (var p in new[] { Vector3.Zero, new Vector3(275, 135, 0), new Vector3(-275, -135, 1) })
                {
                    var error = Vector3.Distance(Vector3.Transform(p, matrix), Vector3.Transform(p, expected));
                    Assert.That(error, Is.LessThan(.001f), $"frame {i}, node {node.Name}");
                }
            }
        }
        Assert.That(live.Playing, Is.False);
    }
}
