using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void CompositeControlsEditOneInstanceOrTheSharedStack()
    {
        using var editor = new Editor();
        void Input(string name, string value)
        {
            var box = editor.Find<TextBox>(name);
            box.Focus();
            box.Text = value;
            editor.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            editor.Window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            editor.Draw();
        }
        void Press(string name)
        {
            var button = editor.Find<Button>(name);
            button.Focus();
            button.BringIntoView();
            editor.Draw();
            var p = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), editor.Window)!.Value;
            editor.Drag(p, p);
        }
        editor.Click("컷인 예제");
        editor.Click("합성 예제 열기");
        var s = editor.Session;
        Assert.That(s.Document.Clips[0].Name, Is.EqualTo("사선 컷인"));
        if (editor.Output is { } output)
        {
            File.WriteAllBytes(Path.Combine(output, "Composite.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(output, "Composite.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
        editor.Click("배치 B");
        editor.Draw("KED-Motion-Composite");
        var before = s.Document.Save();
        Input("Gain_" + s.NodeId + "_flash", "65");
        Assert.That(s.CurrentShot.Effects!.Single(e => e.Kind == "flash").Gain, Is.EqualTo(.65f));
        Assert.That(s.Data.Arrangement!.Shots[0].Effects, Is.Null);
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        editor.Click("원본 편집 · 2곳");
        editor.Click("+   부분 합성");
        Press("Earlier_flash");
        Assert.That(s.Mix.Stack[0].Kind, Is.EqualTo("flash"));
        Press("Bypass_flash");
        Assert.That(s.Mix.Stack[0].Bypass, Is.True);
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Press("Bypass_flash");
        Input("Edit_fx_flash", "33");
        Assert.That(s.Number("fx.flash"), Is.EqualTo(.33f).Within(.001));
        Assert.That(Motion.Keys(s.Document.Track(s.NodeId, "fx.flash")).Any(k => Motion.Same(k.Time, s.Time)), Is.True);
        editor.Draw("KED-Motion-Effects");
    }
}
