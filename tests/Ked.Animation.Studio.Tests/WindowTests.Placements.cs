using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void CutInTimelineEditsOneShotAndRoutesKeysToTheSharedSourceOnly()
    {
        using var editor = new Editor();
        var window = editor.Window;
        void Key(PhysicalKey key)
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            window.KeyReleaseQwerty(key, RawInputModifiers.None);
            editor.Draw();
        }
        void Input(string name, string text)
        {
            var field = editor.Find<TextBox>(name);
            field.Focus();
            field.Text = text;
            Key(PhysicalKey.Enter);
        }
        editor.Click("컷인 예제");
        var s = editor.Session;
        Assert.That(s.Arranging, Is.True);
        var pair = s.Data.Arrangement!;
        string source = s.Document.Save();
        if (editor.Output is { } output)
        {
            File.WriteAllBytes(Path.Combine(output, "Counter.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(output, "Counter.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
        if (editor.Output != null)
        {
            foreach (int f in new[] { 0, 5, 8, 42, 47, 48, 84, 89, 90 })
            {
                s.Seek(f / 30d);
                window.Sample();
                editor.Draw($"Counter-{f:00}f");
            }
            s.Seek(12d / 30);
        }
        editor.Click("배치 B");
        editor.Draw("KED-Motion-Placements");
        Assert.That(s.CurrentShot, Is.EqualTo(pair.Shots[1]));
        Input("ShotFrame", "84");
        Assert.That(s.SourceTime * 30, Is.EqualTo(42).Within(.001));
        Input("ShotFrame", "12");
        Key(PhysicalKey.K);
        Assert.That(s.CanUndo, Is.False);
        Input("ShotLength", "13");
        Assert.That(s.CanUndo, Is.False);
        Input("ShotX", "180");
        Assert.That(s.CurrentShot.X, Is.EqualTo(180));
        editor.Click("원본 그림 복원");
        Assert.That(s.CurrentShot.Picture, Is.Null);
        editor.Click("실행 취소");
        Assert.That(s.CurrentShot.Picture, Is.EqualTo(pair.Shots[1].Picture));
        editor.Click("다시 실행");
        Assert.That(s.CurrentShot.Picture, Is.Null);
        editor.Click("실행 취소");
        var strip = editor.Find<PlacementTimeline>("PlacementTimeline");
        Point At(double f, int row) => strip.TranslatePoint(strip.At(f, row), window)!.Value;
        editor.Drag(At(20, 1), At(25, 1));
        Assert.That(s.CurrentShot.Start, Is.EqualTo(5));
        editor.Drag(At(95, 1), At(77, 1));
        Assert.That(s.CurrentShot.Length, Is.EqualTo(72));
        Assert.That(s.Data.Arrangement!.Shots[0], Is.EqualTo(pair.Shots[0]));
        Assert.That(s.Document.Save(), Is.EqualTo(source));
        editor.Drag(At(24, -1), At(71, -1));
        Assert.That(s.Time * 30, Is.EqualTo(71).Within(.001));
        editor.Click("원본 편집 · 2곳");
        Assert.That(s.Arranging, Is.False);
        Assert.That(s.Time * 30, Is.EqualTo(42).Within(.001));
        editor.Draw("KED-Motion-Source");
        Input("Edit_position_x", "99");
        Assert.That(s.Number("position.x"), Is.EqualTo(99));
        editor.Click("배치 보기");
        Assert.That(s.Time * 30, Is.EqualTo(71).Within(.001));
        Assert.That(s.Player.Frame[s.CurrentShot.Target(s.NodeId)].World.M41, Is.EqualTo(279).Within(.001));
        editor.Click("실행 취소");
        Assert.That(s.Arranging, Is.False);
        Assert.That(s.Document.Save(), Is.EqualTo(source));
        editor.Click("다시 실행");
        Assert.That(s.Arranging, Is.True);
        Key(PhysicalKey.Space);
        window.Advance(.1);
        Assert.That(s.Time * 30, Is.EqualTo(74).Within(.001));
        Key(PhysicalKey.Space);
    }
}
