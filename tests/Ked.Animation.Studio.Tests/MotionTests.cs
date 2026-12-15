using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class MotionTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void PreviewMatchesSavedAndExportedMotionAtEveryFrameInReverseOrder(bool edited)
    {
        using var source = Demo.Create();
        if (edited)
        {
            void MoveAt(int frame, int offset)
            {
                source.SelectKeys(source.Keys().Where(k => Motion.Same(k.Time, source.Document.Seconds(frame))).Select(k => k.Id));
                source.Edit(d => source.Adjust(d, source.Document.Seconds(offset)));
                var snapshot = source.Document.Save();
                source.Undo();
                source.Undo(true);
                Assert.That(source.Document.Save(), Is.EqualTo(snapshot));
            }

            MoveAt(24, 5);
            MoveAt(38, 4);
            var mask = source.Document.Nodes.Single(n => n.Name == "컷인 창");
            source.Locked.Add(mask.Id);
            source.Select(source.Document.Nodes.Single(n => n.ParentId == mask.Id).Id);
            source.Translate(50, 15);
            source.Edit(d => source.Transform(d, new Dictionary<string, float> { { "scale.x", 1.12f }, { "scale.y", 1.12f } }));
            source.Select(source.Document.Nodes.Single(n => n.Rest.ContainsKey("shader.wipe")).Id);
            source.LinkMarkers = true;
            MoveAt(103, 5);
            Assert.That(source.Warning, Is.Null);
        }
        byte[] bytes = MotionFile.Save(source.Document, source.Pictures);
        var (reopened, pictures, _) = MotionFile.Read(bytes);
        using var restored = new Session(reopened, pictures);
        Assert.That(reopened.Save(), Is.EqualTo(source.Document.Save()));
        using var json = JsonDocument.Parse(MotionFile.Export(reopened, pictures));
        var file = json.RootElement;
        Assert.That(file.GetProperty("format").GetString(), Is.EqualTo("ked-motion/1"));
        using var exported = new PictureBank();
        foreach (var image in file.GetProperty("images").EnumerateArray())
            Assert.That(exported.Add(image.GetProperty("png").GetBytesFromBase64()), Is.EqualTo(image.GetProperty("id").GetString()));
        var runtime = AnimationJson.Deserialize(file.GetProperty("animation").GetString()!);
        var frame = runtime.Rig.CreateFrame();
        var sprites = new HashSet<string>();
        for (int i = 120; i >= 0; i--)
        {
            double time = reopened.Seconds(i);
            runtime.Evaluate(time, frame);
            restored.Seek(time);
            source.Seek(time);
            foreach (var n in reopened.Nodes)
            {
                Assert.That(frame[n.Id].World, Is.EqualTo(source.Player.Frame[n.Id].World));
                Assert.That(frame[n.Id].WorldOpacity, Is.EqualTo(restored.Player.Frame[n.Id].WorldOpacity));
            }
            foreach (var pair in frame.Pose)
            {
                Assert.That(pair.Value, Is.EqualTo(source.Player.Frame.Pose[pair.Key]));
                if (pair.Key.Property == "sprite" && pair.Value.Token != Motion.Solid)
                {
                    sprites.Add(pair.Value.Token);
                    Assert.That(exported[pair.Value.Token].Bitmap.Width, Is.Positive);
                }
            }
        }
        Assert.That(sprites.Count, Is.EqualTo(5));
        var hits = new List<MarkerHit>();
        runtime.CollectMarkers(0, 4, hits);
        Assert.That(hits.Select(h => h.Marker.Name), Is.EqualTo(new[] { "covered", "release", "end" }));
    }

    [Test]
    public void AutoKeyAndUndoHaveOneBoundaryPerDrag()
    {
        using var s = new Session(Motion.New(), new());
        s.Translate(40, 10);
        Assert.That(s.Document.Clips[0].Tracks, Is.Empty);
        s.Seek(1);
        s.AutoKey = true;
        s.Translate(90, 80);
        s.Seek(0);
        Assert.That(s.Number("position.x"), Is.EqualTo(40));
        s.Seek(1);
        Assert.That(s.Number("position.y"), Is.EqualTo(80));
        s.Undo();
        Assert.That(s.Document.Clips[0].Tracks, Is.Empty);
        s.Undo(true);
        Assert.That(s.Number("position.x"), Is.EqualTo(90));
        s.AutoKey = false;
        s.Seek(.5);
        s.PutKey("position.x");
        Assert.That(s.Key!.Value, Is.EqualTo(65));
        s.AutoKey = true;
        s.Set("position.x", 42f);
        s.PutKey("position.x");
        Assert.That(s.Key!.Value, Is.EqualTo(42));
        s.PutKey("position.x");
        s.DeleteKeys();
        Assert.That(s.Number("position.x"), Is.EqualTo(65).Within(1e-4));
    }

    [Test]
    public void InvalidDragOrTrimDoesNotChangeTheDocument()
    {
        using var s = Demo.Create();
        string before = s.Document.Save();
        s.PutKey(s.Property);
        string id = s.Key!.Id;
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.MoveKey(d.Track(s.NodeId, s.Property)!, id, 0)));
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.SetLength(d, 1)));
        Assert.Throws<ArgumentException>(() => s.Edit(d => d.Nodes[1].ParentId = s.NodeId));
        Assert.Throws<InvalidOperationException>(() => s.Edit(d => Motion.RemoveNode(d, s.Selected.ParentId!)));
        Assert.That(s.CanUndo || s.Dirty, Is.False);
        Assert.That(s.Document.Save(), Is.EqualTo(before));
    }

    [Test]
    public void SavedStateAndImagesSurviveUndo()
    {
        using var s = Demo.Create();
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".kedmotion");
        try
        {
            string token = s.Sprite;
            s.Set("sprite", "");
            s.Save(path);
            Assert.That(s.Dirty, Is.False);
            s.Undo();
            Assert.That(s.Sprite, Is.EqualTo(token));
            Assert.That(s.Dirty, Is.True);
            Assert.That(s.Pictures[token].Png, Is.Not.Empty);
            s.Undo(true);
            Assert.That(s.Dirty, Is.False);
            var (d, bank, _) = MotionFile.Read(File.ReadAllBytes(path));
            using var other = new Session(d, bank);
            other.Select(s.NodeId);
            other.Seek(s.Time);
            Assert.That(other.Sprite, Is.Empty);
        }
        finally { File.Delete(path); }
    }

    [Test]
    public void CorruptPngAndExecutionFilesCannotBecomeEditableProjects()
    {
        using var s = Demo.Create();
        Assert.Throws<InvalidDataException>(() => s.Pictures.Add([0, 1, 2]));
        Assert.Throws<InvalidDataException>(() => MotionFile.Read(MotionFile.Export(s.Document, s.Pictures)));
        var doc = System.Text.Json.Nodes.JsonNode.Parse(MotionFile.Save(s.Document, s.Pictures))!;
        doc["images"]![0]!["id"] = "swap";
        Assert.Throws<InvalidDataException>(() => MotionFile.Read(JsonSerializer.SerializeToUtf8Bytes(doc)));
    }

    [Test]
    public void StaticGroupAndSolidProjectNeedsNoPngFiles()
    {
        using var s = new Session(Motion.New(), new());
        string child = s.NodeId;
        s.Add(Motion.Node("마스크"));
        s.Edit(d => d.Nodes[0].ParentId = s.NodeId);
        s.Set("opacity", .4f);
        s.Set("mask", 1f);
        s.Edit(d => Motion.SetLength(d, 2));
        var (d, bank, _) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures));
        using var reopened = new Session(d, bank);
        Assert.That(reopened.Duration, Is.EqualTo(2));
        Assert.That(reopened.Player.Frame[child].WorldOpacity, Is.EqualTo(.4f));
        using var json = JsonDocument.Parse(MotionFile.Export(d, bank));
        Assert.That(json.RootElement.GetProperty("images").GetArrayLength(), Is.Zero);
    }
}
