using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

internal sealed class RigLayerTests
{
    private const string R = "rotation.z", X = "position.x", Level = "user.강조";
    private static Session Scene()
    {
        var d = Motion.New();
        d.Nodes.Add(Motion.Node("별", Motion.Solid));
        Motion.Set(d, d.Nodes[0].Id, R, 1, 10, true);
        Motion.Set(d, d.Nodes[0].Id, R, 2, 30, true);
        var s = new Session(d, new()) { Property = R };
        s.Seek(1);
        return s;
    }

    private static TimelinePlayer Runtime(Session s)
    {
        using var json = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        return new(AnimationJson.Deserialize(json.RootElement.GetProperty("animation").GetString()!));
    }

    [Test]
    public void WeightedStackIsReversibleAndNeverTouchesBase()
    {
        using var s = Scene();
        var original = s.Document.Save();
        var baseline = Runtime(s);
        s.AddCorrection("가산", MixMode.Add);
        var add = s.AdjustmentId!;
        s.ConfigureCorrection(add, .5);
        s.Set(R, 20);
        Assert.That(s.Track!.Curve!.Build().Evaluate(s.Time), Is.EqualTo(20));
        Assert.That(s.Number(R), Is.EqualTo(20));
        s.AddCorrection("절대", MixMode.Override);
        var over = s.AdjustmentId!;
        s.ConfigureCorrection(over, .25);
        s.SetRaw(60);
        Assert.That(s.Number(R), Is.EqualTo(30));
        s.PickCorrection(add);
        s.Set(R, 36);
        Assert.That(s.Number(R), Is.EqualTo(36));
        Assert.That(s.Track!.Curve!.Build().Evaluate(1), Is.EqualTo(36));
        s.MoveCorrection(1);
        Assert.That(s.Number(R), Is.EqualTo(40.5));
        s.Undo();
        Assert.That(s.Number(R), Is.EqualTo(36));
        s.ConfigureCorrection(over, mute: true);
        s.ConfigureCorrection(add, mute: true);
        Assert.That(s.Document.Save(), Is.EqualTo(original));
        var exported = Runtime(s);
        Assert.That(exported.Asset.Clips.Count(), Is.EqualTo(1));
        foreach (double t in new[] { 1.5, 0, 3, 2, 1, .13, 1.875, 1 })
        {
            baseline.Seek(t);
            exported.Seek(t);
            s.Seek(t);
            var expected = baseline.Frame.Pose[new(s.NodeId, R)].Number;
            Assert.That(s.Number(R), Is.EqualTo(expected));
            Assert.That(exported.Frame.Pose[new(s.NodeId, R)].Number, Is.EqualTo(expected));
        }
        s.Undo();
        Assert.That(s.Number(R), Is.EqualTo(28));
        s.Undo(redo: true);
        Assert.That(s.Number(R), Is.EqualTo(10));
    }

    [Test]
    public void GestureTweenKeyDragPasteAndCancelStayOnActiveLayer()
    {
        using var s = Scene();
        string original = s.Document.Save();
        s.AddCorrection("회전", MixMode.Add);
        void Turn(AnimationDocument d) => s.Transform(d, new Dictionary<string, float> { [R] = 35 });
        s.PreviewPose(Turn);
        Assert.That(s.Number(R), Is.EqualTo(35));
        Assert.That(s.Track, Is.Null);
        s.CancelPreview();
        Assert.That(s.Number(R), Is.EqualTo(10));
        s.EditMotion(Turn);
        s.PutSelection();
        Assert.That(s.Key!.Value, Is.EqualTo(25));
        s.CopyKeys();
        s.Preview(d => s.Adjust(d, .5));
        Assert.That(s.VisibleKeys.Track(s.NodeId, R)!.Curve!.Keys[1].Input, Is.EqualTo(1.5));
        s.CancelPreview();
        s.Seek(2);
        s.PasteKeys();
        Assert.That(s.Number(R), Is.EqualTo(55));
        s.DeleteKeys();
        s.EditMotion(s.Tween(TweenMode.Between, .5, false));
        Assert.That(s.Number(R), Is.EqualTo(42.5));
        s.ScaleDuration(180);
        Assert.That(s.Track!.Curve!.Keys.Select(k => k.Input), Is.EqualTo(new[] { 0d, 2, 4, 6 }));
        s.Undo();
        s.RemoveCorrection();
        Assert.That(s.Document.Save(), Is.EqualTo(original));
        s.Undo();
        Assert.That(s.ActiveCorrection!.Name, Is.EqualTo("회전"));
    }

    [Test]
    public void LockedMutedZeroWeightAndOccludedEditsFailAtomically()
    {
        using var s = Scene();
        s.AddCorrection("잠금", MixMode.Override);
        var id = s.AdjustmentId!;
        s.SetRaw(80);
        s.ConfigureCorrection(id, locked: true);
        Assert.Throws<InvalidOperationException>(() => s.Set(R, 6));
        Assert.Throws<InvalidOperationException>(() => s.ScaleDuration(200));
        s.ConfigureCorrection(id, locked: false, mute: true);
        Assert.Throws<InvalidOperationException>(s.PutSelection);
        s.ConfigureCorrection(id, mute: false, weight: 0);
        Assert.That(s.Number(R), Is.EqualTo(10));
        Assert.Throws<InvalidOperationException>(() => s.SetRaw(20));
        s.ConfigureCorrection(id, weight: 1);
        s.PickCorrection(null);
        var original = s.Document.Save();
        Assert.Throws<InvalidOperationException>(() => s.Set(R, 12));
        Assert.Throws<InvalidDataException>(() => s.AddCorrection("잠금", MixMode.Add));
        Assert.Throws<InvalidDataException>(() => s.ConfigureCorrection(id, weight: 1.1));
        Assert.That(s.Document.Save(), Is.EqualTo(original));
        Assert.That(s.Number(R), Is.EqualTo(80));
    }

    private static void Connect(Session s)
    {
        s.AddAttribute("강조", 0);
        var input = s.Channel;
        s.Set(Level, 1);
        s.Select(s.Document.Nodes[1].Id);
        s.SelectChannel(X, false);
        s.SetRule(new() { Kind = RuleKind.DrivenKey, Source = input, Target = s.Channel,
            Mapping = new() { Keys = [new() { Input = 0, Value = 0 }, new() { Input = 1, Value = 100 }] } });
        s.SetRule(new() { Kind = RuleKind.Limit, Target = s.Channel, Minimum = 0, Maximum = 80 });
        s.SelectChannel(R, false);
        s.SetRule(new() { Kind = RuleKind.Follow, Source = new(s.NodeId, X), Target = s.Channel, Factor = -.5, Offset = 5 });
    }

    [Test]
    public void DriverChainSurvivesRoundTripAndCorrectionOfInput()
    {
        using var s = Scene();
        Connect(s);
        string star = s.NodeId;
        Assert.That(s.Number(R), Is.EqualTo(-35));
        s.SelectChannel(X, false);
        s.EditMapping(keys => keys.Add(new() { Input = .5, Value = 30 }));
        Assert.Throws<InvalidDataException>(() => s.EditMapping(keys => keys.Add(new() { Input = .5, Value = 60 })));
        s.Select(s.Document.Nodes[0].Id);
        s.SelectChannel(Level, false);
        s.AddCorrection("강조", MixMode.Add);
        s.Set(Level, .5f);
        Assert.That(s.Original(star, R), Is.EqualTo(-10));
        var saved = MotionFile.Save(s.Document, s.Pictures, s.Data);
        using var json = JsonDocument.Parse(saved);
        Assert.That(json.RootElement.GetProperty("format").GetString(), Is.EqualTo("ked-motion-project/9"));
        var read = MotionFile.Read(saved);
        using var reopen = new Session(read.Document, read.Pictures, data: read.Data);
        var runtime = Runtime(reopen);
        foreach (double time in new[] { 1d, 0, 2.3, .2, 1.003, 1 })
        {
            s.Seek(time);
            reopen.Seek(time);
            runtime.Seek(time);
            Assert.That(reopen.Original(star, R), Is.EqualTo(s.Original(star, R)));
            Assert.That(runtime.Frame.Pose[new(star, R)].Number, Is.EqualTo(s.Original(star, R)));
        }
    }

    [Test]
    public void InvalidDriversAndDanglingReferencesCannotDestroyKeys()
    {
        using var s = Scene();
        Connect(s);
        var state = s.Document.Save();
        Assert.Throws<InvalidOperationException>(() => s.Set(R, 90));
        Assert.Throws<InvalidOperationException>(s.PutSelection);
        s.SelectChannel(X, false);
        Assert.Throws<InvalidOperationException>(() => s.SetRule(new() { Kind = RuleKind.Follow, Source = new(s.NodeId, R), Target = s.Channel }));
        s.Select(s.Document.Nodes[0].Id);
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.RemoveNode(d, s.NodeId)));
        s.SelectChannel(Level, false);
        Assert.Throws<InvalidOperationException>(s.RemoveAttribute);
        s.SelectChannel(R, false);
        Assert.Throws<InvalidOperationException>(() => s.SetRule(new() { Kind = RuleKind.Follow, Source = new(s.NodeId, X), Target = s.Channel }));
        Assert.That(s.Document.Save(), Is.EqualTo(state));
    }

    [Test]
    public void FirstKeyInAnEmptyMiddleLayerReusesUnmodifiedClipsAndMatchesCommit()
    {
        using var s = Demo.Accent();
        var below = s.ActiveCorrection!.Id;
        s.AddCorrection("빈 레이어", MixMode.Add);
        s.AddCorrection("중간", MixMode.Add);
        s.MoveCorrection(-1);
        s.MoveCorrection(-1);
        var asset = s.Player.Asset;
        var original = s.Document.Save();
        void Drag(AnimationDocument d) => s.RotateSelection(d, 7);
        s.PreviewPose(Drag);
        Assert.That(s.Player.Asset.Rig, Is.SameAs(asset.Rig));
        Assert.That(s.Player.Asset[below], Is.SameAs(asset[below]));
        Assert.That(s.Player.Asset[s.Document.Clips[0].Id], Is.SameAs(asset[s.Document.Clips[0].Id]));
        Assert.That(s.Number(R), Is.EqualTo(17));
        Assert.That(s.ActiveCorrection!.Tracks, Is.Empty);
        var draft = s.Player.Asset;
        s.CancelPreview();
        Assert.That(s.Number(R), Is.EqualTo(10));
        s.EditMotion(Drag);
        Assert.That(s.Document.Save(), Is.EqualTo(original));
        var cursor = new TimelinePlayer(draft);
        for (int i = 0; i <= 72; i++)
        {
            s.Seek(s.Document.Seconds(i * .5));
            cursor.Seek(s.Time);
            foreach (var pair in s.Player.Frame.Pose)
                Assert.That(cursor.Frame.Pose[pair.Key], Is.EqualTo(pair.Value));
        }
    }

    [Test]
    public void CorrectedDriverPreviewAndCancelReevaluateDownstreamConstraints()
    {
        using var s = Demo.Accent();
        s.AddCorrection("강조", MixMode.Override);
        var layer = s.AdjustmentId!;
        s.ConfigureCorrection(layer, .5);
        var second = s.Document.Nodes[1].Id;
        s.SelectChannel(Level, false);
        void Reduce(AnimationDocument d) => s.Transform(d, new Dictionary<string, float> { [Level] = .5f });
        s.PreviewPose(Reduce);
        Assert.That(s.Number("fx.flash"), Is.Zero);
        Assert.That(s.Number(Level), Is.EqualTo(.5f));
        Assert.That(s.Number(R), Is.EqualTo(10));
        Assert.That(s.Player.Frame.Pose[new(second, "scale.y")].Number, Is.EqualTo(.95f));
        s.CancelPreview();
        Assert.That(s.Number("fx.flash"), Is.EqualTo(.35f));
        s.EditMotion(Reduce);
        Assert.That(s.Original(second, "scale.y"), Is.EqualTo(.95f));
        Assert.That(s.Number("fx.flash"), Is.Zero);
    }

    [Test]
    public void BadMutedDataAndHiddenKeyConflictsAreRejected()
    {
        using var s = Scene();
        s.AddCorrection("회전", MixMode.Add);
        s.SetRaw(24);
        var id = s.AdjustmentId!;
        s.ConfigureCorrection(id, mute: true);
        s.PickCorrection(null);
        s.SelectChannel(X, false);
        var original = s.Data.Save();
        Assert.Throws<InvalidDataException>(() => s.EditScene((_, m) => m.Adjustments[0].Tracks[0].Channel = new(s.NodeId, "mask")));
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.SetLength(d, 2.5)));
        Assert.That(s.Data.Save(), Is.EqualTo(original));
        s.ConfigureCorrection(id, locked: true);
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.RemoveNode(d, s.NodeId)));
    }

    [TestCase(14)]
    [TestCase(47)]
    [TestCase(126)]
    public void EachShotGetsOwnDriversAndOnlyOneContributionAtInclusiveSeams(int length)
    {
        using var s = Scene();
        Connect(s);
        string star = s.NodeId;
        s.Select(s.Document.Nodes[0].Id);
        s.SelectChannel(Level, false);
        s.AddCorrection("상시", MixMode.Add);
        foreach (var t in new[] { 0, s.Duration }) { s.Seek(t); s.SetRaw(-.25f); }
        var first = Shot.Create("앞", length);
        var second = Shot.Create("뒤", length, 2);
        var pair = new Arrangement(s.Document.Clips[0].Id, s.NodeId, [first, second]);
        s.EditScene((_, data) => data.Arrangement = pair);
        var runtime = Runtime(s);
        foreach (var shot in pair.Shots)
        {
            var timing = shot.Timing(s.Document);
            foreach (double t in new[] { timing.Start, timing.Hold, timing.Leave, timing.End, timing.Start + .1 })
            {
                runtime.Seek(t);
                double local = t >= timing.Leave ? s.Duration - (timing.End - t) : t - timing.Start;
                s.Seek(local);
                foreach (var c in new[] { new ChannelId(s.NodeId, Level), new ChannelId(star, R) })
                    Assert.That(runtime.Frame.Pose[new(shot.Target(c.Node), c.Property)].Number,
                        Is.EqualTo(s.Original(c.Node, c.Property)).Within(.0001), $"{shot.Name} at {t} / {c}");
            }
        }
    }
}
