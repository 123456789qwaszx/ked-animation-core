using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture, NonParallelizable]
public sealed class WindowTests
{
    [Test]
    public void EditThroughTheRenderedWindow()
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
        {
            UseHeadlessDrawing = false,
            ShouldRenderOnUIThread = true
        }).SetupWithoutStarting();
        var window = new MainWindow();
        window.Show();
        var s = window.Session;
        var output = Environment.GetEnvironmentVariable("KED_CAPTURE");
        Control Find(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
        void Draw(string? name = null)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using var frame = window.CaptureRenderedFrame();
            Assert.That(frame, Is.Not.Null);
            if (name != null && output != null) frame!.Save(Path.Combine(output, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        void Drag(Point a, Point b)
        {
            window.MouseMove(a);
            window.MouseDown(a, MouseButton.Left);
            window.MouseMove(b, RawInputModifiers.LeftMouseButton);
            window.MouseUp(b, MouseButton.Left);
            Draw();
        }
        void Click(string label)
        {
            var button = window.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, label));
            var p = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            Drag(p, p);
        }
        try
        {
            Draw("KED-Motion-Studio");
            var stage = Find("Stage");
            var sheet = Find("Timeline");
            if (output != null)
            {
                File.WriteAllBytes(Path.Combine(output, "GoldenHour.kedmotion"), MotionFile.Save(s.Document, s.Pictures));
                File.WriteAllBytes(Path.Combine(output, "GoldenHour.motion.json"), MotionFile.Export(s.Document, s.Pictures));
            }
            var w = stage.Bounds.Width;
            var h = stage.Bounds.Height;
            var world = s.Player.Frame[s.NodeId].World.Translation;
            var scale = Math.Min((w - 36) / 1600, (h - 28) / 900);
            var from = stage.TranslatePoint(new Point(w / 2 + world.X * scale, h / 2 - world.Y * scale), window)!.Value;
            string node = s.NodeId;
            Drag(from, from + new Vector(26, -18));
            Assert.That(s.NodeId, Is.EqualTo(node));
            Assert.That(s.Player.Frame[node].World.M41, Is.EqualTo(world.X + 26 / scale).Within(.1));
            Assert.That(s.Player.Frame[node].World.M42, Is.EqualTo(world.Y + 18 / scale).Within(.1));
            Click("실행 취소");
            Assert.That(s.Player.Frame[node].World.Translation, Is.EqualTo(world));
            Assert.That(s.CanUndo, Is.False);

            Point At(int frame, double y) => sheet.TranslatePoint(new Point(168 + (sheet.Bounds.Width - 196) * frame / 120, y), window)!.Value;
            Drag(At(24, 111), At(29, 111));
            Assert.That(s.Time, Is.EqualTo(29d / 30).Within(.0001));
            Assert.That(s.Key, Is.Not.Null);
            Click("실행 취소");
            Drag(At(24, 8), At(24, 8));
            Click("곡선");
            Assert.That(((Timeline)sheet).Graph, Is.True);
            Draw("KED-Motion-Curve");
            var y = 54 + 87d / 257 * (sheet.Bounds.Height - 76);
            var handle = At(29, y);
            Drag(handle, At(32, y - 18));
            Assert.That(s.Key!.OutMode, Is.EqualTo(Authoring.TangentMode.Manual));
            Assert.That(s.Key.OutWeight, Is.EqualTo(.5).Within(.02));
            Assert.That(s.Key.OutSlope, Is.Positive);
            Click("실행 취소");
            var xField = (TextBox)Find("Edit_position_x");
            xField.Focus();
            xField.Text = "625";
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Draw();
            Assert.That(s.Number("position.x"), Is.EqualTo(625));
            Click("실행 취소");
            Assert.That(s.Number("position.x"), Is.EqualTo(510));
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.That(s.Player.Playing, Is.True);
            window.Advance(.2);
            Assert.That(s.Time, Is.EqualTo(1).Within(.001));
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.That(s.Player.Playing, Is.False);
            window.Width = 1100;
            window.Height = 705;
            Draw("compact");
            Click("새 작업");
            Assert.That(window.Session.Document.Nodes, Has.Count.EqualTo(1));
            Click("전환 추가");
            Assert.That(window.Session.Number("shader.wipe"), Is.EqualTo(1));
            Click("실행 취소");
        }
        finally
        {
            while (window.Session.CanUndo) window.Session.Undo();
            window.Close();
        }
    }
}
