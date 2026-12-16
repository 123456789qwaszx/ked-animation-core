using System.Text.Json;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using NUnit.Framework;
using SkiaSharp;

namespace Ked.Animation.Studio.Tests;

[TestFixture]
public sealed partial class ProductionTests
{
    [Test]
    public void PortraitInWideFrameCanFitOrFillWithoutChangingTheOriginal()
    {
        using var s = Demo.Counter();
        using var bitmap = new SKBitmap(80, 160);
        bitmap.Erase(SKColors.Orange);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
        s.ImportPicture(s.Pictures.Add(png.ToArray()), "portrait.png", PictureEdit.Shot);
        s.UpdateShot(s.CurrentShot with { Sizing = SlotSizing.Fit });
        string portrait = s.CurrentShot.Picture!;
        string source = s.Document.Save();
        SKBitmap Displayed() => s.Bitmap(s.Player.Frame.Pose[new(s.CurrentShot.Target(s.Data.Arrangement!.Slot), "sprite")].Token);
        Assert.That(Displayed().Width, Is.GreaterThan(Displayed().Height));
        Assert.That(Displayed().GetPixel(0, 0).Alpha, Is.EqualTo(0));
        Assert.That(Displayed().GetPixel(Displayed().Width / 2, 1).Alpha, Is.EqualTo(255));
        s.UpdateShot(s.CurrentShot with { Sizing = SlotSizing.Fill });
        Assert.That(Displayed().GetPixel(1, 1).Alpha, Is.EqualTo(255));
        using var export = JsonDocument.Parse(MotionFile.Export(s.Document, s.Pictures, s.Data));
        var sprites = export.RootElement.GetProperty("images").EnumerateArray().Select(e => e.GetProperty("id").GetString());
        Assert.That(sprites, Does.Not.Contain(portrait));
        s.Undo();
        Assert.That(Displayed().GetPixel(0, 0).Alpha, Is.Zero);
        Assert.That(s.Bitmap(portrait).Width, Is.EqualTo(80));
        Assert.That(s.Document.Save(), Is.EqualTo(source));
    }
}
