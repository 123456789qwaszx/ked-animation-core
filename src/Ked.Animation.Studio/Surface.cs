using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal abstract class Surface(MainWindow window) : Control
{
    protected readonly MainWindow Host = window;
    protected Session S => Host.Session;
    private WriteableBitmap? buffer;
    internal long RenderCount { get; private set; }

    public override void Render(DrawingContext context)
    {
        double dpi = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var size = PixelSize.FromSize(Bounds.Size, dpi);
        if (size.Width < 1 || size.Height < 1) return;
        if (buffer?.PixelSize != size)
        {
            buffer?.Dispose();
            buffer = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using (var pixels = buffer.Lock())
        using (var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul),
            pixels.Address, pixels.RowBytes))
        {
            surface.Canvas.Scale((float)dpi);
            Paint(surface.Canvas, (float)Bounds.Width, (float)Bounds.Height);
            surface.Canvas.Flush();
        }
        context.DrawImage(buffer, new Rect(Bounds.Size));
        RenderCount++;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        buffer?.Dispose();
        buffer = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected abstract void Paint(SKCanvas canvas, float width, float height);
}
