using Avalonia;
using Avalonia.Input;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class TweenStrip(MainWindow host) : Surface(host)
{
    private static readonly SKTypeface Face = SKTypeface.FromFamilyName(OperatingSystem.IsWindows() ? "Segoe UI" : "DejaVu Sans") ?? SKTypeface.Default;
    private IPointer? pointer;
    public bool Busy => pointer != null;
    public TweenMode Mode { get; set; }
    public bool Common { get; set; }
    private double amount = .5;
    private const float MarginX = 21;
    private double Min => Mode == TweenMode.Between ? -.25 : Mode == TweenMode.Neighbor ? -1 : 0;
    private double Max => Mode == TweenMode.Between ? 1.25 : 1;
    private float X(double value) => MarginX + (float)((value - Min) / (Max - Min) * (Bounds.Width - 2 * MarginX));
    internal Point At(double value) => new(X(value), Bounds.Height * .5);

    public void Reset()
    {
        amount = Mode == TweenMode.Neighbor ? 0 : Mode == TweenMode.Hold ? 1 : .5;
        InvalidateVisual();
    }

    protected override void Paint(SKCanvas canvas, float w, float h)
    {
        canvas.Clear(SKColor.Parse("#141922"));
        using var font = new SKFont(Face, 11);
        using var pen = new SKPaint { IsAntialias = true, Color = SKColor.Parse("#546476"), StrokeWidth = 2 };
        float y = h * .36f;
        canvas.DrawLine(MarginX, y, w - MarginX, y, pen);
        pen.Color = SKColor.Parse("#448f83");
        canvas.DrawLine(X(0), y, X(1), y, pen);
        int steps = Mode == TweenMode.Between ? 6 : 4;
        for (int i = 0; i <= steps; i++)
        {
            double v = Min + (Max - Min) * i / steps;
            float x = X(v);
            pen.Color = SKColor.Parse("#a9bacf");
            canvas.DrawCircle(x, y, 2.7f, pen);
            canvas.DrawText($"{v * 100:0}", x, h - 4, SKTextAlign.Center, font, pen);
        }
        pen.Color = SKColor.Parse(Busy ? "#FFC574" : "#64E4C7");
        canvas.DrawCircle(X(amount), y, 6, pen);
    }

    private double Read(PointerEventArgs e)
    {
        if (Mode == TweenMode.Hold) return 1;
        double alpha = (e.GetPosition(this).X - MarginX) / (Bounds.Width - 2 * MarginX);
        double value = Math.Clamp(Min + alpha * (Max - Min), Min, Max);
        return e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? Math.Round(value * 4) / 4 : Math.Round(value * 100) / 100;
    }

    public void Cancel()
    {
        var old = pointer;
        pointer = null;
        S.CancelPreview();
        old?.Capture(null);
        Reset();
    }

    private void Show(PointerEventArgs e)
    {
        amount = Read(e);
        try
        {
            S.PreviewPose(S.Tween(Mode, amount, Common));
            Host.Notify($"포즈 미리보기   {amount:0%}     ·     놓아서 키 기록     Esc   취소");
        }
        catch (Exception ex) { S.CancelPreview(); Host.Notify(ex.Message, true); }
        Host.Sample();
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (Busy || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        if (S.Player.Playing) S.Seek(S.Snap(S.Time));
        pointer = e.Pointer;
        pointer.Capture(this);
        Show(e);
        e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer == e.Pointer) Show(e);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        double final = Read(e);
        Cancel();
        Host.Change(() => S.EditMotion(S.Tween(Mode, final, Common)));
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (!Busy) return;
        pointer = null;
        Cancel();
        Host.Sample();
    }
}
