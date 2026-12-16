using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

internal sealed class PathAndPoseTests
{
    private static Session Arc()
    {
        var d = Motion.New();
        var a = d.Nodes[0].Id;
        foreach (var (frame, x, y) in new[] { (0, 0, 0), (4, 40, 75), (8, 80, 0) })
        {
            Motion.Set(d, a, "position.x", d.Seconds(frame), x, true);
            Motion.Set(d, a, "position.y", d.Seconds(frame), y, true);
        }
        Motion.Set(d, a, "rotation.z", d.Seconds(8), 45, true);
        d.Nodes.Add(Motion.Node("팝업", Motion.Solid));
        return new(d, new());
    }

    private static TimelinePlayer Export(Session s)
    {
        using var json = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        Assert.That(json.RootElement.TryGetProperty("studio", out _), Is.False);
        return new(AnimationJson.Deserialize(json.RootElement.GetProperty("animation").GetString()!));
    }

    [TestCase(Pace.Linear, 50)]
    [TestCase(Pace.Accelerate, 25)]
    [TestCase(Pace.Decelerate, 75)]
    [TestCase(Pace.Smooth, 50)]
    public void PathKeepsSpatialShapeAndIndependentRotation(Pace pace, int middle)
    {
        using var s = Arc();
        var x = s.Document.Track(s.NodeId, "position.x")!.Curve!.Build();
        var y = s.Document.Track(s.NodeId, "position.y")!.Curve!.Build();
        var angle = s.Document.Track(s.NodeId, "rotation.z")!.Curve!.Build();
        s.EditPath(Pace.Linear);
        var shape = JsonSerializer.Serialize(s.Document.Rules);
        s.EditPath(pace);
        Assert.That(JsonSerializer.Serialize(s.Document.Rules), Is.EqualTo(shape));
        var runtime = Export(s);
        foreach (double frame in new[] { 4, 8, 0, 6, 1.25, 4, 9, 2.125, 4.25 })
        {
            s.Seek(s.Document.Seconds(frame));
            runtime.Seek(s.Time);
            double u = Math.Min(1, frame / 8);
            double p = pace switch
            {
                Pace.Accelerate => u * u,
                Pace.Decelerate => 1 - (1 - u) * (1 - u),
                Pace.Smooth => u * u * (3 - 2 * u),
                _ => u
            };
            Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(frame == 4 ? middle : p * 100).Within(.0001));
            Assert.That(s.Number("position.x"), Is.EqualTo(x.Evaluate(s.Document.Seconds(8 * p))).Within(.0001));
            Assert.That(s.Number("position.y"), Is.EqualTo(y.Evaluate(s.Document.Seconds(8 * p))).Within(.0001));
            Assert.That(s.Number("rotation.z"), Is.EqualTo(angle.Evaluate(s.Time)));
            Assert.That(runtime.Frame[s.NodeId].World, Is.EqualTo(s.Player.Frame[s.NodeId].World));
        }
    }

    [Test]
    public void PathDragsChangeGeometryOnlyAndBakePreservesFrames()
    {
        using var s = Arc();
        s.EditPath(Pace.Accelerate);
        s.Seek(s.Document.Seconds(4));
        var before = s.Document.Save();
        var original = s.Number("position.x");
        void Drag(AnimationDocument d) => s.MoveSelection(d, new(20, 0), false);
        s.PreviewPose(Drag);
        var preview = s.Number("position.x");
        Assert.That(preview, Is.EqualTo(original + 20).Within(.001));
        s.CancelPreview();
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        s.Edit(Drag);
        Assert.That(s.Number("position.x"), Is.EqualTo(preview));
        Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(25).Within(.001));
        s.Set(MotionPath.Progress, 42);
        Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(42));
        var runtime = Export(s);
        s.BakePath();
        Assert.That(s.Selected.HasPath(), Is.False);
        for (int i = 0; i < 20; ++i)
        {
            s.Seek(s.Document.Seconds(i));
            runtime.Seek(s.Time);
            Assert.That(runtime.Frame[s.NodeId].World, Is.EqualTo(s.Player.Frame[s.NodeId].World));
        }
        s.Undo();
        s.Undo();
        s.Undo();
        Assert.That(s.Document.Save(), Is.EqualTo(before));
    }

    [Test]
    public void SingleAxisAndWeightedTangentsRoundTripAcrossPlacements()
    {
        using var s = Arc();
        s.Edit(d =>
        {
            d.Clips[0].Tracks.RemoveAll(t => t.Channel.Property == "position.y");
            var key = d.Track(s.NodeId, "position.x")!.Curve!.Keys[0];
            key.SetHandle(Handle.Out, 32, .16);
        });
        var x = s.Track!.Curve!.Build();
        s.EditPath(Pace.Linear);
        s.CreatePair();
        var runtime = Export(s);
        foreach (var shot in s.Data.Arrangement!.Shots)
        {
            s.Seek(shot.Timing(s.Document).Start + s.Document.Seconds(3.75));
            runtime.Seek(s.Time);
            string id = shot.Target(s.NodeId);
            Assert.That(runtime.Frame.Pose[new(id, "position.x")].Number, Is.EqualTo(x.Evaluate(s.Document.Seconds(3.75))).Within(.0001));
            Assert.That(runtime.Frame[id].World, Is.EqualTo(s.Player.Frame[id].World));
        }
        Assert.Throws<InvalidOperationException>(() => s.EditPath(Pace.Smooth));
    }

    [Test]
    public void PartialPoseUsesIdentityChannelsAndWeightWithOneUndo()
    {
        using var s = Arc();
        var id = s.NodeId;
        var other = s.Document.Nodes[1].Id;
        s.Seek(s.Document.Seconds(8));
        s.Select(other, true);
        s.StorePose("착지", false);
        s.BindRegion(2, "앞");
        s.Select(id);
        s.BindRegion(1, "얼굴");
        s.Seek(s.Document.Seconds(0));
        s.PickRegion(2, false);
        Assert.That(s.SelectedIds, Is.EqualTo(new[] { id, other }));
        s.PickRegion(1, false);
        s.SelectChannel("rotation.z", false);
        var before = s.Document.Save();
        Assert.That(s.ApplyPose("착지", PoseScope.Channels, .5), Is.EqualTo(1));
        Assert.That(s.Number("rotation.z"), Is.EqualTo(22.5));
        Assert.That(s.Number("position.x"), Is.Zero);
        Assert.That(s.Document.Track(other, "rotation.z"), Is.Null);
        s.Undo();
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        s.Locked.Add(other);
        Assert.Throws<InvalidOperationException>(() => s.ApplyPose("착지", PoseScope.EntirePose, 1));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Assert.That(s.CanRedo, Is.True);
        s.ApplyPose("착지", PoseScope.Selection, 1);
        Assert.That(s.Number("position.x"), Is.EqualTo(80));
        Assert.That(s.Document.Track(other, "position.x"), Is.Null);
    }

    [Test]
    public void RegionsAndPosesSurviveReopenPruneOnDeleteAndLeaveExportsAlone()
    {
        using var s = Arc();
        var initial = MotionFile.Export(s.Document, s.Pictures, s.Data);
        var id = s.NodeId;
        s.BindRegion(0, "별");
        s.StorePose("기본", true);
        Assert.Throws<InvalidOperationException>(() => s.StorePose("기본", true));
        Assert.That(MotionFile.Export(s.Document, s.Pictures, s.Data), Is.EqualTo(initial));
        s.EditPath(Pace.Accelerate);
        var bytes = MotionFile.Save(s.Document, s.Pictures, s.Data);
        using var json = JsonDocument.Parse(bytes);
        Assert.That(json.RootElement.GetProperty("format").GetString(), Is.EqualTo("ked-motion-project/8"));
        var (d, bank, data) = MotionFile.Read(bytes);
        using var reopened = new Session(d, bank, data: data);
        Assert.That(reopened.Document.Save(), Is.EqualTo(s.Document.Save()));
        Assert.That(reopened.Data.Save(), Is.EqualTo(s.Data.Save()));
        reopened.Edit(doc => Motion.RemoveNode(doc, id));
        Assert.That(reopened.Document.Rules, Is.Empty);
        Assert.That(reopened.Data.Picker, Is.Empty);
        Assert.That(reopened.Data.Poses, Is.Empty);
        reopened.Undo();
        Assert.That(reopened.Data.Save(), Is.EqualTo(s.Data.Save()));
    }

    [Test]
    public void DelayedStartAndScrubThroughCustomReversalDoNotDrift()
    {
        using var s = Arc();
        s.Edit(d =>
        {
            foreach (var t in d.Clips[0].Tracks.Where(t => MotionPath.IsAxis(t.Channel.Property)))
                t.Curve!.Transform(t.Curve.Keys.Select(k => k.Id), inputOffset: d.Seconds(9));
        });
        s.EditPath(Pace.Linear);
        s.Seek(s.Document.Seconds(13));
        Assert.That(s.Number("position.x"), Is.EqualTo(40).Within(.0001));
        s.Set(MotionPath.Progress, 80);
        s.Seek(s.Document.Seconds(15));
        s.Set(MotionPath.Progress, 20);
        s.EditPath(Pace.Smooth);
        var runtime = Export(s);
        foreach (var f in new[] { 0, 9, 13, 15, 17, 27, 10, 15, 13, 0 })
        {
            s.Seek(s.Document.Seconds(f));
            runtime.Seek(s.Time);
            if (f == 13) Assert.That(s.Number("position.x"), Is.EqualTo(64).Within(.0001));
            if (f == 15) Assert.That(s.Number("position.x"), Is.EqualTo(16).Within(.0001));
            if (f <= 9) Assert.That(s.Number("position.x"), Is.Zero);
            if (f >= 17) Assert.That(s.Number("position.x"), Is.EqualTo(80));
            Assert.That(s.Player.Frame[s.NodeId].World, Is.EqualTo(runtime.Frame[s.NodeId].World));
        }
    }

    [Test]
    public void OlderPoseCannotOverwritePathAndMalformedRegionsFail()
    {
        using var s = Arc();
        s.StorePose("반동", false);
        s.EditPath(Pace.Smooth);
        s.Seek(s.Document.Seconds(3));
        var path = JsonSerializer.Serialize(s.Document.Rules);
        float x = s.Number("position.x");
        Assert.That(s.ApplyPose("반동", PoseScope.Selection, 1), Is.EqualTo(3));
        Assert.That(s.Number("position.x"), Is.EqualTo(x));
        Assert.That(JsonSerializer.Serialize(s.Document.Rules), Is.EqualTo(path));
        Assert.Throws<InvalidDataException>(() => s.BindRegion(36, "오류"));
        Assert.That(s.Data.Picker, Is.Empty);
        s.SelectKeys(s.Keys().Where(k => k.Property == MotionPath.Progress).Select(k => k.Id));
        Assert.Throws<InvalidOperationException>(s.DeleteKeys);
    }
}
