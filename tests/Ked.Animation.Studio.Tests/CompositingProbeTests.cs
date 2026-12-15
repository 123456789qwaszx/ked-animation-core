using NUnit.Framework;
using SkiaSharp;

namespace Ked.Animation.Studio.Tests;

// Original Skia probes from M02. CompositeTests exercises the shared M04 implementation.
[TestFixture]
public sealed class CompositingProbeTests
{
    [Test]
    public void PngMatteClipsBothImagesAndLeavesTheOuterEdgeUntinted()
    {
        using var matte = new SKBitmap(96, 64);
        using var shape = new SKPath();
        shape.MoveTo(32, 0);
        shape.LineTo(96, 0);
        shape.LineTo(64, 64);
        shape.LineTo(0, 64);
        shape.Close();
        using (var c = new SKCanvas(matte))
        using (var paint = new SKPaint { Color = SKColors.White, IsAntialias = true })
        {
            c.Clear(SKColors.Transparent);
            c.DrawPath(shape, paint);
        }
        using var png = matte.Encode(SKEncodedImageFormat.Png, 100);
        using var decoded = SKBitmap.Decode(png);
        using var result = new SKBitmap(96, 64);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.Blue);
        using var flash = new SKPaint { Color = new SKColor(255, 255, 255, 128) };
        canvas.DrawRect(0, 0, 96, 48, flash);
        using var clip = new SKPaint { BlendMode = SKBlendMode.DstIn };
        canvas.DrawBitmap(decoded, 0, 0, clip);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 96; x++)
                Assert.That(result.GetPixel(x, y).Alpha, Is.EqualTo(decoded.GetPixel(x, y).Alpha));
        using var edge = new SKPaint { Color = SKColors.Yellow, Style = SKPaintStyle.Stroke, StrokeWidth = 4 };
        canvas.DrawPath(shape, edge);
        Assert.That(result.GetPixel(16, 32), Is.EqualTo(SKColors.Yellow));
        Assert.That(result.GetPixel(0, 32).Alpha, Is.Zero);
        Assert.That(result.GetPixel(48, 32).Red, Is.EqualTo(128).Within(1));
    }

    [Test]
    public void OverlapOfTwoFadedLayersDiffersFromFadingTheGroup()
    {
        using var image = new SKBitmap(12, 4);
        using var c = new SKCanvas(image);
        c.Clear(SKColors.Transparent);
        using var half = new SKPaint { Color = new SKColor(255, 255, 255, 128) };
        using var solid = new SKPaint { Color = SKColors.White };
        c.DrawRect(0, 0, 4, 4, half);
        c.DrawRect(2, 0, 4, 4, half);
        c.SaveLayer(half);
        c.DrawRect(6, 0, 4, 4, solid);
        c.DrawRect(8, 0, 4, 4, solid);
        c.Restore();
        Assert.That(image.GetPixel(3, 1).Alpha, Is.EqualTo(192).Within(1));
        Assert.That(image.GetPixel(9, 1).Alpha, Is.EqualTo(128).Within(1));
    }

    [Test]
    public void StaticPlatesRestoreByTimeThroughTheCoveredInterval()
    {
        using var image = new SKBitmap(16, 16);
        using var canvas = new SKCanvas(image);
        using var cover = new SKPaint { Color = SKColors.Black };
        foreach (int f in new[] { 20, 11, 12, 8, 0, 16, 15 })
        {
            canvas.Clear(f < 12 ? SKColors.Blue : SKColors.Red);
            Assert.That(image.GetPixel(8, 8), Is.EqualTo(f is 11 or 8 or 0 ? SKColors.Blue : SKColors.Red));
            if (f >= 8 && f < 16) canvas.DrawRect(0, 0, 16, 16, cover);
            Assert.That(image.GetPixel(8, 8), Is.EqualTo(f switch
            {
                0 => SKColors.Blue, 16 or 20 => SKColors.Red, _ => SKColors.Black
            }));
        }
    }
}
