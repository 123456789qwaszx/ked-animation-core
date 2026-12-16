using Ked.Animation.Authoring;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void ClickingOneKeyAfterSelectingThePoseNarrowsTheNextRetime()
    {
        using var editor = new Editor();
        var s = editor.Session;
        var strip = editor.Find<Timeline>("Timeline");
        Point At(string row) => strip.TranslatePoint(strip.At(.8, strip.RowY(row)), editor.Window)!.Value;
        editor.Drag(At(""), At(""));
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        editor.Drag(At("position.y"), At("position.y"));
        Assert.That(s.Selection.Count, Is.EqualTo(1));
        editor.Click("+1 f");
        editor.Click("+1 f");
        Assert.That(s.Keys().Single(k => Motion.Same(k.Time, 26d / 30)).Property, Is.EqualTo("position.y"));
        Assert.That(s.Keys().Count(k => Motion.Same(k.Time, .8)), Is.EqualTo(3));
    }

    [Test]
    public void CompareOriginalWithCroppedPngInTheDialogAndExportTheRevisedExample()
    {
        using var editor = new Editor();
        editor.Click("컷인 예제");
        editor.Click("착지 예제 열기");
        var s = editor.Session;
        Assert.That(s.Document.Clips[0].Name, Is.EqualTo("착지 컷인"));
        var crop = Demo.Portrait(true);
        if (editor.Output is { } output)
        {
            File.WriteAllBytes(Path.Combine(output, "Landing.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(output, "Landing-Crop.png"), crop);
            File.WriteAllBytes(Path.Combine(output, "Landing-Source.png"), Demo.Portrait(false));
        }
        editor.Click("원본 편집 · 2곳");
        var id = s.Data.Arrangement!.Slot;
        s.Select(id);
        var token = s.Sprite;
        var dialog = editor.Window.ArtworkReview(token, s.Pictures.Add(crop), "Landing-Crop.png", false);
        var result = dialog.ShowDialog<Artwork?>(editor.Window);
        void Render()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Render();
        T Find<T>(string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
        Find<TextBox>("NewX").Text = "850";
        Render();
        var apply = Find<Button>("ConfirmArt");
        Assert.That(apply.IsEnabled, Is.False);
        Find<TextBox>("NewX").Text = "260";
        Find<TextBox>("NewY").Text = "250";
        Render();
        Assert.That(apply.IsEnabled, Is.True);
        if (editor.Output != null)
        {
            using var frame = dialog.CaptureRenderedFrame();
            frame!.Save(Path.Combine(editor.Output, "KED-Motion-Registration.png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        }
        var p = apply.TranslatePoint(new Point(20, 15), dialog)!.Value;
        dialog.MouseMove(p);
        dialog.MouseDown(p, MouseButton.Left);
        dialog.MouseUp(p, MouseButton.Left);
        editor.Draw();
        Assert.That(result.IsCompletedSuccessfully, Is.True);
        s.UpdateArtwork(token, result.Result!);
        Assert.That(s.SourceOf(token).Left, Is.EqualTo(140));
        editor.Window.Refresh();
        editor.Draw();
        editor.Click("레이어");
        editor.Draw("KED-Motion-Registered");
        Assert.That(s.Selection, Is.Empty);
        s.SelectChannel("position.y", false);
        var landing = s.Keys().Single(k => k.Property == "position.y" && Motion.Same(k.Time, .8));
        var untouched = s.Keys().Where(k => k.Id != landing.Id).ToHashSet();
        s.SelectKeys([landing.Id]);
        editor.Window.Refresh();
        editor.Draw();
        editor.Click("+1 f");
        editor.Click("+1 f");
        Assert.That(s.Keys().Single(k => k.Id == landing.Id).Time, Is.EqualTo(26d / 30).Within(1e-8));
        Assert.That(s.Keys().Where(k => k.Id != landing.Id).ToHashSet().SetEquals(untouched), Is.True);
        Assert.That(s.Document.Clips[0].Markers.Single(m => m.Name == "flash").Time, Is.EqualTo(.8));
        Assert.That(s.Document.Clips[0].Tracks.Single(t => t.Channel.Property == "opacity").Curve!.Keys.Any(k => k.Input == .8), Is.True);
        s.ShowArrangement();
        editor.Window.Refresh();
        editor.Draw("KED-Motion-Landing");
        if (editor.Output is { } folder)
        {
            File.WriteAllBytes(Path.Combine(folder, "Landing-Revised.kedmotion"), MotionFile.Save(s.Document, s.Pictures, s.Data));
            File.WriteAllBytes(Path.Combine(folder, "Landing-Revised.motion.json"), MotionFile.Export(s.Document, s.Pictures, s.Data));
        }
    }

    [Test]
    public void DisplayTreeDragSearchAndSoloLeaveTheTransformParentAndClipAlone()
    {
        using var editor = new Editor();
        editor.Click("컷인 예제");
        editor.Click("착지 예제 열기");
        editor.Click("원본 편집 · 2곳");
        editor.Click("레이어");
        var s = editor.Session;
        var id = s.NodeId;
        var parent = s.Selected.ParentId;
        var link = s.Data.Links[id];
        var flash = s.Document.Nodes.Single(n => n.Name == "섬광").Id;
        var grip = editor.Find<Border>("Grip_" + id);
        var target = editor.Find<Border>("Grip_" + flash);
        editor.Drag(grip.TranslatePoint(new Point(6, 12), editor.Window)!.Value,
            target.TranslatePoint(new Point(6, 4), editor.Window)!.Value);
        Assert.That(s.Document.Nodes[^1].Id, Is.EqualTo(id));
        Assert.That(s.Selected.ParentId, Is.EqualTo(parent));
        Assert.That(s.Data.Links[id], Is.EqualTo(link));
        editor.Click("폴더");
        var folder = s.NodeId;
        Assert.That(s.Data.Links[id], Is.EqualTo(link with { Group = folder }));
        Assert.That(s.Document.Nodes.Single(n => n.Id == id).ParentId, Is.EqualTo(parent));
        editor.Click("단독");
        Assert.That(s.Solo, Is.EqualTo(folder));
        var filter = editor.Find<TextBox>("LayerSearch");
        filter.Text = "얼굴";
        editor.Draw();
        Assert.That(editor.Window.GetVisualDescendants().Count(c => c.Name?.StartsWith("Grip_") == true), Is.EqualTo(2));
        editor.Click("해제");
        Assert.That(s.Solo, Is.Null);
        editor.Click("실행 취소");
        Assert.That(s.Data.Links[id], Is.EqualTo(link));
    }

    [Test]
    public void PinnedCurveKeepsItsPreviousShapeWhileEditingOnlyOneHandle()
    {
        using var editor = new Editor();
        editor.Click("컷인 예제");
        editor.Click("착지 예제 열기");
        editor.Click("원본 편집 · 2곳");
        var s = editor.Session;
        var win = editor.Window;
        var graph = editor.Find<Timeline>("Timeline");
        void Choose(string property, bool extend)
        {
            var row = editor.Find<Button>("Channel_" + property);
            var point = row.TranslatePoint(new Point(18, 12), win)!.Value;
            editor.Drag(point, point, extend ? RawInputModifiers.Control : RawInputModifiers.None);
        }
        void Type(string field, string value)
        {
            var box = editor.Find<TextBox>(field);
            Assert.That(box.IsEnabled, Is.True, field);
            box.Focus();
            box.Text = value;
            win.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            win.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            editor.Draw();
        }
        Choose("rotation_z", false);
        Choose("position_y", true);
        Assert.That(s.Channels, Is.EquivalentTo(new[] { "position.y", "rotation.z" }));
        var pt = graph.TranslatePoint(graph.At(.8, graph.RowY("position.y")), win)!.Value;
        editor.Drag(pt, pt);
        Assert.That(s.Selection.Count, Is.EqualTo(1));
        editor.Click("곡선");
        editor.Click("곡선 비교");
        Assert.That(graph.Comparisons().Select(t => t.Channel.Property), Is.EqualTo(new[] { "rotation.z" }));
        editor.Click("기준 고정");
        var old = s.Document.Save();
        var reference = graph.Reference!.Curve;
        var at23 = reference.Evaluate(23d / 30);
        var rotation = s.Document.Track(s.NodeId, "rotation.z")!.Curve!.Build().Evaluate(23d / 30);
        var outgoing = s.Key!.OutMode;
        Type("InSlope", "-640");
        Type("InWeight", "0.48");
        Assert.That(s.Key!.InSlope, Is.EqualTo(-640));
        Assert.That(s.Key.InWeight, Is.EqualTo(.48));
        Assert.That(s.Key.OutMode, Is.EqualTo(outgoing));
        Assert.That(s.Key.OutWeight, Is.EqualTo(1d / 3));
        Assert.That(s.Key.Value, Is.EqualTo(-55));
        Assert.That(s.Track!.Curve!.Build().Evaluate(23d / 30), Is.Not.EqualTo(at23));
        Assert.That(graph.Reference!.Curve.Evaluate(23d / 30), Is.EqualTo(at23));
        Assert.That(s.Document.Track(s.NodeId, "rotation.z")!.Curve!.Build().Evaluate(23d / 30), Is.EqualTo(rotation));
        editor.Click("전체");
        editor.Draw("KED-Motion-CurveTools");
        Type("InWeight", "1.5");
        Assert.That(s.Key.InWeight, Is.EqualTo(.48));
        editor.Click("실행 취소");
        editor.Click("실행 취소");
        Assert.That(s.Document.Save(), Is.EqualTo(old));
        editor.Click("기준 해제");
        Assert.That(graph.Reference, Is.Null);
    }
}
