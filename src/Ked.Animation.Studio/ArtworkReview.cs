using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using SkiaSharp;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private async Task ReviewArt(bool relink)
    {
        try
        {
            Session.RequireWritable();
            var id = Session.Sprite;
            if (id is "" or Motion.Solid) throw new InvalidOperationException("현재 프레임에 PNG가 없습니다.");
            var path = await PickPng();
            if (path == null) return;
            var hash = Session.Pictures.Add(File.ReadAllBytes(path));
            var review = ArtworkReview(id, hash, path, relink);
            var next = await review.ShowDialog<Artwork?>(this);
            if (next != null) Change(() => Session.UpdateArtwork(id, next));
        }
        catch (Exception ex) { Notify(ex.Message, true); }
    }

    internal Window ArtworkReview(string id, string hash, string fileName, bool relink)
    {
        var s = Session;
        var before = s.SourceOf(id);
        var raw = s.Pictures[before.Hash].Bitmap;
        var replacement = s.Pictures[hash].Bitmap;
        var title = relink ? "파일 다시 연결" : "공유 원본 갱신";
        var dialog = new Window
        {
            Width = 834, Height = 536, CanResize = false, Title = title, FontFamily = FontFamily,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        TextBox Pixel(string key, int value) => new()
        {
            Name = key, Text = value.ToString(), FontSize = 13, MinHeight = 0, Height = 30,
            Padding = new Thickness(5, 3), IsReadOnly = relink, VerticalContentAlignment = VerticalAlignment.Center
        };
        var oldX = Pixel("OldX", before.RegisterX);
        var oldY = Pixel("OldY", before.RegisterY);
        var newX = Pixel("NewX", before.RegisterX);
        var newY = Pixel("NewY", before.RegisterY);
        var details = Label("", Accent, 12);
        var preview = new ArtworkOverlay(this, s.Bitmap(id), replacement) { ClipToBounds = true };
        Artwork? result = null;
        var confirm = Btn(relink ? "다시 연결 적용" : "모든 사용처 갱신", () => dialog.Close(result), null, Accent, Deep);
        confirm.Name = "ConfirmArt";
        void Update()
        {
            static int Read(TextBox box) => int.TryParse(box.Text, out var p) ? p :
                throw new FormatException("등록점은 정수 픽셀로 입력하세요.");
            try
            {
                result = relink ? before.Relink(hash, fileName) :
                    before.Revise(s.Pictures, hash, fileName, Read(oldX), Read(oldY), Read(newX), Read(newY));
                details.Text = $"왼쪽 {result.Left}px   위 {result.Top}px   ·   {result.Width} × {result.Height} 유지";
                details.Foreground = Brush(Accent);
                preview.Offset = new(result.Left, result.Top);
                preview.Eye = new(result.Left + result.RegisterX, result.Top + result.RegisterY);
            }
            catch (Exception ex)
            {
                result = null;
                details.Text = ex.Message;
                ToolTip.SetTip(details, ex.Message);
                details.Foreground = Brush(Orange);
            }
            confirm.IsEnabled = preview.Valid = result != null;
            preview.InvalidateVisual();
        }
        foreach (var box in new[] { oldX, oldY, newX, newY }) box.TextChanged += (_, _) => Update();
        Update();
        var list = new StackPanel { Spacing = 4 };
        foreach (string use in s.Uses(id)) list.Children.Add(Label(use, Ink, 12));
        var side = Rows("32,38,38,33,32,*,34",
            Label("PNG 왼쪽 위 기준   ·   X, Y", Quiet, 12),
            Line("68,*,6,*", Label("이전"), oldX, new Border(), oldY),
            Line("68,*,6,*", Label("교체"), newX, new Border(), newY),
            details, Label("영향을 받는 사용처", Ink, 13, true), new ScrollViewer { Content = list },
            Line("*,6,80", confirm, new Border(), Btn("취소", dialog.Close)));
        var grouping = Label($"v{before.Version}   {raw.Width} × {raw.Height}    →    {replacement.Width} × {replacement.Height}    ·    " +
            (before.Hash == hash ? "해시 일치" : "해시 변경") + "    ·    " + Path.GetFileName(fileName), Quiet, 13);
        ToolTip.SetTip(grouping, (before.File == "" ? "내장 PNG" : before.File) + "\n→ " + fileName);
        var opacity = new Slider { Minimum = 0, Maximum = 1, Value = .5, Height = 32 };
        opacity.ValueChanged += (_, _) => { preview.Mix = (float)opacity.Value; preview.InvalidateVisual(); };
        dialog.Content = Box(Rows("37,36,*", Label(title, Ink, 18, true), grouping,
            Line("*,16,290", Rows("*,38", preview, Line("52,*,52", Label("이전"), opacity, Label("  교체"))),
                new Border(), Box(side, Deep, 12, 10))), SurfaceColor, 20, 18);
        return dialog;
    }
}

internal sealed class ArtworkOverlay(MainWindow host, SKBitmap original, SKBitmap candidate) : Surface(host)
{
    public bool Valid;
    public SKPoint Offset, Eye;
    public float Mix = .5f;

    protected override void Paint(SKCanvas c, float width, float height)
    {
        c.Clear(SKColor.Parse("#111722"));
        float scale = Math.Min((width - 18) / original.Width, (height - 18) / original.Height);
        c.Translate((width - original.Width * scale) / 2, (height - original.Height * scale) / 2);
        c.Scale(scale);
        using var paint = new SKPaint { Color = SKColor.Parse("#303848") };
        c.DrawRect(0, 0, original.Width, original.Height, paint);
        c.DrawBitmap(original, 0, 0);
        if (!Valid) return;
        // Crossfade complete canvases, including transparent pixels outside the cropped PNG.
        paint.Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Mix));
        paint.BlendMode = SKBlendMode.SrcOver;
        c.SaveLayer(paint);
        paint.Color = SKColor.Parse("#303848");
        c.DrawRect(0, 0, original.Width, original.Height, paint);
        c.DrawBitmap(candidate, Offset.X, Offset.Y);
        c.Restore();
        paint.Color = SKColor.Parse(Accent);
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1.5f / scale;
        c.DrawRect(Offset.X, Offset.Y, candidate.Width, candidate.Height, paint);
        float r = 11 / scale;
        c.DrawCircle(Eye, r, paint);
        c.DrawLine(Eye.X - r * 1.5f, Eye.Y, Eye.X + r * 1.5f, Eye.Y, paint);
        c.DrawLine(Eye.X, Eye.Y - r * 1.5f, Eye.X, Eye.Y + r * 1.5f, paint);
    }
}
