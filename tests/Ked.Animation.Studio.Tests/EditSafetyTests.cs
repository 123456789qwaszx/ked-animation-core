using System.Numerics;
using System.Text;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class EditSafetyTests
{
    [TestCase(23.9f, true)]
    [TestCase(24f, true)]
    [TestCase(24.1f, false)]
    public void SnapIgnoresHiddenAndMovingGuidesAtTheThreshold(float distance, bool useGuide)
    {
        var doc = Motion.New();
        var node = doc.Nodes[0];
        var group = Motion.Node("숨김");
        var hidden = Motion.Node("숨긴 목표");
        hidden.ParentId = group.Id;
        var child = Motion.Node("같이 움직이는 목표");
        child.ParentId = node.Id;
        var target = Motion.Node("고정 목표");
        foreach (var guide in new[] { child, hidden, target })
            guide.Rest["position.x"] = 13;
        target.Rest["position.y"] = distance;
        doc.Nodes.AddRange([group, hidden, child, target]);
        var meta = StudioData.Import(doc);
        foreach (var guide in new[] { node, child, hidden, target })
            meta.Guides.Add(guide.Id, new(Symbol.Cross, 16, "#66E2C6"));
        using var s = new Session(doc, new PictureBank(), data: meta);
        s.Hidden.Add(group.Id);
        s.Edit(d => s.MoveSelection(d, new Vector2(13, 0), true));
        Assert.That(s.Pivot(node.Id), Is.EqualTo(useGuide ? new Vector2(13, distance) : new Vector2(10, 0)));
    }

    [Test]
    public void LegacySetUsesFileOrderAndInvalidActiveChannelCannotReplaceIt()
    {
        using var s = Demo.Create(true);
        var old = s.Data.Sets[0];
        Assert.That(old.ActiveChannel, Is.Null);
        s.Recall(old);
        Assert.That(s.Property, Is.EqualTo(old.Channels[^1]));
        s.ActivateProperty("position.y");
        s.SaveSet("새 세트");
        var saved = s.Data.Save();
        var export = Encoding.UTF8.GetString(MotionFile.Export(s.Document, s.Pictures, s.Data));
        Assert.That(export, Does.Not.Contain("ActiveChannel"));
        s.Undo();
        Assert.That(s.Dirty, Is.False);
        Assert.Throws<InvalidDataException>(() => s.EditScene((_, data) =>
            data.Sets[0] = old with { ActiveChannel = "opacity" }));
        Assert.That(s.CanRedo, Is.True);
        s.Undo(redo: true);
        Assert.That(s.Data.Save(), Is.EqualTo(saved));
        Assert.That(s.Property, Is.EqualTo("position.y"));
    }

    [Test]
    public void SetSelectionFollowsIdsAfterRenameAndReparentWithoutChangingTimeOrHistory()
    {
        using var s = Demo.Create();
        string fox = s.NodeId;
        s.SaveSet("초상화");
        s.Reparent(null, false);
        s.ToEdge(true);
        var other = s.Document.Nodes.First(n => n.Id != fox);
        s.Edit(d => d.Nodes.Single(n => n.Id == fox).Name = other.Name);
        s.Select(other.Id);
        s.Seek(1.5);
        var before = s.Document.Save();
        s.Recall(s.Data.Sets.Single());
        Assert.That(s.NodeId, Is.EqualTo(fox));
        Assert.That(s.Time, Is.EqualTo(1.5));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        s.Undo();
        Assert.That(s.Document.Nodes.Single(n => n.Id == fox).Name, Is.Not.EqualTo(other.Name));
    }

    [Test]
    public void LastMemberRemovalAndInvalidSetNamesPreserveUndo()
    {
        using var s = Demo.Create();
        string id = s.NodeId;
        s.SaveSet("눈");
        Assert.Throws<InvalidOperationException>(() => s.SaveSet("  "));
        Assert.Throws<InvalidDataException>(() => s.SaveSet(" 눈 "));
        s.Edit(d => Motion.RemoveNode(d, id));
        Assert.That(s.Data.Sets, Is.Empty);
        s.Undo();
        Assert.That(s.Data.Sets.Single().Nodes, Is.EqualTo(new[] { id }));
        s.Undo(redo: true);
        Assert.That(s.Data.Sets, Is.Empty);
        s.Undo();
        s.EditScene((_, meta) => meta.Sets.Clear());
        Assert.That(s.Document.Nodes.Any(n => n.Id == id), Is.True);
        s.Undo();
        Assert.That(s.Data.Sets.Single().Name, Is.EqualTo("눈"));
        s.Undo(redo: true);
        Assert.That(s.Data.Sets, Is.Empty);
    }

    [Test]
    public void TwentyMixedEditsSurviveUndoFailurePreviewCancellationAndRedo()
    {
        using var s = Demo.Create();
        s.Seek(1);
        s.SelectChannel("rotation.z", true);
        s.ActivateProperty("position.y");
        string State() => System.Text.Json.JsonSerializer.Serialize(new
        {
            Animation = s.Document.Save(), Metadata = s.Data.Save(), s.SelectedIds, s.Channels,
            s.Property, s.Selection, s.Time, s.Dirty
        });
        var states = new List<string> { State() };
        for (int i = 0; i < 5; i++)
        {
            s.SaveSet("반동 " + i);
            states.Add(State());
            s.Edit(s.Tween(TweenMode.Between, .25 + i * .1, false));
            states.Add(State());
            s.Edit(d => s.MoveSelection(d, new Vector2(14, 0), true, constrainToDrag: true));
            states.Add(State());
            s.SetLinks(i % 2 == 0 ? "" : s.Selected.ParentId!, "");
            states.Add(State());
        }

        for (int i = 19; i >= 0; i--)
        {
            s.Undo();
            s.Preview(s.Tween(TweenMode.Push, .5, false));
            s.CancelPreview();
            Assert.Throws<InvalidOperationException>(() => s.SaveSet(""));
            Assert.That(State(), Is.EqualTo(states[i]), "undo " + i);
            Assert.That(s.CanRedo, Is.True);
        }
        Assert.That(s.CanUndo, Is.False);
        for (int i = 1; i <= 20; i++)
        {
            s.Undo(redo: true);
            Assert.That(State(), Is.EqualTo(states[i]), "redo " + i);
        }
        Assert.That(s.CanRedo, Is.False);
    }
}
