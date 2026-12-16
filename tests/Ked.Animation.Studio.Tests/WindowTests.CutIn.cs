using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;
using System.Text.Json;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void BuildFromNewTweenOnlyTheFaceAndReopenForThreeIndependentChanges()
    {
        using var directory = new WorkFolder();
        var path = Path.Combine(directory.Path, "Work.kedmotion");
        string frame, face, light;
        using (var editor = new Editor())
        {
            editor.Click("새 작업");
            var s = editor.Session;
            frame = s.NodeId;
            s.Set("size.x", 1192);
            s.Set("size.y", 304);
            var window = Motion.Node("창", Motion.Solid, 1160, 280);
            window.Rest["color.r"] = .17f;
            window.Rest["color.g"] = .14f;
            window.Rest["color.b"] = .32f;
            window.Rest["mask"] = 1;
            window.ParentId = frame;
            s.Add(window);
            using var demo = Demo.Create();
            string png = s.Pictures.Add(demo.Pictures[demo.Sprite].Png);
            s.ImportPicture(png, "얼굴.png", PictureEdit.Add);
            face = s.NodeId;
            s.Reparent(window.Id, false);
            s.SetLinks(window.Id, window.Id);
            var flash = Motion.Node("빛", Motion.Solid, 76, 550);
            flash.ParentId = window.Id;
            flash.Rest["rotation.z"] = -22;
            flash.Rest["opacity"] = .55f;
            light = flash.Id;
            s.Add(flash);
            s.AutoKey = true;
            void Pose(string node, int f, float x)
            {
                s.Select(node);
                s.Seek(f / 30d);
                s.Set("position.x", x);
            }
            Pose(frame, 0, -1500); Pose(frame, 6, 48); Pose(frame, 8, 0); Pose(frame, 42, 0); Pose(frame, 48, 1500);
            Pose(light, 0, -900); Pose(light, 8, -250); Pose(light, 15, 900);
            Pose(face, 0, -76); Pose(face, 8, 40); Pose(face, 16, -22);
            s.SaveSet("얼굴만");
            s.Seek(.4);
            editor.Window.Refresh();
            editor.Draw();
            string Rest() => JsonSerializer.Serialize(s.Document.Clips[0].Tracks.Where(t => t.Channel.Node != face));
            var untouched = Rest();
            var tween = editor.Find<TweenStrip>("Tween");
            Point At(double f) => tween.TranslatePoint(tween.At(f), editor.Window)!.Value;
            editor.Drag(At(.5), At(.75), RawInputModifiers.Shift);
            Assert.That(s.Number("position.x"), Is.EqualTo(-6.5f).Within(.01));
            Assert.That(Rest(), Is.EqualTo(untouched));
            editor.Click("실행 취소");
            Assert.That(s.Keyed, Is.False);
            editor.Click("다시 실행");
            Assert.That(s.Keyed, Is.True);
            s.Save(path);
            if (editor.Output != null) File.Copy(path, Path.Combine(editor.Output, "Studio-Work-Before.kedmotion"), true);
            editor.Draw("Studio-Work-Before");
            editor.Window.OpenProject(path);
        }
        using (var editor = new Editor())
        {
            editor.Window.OpenProject(path);
            var s = editor.Session;
            s.Seek(.4);
            s.AutoKey = false;
            string Tracks() => JsonSerializer.Serialize(s.Document.Clips[0].Tracks);
            string original = Tracks();
            var windowId = s.Document.Nodes.Single(n => n.Name == "창").Id;
            s.Select(windowId);
            s.Set("position.y", 55);
            s.Recall(s.Data.Sets.Single());
            var old = s.Player.Frame[face].World;
            s.Edit(d => s.MovePivot(d, face, new(28, 12)));
            Assert.That(s.Player.Frame[face].World, Is.EqualTo(old));
            s.Select(light);
            s.InsertLayers(face, Insertion.Behind);
            Assert.That(Tracks(), Is.EqualTo(original));
            Assert.That(s.Data.Sets.Single().Nodes.Single(), Is.EqualTo(face));
            var after = s.Document.Save();
            for (int i = 0; i < 3; ++i) s.Undo();
            Assert.That(s.Dirty, Is.False);
            for (int i = 0; i < 3; ++i) s.Undo(true);
            s.Seek(.9);
            s.Seek(.4);
            Assert.That(s.Document.Save(), Is.EqualTo(after));
            Assert.That(s.Player.Frame[face].World, Is.EqualTo(old));
            editor.Window.Refresh();
            var revised = Path.Combine(directory.Path, "Revised.kedmotion");
            s.Save(revised);
            if (editor.Output != null) File.Copy(revised, Path.Combine(editor.Output, "Studio-Work-After.kedmotion"), true);
            editor.Draw("Studio-Work-After");
            editor.Window.OpenProject(revised);
            Assert.That(editor.Session.Document.Save(), Is.EqualTo(after));
            Assert.That(editor.Session.Data.Sets.Single().Nodes.Single(), Is.EqualTo(face));
        }
    }

    private sealed class WorkFolder : IDisposable
    {
        private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("ked-cut-in");
        public string Path => folder.FullName;
        public void Dispose() => folder.Delete(true);
    }
}
