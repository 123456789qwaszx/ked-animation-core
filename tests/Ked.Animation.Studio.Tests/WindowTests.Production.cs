using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void ProductionMenuOpensFiveIndependentProjects()
    {
        using var editor = new Editor();
        var w = editor.Window;
        var menu = editor.Find<ComboBox>("ProductionExamples");
        for (int i = 0; i < Demo.Examples.Length; i++)
        {
            var example = Demo.Examples[i];
            menu.SelectedIndex = i;
            editor.Draw("Studio-" + example.Id);
            var s = editor.Session;
            Assert.That(s.Document.Clips[0].Name, Is.EqualTo(example.Title));
            Assert.That(s.Dirty, Is.False);
            Assert.That(s.Time * s.Fps, Is.EqualTo(example.Frame).Within(.0001));
            if (i == 0)
            {
                s.ApplyPicture(s.Data.Art.Single().Key, PictureEdit.Shot);
                w.Refresh();
                editor.Choice("늘이기").SelectedIndex = 1;
                editor.Draw("Studio-Fit");
                Assert.That(s.CurrentShot.Sizing, Is.EqualTo(SlotSizing.Fit));
                editor.Choice("늘이기").SelectedIndex = 2;
                editor.Draw("Studio-Fill");
                Assert.That(s.CurrentShot.Sizing, Is.EqualTo(SlotSizing.Fill));
                while (s.CanUndo) s.Undo();
                w.Refresh();
            }
            if (i == 4)
            {
                var section = w.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "+   장면 시간"));
                section.BringIntoView();
                editor.Draw();
                editor.Click("+   장면 시간");
                var box = editor.Find<TextBox>("StretchDuration");
                box.Focus();
                box.Text = "36";
                w.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                w.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
                editor.Draw();
                Assert.That(s.Duration, Is.EqualTo(1.2));
                Assert.That(s.Time * 30, Is.EqualTo(4.5).Within(1e-8));
            }
        }
    }
}
