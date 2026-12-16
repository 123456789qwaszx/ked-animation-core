using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [TestCase(1440, 900, 1)]
    [TestCase(1100, 705, 1.5)]
    public void RelayThroughWindow(int width, int height, double scale)
    {
        using var e = new Editor();
        var window = e.Window;
        window.SetRenderScaling(scale);
        window.Width = width;
        window.Height = height;
        e.Draw();
        e.Find<ComboBox>("ProductionExamples").SelectedIndex = Demo.Examples.Length + 2;
        e.Draw("Studio-Relay-" + width);
        var s = e.Session;
        if (e.Output != null && width == 1440)
        {
            File.WriteAllBytes(Path.Combine(e.Output, "Relay.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(e.Output, "Relay.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
        var strip = e.Find<PlacementTimeline>("PlacementTimeline");
        Point At(int frame, int row = 0) => strip.TranslatePoint(strip.At(frame, row), window)!.Value;
        var original = s.Data.Save();
        window.MouseDown(At(14), MouseButton.Left, RawInputModifiers.Alt);
        window.MouseMove(At(17), RawInputModifiers.LeftMouseButton | RawInputModifiers.Alt);
        e.Draw();
        Assert.That(s.Previewing, Is.True);
        Assert.That(s.Data.Save(), Is.EqualTo(original));
        Press(e, PhysicalKey.Escape);
        window.MouseUp(At(17), MouseButton.Left);
        e.Draw();
        Assert.That(s.Previewing || s.CanUndo, Is.False);
        Hit(e, "SlipMode");
        e.Drag(At(14), At(17));
        Assert.That((s.CurrentShot.Start, s.CurrentShot.Length, s.CurrentShot.TrimIn), Is.EqualTo((0, 46, 7)));
        Hit(e, "SlipMode");
        Hit(e, "RippleMode");
        e.Drag(At(46), At(41), RawInputModifiers.Shift);
        Assert.That((s.Plan.Shots[1].Start, s.Plan.Screen!.Cut), Is.EqualTo((47, 53)));
        e.Click("실행 취소");
        e.Click("실행 취소");
        Assert.That(s.Data.Save(), Is.EqualTo(original));
        Hit(e, "ForkPreset");
        Assert.That(s.Data.Presets, Has.Count.EqualTo(2));
        var field = e.Find<TextBox>("BandGain");
        field.Focus();
        field.Text = "85";
        Press(e, PhysicalKey.Enter);
        e.Draw();
        Assert.That(s.CurrentShot.Bands![0].Gain, Is.EqualTo(.85f));
        Hit(e, "PlacementTab1");
        e.Draw("Studio-Nesting-" + width);
        Hit(e, "EnterComposition");
        Assert.That(s.Nested, Is.True);
        Hit(e, "NestShots");
        Assert.That(s.Plan.Shots.Length, Is.EqualTo(1));
        Hit(e, "LeaveComposition");
        Assert.That(s.Nested, Is.False);
        Hit(e, "DetachComposition");
        Assert.That(s.CompositionUses(s.CurrentShot.CompositionId!), Is.EqualTo(1));
        Hit(e, "PlacementTab0");
        e.Draw();
        Assert.That(e.Find<TextBox>("ShotName").Text, Is.EqualTo(s.CurrentShot.Name));
    }
}
