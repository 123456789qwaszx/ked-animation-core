using System.Numerics;
using System.Text;
using System.Text.Json;
using Ked.Animation.Core;
using NUnit.Framework;
using SkiaSharp;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed class ArtworkTests
{
    [Test]
    public void RegisteredCropPreservesEyesKeysLocatorAndTheOtherShot()
    {
        using var s = Demo.Landing();
        var pair = s.Data.Arrangement!;
        var face = pair.Slot;
        var a = pair.Shots[0];
        var b = pair.Shots[1];
        var before = s.Document.Save();
        var token = s.ShotPicture;
        var src = s.SourceOf(token);
        var colour = s.Bitmap(token).GetPixel(400, 300);
        var crop = s.Pictures.Add(Demo.Portrait(true));
        var changed = src.Revise(s.Pictures, crop, "ref/new.png", 400, 300, 260, 250);
        Assert.That((changed.Left, changed.Top), Is.EqualTo((140, 50)));
        Vector3 Eye(Artwork art) => Vector3.Transform(new Vector3(art.Left + art.RegisterX - 400,
            240 - art.Top - art.RegisterY, 0), s.Player.Frame[a.Target(face)].World);
        var eyes = Enumerable.Range(0, 48).Select(f => { s.Seek(f / 30d); return Eye(src); }).ToArray();
        s.Seek(20d / 30);
        Assert.Throws<InvalidOperationException>(() => s.UpdateArtwork(token, changed));
        s.ShowSource();
        s.UpdateArtwork(token, changed);
        Assert.That(s.Data.Guides.Count, Is.EqualTo(1));
        Assert.That(s.Sprite, Is.EqualTo(token));
        Assert.That(s.SourceOf(token).Version, Is.EqualTo(2));
        Assert.That(s.Document.Save(), Is.EqualTo(before));
        Assert.That(s.Bitmap(token).GetPixel(400, 300), Is.EqualTo(colour));
        Assert.That(s.Bitmap(token).GetPixel(0, 0).Alpha, Is.Zero);
        Assert.NotNull(s.Bitmap(token));
        s.ShowArrangement();
        for (int f = 47; f >= 0; f--)
        {
            s.Seek(f / 30d);
            Assert.That(Vector3.Distance(Eye(changed), eyes[f]), Is.LessThan(.01f));
            Assert.That(s.Player.Frame.Pose[new(b.Target(face), "sprite")].Token, Is.EqualTo(b.Picture));
        }
        s.Undo();
        Assert.That(s.SourceOf(token), Is.EqualTo(src));
        Assert.That(s.Arranging, Is.False);
        s.Undo(true);
        Assert.That(s.SourceOf(token), Is.EqualTo(changed));
        var raw = MotionFile.Save(s.Document, s.Pictures, s.Data);
        Assert.That(Encoding.UTF8.GetString(raw), Does.Contain("ked-motion-project/4"));
        var (doc, bank, data) = MotionFile.Read(raw);
        using var loaded = new Session(doc, bank, data: data);
        Assert.That(loaded.SourceOf(token), Is.EqualTo(changed));
        Assert.That(bank[crop].Bitmap.Width, Is.EqualTo(660));
        var output = MotionFile.Export(doc, bank, data);
        Assert.That(Encoding.UTF8.GetString(output), Does.Not.Contain("new.png"));
        using var json = JsonDocument.Parse(output);
        var img = json.RootElement.GetProperty("images").EnumerateArray().Single(e => e.GetProperty("id").GetString() == token);
        using var png = SKBitmap.Decode(img.GetProperty("png").GetBytesFromBase64());
        Assert.That((png.Width, png.Height), Is.EqualTo((800, 480)));
        Assert.That(png.GetPixel(400, 300), Is.EqualTo(colour));
        Assert.That(png.GetPixel(230, 208), Is.EqualTo(SKColor.Parse("#FFE487")));
    }

    [Test]
    public void SeparateImportsOfTheSameBytesCanBeIndependentlyRevisedAndRelinked()
    {
        using var s = new Session(Motion.New(), new());
        var hash = s.Pictures.Add(Demo.Portrait(false));
        s.ImportPicture(hash, "one.png", PictureEdit.Add);
        var first = s.Sprite;
        s.ImportPicture(hash, "two.png", PictureEdit.Add);
        var second = s.Sprite;
        Assert.That(second, Is.Not.EqualTo(first));
        var src = s.SourceOf(first);
        var crop = s.Pictures.Add(Demo.Portrait(true));
        Assert.Throws<InvalidDataException>(() => src.Revise(s.Pictures, crop, "", 50, 50, 260, 250));
        Assert.Throws<InvalidOperationException>(() => src.Relink(crop, "new.png"));
        var moved = src.Relink(hash, "elsewhere.png");
        s.UpdateArtwork(first, moved);
        Assert.That(s.SourceOf(first).Version, Is.EqualTo(1));
        s.UpdateArtwork(first, moved.Revise(s.Pictures, crop, "new.png", 400, 300, 260, 250));
        Assert.That(s.SourceOf(first).Hash, Is.EqualTo(crop));
        Assert.That(s.SourceOf(second).Hash, Is.EqualTo(hash));
        s.AutoKey = false;
        s.Seek(.5);
        s.ApplyPicture(first, PictureEdit.Key);
        s.Seek(1);
        s.ApplyPicture(second, PictureEdit.Key);
        Assert.Throws<InvalidOperationException>(() => s.ApplyPicture(first, PictureEdit.Default));
        foreach (double t in new[] { .9, .499, 1, 0, .5 })
        {
            s.Seek(t);
            Assert.That(s.Sprite, Is.EqualTo(t is >= .5 and < 1 ? first : second));
        }
        s.Locked.Add(s.NodeId);
        Assert.Throws<InvalidOperationException>(() => s.UpdateArtwork(first, s.SourceOf(first).Relink(crop, "moved.png")));
    }

    [Test]
    public void MoveTiedSiblingsTogetherWhileKeepingLockedNeighboursAndExternalClips()
    {
        using var s = Demo.Landing();
        s.ShowSource();
        var face = s.NodeId;
        var parent = s.Selected.ParentId;
        var mask = s.Data.Links[face].Clip;
        var flash = s.Document.Nodes.Last().Id;
        var border = s.Document.Nodes.First().Id;
        string[] Stack(Session scene) => scene.Layout.Evaluate(scene.Player.Frame).Select(l => l.Id).ToArray();
        s.Select(flash, true);
        s.Locked.Add(flash);
        Assert.Throws<InvalidOperationException>(() => s.InsertLayers(border, Insertion.Behind));
        Assert.That(s.Dirty, Is.False);
        s.Locked.Remove(flash);
        s.Locked.Add(border);
        s.InsertLayers(border, Insertion.Behind);
        Assert.That(Stack(s).Take(3), Is.EqualTo(new[] { face, flash, border }));
        Assert.That(s.Document.Nodes.Single(n => n.Id == face).ParentId, Is.EqualTo(parent));
        Assert.That(s.Data.Links[face].Clip, Is.EqualTo(mask));
        s.StepLayers(true);
        Assert.That(Stack(s).Take(3), Is.EqualTo(new[] { border, face, flash }));
        s.GroupLayers();
        var folder = s.NodeId;
        Assert.That(s.Data.Links[face].Group, Is.EqualTo(folder));
        Assert.Throws<ArgumentException>(() => s.InsertLayers(face, Insertion.Ahead));
        Assert.That(s.Original(border, "drawOrder"), Is.Zero);
        var (doc, bank, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var reopened = new Session(doc, bank, data: data);
        reopened.ShowSource();
        Assert.That(Stack(reopened), Is.EqualTo(Stack(s)));
        Assert.That(data.Links[face], Is.EqualTo(new Links(folder, mask)));
    }

    [Test]
    public void ReopenRetimedLandingAndCompareEveryExportedFrame()
    {
        using var s = Demo.Landing();
        s.ShowSource();
        string id = s.Sprite;
        var crop = s.Pictures.Add(Demo.Portrait(true));
        s.UpdateArtwork(id, s.SourceOf(id).Revise(s.Pictures, crop, "crop.png", 400, 300, 260, 250));
        s.SelectKeys(s.Keys().Where(k => k.Property == "position.y" && Motion.Same(k.Time, .8)).Select(k => k.Id));
        s.Edit(d => s.Adjust(d, 2d / 30));
        var (doc, bank, data) = MotionFile.Read(MotionFile.Save(s.Document, s.Pictures, s.Data));
        using var reloaded = new Session(doc, bank, data: data);
        var exported = MotionFile.Export(s.Document, s.Pictures, s.Data);
        using var file = JsonDocument.Parse(exported);
        var runtime = AnimationJson.Deserialize(file.RootElement.GetProperty("animation").GetString()!);
        var output = runtime.Rig.CreateFrame();
        var pair = data.Arrangement!;
        var frames = Enumerable.Range(0, 91);
        foreach (int f in frames.Concat(frames.Reverse()))
        {
            var time = f / 30d;
            reloaded.Seek(time);
            runtime.Evaluate(time, output);
            foreach (var shot in pair.Shots)
            {
                string target = shot.Target(pair.Slot);
                Assert.That(output[target].World, Is.EqualTo(reloaded.Player.Frame[target].World));
                var key = new ChannelId(target, "sprite");
                Assert.That(output.Pose[key].Token, Is.EqualTo(reloaded.Player.Frame.Pose[key].Token));
                if (shot.Picture != null) Assert.That(output.Pose[key].Token, Is.EqualTo(shot.Picture));
            }
        }
    }

    [Test]
    public void DamagedRegistrationMetadataAndFalseVersionTagsCannotBeReopened()
    {
        using var s = Demo.Landing();
        var json = System.Text.Json.Nodes.JsonNode.Parse(MotionFile.Save(s.Document, s.Pictures, s.Data))!;
        void Reject() => Assert.Throws<InvalidDataException>(() => MotionFile.Read(Encoding.UTF8.GetBytes(json.ToJsonString())));
        json["format"] = "ked-motion-project/3";
        Reject();
        json["format"] = "ked-motion-project/4";
        var art = json["studio"]!["Art"]![s.ShotPicture]!;
        art["Left"] = 1;
        Reject();
        art["Left"] = 0;
        art["Hash"] = "missing";
        Reject();
        Assert.That(s.Dirty || s.CanUndo, Is.False);
    }
}
