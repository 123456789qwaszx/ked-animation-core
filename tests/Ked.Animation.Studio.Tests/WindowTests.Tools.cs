using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;
using SkiaSharp;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    private static void Press(Editor editor, PhysicalKey key)
    {
        editor.Window.KeyPressQwerty(key, RawInputModifiers.None);
        editor.Window.KeyReleaseQwerty(key, RawInputModifiers.None);
        editor.Draw();
    }

    private static Point CenterOfStage(Editor editor)
    {
        var stage = editor.Find<Stage>("Stage");
        return stage.TranslatePoint(new Point(stage.Bounds.Width / 2, stage.Bounds.Height / 2), editor.Window)!.Value;
    }

    private static Session Overlap(Editor editor)
    {
        var doc = Motion.New();
        var back = doc.Nodes[0];
        back.Name = "배경";
        var bank = new PictureBank();
        using var image = new SKBitmap(120, 100);
        image.Erase(SKColors.Tomato);
        image.Erase(SKColors.Transparent, new SKRectI(40, 30, 80, 70));
        using var png = image.Encode(SKEncodedImageFormat.Png, 90);
        var front = Motion.Node("액자", bank.Add(png.ToArray()), 380, 256);
        doc.Nodes.Add(front);
        var s = new Session(doc, bank);
        s.Select(front.Id);
        editor.Window.Switch(s, "겹친 그림");
        editor.Draw();
        return s;
    }

    [Test]
    public void DragFromTransparentCenterOfSelectedFrameDoesNotMoveBackground()
    {
        using var e = new Editor();
        var s = Overlap(e);
        var id = s.NodeId;
        var point = CenterOfStage(e);
        e.Drag(point, point + new Vector(26, 0));
        Assert.That(s.Selected.Name, Is.EqualTo("액자"));
        Assert.That(s.Original(id, "position.x"), Is.GreaterThan(0));
        Assert.That(s.Original(s.Document.Nodes[0].Id, "position.x"), Is.Zero);
        e.Click("실행 취소");
        Assert.That(s.Dirty, Is.False);
    }

    [TestCase(PhysicalKey.Q)]
    [TestCase(PhysicalKey.E)]
    [TestCase(PhysicalKey.R)]
    public void ToolShortcutsDoNotMoveTheBody(PhysicalKey key)
    {
        using var e = new Editor();
        e.Click("새 작업");
        var s = e.Session;
        var point = CenterOfStage(e) + new Vector(38, -24);
        Press(e, key);
        e.Drag(point, point + new Vector(30, -30));
        Assert.That(s.Number("position.x"), Is.Zero);
        Assert.That(s.Number("position.y"), Is.Zero);
        Assert.That(s.Number("rotation.z"), key == PhysicalKey.E ? Is.GreaterThan(0) : Is.EqualTo(0));
        Assert.That(s.Number("scale.x"), key == PhysicalKey.R ? Is.GreaterThan(1) : Is.EqualTo(1));
        Assert.That(s.Number("scale.y"), Is.EqualTo(s.Number("scale.x")));
        Assert.That(s.Dirty, Is.EqualTo(key != PhysicalKey.Q));
    }

    private static Point ToolPoint(Editor e, Stage.Tool tool)
    {
        var stage = e.Find<Stage>("Stage");
        return stage.TranslatePoint(stage.HandleAt(tool), e.Window)!.Value;
    }

    [Test]
    public void ExplicitPickCyclesAndPinsOnlyVisibleUnlockedLayers()
    {
        using var e = new Editor();
        var s = Overlap(e);
        var stage = e.Find<Stage>("Stage");
        string frame = s.NodeId, back = s.Document.Nodes[0].Id;
        var center = CenterOfStage(e);
        var edge = center + new Vector(63, 0);
        Point Local(Point p) => e.Window.TranslatePoint(p, stage)!.Value;
        Assert.That(stage.PickStack(Local(center)), Is.EqualTo(new[] { back }));
        Assert.That(stage.PickStack(Local(edge)), Is.EqualTo(new[] { frame, back }));
        Press(e, PhysicalKey.Q);
        e.Drag(center, center + new Vector(20, 0));
        Assert.That(s.NodeId, Is.EqualTo(back));
        e.Drag(edge, edge, RawInputModifiers.Control);
        Assert.That(s.SelectedIds, Is.EqualTo(new[] { back, frame }));
        e.Drag(edge, edge, RawInputModifiers.Alt);
        Assert.That(s.SelectedIds, Is.EqualTo(new[] { back }));
        e.Drag(edge, edge, RawInputModifiers.Alt);
        Assert.That(s.SelectedIds, Is.EqualTo(new[] { frame }));
        Assert.That(s.Dirty, Is.False);
        s.Locked.Add(frame);
        e.Window.Refresh();
        e.Draw();
        Assert.That(stage.PickStack(Local(edge)), Is.EqualTo(new[] { back }));
        s.Locked.Clear();
        s.Hidden.Add(frame);
        e.Window.Refresh();
        e.Draw();
        Assert.That(stage.PickStack(Local(edge)), Is.EqualTo(new[] { back }));
        s.Hidden.Clear();
        s.Select(back);
        e.Window.Refresh();
        e.Draw();
        e.Click("선택 고정");
        Press(e, PhysicalKey.W);
        var point = center + new Vector(-53, -22);
        e.Drag(point, point + new Vector(18, 13));
        Assert.That(s.NodeId, Is.EqualTo(back));
        Assert.That(s.Original(frame, "position.x"), Is.Zero);
        Assert.That(s.Number("position.x"), Is.GreaterThan(0));
        e.Click("실행 취소");
        Assert.That(s.Dirty, Is.False);
        Press(e, PhysicalKey.Q);
        Assert.That(stage.SelectionPinned, Is.False);
        e.Drag(point, point);
        Assert.That(s.NodeId, Is.EqualTo(frame));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ScaleAxisOnlyWritesItsOwnKeysAndCancelsWithoutTouchingRedo(bool horizontal)
    {
        using var e = new Editor();
        e.Click("새 작업");
        var s = e.Session;
        s.AutoKey = true;
        Press(e, PhysicalKey.R);
        var axis = horizontal ? Stage.Tool.ScaleX : Stage.Tool.ScaleY;
        Point from = ToolPoint(e, axis);
        var to = from + (horizontal ? new Vector(32, -18) : new Vector(18, -32));
        e.Drag(from, to, RawInputModifiers.Shift);
        string changed = horizontal ? "scale.x" : "scale.y";
        string unchanged = horizontal ? "scale.y" : "scale.x";
        Assert.That(s.Number(changed), Is.EqualTo(1.5f).Within(.001));
        Assert.That(s.Number(unchanged), Is.EqualTo(1));
        Assert.That(s.Document.Clips[0].Tracks.Single().Channel.Property, Is.EqualTo(changed));
        e.Click("실행 취소");
        Assert.That(s.Dirty || s.CanUndo, Is.False);
        e.Window.MouseMove(from);
        e.Window.MouseDown(from, MouseButton.Left);
        e.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Assert.That(s.Previewing, Is.True);
        Press(e, PhysicalKey.Escape);
        e.Window.MouseUp(to, MouseButton.Left);
        Assert.That(s.Dirty || s.Previewing, Is.False);
        Assert.That(s.CanRedo, Is.True);
        e.Click("다시 실행");
        Assert.That(s.Number(changed), Is.EqualTo(1.5f).Within(.001));
        Assert.That(e.Find<Stage>("Stage").Mode, Is.EqualTo(Stage.Tool.Scale));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void MoveArrowsFollowTheDisplayedAxis(bool parentAxes)
    {
        using var e = new Editor();
        var d = Motion.New();
        var root = Motion.Node("축");
        root.Rest["rotation.z"] = 60;
        root.Rest["scale.x"] = 1.75f;
        d.Nodes[0].ParentId = root.Id;
        d.Nodes.Add(root);
        var s = new Session(d, new PictureBank());
        e.Window.Switch(s, "이동 축");
        e.Draw();
        Press(e, PhysicalKey.W);
        if (parentAxes) e.Click("화면 축");
        var from = ToolPoint(e, Stage.Tool.MoveX);
        var start = s.Pivot(s.NodeId);
        var toward = (Vector)(from - CenterOfStage(e));
        var to = from + toward * .5 + new Vector(12, 9);
        e.Drag(from, to);
        var motion = s.Pivot(s.NodeId) - start;
        Assert.That(motion.Length(), Is.GreaterThan(20));
        Assert.That(motion.Y * toward.X + motion.X * toward.Y, Is.Zero.Within(.01));
        if (parentAxes) Assert.That(s.Number("position.y"), Is.Zero.Within(.001));
        else Assert.That(motion.Y, Is.Zero.Within(.001));
        e.Click("실행 취소");
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void RingCrossesTheAngleSeamAndPivotKeepsThePictureStill()
    {
        using var e = new Editor();
        e.Click("새 작업");
        var s = e.Session;
        var stage = e.Find<Stage>("Stage");
        Press(e, PhysicalKey.E);
        var center = CenterOfStage(e);
        var from = ToolPoint(e, Stage.Tool.Rotate);
        e.Window.MouseMove(from);
        e.Window.MouseDown(from, MouseButton.Left);
        foreach (var delta in new[] { new Vector(0,-58), new Vector(-58,0), new Vector(0,58) })
            e.Window.MouseMove(center + delta, RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
        e.Window.MouseUp(center + new Vector(0,58), MouseButton.Left, RawInputModifiers.Shift);
        e.Draw();
        Assert.That(s.Number("rotation.z"), Is.EqualTo(270).Within(.001));
        var position = s.Player.Frame[s.NodeId].World.Translation;
        Press(e, PhysicalKey.D);
        e.Drag(ToolPoint(e, Stage.Tool.Pivot), center + new Vector(42, 21));
        Assert.That(s.Number("pivot.y"), Is.Not.Zero);
        Assert.That(System.Numerics.Vector3.Distance(position, s.Player.Frame[s.NodeId].World.Translation), Is.LessThan(.001));
        Press(e, PhysicalKey.D);
        Assert.That(stage.Mode, Is.EqualTo(Stage.Tool.Rotate));
        e.Click("자유");
        Assert.That(stage.Mode, Is.EqualTo(Stage.Tool.Free));
    }

    [Test]
    public void ToolsStayOutOfTextAndPlacementEditing()
    {
        using var e = new Editor();
        var input = e.Find<TextBox>("NodeName");
        var stage = e.Find<Stage>("Stage");
        input.Focus();
        foreach (var key in new[] { PhysicalKey.W, PhysicalKey.E, PhysicalKey.R, PhysicalKey.D, PhysicalKey.Q })
        {
            Press(e, key);
            Assert.That(stage.Mode, Is.EqualTo(Stage.Tool.Free));
            Assert.That(input.IsFocused, Is.True);
        }
        Press(e, PhysicalKey.Escape);
        e.Click("컷인 예제");
        Press(e, PhysicalKey.R);
        e.Click("원본 편집 · 2곳");
        Assert.That(stage.Mode, Is.EqualTo(Stage.Tool.Free));
        Assert.That(e.Session.Dirty, Is.False);
    }

    [Test]
    public void ToolStripFitsAtMinimumWidthAndFullSize()
    {
        using var e = new Editor();
        var stage = e.Find<Stage>("Stage");
        foreach (var (width, height, factor) in new[] { (1440, 900, 1d), (1100, 705, 1.5) })
        {
            e.Window.Width = width;
            e.Window.Height = height;
            e.Window.SetRenderScaling(factor);
            e.Draw();
            var bar = new[] { "ToolFree", "ToolSelect", "ToolMove", "ToolRotate", "ToolScale", "ToolPivot", "PinSelection" };
            double last = 0;
            foreach (var name in bar)
            {
                var b = e.Find<Button>(name);
                var left = b.TranslatePoint(default, stage)!.Value.X;
                Assert.That(left, Is.GreaterThanOrEqualTo(last - .1));
                last = left + b.Bounds.Width;
            }
            var axes = e.Window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "화면 축"));
            Assert.That(axes.TranslatePoint(default, stage)!.Value.X, Is.GreaterThan(last));
            e.Click(width == 1440 ? "W 이동" : "W");
            Assert.That(stage.Mode, Is.EqualTo(Stage.Tool.Move));
            e.Draw("Studio-Move-" + width);
            Press(e, PhysicalKey.E);
            e.Draw("Studio-Rotate-" + width);
            Press(e, PhysicalKey.R);
            e.Draw("Studio-Scale-" + width);
            Press(e, PhysicalKey.D);
            e.Draw("Studio-Pivot-" + width);
        }
    }

    [Test]
    public void RightClickPicksAVisibleLayerWithoutMovingTheOthers()
    {
        using var e = new Editor();
        var s = Overlap(e);
        var frame = s.NodeId;
        var back = s.Document.Nodes[0].Id;
        var stage = e.Find<Stage>("Stage");
        var point = CenterOfStage(e) + new Vector(62, 0);
        e.Window.MouseMove(point);
        e.Window.MouseDown(point, MouseButton.Right);
        e.Window.MouseUp(point, MouseButton.Right);
        e.Draw();
        var menu = stage.ContextMenu!;
        Assert.That(menu?.IsOpen, Is.True);
        var items = menu!.Items.OfType<MenuItem>().ToArray();
        Assert.That(items.Select(i => i.Name), Is.EqualTo(new[] { "Pick_" + frame, "Pick_" + back }));
        items[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        e.Draw();
        Assert.That(s.NodeId, Is.EqualTo(back));
        Assert.That(s.Dirty || s.CanUndo || stage.Busy, Is.False);
        var body = CenterOfStage(e) + new Vector(-61, -21);
        foreach (var key in new[] { PhysicalKey.W, PhysicalKey.E, PhysicalKey.R })
        {
            Press(e, key);
            e.Drag(body, body + new Vector(12, 20));
            Assert.That(s.NodeId, Is.EqualTo(back));
        }
        Assert.That(s.Original(frame, "position.x"), Is.Zero);
        Assert.That(s.Original(frame, "rotation.z"), Is.Zero);
        Assert.That(s.Original(frame, "scale.x"), Is.EqualTo(1));
        Assert.That(s.Number("position.x"), Is.GreaterThan(0));
        Assert.That(s.Number("rotation.z"), Is.Not.Zero);
        Assert.That(s.Number("scale.x"), Is.Not.EqualTo(1));
        for (int i = 0; i < 3; i++) e.Click("실행 취소");
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void TransformingParentAndChildOnlyWritesTheTopNodeAndPreservesMirror()
    {
        using var e = new Editor();
        var doc = Motion.New();
        var root = doc.Nodes[0];
        root.Rest["scale.x"] = -1;
        var child = Motion.Node("앞", Motion.Solid, 120, 80);
        child.ParentId = root.Id;
        doc.Nodes.Add(child);
        var s = new Session(doc, new PictureBank()) { AutoKey = true };
        s.Select(child.Id, true);
        e.Window.Switch(s, "부모와 자식");
        e.Draw();
        Press(e, PhysicalKey.R);
        var from = ToolPoint(e, Stage.Tool.ScaleX);
        Assert.That(from.X, Is.LessThan(CenterOfStage(e).X));
        e.Drag(from, from + new Vector(-33, 0));
        Assert.That(s.Original(root.Id, "scale.x"), Is.EqualTo(-1.5f).Within(.001));
        Assert.That(s.Original(child.Id, "scale.x"), Is.EqualTo(1));
        Assert.That(s.Document.Clips[0].Tracks.Single().Channel.Node, Is.EqualTo(root.Id));
        var file = MotionFile.Save(s.Document, s.Pictures, s.Data);
        var (read, pictures, _) = MotionFile.Read(file);
        using (pictures) Assert.That(read.Save(), Is.EqualTo(s.Document.Save()));
        s.Undo();
        Assert.That(s.Dirty, Is.False);
        s.Locked.Add(root.Id);
        e.Window.Refresh();
        e.Draw();
        e.Drag(from, from + new Vector(-33, 0));
        Assert.That(s.Dirty || s.Previewing, Is.False);
        Assert.That(s.CanRedo, Is.True);
    }

    [Test]
    public void RotationAndScaleWorkOnLocatorWithoutPickingTheBackground()
    {
        using var e = new Editor();
        e.Click("새 작업");
        e.Click("+ 로케이터");
        var s = e.Session;
        var id = s.NodeId;
        var center = CenterOfStage(e);
        Press(e, PhysicalKey.E);
        var start = center + new Vector(0, -58);
        e.Drag(start, center + new Vector(-58, 0));
        Assert.That(s.NodeId, Is.EqualTo(id));
        Assert.That(s.Number("rotation.z"), Is.EqualTo(90).Within(.01));
        Press(e, PhysicalKey.R);
        var x = ToolPoint(e, Stage.Tool.ScaleX);
        e.Drag(x, x + new Vector(0,-33));
        Assert.That(s.NodeId, Is.EqualTo(id));
        Assert.That(s.Number("scale.x"), Is.EqualTo(1.5f).Within(.001));
        Assert.That(s.Number("scale.y"), Is.EqualTo(1));
        e.Click("실행 취소");
        e.Click("실행 취소");
        Assert.That(s.Number("rotation.z"), Is.Zero);
    }
}
