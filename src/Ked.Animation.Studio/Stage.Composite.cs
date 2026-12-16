using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Ked.Animation.Presentation;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed partial class Stage
{
    private CompositeCanvas? composite;
    private SceneLayout? renderedLayout;
    private static readonly ConditionalWeakTable<SKBitmap, PixelPlane> planes = new();

    internal static PixelPlane Pixels(SKBitmap bitmap) => planes.GetValue(bitmap, source =>
    {
        var plane = new PixelPlane(source.Width, source.Height);
        using var converted = new SKBitmap(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(converted);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawBitmap(source, 0, 0);
        Marshal.Copy(converted.GetPixels(), plane.Pixels, 0, plane.Pixels.Length);
        return plane;
    });

    private void DrawComposition(SKCanvas c, SKRect stage, Func<SceneLayout.Layer, bool> visible)
    {
        if (renderedLayout != S.Layout)
        {
            renderedLayout = S.Layout;
            composite = S.Layout.Composition.Length == 0 ? null : new(S.Layout, id => Pixels(S.Bitmap(id)));
        }
        if (composite == null) return;
        composite.Render(S.Player.Frame, visible);
        var output = composite.Output;
        var info = new SKImageInfo(output.Width, output.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var pinned = GCHandle.Alloc(output.Pixels, GCHandleType.Pinned);
        try
        {
            // Surface paints synchronously into a locked raster bitmap. Finish reading before unpinning.
            using var pixmap = new SKPixmap(info, pinned.AddrOfPinnedObject(), info.RowBytes);
            using var image = SKImage.FromPixels(pixmap);
            c.DrawImage(image, stage, new SKSamplingOptions(SKFilterMode.Linear));
            c.Flush();
        }
        finally { pinned.Free(); }
    }
}
