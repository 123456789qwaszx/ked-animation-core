using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture, NonParallelizable, SingleThreaded]
public sealed partial class WindowTests
{
    [OneTimeSetUp]
    public void StartAvalonia()
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
        {
            UseHeadlessDrawing = false,
            ShouldRenderOnUIThread = true
        }).SetupWithoutStarting();
    }

    private sealed class Editor : IDisposable
    {
        public string? Output { get; } = Environment.GetEnvironmentVariable("KED_CAPTURE");
        public MainWindow Window { get; } = new();
        public Session Session => Window.Session;

        public Editor()
        {
            Window.Show();
            Draw();
        }

        public void Dispose()
        {
            while (Session.CanUndo) Session.Undo();
            Window.Close();
        }

        public void Draw(string? name = null)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            using var frame = Window.CaptureRenderedFrame();
            Assert.That(frame, Is.Not.Null);
            if (name != null && Output != null)
                frame!.Save(Path.Combine(Output, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }

        public T Find<T>(string name) where T : Control =>
            Window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        public ComboBox Choice(string first) =>
            Window.GetVisualDescendants().OfType<ComboBox>().Single(c => Equals(c.Items[0], first));

        public void Drag(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseMove(from);
            Window.MouseDown(from, MouseButton.Left, modifiers);
            Window.MouseMove(to, RawInputModifiers.LeftMouseButton | modifiers);
            Window.MouseUp(to, MouseButton.Left, modifiers);
            Draw();
        }

        public void Click(string label)
        {
            var button = Window.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, label));
            var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), Window)!.Value;
            Drag(point, point);
        }

        public void CheckTween(double amount, string property, double expected)
        {
            var strip = Find<TweenStrip>("Tween");
            var point = strip.TranslatePoint(strip.At(amount), Window)!.Value;
            Window.MouseMove(point);
            Window.MouseDown(point, MouseButton.Left, RawInputModifiers.Shift);
            var preview = Session.Number(property);
            Window.MouseUp(point, MouseButton.Left, RawInputModifiers.Shift);
            Draw();
            Assert.That(Session.Number(property), Is.EqualTo(expected).Within(.001), "committed");
            Assert.That(preview, Is.EqualTo(expected).Within(.001), "preview");
            Assert.That(Session.Keys().Count(k => k.Property == property && Motion.Same(k.Time, Session.Time)), Is.EqualTo(1));
            Session.Undo();
            Assert.That(Session.Dirty, Is.False);
            Window.Refresh();
        }
    }

    [Test]
    public void EditThroughTheRenderedWindow()
    {
        using (var editor = new Editor())
        {
            var window = editor.Window;
            var s = window.Session;
            var output = editor.Output;
            Control Find(string name) => editor.Find<Control>(name);
            void Draw(string? name = null) => editor.Draw(name);
            void Drag(Point from, Point to) => editor.Drag(from, to);
            void Click(string label) => editor.Click(label);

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
            window.Width = 1440;
            window.Height = 908;
            Draw();
            Click("리그 예제");
            s = window.Session;
            Assert.That(s.Data.Guides, Has.Count.EqualTo(2));
            if (output != null)
            {
                File.WriteAllBytes(Path.Combine(output, "GoldenHour-Rig.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
                File.WriteAllBytes(Path.Combine(output, "GoldenHour-Rig.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
            }
            var strip = (TweenStrip)Find("Tween");
            Point Tween(double ratio) => strip.TranslatePoint(strip.At(ratio), window)!.Value;
            Drag(At(30, 8), At(30, 8));
            float initial = s.Number("position.y");
            window.MouseMove(Tween(.5));
            window.MouseDown(Tween(.5), MouseButton.Left);
            window.MouseMove(Tween(.25), RawInputModifiers.LeftMouseButton);
            Draw("KED-Motion-Tween");
            Assert.That(s.Number("position.y"), Is.EqualTo(-188.25).Within(.01));
            Key(PhysicalKey.Escape);
            window.MouseUp(Tween(.25), MouseButton.Left);
            Assert.That(s.Number("position.y"), Is.EqualTo(initial));
            Assert.That(s.CanUndo, Is.False);
            Drag(Tween(.25), Tween(.5));
            Assert.That(s.Number("position.y"), Is.EqualTo(-171.5).Within(.01));
            Click("실행 취소");
            void CtrlClick(string name)
            {
                var control = Find(name);
                var p = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
                window.MouseMove(p);
                window.MouseDown(p, MouseButton.Left, RawInputModifiers.Control);
                window.MouseUp(p, MouseButton.Left, RawInputModifiers.Control);
                Draw();
            }
            CtrlClick("Channel_rotation_z");
            Assert.That(s.Channels, Has.Count.EqualTo(2));
            var locator = s.Data.Guides.First(pair => pair.Value.Shape == Symbol.Cross).Key;
            CtrlClick("Node_" + locator);
            Assert.That(s.SelectedIds, Has.Count.EqualTo(2));
            Click("선택 세트");
            Draw("KED-Motion-Selection");
            Click("레이어");
            s.Select(s.Document.Nodes.Single(n => n.Name == "노을 풍경").Id);
            window.Refresh();
            Draw();
            Click("+   계층과 이미지");
            Draw("KED-Motion-Relations");
            Click("−   계층과 이미지");
            Click("변환");
            Click("+ 로케이터");
            Assert.That(s.Data.Guides, Has.Count.EqualTo(3));
            Click("실행 취소");
            Click("새 작업");
            Assert.That(window.Session.Document.Nodes, Has.Count.EqualTo(1));
            Click("전환 추가");
            Assert.That(window.Session.Number("shader.wipe"), Is.EqualTo(1));
            Click("실행 취소");
        }
    }
}
