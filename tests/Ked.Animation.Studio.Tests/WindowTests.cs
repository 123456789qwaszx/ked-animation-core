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
            var stage = (Stage)Find("Stage");
            var sheet = (Timeline)Find("Timeline");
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

            void Key(PhysicalKey code, RawInputModifiers modifiers = RawInputModifiers.None)
            {
                window.KeyPressQwerty(code, modifiers);
                window.KeyReleaseQwerty(code, modifiers);
                Draw();
            }
            Point Screen(Point p) => stage.TranslatePoint(p, window)!.Value;
            Point Handle(Stage.Tool tool) => Screen(stage.HandleAt(tool));
            var corner = Handle(Stage.Tool.Scale);
            Drag(corner, corner + new Vector(-18, -21));
            Assert.That(s.NodeId, Is.EqualTo(node));
            Assert.That(s.Number("scale.x"), Is.GreaterThan(1));
            Assert.That(s.Number("scale.x"), Is.EqualTo(s.Number("scale.y")));
            Click("실행 취소");
            var knob = Handle(Stage.Tool.Rotate);
            Drag(knob, knob + new Vector(20, 0));
            Assert.That(s.Number("rotation.z"), Is.LessThan(-10));
            Click("실행 취소");
            Click("피벗");
            var pivot = Handle(Stage.Tool.Pivot);
            Drag(pivot, pivot + new Vector(1, 27));
            Assert.That(s.Number("pivot.y"), Is.LessThan(0));
            Assert.That(s.Player.Frame[node].World.M41, Is.EqualTo(world.X).Within(.01));
            Assert.That(s.Player.Frame[node].World.M42, Is.EqualTo(world.Y).Within(.01));
            Click("실행 취소");
            Click("피벗");

            Point At(double frame, double y) => sheet.TranslatePoint(sheet.At(frame / 30, y), window)!.Value;
            Point On(double frame, string property) => At(frame, sheet.RowY(property));
            var a = On(24, "position.y");
            var b = On(29, "position.y");
            window.MouseMove(a);
            window.MouseDown(a, MouseButton.Left);
            window.MouseMove(b, RawInputModifiers.LeftMouseButton);
            Draw();
            Assert.That(s.Previewing, Is.True);
            Assert.That(s.CanUndo, Is.False);
            window.MouseMove(a, RawInputModifiers.LeftMouseButton);
            window.MouseUp(a, MouseButton.Left);
            Draw();
            Assert.That(s.Previewing || s.CanUndo, Is.False);
            window.MouseDown(a, MouseButton.Left);
            window.MouseMove(b, RawInputModifiers.LeftMouseButton);
            Key(PhysicalKey.Escape);
            window.MouseUp(b, MouseButton.Left);
            Assert.That(s.Previewing || s.CanUndo, Is.False);
            Key(PhysicalKey.Escape);
            Drag(At(24, 8), At(24, 8));
            Key(PhysicalKey.Delete);
            Assert.That(s.CanUndo, Is.False);
            Key(PhysicalKey.K);
            Assert.That(s.CanUndo, Is.False);
            Drag(On(24, ""), On(29, ""));
            Assert.That(s.Keys().Count(k => Motion.Same(k.Time, 29d / 30)), Is.EqualTo(4));
            Assert.That(s.Time, Is.EqualTo(.8));
            Key(PhysicalKey.Z, RawInputModifiers.Control);
            Assert.That(s.CanUndo, Is.False);
            Drag(On(38, "sprite"), On(42, "sprite"));
            s.Seek(40d / 30);
            Assert.That(s.Sprite, Is.EqualTo(s.Track!.Keys[1].Value.Token));
            Click("실행 취소");
            Drag(a, a);
            Assert.That(s.Key, Is.Not.Null);
            Click("곡선");
            Assert.That(sheet.Graph, Is.True);
            Drag(At(30, 8), At(30, 8));
            Assert.That(s.Time, Is.EqualTo(1));
            Assert.That(s.Key!.Input, Is.EqualTo(.8));
            Draw("KED-Motion-Curve");
            var handle = sheet.TranslatePoint(sheet.HandlePoint(Authoring.Handle.Out), window)!.Value;
            var endpoint = new Point(At(32, 8).X, handle.Y - 18);
            float baseline = s.Number("position.y");
            window.MouseMove(handle);
            window.MouseDown(handle, MouseButton.Left);
            window.MouseMove(endpoint, RawInputModifiers.LeftMouseButton);
            Draw();
            Assert.That(s.Number("position.y"), Is.Not.EqualTo(baseline));
            window.MouseUp(endpoint, MouseButton.Left);
            Draw();
            Assert.That(s.Key!.OutMode, Is.EqualTo(Authoring.TangentMode.Manual));
            Assert.That(s.Key.OutWeight, Is.EqualTo(.5).Within(.02));
            Assert.That(s.Key.OutSlope, Is.Positive);
            Click("실행 취소");
            Drag(At(24, 8), At(24, 8));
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
            s.SetRange(.6, 1);
            s.Seek(.8);
            Key(PhysicalKey.Space);
            window.Advance(.3);
            Assert.That(s.Time, Is.EqualTo(.7).Within(1e-6));
            Key(PhysicalKey.Space);
            Click("곡선 비교");
            Click("잔상");
            Click("궤적");
            Draw("guides");
            window.Width = 1100;
            window.Height = 705;
            Draw("compact");
            Click("키 시트");
            Click("잔상");
            Click("궤적");
            Draw("compact-sheet");
            Assert.That(sheet.RowY("sprite"), Is.LessThan(sheet.Bounds.Height));
            Assert.That(sheet.RowY("rotation.z"), Is.LessThan(sheet.Bounds.Height));
            var mask = s.Document.Nodes.Single(n => n.Name == "컷인 창");
            var child = s.Document.Nodes.Single(n => n.ParentId == mask.Id);
            s.Locked.Add(mask.Id);
            s.Select(child.Id);
            window.Refresh();
            Draw();
            var center = Screen(new Point(stage.Bounds.Width / 2, stage.Bounds.Height / 2));
            var lockedWorld = s.Player.Frame[mask.Id].World;
            Drag(center, center + new Vector(15, 10));
            Assert.That(s.NodeId, Is.EqualTo(child.Id));
            Assert.That(s.Player.Frame[mask.Id].World, Is.EqualTo(lockedWorld));
            var scaleHandle = Handle(Stage.Tool.Scale);
            Drag(scaleHandle, scaleHandle + new Vector(-10, -10));
            Assert.That(s.Number("scale.x"), Is.GreaterThan(1));
            Assert.That(s.Player.Frame[mask.Id].World, Is.EqualTo(lockedWorld));
            Draw("cutin");
            Click("실행 취소");
            Click("실행 취소");
            Assert.That(s.CanUndo, Is.False);
            s.Select(s.Document.Nodes.Single(n => n.Rest.ContainsKey("shader.wipe")).Id);
            s.Property = "shader.wipe";
            s.SetRange(0, 4);
            s.Seek(103d / 30);
            window.Refresh();
            Draw();
            Drag(On(103, "shader.wipe"), On(108, "shader.wipe"));
            Assert.That(s.Warning, Does.Contain("103"));
            Draw("KED-Motion-Wipe");
            Click("실행 취소");
            Click("마커 연동");
            Drag(On(103, "shader.wipe"), On(108, "shader.wipe"));
            Assert.That(s.Warning, Is.Null);
            Assert.That(s.Document.Clips[0].Markers.Single(m => m.Name == "covered").Time * 30, Is.EqualTo(108).Within(.001));
            Click("실행 취소");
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
