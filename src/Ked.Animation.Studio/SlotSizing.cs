using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal enum SlotSizing { Stretch, Fit, Fill }

internal sealed partial class PictureBank
{
    private readonly Dictionary<(Artwork Source, SlotSizing Sizing, int W, int H), string> fitted = [];

    // Bake the slot, never the source. Unity and Studio then use the same pixels and the same transform.
    public string FramePicture(NodeDocument slot, Shot shot, StudioData data)
    {
        var id = shot.Picture!;
        if (shot.Sizing == SlotSizing.Stretch || id == Motion.Solid) return id;
        int w = (int)Math.Round(slot.Rest["size.x"].Number!.Value);
        int h = (int)Math.Round(slot.Rest["size.y"].Number!.Value);
        if (w is < 1 or > 8192 || h is < 1 or > 8192 || (long)w * h > 16777216)
            throw new InvalidDataException("사진 슬롯의 크기를 PNG 허용 범위로 조절하세요.");
        var art = data.Art.GetValueOrDefault(id) ?? Artwork.Original(this, id);
        var key = (art, shot.Sizing, w, h);
        if (fitted.TryGetValue(key, out string? cached)) return cached;
        var source = Display(id, data);
        float x = (float)w / source.Width, y = (float)h / source.Height;
        float scale = shot.Sizing == SlotSizing.Fit ? Math.Min(x, y) : Math.Max(x, y);
        float width = source.Width * scale, height = source.Height * scale;
        using var image = SKImage.FromBitmap(source);
        using var bitmap = new SKBitmap(w, h);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.DrawImage(image, SKRect.Create((w - width) / 2, (h - height) / 2, width, height),
            new SKSamplingOptions(SKFilterMode.Linear));
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return fitted[key] = Add(png.ToArray());
    }
}
