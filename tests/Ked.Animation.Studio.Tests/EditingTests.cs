using NUnit.Framework;
using Ked.Animation.Core;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class EditingTests
{
    [Test]
    public void OneGestureNeverMixesRestAndAnimatedAxes()
    {
        using var s = Demo.Create();
        s.Seek(1);
        s.AutoKey = false;
        Assert.Throws<InvalidOperationException>(() => s.Translate(564, -149));
        Assert.That(s.Dirty || s.CanUndo, Is.False);
        Assert.That(s.Number("position.x"), Is.EqualTo(510));
        s.AutoKey = true;
        s.Translate(564, -149);
        Assert.That(s.Number("position.x"), Is.EqualTo(564));
        s.Seek(.6);
        Assert.That(s.Number("position.y"), Is.EqualTo(-118));
        Assert.That(s.Number("position.x"), Is.EqualTo(510));
        s.Seek(40d / 30);
        Assert.That(s.Number("position.x"), Is.EqualTo(510));
        Assert.That(s.Selected.Rest["position.x"].Number, Is.EqualTo(510));
        s.Undo();
        Assert.That(s.Dirty || s.CanUndo, Is.False);
        Assert.That(s.Time, Is.EqualTo(1));
    }

    [Test]
    public void SeekIsIndependentOfSelectionAndSetKeyNeverDeletes()
    {
        using var s = Demo.Create();
        Assert.That(s.Key, Is.Null);
        Assert.Throws<InvalidOperationException>(() => s.DeleteKeys());
        s.PutKey(s.Property);
        s.PutKey(s.Property);
        Assert.That(s.Dirty, Is.False);
        Assert.That(s.Selection, Has.Count.EqualTo(1));
        s.Seek(1);
        Assert.That(s.Key!.Input, Is.EqualTo(.8));
        s.DeleteKeys();
        Assert.That(s.Track!.Curve!.Keys, Has.Count.EqualTo(6));
        s.Undo();
        Assert.That(s.Key!.Input, Is.EqualTo(.8));
        Assert.That(s.Time, Is.EqualTo(1));
    }

    [Test]
    public void ShiftPosePreservesSpriteAndReversesInOneUndo()
    {
        using var s = Demo.Create();
        s.SelectKeys(s.Keys().Where(k => k.Time == .8).Select(k => k.Id));
        Assert.That(s.Selection, Has.Count.EqualTo(4));
        s.Edit(d => s.Adjust(d, 5d / 30));
        Assert.That(s.Keys().Count(k => Motion.Same(k.Time, 29d / 30)), Is.EqualTo(4));
        Assert.That(s.Keys().Where(k => k.Property == "sprite").Select(k => k.Time),
            Is.EqualTo(new[] { 0d, 22d / 30, 38d / 30 }));
        s.Undo();
        Assert.That(s.Dirty || s.CanUndo, Is.False);
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => s.Adjust(d, -.2)));
        Assert.That(s.CanRedo, Is.True);
        s.Undo(true);
        Assert.That(s.Dirty, Is.True);
    }

    [Test]
    public void ClipboardAllocatesUniqueKeysAndRejectsOverlap()
    {
        using var s = Demo.Create();
        s.SelectKeys(s.Keys().Where(k => k.Property == "sprite" && k.Time > 0).Select(k => k.Id));
        var original = s.Selection.ToArray();
        s.CopyKeys();
        s.Seek(2);
        s.PasteKeys();
        Assert.That(s.Selection.Overlaps(original), Is.False);
        Assert.That(s.Selection, Has.Count.EqualTo(2));
        Assert.Throws<InvalidOperationException>(s.PasteKeys);
        Assert.That(s.Keys().Count(k => k.Property == "sprite"), Is.EqualTo(5));
        s.Edit(d => s.Adjust(d, 0, 1.5));
        Assert.That(s.Keys().Max(k => k.Property == "sprite" ? k.Time : 0), Is.EqualTo(2.8).Within(1e-8));
    }

    [Test]
    public void TangentAndPositionPreviewDoNotMutateHistory()
    {
        using var s = Demo.Create();
        s.PutKey(s.Property);
        var saved = s.Document.Save();
        s.Seek(1);
        float before = s.Number(s.Property);
        s.Preview(d => d.Track(s.NodeId, s.Property)!.Curve!.Keys.Single(k => s.Selection.Contains(k.Id))
            .SetHandle(Authoring.Handle.Out, 300, .5));
        Assert.That(s.Number(s.Property), Is.Not.EqualTo(before));
        s.CancelPreview();
        Assert.That(s.Number(s.Property), Is.EqualTo(before));
        s.Preview(d => s.Transform(d, new Dictionary<string, float> { ["position.x"] = 99 }));
        Assert.That(s.Number("position.x"), Is.EqualTo(99));
        s.CancelPreview();
        Assert.That(s.Document.Save(), Is.EqualTo(saved));
        Assert.That(s.CanUndo, Is.False);
        s.Locked.Add(s.NodeId);
        Assert.Throws<InvalidOperationException>(() => s.PutKey(s.Property));
        Assert.Throws<InvalidOperationException>(() => s.Translate(20, 60));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void WipeAtCoveredIsCheckedAndCanBeLinked(bool link)
    {
        using var s = Demo.Create();
        s.Select(s.Document.Nodes.Single(n => n.Rest.ContainsKey("shader.wipe")).Id);
        s.LinkMarkers = link;
        s.SelectKeys(s.Keys().Where(k => k.Time == 103d / 30).Select(k => k.Id));
        s.Edit(d => s.Adjust(d, 5d / 30));
        Assert.That(s.Warning == null, Is.EqualTo(link));
        var start = s.Document.Clips[0].Markers.Single(m => m.Name == "covered").Time;
        Assert.That(start * 30, Is.EqualTo(link ? 108 : 103).Within(1e-7));
        s.Seek(start);
        Assert.That(s.Number("shader.wipe"), Is.EqualTo(link ? 1 : .84375).Within(1e-6));
        s.Undo();
        Assert.That(s.Warning, Is.Null);
    }
}
