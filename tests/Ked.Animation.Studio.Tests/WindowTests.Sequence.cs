using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void ThreeLanesAndTheScreenTrackRespondToTrimsAndMarkerDrags()
    {
        using var editor = new Editor();
        var window = editor.Window;
        void Input(string name, string value)
        {
            var box = editor.Find<TextBox>(name);
            box.Focus();
            box.Text = value;
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            editor.Draw();
        }
        editor.Click("컷인 예제");
        editor.Click("배치 복제");
        Assert.That(editor.Session.Data.Arrangement!.Shots, Has.Length.EqualTo(3));
        editor.Click("실행 취소");
        Assert.That(editor.Session.Data.Arrangement!.Shots, Has.Length.EqualTo(2));
        editor.Click("편집 예제");
        var s = editor.Session;
        Assert.That(s.Data.Arrangement!.Shots.Length, Is.EqualTo(3));
        var original = s.Document.Save();
        var strip = editor.Find<PlacementTimeline>("PlacementTimeline");
        Point At(double f, int row) => strip.TranslatePoint(strip.At(f, row), window)!.Value;
        editor.Draw("KED-Motion-Sequence");
        if (editor.Output is { } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, "Sequence.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(folder, "Sequence.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(folder, "Screen-Wipe24.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data, screenOnly: true));
            var flash = StudioData.Parse(s.Data.Save());
            flash.Arrangement = flash.Arrangement! with { Screen = flash.Arrangement.Screen! with { Mode = ScreenMode.Flash, Color = "#FFCD8A" } };
            File.WriteAllBytes(Path.Combine(folder, "Screen-Flash24.motion.json"), MotionFile.Export(s.Document, s.Pictures, flash, screenOnly: true));
        }

        editor.Drag(At(36, 2), At(40, 2));
        Assert.That((s.CurrentShot.Start, s.CurrentShot.TrimIn, s.CurrentShot.Length), Is.EqualTo((40, 4, 68)));
        editor.Drag(At(108, 2), At(103, 2), RawInputModifiers.Control);
        Assert.That((s.CurrentShot.TrimOut, s.CurrentShot.FullLength), Is.EqualTo((5, 72)));
        editor.Click("실행 취소");
        editor.Click("실행 취소");
        editor.Click("전체 비례");
        Input("ShotLength", "12");
        Assert.That((s.CurrentShot.Length, s.CurrentShot.Uniform), Is.EqualTo((12, true)));
        editor.Click("실행 취소");
        editor.Click("실행 취소");
        editor.Click("배치 복제");
        Assert.That(s.Data.Arrangement.Shots.Length, Is.EqualTo(4));
        editor.Click("실행 취소");
        Assert.That(s.Data.Arrangement.Shots.Length, Is.EqualTo(3));

        editor.Click("화면 트랙");
        Input("ShotFrame", "5");
        editor.Draw("KED-Motion-Transition");
        foreach (var f in new[] { 8, 11, 12, 16, 20, 24 })
        {
            s.Seek(f / 30d);
            window.Sample();
            editor.Draw($"Sequence-{f:00}f");
        }
        editor.Drag(At(12, 3), At(16, 3));
        Assert.That(s.Data.Arrangement.Screen!.Cut, Is.EqualTo(16));
        Assert.Throws<InvalidDataException>(() => MotionFile.Export(s.Document, s.Pictures, s.Data));
        editor.Click("중앙으로 복원");
        Assert.That(s.Data.Arrangement.Screen!.Cut, Is.EqualTo(12));
        editor.Drag(At(3, 3), At(8, 3));
        Assert.That(s.Data.Arrangement.Screen!.Cut, Is.EqualTo(17));
        editor.Click("마커 연동");
        Input("ScreenStart", "6");
        Assert.That(s.Data.Arrangement.Screen!.Cut, Is.EqualTo(17));
        Assert.That(s.Data.Arrangement.Screen!.Warning, Is.Null);
        editor.Choice("가림 전환").SelectedIndex = 1;
        editor.Draw();
        Assert.That(s.Data.Arrangement.Screen.Mode, Is.EqualTo(ScreenMode.Flash));
        Assert.That(s.Document.Save(), Is.EqualTo(original));
        editor.Click("배치 속성");
        editor.Click("원본 편집 · 3곳");
        Assert.That(s.Arranging, Is.False);
    }
}
