using System.Numerics;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class ProductionTests
{
    [Test]
    public void DirectPosePreviewMatchesFullCompilationAcrossCommitUndoAndCancel()
    {
        using var s = Demo.Create(true);
        var doc = Snapshot(s);
        s.Seek(1);
        s.Select(s.Selected.ParentId!, true);
        void Compare(Action<Ked.Animation.Authoring.AnimationDocument> edit)
        {
            s.PreviewPose(edit);
            var rebuilt = new TimelinePlayer(s.Display.Compile(preview: true));
            rebuilt.Seek(s.Time);
            foreach (var value in rebuilt.Frame.Pose) Assert.That(s.Player.Frame.Pose[value.Key], Is.EqualTo(value.Value));
            foreach (var n in s.Document.Nodes) Assert.That(s.Player.Frame[n.Id].World, Is.EqualTo(rebuilt.Frame[n.Id].World));
        }
        Compare(d => s.MoveSelection(d, new(24, 17), false));
        s.CancelPreview();
        Assert.That(Snapshot(s), Is.EqualTo(doc));
        s.Edit(d => s.MoveSelection(d, new(13, 7), false));
        s.Recall(s.Data.Sets[0]);
        Compare(s.Tween(TweenMode.Push, .5, false));
        Compare(s.Tween(TweenMode.Between, .25, false));
        s.Undo();
        Compare(d => s.MovePivot(d, s.NodeId, new Vector2(9, -7)));
        s.CancelPreview();
        Assert.That(s.CanRedo && !s.Dirty, Is.True);
    }

    [Test]
    public void DamagePreservesHudAndRestoresEveryOriginalPixel()
    {
        using var s = Demo.Examples[4].Create();
        var canvas = new CompositeCanvas(s.Layout, id => Stage.Pixels(s.Bitmap(id)));
        int[] At(int f)
        {
            s.Seek(s.Document.Seconds(f));
            canvas.Render(s.Player.Frame);
            return canvas.Output.Pixels;
        }
        var before = At(0).ToArray();
        foreach (int f in new[] { 2, 4, 7, 10 })
        {
            var now = At(f);
            Assert.That(now[450 * 1600 + 800], Is.Not.EqualTo(before[450 * 1600 + 800]));
            for (int y = 54; y < 126; ++y)
            {
                int from = y * 1600 + 59;
                for (int i = from; i < from + 466; ++i)
                    if ((uint)before[i] == 0xffd4f18f && now[i] != before[i]) Assert.Fail("UI affected");
            }
            Assert.That((uint)now[90 * 1600 + 99], Is.EqualTo(0xffd4f18f));
        }
        Assert.That(At(24).AsSpan().SequenceEqual(before), Is.True);
        Assert.That(At(0).AsSpan().SequenceEqual(before), Is.True);
    }

    [Test]
    public void RetimeScalesWeightedTangentAndSpritesAndRefusesLockedTracks()
    {
        using var s = Demo.Create();
        s.Seek(.8);
        s.Edit(d => d.Track(s.NodeId, "position.y")!.Curve!.Keys.Single(k => k.Input == .8)
            .SetHandle(Ked.Animation.Authoring.Handle.Out, 94, .41));
        var old = new TimelinePlayer(s.Player.Asset);
        s.Locked.Add(s.NodeId);
        Assert.Throws<InvalidOperationException>(() => s.ScaleDuration(60));
        s.Locked.Clear();
        s.ScaleDuration(60);
        Assert.That(s.Time, Is.EqualTo(.4));
        Assert.That(s.Document.Clips[0].Markers.Single(m => m.Name == "covered").Time * 30, Is.EqualTo(51.5).Within(.0001));
        for (int i = 0; i <= 120; i++)
        {
            old.Seek(i / 30d);
            s.Seek(i / 60d);
            foreach (var value in old.Frame.Pose)
                Assert.That(s.Player.Frame.Pose[value.Key], Is.EqualTo(value.Value));
        }
        s.Undo();
        Assert.That(s.Duration, Is.EqualTo(4));
    }

    [Test]
    public void SourceControllerAndInstanceEditsStayIndependent()
    {
        using var s = Demo.Examples[2].Create();
        var layers = s.Data.Arrangement!.Shots;
        var actor = s.Document.Nodes.Single(n => n.Name == "얼굴 컨트롤");
        var rim = s.Document.Nodes.Single(n => n.Name == "금빛 테두리");
        var asset = new TimelinePlayer(s.Player.Asset);
        s.ShowSource();
        s.Select(actor.Id);
        s.Seek(.2);
        s.Set("position.y", 36);
        s.ShowArrangement();
        foreach (var shot in layers)
        {
            s.Seek(s.Document.Seconds(shot.Start + 6));
            asset.Seek(s.Time);
            Assert.That(s.Player.Frame[shot.Target(rim.Id)].World, Is.EqualTo(asset.Frame[shot.Target(rim.Id)].World));
            Assert.That(s.Player.Frame[shot.Target(actor.Id)].World.M42 - asset.Frame[shot.Target(actor.Id)].World.M42,
                Is.EqualTo(.77 * 27).Within(.001));
        }
    }
}
