using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;
using Vector2 = System.Numerics.Vector2;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void TweenModeRoundTripWritesWhatTheSliderShows()
    {
        using var editor = new Editor();
        var s = editor.Session;
        s.Seek(1);
        var mode = editor.Choice("트윈");
        var original = s.Original("position.y");
        void Check(int index, double amount, double expected)
        {
            mode.SelectedIndex = index;
            editor.CheckTween(amount, "position.y", expected);
            Assert.That((int)editor.Find<TweenStrip>("Tween").Mode, Is.EqualTo(index));
        }

        Check(1, 1, 2 * original + 179.875);
        Check(0, .5, -171.5);
        Check(2, 1, -179.875);
        Check(3, -1, -205);
        Check(3, 1, -138);
        Check(4, 1, 0);
        Check(5, 1, -205);
        Check(0, -.25, -221.75);
        Check(0, 1.25, -121.25);
    }

    [Test]
    public void TweenTimeBasisRoundTripUsesEachChannelsKeysAgain()
    {
        using var editor = new Editor();
        var s = editor.Session;
        s.Seek(1);
        s.SelectChannel("rotation.z", true);
        var basis = editor.Choice("채널별 키");
        foreach (var (index, expected) in new[] { (0, -15.0), (1, -12.5), (0, -15.0) })
        {
            basis.SelectedIndex = index;
            editor.CheckTween(.5, "rotation.z", expected);
        }
    }

    [Test]
    public void ShiftMoveSnapsOnlyAlongThePermittedAxis(
        [Values] bool parentAxes, [Values] bool horizontal, [Values] bool guide)
    {
        using var editor = new Editor();
        var s = editor.Session;
        var stage = editor.Find<Stage>("Stage");
        stage.SnapEnabled = true;
        stage.ParentAxes = parentAxes;
        var start = s.Pivot(s.NodeId);
        var scale = Math.Min((stage.Bounds.Width - 36) / 1600, (stage.Bounds.Height - 28) / 900);
        var point = stage.TranslatePoint(new Point(stage.Bounds.Width / 2 + start.X * scale,
            stage.Bounds.Height / 2 - start.Y * scale), editor.Window)!.Value;

        var parent = s.Player.Frame[s.Selected.ParentId!].World;
        var axis = horizontal ? Vector2.UnitX : Vector2.UnitY;
        if (parentAxes) axis = Vector2.Normalize(Vector2.TransformNormal(axis, parent));
        var raw = horizontal ? new Vector(43, 0) : new Vector(0, -43);
        var requested = start + axis * (float)(43 / scale) * (horizontal ? axis.X : axis.Y);
        var target = new Vector2(MathF.Round(requested.X / 10) * 10, MathF.Round(requested.Y / 10) * 10);
        if (guide)
        {
            target = requested + new Vector2(12, -9);
            var locator = Motion.Node("스냅 목표");
            locator.Rest["position.x"] = target.X;
            locator.Rest["position.y"] = target.Y;
            s.EditScene((d, meta) =>
            {
                d.Nodes.Add(locator);
                meta.Guides.Add(locator.Id, new(Symbol.Cross, 18, "#FFFFFF"));
            });
            editor.Window.Refresh();
            editor.Draw();
        }
        editor.Drag(point, point + raw, RawInputModifiers.Shift);
        var movement = s.Pivot(s.NodeId) - start;
        var normal = new Vector2(-axis.Y, axis.X);
        Assert.That(Vector2.Dot(movement, normal), Is.EqualTo(0).Within(.01));
        Assert.That(Vector2.Dot(movement, axis), Is.EqualTo(Vector2.Dot(target - start, axis)).Within(.01));
        s.Undo();
        Assert.That(s.Pivot(s.NodeId), Is.EqualTo(start));
        s.Undo(redo: true);
        Assert.That(s.Pivot(s.NodeId) - start, Is.EqualTo(movement));
    }

    [Test]
    public void EditScopeShowsSourceChannelsAndLocksOutsideTheActiveNode()
    {
        using var editor = new Editor();
        var s = editor.Session;
        var scope = editor.Find<TextBlock>("EditScope");
        Assert.That(scope.Text, Does.Contain("원본").And.Contain("위치 Y"));
        string fox = s.NodeId;
        s.Select(s.Selected.ParentId!, true);
        s.SelectChannel("rotation.z", true);
        s.Locked.Add(fox);
        editor.Window.Refresh();
        editor.Draw();
        Assert.That(scope.Text, Does.Contain("잠금 1").And.Contain("2개 선택").And.Contain("2채널"));
        Assert.That(s.ReadOnly, Is.False);
        Assert.Throws<InvalidOperationException>(() => s.PutSelection());
        Assert.That(s.Dirty, Is.False);
        s.Locked.Clear();
        editor.Window.Refresh();
        editor.Draw();
        Assert.That(scope.Text, Does.Contain("원본").And.Contain("2채널"));
    }

    [Test]
    public void SelectionSetRestoresTheChannelActivatedInTheSheet()
    {
        using var editor = new Editor();
        var s = editor.Session;
        s.SelectChannel("rotation.z", true);
        var sheet = editor.Find<Timeline>("Timeline");
        var row = sheet.TranslatePoint(new Point(60, sheet.RowY("position.y")), editor.Window)!.Value;
        editor.Drag(row, row);
        Assert.That(s.Property, Is.EqualTo("position.y"));
        s.SaveSet("반동");
        s.SelectChannel("position.x", false);
        s.Recall(s.Data.Sets.Single());
        editor.Window.Refresh();
        editor.Click("곡선");
        Assert.That(editor.Find<Timeline>("Timeline").Graph, Is.True);
        Assert.That(s.Track!.Channel.Property, Is.EqualTo("position.y"));
        var (doc, pictures, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var restored = new Session(doc, pictures, data: data);
        restored.Recall(restored.Data.Sets.Single());
        Assert.Multiple(() =>
        {
            foreach (var session in new[] { s, restored })
            {
                Assert.That(session.SelectedIds, Is.EqualTo(new[] { s.NodeId }));
                Assert.That(session.ActiveChannels, Is.EquivalentTo(new[] { "position.y", "rotation.z" }));
                Assert.That(session.Property, Is.EqualTo("position.y"));
            }
        });
    }
}
