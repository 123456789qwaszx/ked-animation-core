using Avalonia;
using Avalonia.Input;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class PlacementTimeline(MainWindow window) : Surface(window)
{
    private const float Left = 182, Top = 34, Row = 56;
    private IPointer? pointer;
    private Shot? origin, proposed;
    private double pressX;
    private bool resize;
    public bool Busy => pointer != null;
    private double Unit => (Bounds.Width - Left - 24) / (Math.Round(S.Duration * S.Fps) * 1.09);
    private float X(double frame) => Left + (float)(Unit * frame);
    internal Point At(double frame, int row) => new(X(frame), Top + (row + .5) * Row);

    protected override void Paint(SKCanvas c, float width, float height)
    {
        if (!S.Arranging) return;
        c.Clear(SKColor.Parse(Ui.Deep));
        using var type = SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Malgun Gothic" : "Noto Sans CJK KR");
        using var font = new SKFont(type, 13);
        using var paint = new SKPaint { IsAntialias = true };
        void Label(string text, float x, float y, string color, SKTextAlign align = SKTextAlign.Left)
        {
            paint.Color = SKColor.Parse(color);
            c.DrawText(text, x, y, align, font, paint);
        }
        Label("배치   /   길이", 16, 21, Ui.Quiet);
        for (int i = 0; i < 2; i++)
        {
            var shot = S.Data.Arrangement!.Shots[i];
            bool selected = S.CurrentShot == shot;
            if (selected && proposed != null) shot = proposed;
            float y = Top + Row * i;
            paint.Color = SKColor.Parse(selected ? "#22343D" : Ui.SurfaceColor);
            c.DrawRect(0, y, width, Row - 2, paint);
            Label(i == 0 ? "A" : "B", 16, y + 31, selected ? Ui.Accent : Ui.Quiet);
            c.Save();
            c.ClipRect(new(36, y, Left - 62, y + Row));
            Label(shot.Name, 38, y + 31, Ui.Ink);
            c.Restore();
            Label(shot.Length + "f", Left - 16, y + 31, Ui.Quiet, SKTextAlign.Right);
            float a = X(shot.Start), b = X(shot.Start + Shot.Entry);
            float end = X(shot.Start + shot.Length), exit = X(shot.Start + shot.Length - Shot.Exit);
            paint.Color = SKColor.Parse(shot.Length < Shot.Minimum ? Ui.Orange : selected ? Ui.Accent : "#92B7ED");
            c.DrawRoundRect(a, y + 8, Math.Max(1, end - a), Row - 18, 5, 5, paint);
            if (shot.Length >= Shot.Minimum)
            {
                paint.Color = SKColor.Parse(selected ? "#388C82" : "#486EA1");
                c.DrawRect(b, y + 8, Math.Max(0, exit - b), Row - 18, paint);
                if (b - a >= 56) Label("진입 8", (a + b) / 2, y + 31, Ui.Deep, SKTextAlign.Center);
                if (end - exit >= 55) Label("퇴장 6", (exit + end) / 2 - 2, y + 31, Ui.Deep, SKTextAlign.Center);
                if (exit - b >= 90) Label($"유지  {shot.Length - Shot.Minimum}f", (b + exit) / 2, y + 31, "#FFFFFF", SKTextAlign.Center);
            }
            if (end - a > 16)
            {
                paint.Color = SKColor.Parse(Ui.Deep);
                c.DrawRect(end - 7, y + 18, 2, 17, paint);
            }
        }
        if (Unit <= 0) return;
        int step = 1;
        while (step < 1_000_000 && step * Unit < 52) step *= 2;
        for (int f = 0; f <= 1_000_000 && X(f) < width - 12; f += step)
        {
            Label(f.ToString(), X(f), 20, Ui.Quiet, SKTextAlign.Center);
            paint.Color = SKColor.Parse("#29ACBCD0");
            c.DrawLine(X(f), Top - 5, X(f), height - 10, paint);
        }
        float cursor = X(S.Time * S.Fps);
        paint.Color = SKColor.Parse(Ui.Orange);
        c.DrawRect(cursor - 1, 26, 2, height - 32, paint);
        c.DrawRoundRect(cursor - 5, 24, 10, 8, 2, 2, paint);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Busy || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        S.Player.Pause();
        var p = e.GetPosition(this);
        int row = (int)Math.Floor((p.Y - Top) / Row);
        if (row is 0 or 1)
        {
            var shot = S.Data.Arrangement!.Shots[row];
            S.SelectShot(shot.Id);
            Host.Refresh();
            if (p.X < Left) return;
            double end = X(shot.Start + shot.Length);
            if (p.X >= X(shot.Start) && p.X <= end + 3)
            {
                resize = end - p.X < Math.Min(11, Unit * shot.Length * .4);
                origin = proposed = shot;
                pressX = p.X;
            }
        }
        else if (p.X < Left) return;
        pointer = e.Pointer;
        pointer.Capture(this);
        Update(p);
    }

    private void Update(Point p)
    {
        if (origin == null)
        {
            S.Seek(S.Snap((p.X - Left) / Unit / S.Fps));
            Host.Sample();
            return;
        }
        int delta = (int)Math.Round((p.X - pressX) / Unit);
        proposed = resize ? origin with { Length = Math.Max(1, origin.Length + delta) } :
            origin with { Start = Math.Max(0, origin.Start + delta) };
        Host.Notify($"{origin.Name}    ·    시작 {proposed.Start}f    길이 {proposed.Length}f    ·    놓아서 적용     Esc  취소");
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer == e.Pointer) Update(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        Update(e.GetPosition(this));
        var result = proposed;
        Cancel();
        if (result != null) Host.Change(() => S.UpdateShot(result));
    }

    public void Cancel()
    {
        var held = pointer;
        pointer = null;
        origin = proposed = null;
        held?.Capture(null);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (!Busy) return;
        pointer = null;
        Cancel();
    }
}
