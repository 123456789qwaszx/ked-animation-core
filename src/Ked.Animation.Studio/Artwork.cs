using Ked.Animation.Authoring;
using SkiaSharp;

namespace Ked.Animation.Studio;

// Left and Top locate the PNG inside the original canvas. The registration point lives in PNG pixels.
internal sealed record Artwork(string Hash, int Version, int Width, int Height, int Left, int Top,
    int RegisterX, int RegisterY, string File)
{
    public static Artwork Original(PictureBank bank, string hash, string file = "")
    {
        var image = bank[hash].Bitmap;
        return new(hash, 1, image.Width, image.Height, 0, 0, image.Width / 2, image.Height / 2, file);
    }

    public void Validate(PictureBank bank)
    {
        if (Hash == null || !bank.Ids.Contains(Hash) || File == null || Version <= 0 ||
            Width is <= 0 or > 8192 || Height is <= 0 or > 8192 || (long)Width * Height > 16777216)
            throw new InvalidDataException("원화 파일과 원본 캔버스 크기를 확인하세요.");
        var png = bank[Hash].Bitmap;
        if (Left < 0 || Top < 0 || Left > Width - png.Width || Top > Height - png.Height)
            throw new InvalidDataException("원화가 기존 캔버스를 벗어납니다. 양쪽 등록점을 확인하세요.");
        if (RegisterX < 0 || RegisterY < 0 || RegisterX >= png.Width || RegisterY >= png.Height)
            throw new InvalidDataException("등록점은 PNG 안의 픽셀이어야 합니다.");
    }

    public Artwork Revise(PictureBank bank, string hash, string file, int oldX, int oldY, int newX, int newY)
    {
        (this with { RegisterX = oldX, RegisterY = oldY }).Validate(bank);
        var next = this with
        {
            Hash = hash, File = file, Version = checked(Version + 1),
            Left = checked(Left + oldX - newX), Top = checked(Top + oldY - newY),
            RegisterX = newX, RegisterY = newY
        };
        next.Validate(bank);
        return next;
    }

    public Artwork Relink(string hash, string file) => hash == Hash ? this with { File = file } :
        throw new InvalidOperationException("내용이 달라졌습니다. 등록점을 확인한 뒤 원본 갱신을 사용하세요.");

    public bool NeedsPadding(SKBitmap png) => png.Width != Width || png.Height != Height;

    // A fixed canvas keeps animated size, masks and transform pivots identical on both renderers.
    public SKBitmap Compose(SKBitmap png)
    {
        var canvas = new SKBitmap(Width, Height);
        using var c = new SKCanvas(canvas);
        c.Clear(SKColors.Transparent);
        c.DrawBitmap(png, Left, Top);
        canvas.SetImmutable();
        return canvas;
    }
}

internal enum PictureEdit { Add, Default, Key, Shot, Detail }

internal sealed partial class Session
{
    public IEnumerable<string> ImageIds => MotionFile.Tokens(Document, Data).Concat(Data.Art.Keys).Distinct();

    public Artwork SourceOf(string id) => Data.Art.TryGetValue(id, out var art) ? art : Artwork.Original(Pictures, id);
    public SKBitmap Bitmap(string id) => Pictures.Display(id, Data);

    public IEnumerable<string> Uses(string id)
    {
        foreach (var node in Document.Nodes.Where(n => n.Rest.GetValueOrDefault("sprite")?.Token == id))
            yield return node.Name + " · 기본 그림";
        foreach (var track in Document.Clips[0].Tracks.Where(t => t.Channel.Property == "sprite"))
            foreach (var key in track.Keys.Where(k => k.Value.Token == id))
                yield return Document.Nodes.Single(n => n.Id == track.Channel.Node).Name + $" · {key.Time * Fps:0.##}f";
        if (Data.Arrangement is not { } pair) yield break;
        if (pair.Screen?.Before == id) yield return "화면 A";
        if (pair.Screen?.After == id) yield return "화면 B";
        foreach (var shot in pair.Shots)
        {
            if (shot.DetailPicture == id) yield return shot.Name + " · 보조 그림";
            if (shot.Picture == id) yield return shot.Name + " · 개별 그림";
            else if (shot.Picture == null &&
                (Document.Nodes.Single(n => n.Id == pair.Slot).Rest["sprite"].Token == id ||
                 Document.Track(pair.Slot, "sprite")?.Keys.Any(k => k.Value.Token == id) == true))
                yield return shot.Name + " · 원본 슬롯";
        }
    }

    public void UpdateArtwork(string id, Artwork next)
    {
        RequireSource();
        if (!ImageIds.Contains(id)) throw new InvalidOperationException("문서에 없는 원화입니다.");
        var old = SourceOf(id);
        if (next.Width != old.Width || next.Height != old.Height ||
            (next.Version != old.Version + 1 && next != (old with { File = next.File })))
            throw new InvalidOperationException("원화 버전과 원본 크기를 확인하세요.");
        next.Validate(Pictures);
        foreach (var locked in Document.Nodes.Where(n => Locked.Contains(n.Id)))
            if (locked.Rest.GetValueOrDefault("sprite")?.Token == id ||
                Document.Track(locked.Id, "sprite")?.Keys.Any(k => k.Value.Token == id) == true)
                throw new InvalidOperationException($"잠긴 레이어에서 사용 중입니다. {locked.Name}");
        EditScene((_, data) => data.Art[id] = next);
    }

    public void ImportPicture(string hash, string file, PictureEdit edit)
    {
        var art = Artwork.Original(Pictures, hash, file);
        ApplyPicture("art-" + Guid.NewGuid().ToString("N"), edit, art);
    }

    public void ApplyPicture(string id, PictureEdit edit, Artwork? imported = null)
    {
        if (imported == null && id is not (Motion.Solid or "") && !ImageIds.Contains(id))
            throw new InvalidOperationException("그림을 찾을 수 없습니다.");
        void Register(StudioData data)
        {
            if (imported != null) data.Art.Add(id, imported);
        }
        if (edit is PictureEdit.Shot or PictureEdit.Detail)
        {
            if (!Arranging) throw new InvalidOperationException("배치를 먼저 선택하세요.");
            Commit((_, data) =>
            {
                Register(data);
                data.Arrangement = data.Arrangement!.Replace(edit == PictureEdit.Shot ? CurrentShot with { Picture = id } : CurrentShot with { DetailPicture = id });
            }, Capture());
            return;
        }
        if (edit == PictureEdit.Add && imported != null)
        {
            float scale = Math.Min(1, Math.Min(1400f / imported.Width, 800f / imported.Height));
            var node = Motion.Node(System.IO.Path.GetFileNameWithoutExtension(imported.File), id, imported.Width * scale, imported.Height * scale);
            EditScene((d, data) => { Register(data); d.Nodes.Add(node); });
            Select(node.Id);
            Property = "position.x";
            return;
        }
        RequireWritable();
        if (!Selected.Rest.ContainsKey("sprite")) throw new InvalidOperationException("그림 레이어를 선택하세요.");
        if (edit == PictureEdit.Default && Document.Track(NodeId, "sprite") != null)
            throw new InvalidOperationException("이미지 키가 있는 레이어입니다. 이미지 키 기록을 사용하세요.");
        EditScene((d, data) =>
        {
            Register(data);
            Motion.Set(d, NodeId, "sprite", Time, id, edit == PictureEdit.Key);
        });
        ActivateProperty("sprite");
        Selection.Clear();
    }
}
