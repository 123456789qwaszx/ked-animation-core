using System.Numerics;
using System.Text.Json;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class RigEditingTests
{
    private static void Close(Vector2 a, Vector2 b) => Assert.That(Vector2.Distance(a, b), Is.LessThan(.002f));

    [Test]
    public void IndependentGroupAndClipKeepTransformAndSerializeOutsideCore()
    {
        using var s = Demo.Create();
        var fox = s.NodeId;
        var parent = s.Selected.ParentId;
        var mask = s.Document.Nodes.Single(n => n.Name == "컷인 창").Id;
        var matrix = s.Player.Frame[fox].World;
        s.SetLinks("", mask);
        s.ToEdge(true);
        var layers = s.Layout.Evaluate(s.Player.Frame);
        Assert.That(layers[^1].Id, Is.EqualTo(fox));
        Assert.That(layers[^1].Clip.HasValue, Is.True);
        Assert.That(s.Selected.ParentId, Is.EqualTo(parent));
        Assert.That(s.Player.Frame[fox].World, Is.EqualTo(matrix));
        using var exported = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        Assert.That(exported.RootElement.GetProperty("format").GetString(), Is.EqualTo("ked-motion/2"));
        var asset = AnimationJson.Deserialize(exported.RootElement.GetProperty("animation").GetString()!);
        var links = JsonSerializer.Deserialize<VisualLink[]>(exported.RootElement.GetProperty("layout"), new JsonSerializerOptions { IncludeFields = true })!;
        var layout = new SceneLayout(asset.Rig.Nodes, links);
        var frame = asset.Rig.CreateFrame();
        foreach (double t in new[] { 3.8, .8, 1.25, 0, .8 })
        {
            asset.Evaluate(t, frame);
            s.Seek(t);
            var actual = layout.Evaluate(frame);
            var expected = s.Layout.Evaluate(s.Player.Frame);
            Assert.That(actual.Select(l => (l.Id, l.Alpha, l.Clip)), Is.EqualTo(expected.Select(l => (l.Id, l.Alpha, l.Clip))));
            Assert.That(frame[fox].World, Is.EqualTo(s.Player.Frame[fox].World));
        }
        var (d, bank, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var restored = new Session(d, bank, data: data);
        Assert.That(restored.Data.Links[fox], Is.EqualTo(new Links("", mask)));
        s.Undo(); s.Undo();
        Assert.That(s.CanUndo || s.Dirty, Is.False);
    }

    [Test]
    public void RejectsCyclesWithoutLosingRedo()
    {
        using var s = Demo.Create();
        var card = s.Selected.ParentId!;
        var fox = s.NodeId;
        s.SetLinks("", "");
        s.Undo();
        s.Select(card);
        Assert.Throws<ArgumentException>(() => s.SetLinks(fox, ""));
        Assert.Throws<ArgumentException>(() => s.SetLinks("", fox));
        Assert.Throws<ArgumentException>(() => s.Reparent(fox, false));
        Assert.That(s.CanRedo, Is.True);
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void MoveIsWorldRelativeAndDoesNotMoveNestedSelectionTwice()
    {
        using var s = Demo.Create();
        string fox = s.NodeId;
        string card = s.Selected.ParentId!;
        string sky = s.Document.Nodes[0].Id;
        s.Select(card, true);
        s.Select(sky, true);
        var before = s.SelectedIds.ToDictionary(id => id, s.Pivot);
        Vector2 delta = new(72, -30);
        s.Preview(d => s.MoveSelection(d, delta, false));
        Assert.That(s.Previewing, Is.True);
        Assert.That(s.Dirty, Is.False);
        s.CancelPreview();
        s.Edit(d => s.MoveSelection(d, delta, false));
        foreach (var id in s.SelectedIds) Close(s.Pivot(id), before[id] + delta);
        Assert.That(s.Document.Track(fox, "position.x"), Is.Null);
        s.Undo();
        Assert.That(s.SelectedIds, Has.Count.EqualTo(3));
        s.Locked.Add(fox);
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => s.MoveSelection(d, delta, false)));
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void GuideSnappingAndPivotMatchingDoNotChangeImageOrControllerSize()
    {
        using var s = Demo.Create();
        var fox = s.NodeId;
        var start = s.Player.Frame[fox].World;
        s.AddControl(Symbol.Cross);
        var locator = s.NodeId;
        s.ChangeGuide(new(Symbol.Arrow, 48, "#B194FF"));
        s.Translate(s.Original("position.x") + 8, s.Original("position.y") + 18);
        Assert.That(s.Number("scale.x"), Is.EqualTo(1));
        s.Select(fox);
        s.Edit(d => s.MoveSelection(d, new(4, 10), true));
        Close(s.Pivot(fox), s.Pivot(locator));
        s.Undo();
        s.Select(locator, true);
        s.Align(AlignmentOp.MatchPivot);
        Close(s.Pivot(fox), s.Pivot(locator));
        Assert.That(s.Player.Frame[fox].World.M41, Is.EqualTo(start.M41).Within(.001));
        Assert.That(s.Player.Frame[fox].World.M42, Is.EqualTo(start.M42).Within(.001));
        var json = System.Text.Encoding.UTF8.GetString(MotionFile.Export(s.Document, s.Pictures, s.Data));
        Assert.That(json, Does.Not.Contain("B194FF"));
        Assert.That(json, Does.Contain("ked-motion/1"));
    }

    [Test]
    public void ReparentKeepsCurrentWorldAndRejectsShear()
    {
        using var s = Demo.Create();
        string fox = s.NodeId;
        var links = s.Data.Links[fox];
        var m = s.Player.Frame[fox].World;
        s.Reparent(null, true);
        var n = s.Player.Frame[fox].World;
        Assert.That(n.M11, Is.EqualTo(m.M11).Within(.0001));
        Assert.That(n.M41, Is.EqualTo(m.M41).Within(.0001));
        Assert.That(n.M42, Is.EqualTo(m.M42).Within(.0001));
        Assert.That(s.Data.Links[fox], Is.EqualTo(links));
        s.Undo();
        Assert.That(s.Dirty, Is.False);
        s.Select(s.Selected.ParentId!);
        s.Set("scale.x", 2);
        s.Select(fox);
        var before = s.Document.Save();
        Assert.Throws<InvalidOperationException>(() => s.Reparent(null, true));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
    }

    [Test]
    public void MultiChannelKeysSetsAndNodeDeletionRoundTrip()
    {
        using var s = Demo.Create();
        string fox = s.NodeId;
        s.AddControl(Symbol.Circle);
        string ctrl = s.NodeId;
        s.Select(fox, true);
        s.SelectChannel("position.x", false);
        s.SelectChannel("position.y", true);
        s.SaveSet("두 대상");
        s.Seek(1);
        s.PutSelection();
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        s.Edit(d => s.Adjust(d, 1d / 30));
        Assert.That(s.Keys().Count(k => Motion.Same(k.Time, 31d / 30)), Is.EqualTo(4));
        s.Undo();
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        s.CopyKeys();
        s.Seek(1.1);
        s.PasteKeys();
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        s.DeleteKeys();
        Assert.That(s.Keys().Any(k => Motion.Same(k.Time, 1.1)), Is.False);
        s.Edit(d => Motion.RemoveNode(d, ctrl));
        Assert.That(s.Data.Sets.Single().Nodes, Is.EqualTo(new[] { fox }));
        s.Undo();
        var (d, bank, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var other = new Session(d, bank, data: data);
        other.Recall(other.Data.Sets.Single());
        Assert.That(other.SelectedIds, Is.EqualTo(new[] { ctrl, fox }));
        Assert.That(other.Channels, Is.EquivalentTo(new[] { "position.x", "position.y" }));
        Assert.That(other.Data.Guides[ctrl].Shape, Is.EqualTo(Symbol.Circle));
    }

    [TestCase(.25, -188.25)]
    [TestCase(.5, -171.5)]
    [TestCase(1.25, -121.25)]
    public void TweenPreviewsFromInitialValuesAndSkipsDiscreteKeys(double amount, double expected)
    {
        using var s = Demo.Create();
        s.Seek(1);
        var sprite = s.Sprite;
        s.Channels.UnionWith(["position.y", "sprite"]);
        s.Preview(s.Tween(TweenMode.Between, .1, false));
        s.Preview(s.Tween(TweenMode.Between, amount, false));
        Assert.That(s.Number("position.y"), Is.EqualTo(expected).Within(.0001));
        Assert.That(s.Dirty, Is.False);
        s.Edit(s.Tween(TweenMode.Between, amount, false));
        Assert.That(s.Sprite, Is.EqualTo(sprite));
        Assert.That(s.Keys().Count(k => k.Property == "sprite"), Is.EqualTo(3));
        Assert.That(s.Number("position.y"), Is.EqualTo(expected).Within(.0001));
        s.Undo();
        Assert.That(s.CanUndo || s.Dirty, Is.False);
    }

    [Test]
    public void CommonTimesAndChannelTimesDifferAndRelaxUsesLinearBreakdown()
    {
        using var s = Demo.Create();
        s.Seek(1);
        s.Channels.UnionWith(["position.y", "rotation.z"]);
        s.Preview(s.Tween(TweenMode.Between, .5, false));
        float rotation = s.Number("rotation.z");
        s.Preview(s.Tween(TweenMode.Between, .5, true));
        Assert.That(s.Number("rotation.z"), Is.Not.EqualTo(rotation));
        s.CancelPreview();
        float current = s.Number("position.y");
        s.Preview(s.Tween(TweenMode.Relax, 1, false));
        float line = s.Number("position.y");
        Assert.That(line, Is.EqualTo(-205 + 67 * 6d / 16).Within(.001));
        s.Preview(s.Tween(TweenMode.Push, 1, false));
        Assert.That(s.Number("position.y"), Is.EqualTo(2 * current - line).Within(.001));
        s.Preview(s.Tween(TweenMode.Neighbor, -1, false));
        Assert.That(s.Number("position.y"), Is.EqualTo(-205));
        s.Preview(s.Tween(TweenMode.Default, 1, false));
        Assert.That(s.Number("position.y"), Is.EqualTo(0));
    }

    [Test]
    public void AlignmentAndDistributionUseWorldSpaceAcrossDifferentParents()
    {
        using var s = Demo.Create(true);
        var fox = s.NodeId;
        var point = s.Data.Guides.Single(p => p.Value.Shape == Symbol.Cross).Key;
        var sky = s.Document.Nodes[0].Id;
        var before = s.Pivot(fox);
        s.Select(sky, true);
        s.Select(point, true);
        s.Align(AlignmentOp.SpreadX);
        Assert.That(s.Pivot(point).X, Is.EqualTo(before.X / 2).Within(.001));
        Close(s.Pivot(fox), before);
        s.Undo();
        s.Select(sky, true);
        s.Align(AlignmentOp.MatchAll);
        var matched = s.Player.Frame[fox].World;
        Assert.That(matched.M11, Is.EqualTo(1).Within(.001));
        Assert.That(matched.M21, Is.EqualTo(0).Within(.001));
        Close(s.Pivot(fox), s.Pivot(point));
        s.Undo();
        s.Align(AlignmentOp.Left);
        Assert.That(ClipBounds.From(s.Player.Frame[fox].World, 290, 290).Left, Is.EqualTo(s.Pivot(point).X).Within(.002));
        s.Undo();
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void IndependentLinksSeparateInheritedOpacityFromParentAndIntersectMasks()
    {
        using var s = Demo.Create();
        string fox = s.NodeId, card = s.Selected.ParentId!;
        var mask = s.Document.Nodes.Single(n => n.Name == "컷인 창").Id;
        s.Select(card);
        s.Set("opacity", .2f);
        s.Set("mask", 1);
        s.Set("size.y", 100);
        s.Select(fox);
        s.SetLinks("", mask);
        var layer = s.Layout.Evaluate(s.Player.Frame).Single(l => l.Id == fox);
        Assert.That(layer.Alpha, Is.EqualTo(1));
        Assert.That(s.Player.Frame[fox].WorldOpacity, Is.EqualTo(.2f).Within(.001));
        var expected = ClipBounds.From(s.Player.Frame[mask].World, 1128, 494)
            .Intersect(ClipBounds.From(s.Player.Frame[card].World, 1176, 100));
        Assert.That(layer.Clip, Is.EqualTo(expected));
        s.SetLinks(card, "");
        layer = s.Layout.Evaluate(s.Player.Frame).Single(l => l.Id == fox);
        Assert.That(layer.Alpha, Is.EqualTo(.2f).Within(.001));
        Assert.That(layer.Clip, Is.Null);
    }

    [Test]
    public void ControllerHitsPermitSelectingTheArtInsideTheRing()
    {
        var ring = new Stage.ControlHit("control", new(40, 50), 40, Symbol.Circle, 0);
        Assert.That(ring.Contains(new(40, 50)), Is.True);
        Assert.That(ring.Contains(new(40, 70)), Is.False);
        Assert.That(ring.Contains(new(40, 90)), Is.True);
        var box = ring with { Shape = Symbol.Box, Angle = MathF.PI / 4 };
        Assert.That(box.Contains(new(40, 106)), Is.True);
        Assert.That(box.Contains(new(40, 90)), Is.False);
    }
}
