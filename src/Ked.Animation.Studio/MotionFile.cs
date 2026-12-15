using System.Security.Cryptography;
using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class Picture(byte[] png, SKBitmap bitmap) : IDisposable
{
    public byte[] Png { get; } = png;
    public SKBitmap Bitmap { get; } = bitmap;
    public void Dispose() => Bitmap.Dispose();
}

// Immutable content IDs keep old sprites valid through undo, without putting pixels in every snapshot.
internal sealed class PictureBank : IDisposable
{
    private readonly Dictionary<string, Picture> pictures = [];
    public IEnumerable<string> Ids => pictures.Keys;
    public Picture this[string id] => pictures[id];
    public const int Limit = 64 * 1024 * 1024;

    public string Add(byte[] bytes)
    {
        var id = Convert.ToHexString(SHA256.HashData(bytes));
        if (pictures.ContainsKey(id)) return id;
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        if (codec == null || codec.EncodedFormat != SKEncodedImageFormat.Png ||
            codec.Info.Width is <= 0 or > 8192 || codec.Info.Height is <= 0 or > 8192 ||
            (long)codec.Info.Width * codec.Info.Height > 16777216 || bytes.Length > Limit)
            throw new InvalidDataException("PNG 파일을 확인하세요. 한 변 최대 8192, 총 1677만 픽셀까지 지원합니다.");
        var bitmap = new SKBitmap(codec.Info.Width, codec.Info.Height);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
        {
            bitmap.Dispose();
            throw new InvalidDataException("PNG 데이터를 읽지 못했습니다.");
        }
        bitmap.SetImmutable();
        pictures.Add(id, new Picture(bytes, bitmap));
        return id;
    }

    public static IEnumerable<string> Used(AnimationDocument d) =>
        d.Nodes.Select(n => n.Rest.GetValueOrDefault("sprite")?.Token)
            .Concat(d.Clips.SelectMany(c => c.Tracks).Where(t => t.Channel.Property == "sprite")
                .SelectMany(t => t.Keys).Select(k => k.Value.Token))
            .OfType<string>().Where(id => id is not ("" or Motion.Solid)).Distinct();

    public void Dispose()
    {
        foreach (var picture in pictures.Values) picture.Dispose();
        pictures.Clear();
    }
}

internal static class MotionFile
{
    private sealed record ImageEntry(string id, byte[] png);
    private sealed record Project(string format, JsonElement project, ImageEntry[] images);
    private static ImageEntry[] Entries(AnimationDocument d, PictureBank bank) =>
        PictureBank.Used(d).Select(id => new ImageEntry(id, bank[id].Png)).ToArray();

    public static byte[] Save(AnimationDocument d, PictureBank bank)
    {
        Motion.Validate(d);
        using var json = JsonDocument.Parse(d.Save());
        return JsonSerializer.SerializeToUtf8Bytes(new Project("ked-motion-project/1", json.RootElement, Entries(d, bank)));
    }

    public static (AnimationDocument Document, PictureBank Pictures) Read(byte[] bytes)
    {
        var file = JsonSerializer.Deserialize<Project>(bytes);
        if (file?.format != "ked-motion-project/1" || file.images == null)
            throw new InvalidDataException("편집용 .kedmotion 파일을 선택하세요.");
        var d = AnimationDocument.Load(file.project.GetRawText());
        Motion.Validate(d);
        var bank = new PictureBank();
        try
        {
            var required = PictureBank.Used(d).ToHashSet();
            foreach (var entry in file.images)
                if (!required.Remove(entry.id) || entry.id != bank.Add(entry.png))
                    throw new InvalidDataException("이미지 식별자가 일치하지 않습니다.");
            if (required.Count != 0) throw new InvalidDataException("누락된 이미지가 있습니다.");
            return (d, bank);
        }
        catch { bank.Dispose(); throw; }
    }

    // Unity's JsonUtility reads public fields. Keep the core JSON opaque to that serializer.
    public static byte[] Export(AnimationDocument d, PictureBank bank)
    {
        Motion.Validate(d);
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "ked-motion/1",
            animation = AnimationJson.Serialize(d.Compile()),
            images = Entries(d, bank)
        });
    }

    public static void Write(string path, byte[] data)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, data);
            File.Move(temporary, path, true);
        }
        finally { File.Delete(temporary); }
    }
}
