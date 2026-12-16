using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Ked.Animation.Core;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [TestCase(1440, 900, 1)]
    [TestCase(1100, 705, 1.5)]
    public void AccentLayersAndRigInWindow(int width, int height, double scale)
    {
        using var e = new Editor();
        e.Window.SetRenderScaling(scale);
        e.Window.Width = width;
        e.Window.Height = height;
        e.Draw();
        e.Find<ComboBox>("ProductionExamples").SelectedIndex = Demo.Examples.Length + 1;
        e.Draw("Studio-Accent-" + width);
        var s = e.Session;
        var before = s.Document.Save();
        Assert.That(s.Number("rotation.z"), Is.EqualTo(10));
        Assert.That(s.Number("fx.flash"), Is.EqualTo(.35f));
        if (e.Output != null && width == 1440)
        {
            File.WriteAllBytes(Path.Combine(e.Output, "Accent.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(e.Output, "Accent.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
        Hit(e, "Mute_1");
        Assert.That(s.Number("rotation.z"), Is.EqualTo(36));
        Hit(e, "Mute_0");
        Assert.That(s.Number("rotation.z"), Is.Zero);
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Hit(e, "BaseMotion");
        Hit(e, "Channel_user_강조");
        void Type(string id, string text)
        {
            var box = e.Find<TextBox>(id);
            box.BringIntoView();
            e.Draw();
            box.Focus();
            box.Text = text;
            Press(e, PhysicalKey.Enter);
            e.Draw();
        }
        Type("Edit_user_강조", "0.5");
        Assert.That(s.Number("fx.flash"), Is.Zero);
        Assert.That(s.Original(s.Document.Nodes[2].Id, "scale.y"), Is.EqualTo(.95f));
        Hit(e, "NewAdd");
        Type("LayerWeight", "50");
        Type("LayerValue", "1");
        Assert.That(s.Number("user.강조"), Is.EqualTo(1));
        Assert.That(s.Number("fx.flash"), Is.EqualTo(.35f));
        Assert.That(s.Original(s.Document.Nodes[2].Id, "scale.y"), Is.EqualTo(1.8f));
    }

    [Test]
    public void ManipulatorsAndUndoOnCorrectionLeaveOriginalArtworkAndRestAlone()
    {
        using var e = new Editor();
        e.Click("새 작업");
        var s = e.Session;
        var before = s.Document.Save();
        Hit(e, "Corrections");
        Hit(e, "NewAdd");
        var point = CenterOfStage(e) + new Vector(38, -24);
        Press(e, PhysicalKey.E);
        e.Drag(point, point + new Vector(30, -30));
        Assert.That(s.Number("rotation.z"), Is.GreaterThan(0));
        Press(e, PhysicalKey.R);
        e.Drag(point, point + new Vector(30, -30));
        Assert.That(s.Number("scale.x"), Is.GreaterThan(1));
        Press(e, PhysicalKey.W);
        e.Drag(point, point + new Vector(20, 0));
        Assert.That(s.Number("position.x"), Is.GreaterThan(0));
        Hit(e, "Mute_0");
        Assert.That(s.Number("rotation.z"), Is.Zero);
        Assert.That(s.Number("position.x"), Is.Zero);
        Assert.That(s.Number("scale.x"), Is.EqualTo(1));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        e.Click("실행 취소");
        Assert.That(s.Number("position.x"), Is.GreaterThan(0));
    }

    [Test]
    public void DuplicateAndBakePreserveIndependentRulesAndCorrectionKeys()
    {
        using var e = new Editor();
        e.Window.Switch(Demo.Accent(), "리그 복제");
        e.Draw();
        var s = e.Session;
        string original = s.NodeId;
        e.Click("복제");
        Assert.That(s.NodeId, Is.Not.EqualTo(original));
        Assert.That(s.Number("rotation.z"), Is.EqualTo(10));
        s.SetRaw(0);
        Assert.That(s.Number("rotation.z"), Is.EqualTo(-8));
        Assert.That(s.Original(original, "rotation.z"), Is.EqualTo(10));
        s.PickCorrection(null);
        s.BakePath();
        Assert.That(s.Selected.HasPath(), Is.False);
        Assert.That(s.Number("fx.flash"), Is.EqualTo(.35f));
        s.Set("user.강조", 0);
        Assert.That(s.Number("fx.flash"), Is.Zero);
        Assert.That(s.Original(original, "fx.flash"), Is.EqualTo(.35f));
    }

    [Test]
    public void BuildScalarRigWithInspectorControls()
    {
        using var e = new Editor();
        e.Window.Switch(new Session(Motion.New(), new()), "리그");
        e.Draw();
        e.Click("+   리그 · 사용자 속성");
        e.Find<TextBox>("AttributeName").Text = "반짝임";
        e.Find<TextBox>("InitialValue").Text = ".25";
        Hit(e, "AddAttribute");
        var s = e.Session;
        Assert.That(s.Property, Is.EqualTo("user.반짝임"));
        Hit(e, "PinDriver");
        Hit(e, "Channel_scale_x");
        Hit(e, "DrivenKey");
        Assert.That(s.Number("scale.x"), Is.EqualTo(.25f));
        Hit(e, "InsertMapping");
        Assert.That(s.Document.Driver(s.Channel)!.Mapping!.Keys, Has.Count.EqualTo(3));
        e.Find<TextBox>("LowerLimit").Text = ".5";
        Hit(e, "Limit");
        Assert.That(s.Number("scale.x"), Is.EqualTo(.5f));
        e.Draw("Studio-DrivenKey");
        Hit(e, "Disconnect");
        Hit(e, "Follow");
        Assert.That(s.Document.Driver(s.Channel)!.Kind, Is.EqualTo(RuleKind.Follow));
    }
}
