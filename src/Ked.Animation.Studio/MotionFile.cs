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
internal sealed partial class PictureBank : IDisposable
{
    private readonly Dictionary<string, Picture> pictures = [];
    private readonly Dictionary<string, (Artwork Art, SKBitmap Bitmap)> padded = [];
    public SKBitmap Display(string id, StudioData? data)
    {
        if (data == null || !data.Art.TryGetValue(id, out var art)) return this[id].Bitmap;
        var png = this[art.Hash].Bitmap;
        if (!art.NeedsPadding(png)) return png;
        if (padded.TryGetValue(id, out var old))
        {
            if (old.Art == art) return old.Bitmap;
            old.Bitmap.Dispose();
        }
        var image = art.Compose(png);
        padded[id] = (art, image);
        return image;
    }

    public byte[] RenderPng(string id, StudioData? data)
    {
        if (data == null || !data.Art.TryGetValue(id, out var art)) return this[id].Png;
        if (!art.NeedsPadding(this[art.Hash].Bitmap)) return this[art.Hash].Png;
        using var image = Display(id, data).Encode(SKEncodedImageFormat.Png, 100);
        return image.ToArray();
    }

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
        foreach (var entry in padded.Values) entry.Bitmap.Dispose();
        padded.Clear();
    }
}

internal static class MotionFile
{
    private sealed record ImageEntry(string id, byte[] png);
    private sealed record Project(string format, JsonElement project, ImageEntry[] images, StudioData? studio = null);
    private static IEnumerable<string> Plates(ScreenEdit? screen, bool runtime)
    {
        if (screen == null) yield break;
        if (screen.Before != "") yield return screen.Before;
        if (screen.After != "" && (!runtime || screen.Mode == ScreenMode.Cover)) yield return screen.After;
    }

    internal static IEnumerable<string> Tokens(AnimationDocument d, StudioData? data, bool runtime = false) =>
        PictureBank.Used(d).Concat((data?.AllShots() ?? []).SelectMany(s => new[] { s.Picture, s.DetailPicture })
            .OfType<string>().Where(id => id != Motion.Solid)).Concat(Plates(data?.Arrangement?.Screen, runtime)).Distinct();

    private static IEnumerable<string> Used(AnimationDocument d, StudioData? data) =>
        Tokens(d, data).Select(id => data?.Art.GetValueOrDefault(id)?.Hash ?? id)
            .Concat(data?.Art.Values.Select(a => a.Hash) ?? []).Distinct();

    public static void ValidatePictures(AnimationDocument d, PictureBank bank, StudioData? data)
    {
        if (Used(d, data).Except(bank.Ids).Any()) throw new InvalidDataException("누락된 원화입니다.");
        if (data != null) foreach (var art in data.Art.Values) art.Validate(bank);
    }

    private static ImageEntry[] Entries(AnimationDocument d, PictureBank bank, StudioData? data) =>
        Used(d, data).Select(id => new ImageEntry(id, bank[id].Png)).ToArray();

    private static string Format(StudioData? data, AnimationDocument d) =>
        data?.Compositions?.Count > 0 || data?.Presets?.Count > 0 ||
        data?.Arrangement?.Shots?.Any(s => s?.CompositionId != null || s?.Bands != null) == true ? "ked-motion-project/10" :
        data?.Adjustments?.Count > 0 || d.Rules.Any(r => !MotionPath.IsPathRule(r)) ||
        d.Nodes.Any(n => n.Rest.Keys.Any(Motion.IsCustom)) ? "ked-motion-project/9" :
        d.Rules.Count > 0 || data?.Poses?.Count > 0 || data?.Picker?.Count > 0 ? "ked-motion-project/8" :
        data == null ? "ked-motion-project/1" :
        data.Arrangement?.Shots?.Any(s => s != null && s.Sizing != SlotSizing.Stretch) == true ? "ked-motion-project/7" :
        data.Arrangement is { } a && (a.Screen != null || a.Shots is not { Length: 2 } ||
            a.Shots.Any(s => s == null || s.TrimIn != 0 || s.TrimOut != 0 || s.Uniform || s.Cycle != null)) ? "ked-motion-project/6" :
        data.Mixing?.Count > 0 || data.Arrangement?.DetailSlot != null ? "ked-motion-project/5" :
        data.Art?.Count > 0 ? "ked-motion-project/4" :
        data.Arrangement == null ? "ked-motion-project/2" : "ked-motion-project/3";

    public static byte[] Save(AnimationDocument d, PictureBank bank, StudioData? data = null)
    {
        Motion.Validate(d);
        using var json = JsonDocument.Parse(d.Save());
        data?.Validate(d, data.CompileSource(d));
        ValidatePictures(d, bank, data);
        string format = Format(data, d);
        return JsonSerializer.SerializeToUtf8Bytes(new Project(format, json.RootElement, Entries(d, bank, data), data));
    }

    public static (AnimationDocument Document, PictureBank Pictures, StudioData Data) Read(byte[] bytes)
    {
        var file = JsonSerializer.Deserialize<Project>(bytes);
        if (file?.images == null || file.project.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("편집용 .kedmotion 파일을 선택하세요.");
        var d = AnimationDocument.Load(file.project.GetRawText());
        if (file.format != Format(file.studio, d)) throw new InvalidDataException("편집 파일의 형식 번호를 확인하세요.");
        Motion.Validate(d);
        var bank = new PictureBank();
        try
        {
            file.studio?.Validate(d, file.studio.CompileSource(d));
            var required = Used(d, file.studio).ToHashSet();
            foreach (var entry in file.images)
                if (!required.Remove(entry.id) || entry.id != bank.Add(entry.png))
                    throw new InvalidDataException("이미지 식별자가 일치하지 않습니다.");
            if (required.Count != 0) throw new InvalidDataException("누락된 이미지가 있습니다.");
            var data = file.studio ?? StudioData.Import(d);
            ValidatePictures(d, bank, data);
            return (d, bank, data);
        }
        catch { bank.Dispose(); throw; }
    }

    // Unity's JsonUtility reads public fields. Keep the core JSON opaque to that serializer.
    public static byte[] Export(AnimationDocument d, PictureBank bank, StudioData? data = null, bool screenOnly = false)
    {
        Motion.Validate(d);
        if (data?.Arrangement?.Screen?.Warning is { } warning) throw new InvalidDataException(warning);
        var asset = data?.CompileSource(d, export: true) ?? d.Compile();
        var original = data?.Validate(d, asset);
        ValidatePictures(d, bank, data);
        var placed = screenOnly ? ArrangementCompiler.ScreenOnly(d, data?.Arrangement?.Screen ??
            throw new InvalidDataException("화면 트랙을 추가하세요.")) :
            data?.Arrangement is { } arrangement ? ArrangementCompiler.Build(d, data, arrangement, bank) : null;
        var runtime = placed?.Asset ?? asset;
        var animation = AnimationJson.Serialize(runtime);
        // Only include the sprite IDs that the compiled rig or its tracks actually address.
        var used = new HashSet<string>();
        foreach (var entry in runtime.Rig.RestPose())
            if (entry.Key.Property == "sprite") used.Add(entry.Value.Token);
        foreach (var track in runtime.Clips.SelectMany(c => c.Tracks).Where(t => t.Id.Property == "sprite"))
            foreach (var key in track.Keys) used.Add(key.Value.Token);
        used.Remove("");
        used.Remove(Motion.Solid);
        var tokens = Tokens(d, data, runtime: true).Where(used.Remove).ToList();
        tokens.AddRange(used);
        var images = tokens.Select(id => new ImageEntry(id, bank.RenderPng(id, data))).ToArray();
        if ((placed?.Layout ?? original)?.Composition is { Length: > 0 } composition)
            return JsonSerializer.SerializeToUtf8Bytes(new { format = "ked-motion/3", animation, images,
                layout = placed?.Links ?? data!.RenderLinks(d), composition }, new JsonSerializerOptions { IncludeFields = true });
        if (data != null && (placed != null || d.Nodes.Any(n => data.Links[n.Id] != new Links(n.ParentId ?? "", n.ParentId ?? ""))))
            return JsonSerializer.SerializeToUtf8Bytes(new { format = "ked-motion/2", animation, images, layout = placed?.Links ?? data.RenderLinks(d) },
                new JsonSerializerOptions { IncludeFields = true });
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            format = "ked-motion/1",
            animation,
            images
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
