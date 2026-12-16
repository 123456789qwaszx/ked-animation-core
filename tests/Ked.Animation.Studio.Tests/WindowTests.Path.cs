using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    private static void Hit(Editor e, string id, RawInputModifiers keys = RawInputModifiers.None)
    {
        var button = e.Find<Button>(id);
        button.BringIntoView();
        e.Draw();
        var p = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), e.Window)!.Value;
        e.Drag(p, p, keys);
    }

    [TestCase(1440, 900, 1)]
    [TestCase(1100, 705, 1.5)]
    public void OrbitPickerAndPathThroughWindow(int width, int height, double scale)
    {
        using var e = new Editor();
        var w = e.Window;
        w.SetRenderScaling(scale);
        w.Width = width;
        w.Height = height;
        e.Draw();
        e.Find<ComboBox>("ProductionExamples").SelectedIndex = Demo.Examples.Length;
        e.Draw("Studio-Orbit-" + width);
        var s = e.Session;
        string fox = s.NodeId;
        var stage = e.Find<Stage>("Stage");
        Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(50).Within(.0001));
        if (e.Output != null && width == 1440)
        {
            File.WriteAllBytes(Path.Combine(e.Output, "Orbit.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(e.Output, "Orbit.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
        Hit(e, "HoldTrail");
        Assert.That(stage.HasReference, Is.True);
        Hit(e, "PaceAccelerate");
        Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(25).Within(.0001));
        e.Draw("Studio-Pace-" + width);
        var interval = e.Find<ComboBox>("GhostSpacing");
        interval.SelectedIndex = 2;
        e.Draw();
        var (a, b) = stage.GhostTimes();
        Assert.That(a * s.Fps, Is.EqualTo(15).Within(.0001));
        Assert.That(b * s.Fps, Is.EqualTo(21).Within(.0001));
        var before = s.Document.Save();
        Hit(e, "Region_1");
        Assert.That(s.SelectedIds, Has.Count.EqualTo(2));
        Assert.That(s.Includes(fox), Is.False);
        Hit(e, "ApplyPose_착지");
        Assert.That(s.Number("scale.y"), Is.EqualTo(1.6f));
        Assert.That(s.Original(fox, "scale.y"), Is.EqualTo(1));
        Assert.That(s.Original(fox, MotionPath.Progress), Is.EqualTo(25).Within(.0001));
        e.Draw("Studio-PartialPose-" + width);
        w.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        w.KeyReleaseQwerty(PhysicalKey.Z, RawInputModifiers.Control);
        e.Draw();
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Hit(e, "Region_4", RawInputModifiers.Control);
        Assert.That(s.SelectedIds, Has.Count.EqualTo(3));
        Hit(e, "Region_4");
        Assert.That(s.NodeId, Is.EqualTo(fox));
        Assert.That(stage.HasReference, Is.True);
        Hit(e, "HoldTrail");
        Assert.That(stage.HasReference, Is.False);
        s.Undo();
        Assert.That(s.Dirty, Is.False);
    }

    [Test]
    public void EditPathPointWithoutSeekingOrMovingTimingKeys()
    {
        using var e = new Editor();
        e.Find<ComboBox>("ProductionExamples").SelectedIndex = Demo.Examples.Length;
        e.Draw();
        var s = e.Session;
        Hit(e, "PaceAccelerate");
        var timing = System.Text.Json.JsonSerializer.Serialize(s.Track);
        double time = s.Time;
        Hit(e, "InsertPoint");
        Assert.That(s.PathPoints(), Is.EqualTo(new float[] { 0, 25, 50, 100 }));
        e.Find<ComboBox>("PathPoints").SelectedIndex = 3;
        e.Draw();
        var y = e.Find<TextBox>("PointY");
        y.BringIntoView();
        e.Draw();
        y.Focus();
        y.Text = "225";
        Press(e, PhysicalKey.Enter);
        Assert.That(s.Time, Is.EqualTo(time));
        Assert.That(System.Text.Json.JsonSerializer.Serialize(s.Track), Is.EqualTo(timing));
        var axis = s.Document.Rules.Single(r => r.Target.Property == "position.y").Mapping!;
        Assert.That(axis.Build().Evaluate(50), Is.EqualTo(225));
        Hit(e, "DeletePoint");
        Assert.That(s.PathPoints(), Is.EqualTo(new float[] { 0, 25, 100 }));
        s.Undo();
        Assert.That(s.PathPoints(), Has.Length.EqualTo(4));
    }

    [Test]
    public void DuplicatePathAndEditCopyWithMoveTool()
    {
        using var e = new Editor();
        e.Find<ComboBox>("ProductionExamples").SelectedIndex = Demo.Examples.Length;
        e.Draw();
        var s = e.Session;
        string original = s.NodeId;
        e.Click("복제");
        Assert.That(s.NodeId, Is.Not.EqualTo(original));
        Assert.That(s.Document.Rules, Has.Count.EqualTo(4));
        Press(e, PhysicalKey.W);
        var stage = e.Find<Stage>("Stage");
        var point = ToolPoint(e, Stage.Tool.MoveX);
        e.Drag(point, point + new Vector(40, 0));
        Assert.That(s.Number("position.x"), Is.GreaterThan(0));
        Assert.That(s.Original(original, "position.x"), Is.EqualTo(0).Within(.0001));
        Assert.That(s.Number(MotionPath.Progress), Is.EqualTo(50).Within(.0001));
        s.Seek(0);
        Assert.That(stage.GhostTimes().Previous, Is.Null);
        s.Seek(s.Duration);
        Assert.That(stage.GhostTimes().Next, Is.Null);
    }

    [Test]
    public void UserCanCreateAndUsePickerInOrdinaryImageProject()
    {
        using var e = new Editor();
        var s = e.Session;
        var id = s.NodeId;
        e.Click("피커");
        Hit(e, "EditPicker");
        e.Find<TextBox>("RegionName").Text = "주인공";
        e.Draw();
        Hit(e, "Region_4");
        Assert.That(s.Data.Picker.Single().Label, Is.EqualTo("주인공"));
        Hit(e, "EditPicker");
        e.Find<TextBox>("PoseName").Text = "첫 동작";
        e.Draw();
        Hit(e, "SavePose");
        Assert.That(s.Data.Poses.Single().Values, Has.Length.EqualTo(5));
        s.Select(s.Document.Nodes.First(n => n.Id != id).Id);
        s.Seek(0);
        e.Window.Refresh();
        e.Draw();
        Hit(e, "Region_4");
        Assert.That(s.NodeId, Is.EqualTo(id));
        var start = s.Number("rotation.z");
        var weight = e.Find<TextBox>("PoseStrength");
        weight.Focus();
        weight.Text = "50";
        Press(e, PhysicalKey.Enter);
        Hit(e, "ApplyPose_첫 동작");
        float end = s.Data.Poses[0].Values.Single(v => v.Property == "rotation.z").Value;
        Assert.That(s.Number("rotation.z"), Is.EqualTo((start + end) / 2).Within(.001));
    }
}
