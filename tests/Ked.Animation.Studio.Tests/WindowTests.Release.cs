using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using System.Text.Json.Nodes;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [TestCase(1100, 705, 1)]
    [TestCase(1100, 705, 1.5)]
    [TestCase(1440, 900, 1)]
    [TestCase(1440, 900, 1.5)]
    public void SourceAndPlacementKeepFocusAndControlsAtBothScales(int width, int height, double scale)
    {
        using var editor = new Editor();
        var w = editor.Window;
        w.SetRenderScaling(scale);
        w.Width = width;
        w.Height = height;
        editor.Draw();
        Assert.That(w.RenderScaling, Is.EqualTo(scale));
        Assert.That(w.Bounds.Width, Is.EqualTo(width).Within(1));
        Rect Bounds(Control c)
        {
            Rect r = new(c.TranslatePoint(default, w)!.Value, c.Bounds.Size);
            Assert.That(r.Width, Is.GreaterThan(1), c.Name);
            Assert.That(r.Right, Is.LessThanOrEqualTo(w.Bounds.Width + 1), c.Name);
            Assert.That(r.Left, Is.GreaterThanOrEqualTo(-1), c.Name);
            return r;
        }
        Button Button(string label) => w.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, label));
        var menu = editor.Find<ComboBox>("ProductionExamples");
        Assert.That(Bounds(menu).Intersects(Bounds(Button("두 배치 만들기"))), Is.False);
        Assert.That(Bounds(Button("두 배치 만들기")).Intersects(Bounds(Button("실행 취소"))), Is.False);
        Bounds(Button("Unity 내보내기"));
        Bounds(editor.Find<TweenStrip>("Tween"));
        Bounds(editor.Find<TextBlock>("EditScope"));
        Bounds(editor.Find<TextBox>("CurrentFrame"));
        var input = editor.Find<TextBox>("NodeName");
        input.Focus();
        input.Text = "이름 수정";
        w.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        w.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        editor.Draw();
        Assert.That(input.IsFocused, Is.True);
        Assert.That(editor.Session.Player.Playing, Is.False);
        w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        w.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        editor.Draw();
        Assert.That(editor.Session.Dirty, Is.False);
        menu.SelectedIndex = 3;
        editor.Draw();
        Assert.That(Bounds(Button("원본 편집 · 1곳")).Intersects(Bounds(Button("실행 취소"))), Is.False);
        Bounds(editor.Find<TextBox>("ShotFrame"));
        var s = editor.Session;
        s.SetScreen(s.Data.Arrangement!.Screen! with { Cut = 16 });
        w.Refresh();
        editor.Draw($"Studio-Check-{width}-{scale * 100:0}");
        var warning = w.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text?.Contains("가림 범위") == true && t.IsVisible);
        Bounds(warning);
        Assert.That(s.Data.Arrangement.Screen!.Warning, Is.Not.Null);
    }

    [Test]
    public void FailedReplacementFailedWriteAndCloseCancelPreserveTheWorkingSession()
    {
        using var editor = new Editor();
        var w = editor.Window;
        var s = editor.Session;
        var directory = Directory.CreateTempSubdirectory("ked-m06");
        try
        {
            string original = Path.Combine(directory.FullName, "original.kedmotion");
            string bad = Path.Combine(directory.FullName, "broken.kedmotion");
            s.Save(original);
            var saved = File.ReadAllBytes(original);
            s.Set("position.x", 625);
            var expected = s.Document.Save();
            var file = JsonNode.Parse(saved)!;
            var pictures = file["images"]!.AsArray();
            pictures[0]!["png"] = Convert.ToBase64String([0, 1, 2]);
            File.WriteAllText(bad, file.ToJsonString());
            Assert.Throws<InvalidDataException>(() => w.OpenProject(bad));
            pictures.RemoveAt(0);
            File.WriteAllText(bad, file.ToJsonString());
            Assert.Throws<InvalidDataException>(() => w.OpenProject(bad));
            Assert.Catch<IOException>(() => s.Save(Path.Combine(original, "child.kedmotion")));
            Assert.That(s.Path, Is.EqualTo(original));
            Assert.That(s.Dirty && s.CanUndo, Is.True);
            w.Refresh();
            w.Close();
            editor.Draw();
            var dialog = w.OwnedWindows.Single();
            var cancel = dialog.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "취소"));
            var point = cancel.TranslatePoint(new Point(cancel.Bounds.Width / 2, 12), dialog)!.Value;
            dialog.MouseDown(point, MouseButton.Left);
            dialog.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            editor.Draw();
            Assert.That(w.IsVisible && !w.OwnedWindows.Any(), Is.True);
            Assert.That(w.Session, Is.SameAs(s));
            Assert.That(s.Document.Save(), Is.EqualTo(expected));
            Assert.That(File.ReadAllBytes(original).AsSpan().SequenceEqual(saved), Is.True);
            s.Undo();
            Assert.That(s.Dirty, Is.False);
            w.OpenProject(original);
            editor.Draw();
            Assert.That(editor.Session.Dirty || editor.Session.CanUndo, Is.False);
        }
        finally { directory.Delete(true); }
    }
}
