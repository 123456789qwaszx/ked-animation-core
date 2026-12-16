using Avalonia;
using Avalonia.Input;
using SkiaSharp;

namespace Ked.Animation.Studio;

internal sealed class PlacementTimeline(MainWindow window) : Surface(window)
{
    private const float Left = 182, Top = 34, Row = 46;
    private enum Tool { Scrub, Move, Slip, TrimLeft, TrimRight, Retime, Screen, Cut }
    private IPointer? pointer;
    private Shot? origin, proposed;
    private Arrangement? proposal;
    private ScreenEdit? screen, draft;
    private double pressX;
    private Tool tool;
    private int first;
    private string? lastSelection;
    public bool Busy => pointer != null;
    public bool Snap { get; set; } = true;
    public bool TrimEdges { get; set; }
    public bool SlipMode { get; set; }
    private Arrangement Plan => S.Plan;
    private int Count => Plan.Shots.Length + (Plan.Screen == null ? 0 : 1);
    private const int MaxRows = 5;
    private double Unit => Math.Max(.0001, (Bounds.Width - Left - 24) / (Math.Round(S.Duration * S.Fps) * 1.09));
    private float X(double frame) => Left + (float)(Unit * frame);
    internal Point At(double frame, int row) => new(X(frame), Top + (row + .5 - first) * Row);
    public static string NameOf(int i) => i < 26 ? ((char)('A' + i)).ToString() : (i + 1).ToString();

    public void FitLanes()
    {
        Height = Top + Row * Math.Min(Count, MaxRows) + 5;
        string selection = Host.EditingScreen ? "screen" : S.CurrentShot.Id;
        if (lastSelection != selection)
        {
            lastSelection = selection;
            int row = Host.EditingScreen ? Count - 1 : Array.IndexOf(Plan.Shots, S.CurrentShot);
            first = Math.Clamp(first, Math.Max(0, row - MaxRows + 1), row);
        }
        first = Math.Clamp(first, 0, Math.Max(0, Count - MaxRows));
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        if (Busy || Count <= MaxRows) return;
        first = Math.Clamp(first - Math.Sign(e.Delta.Y), 0, Count - MaxRows);
        InvalidateVisual();
        e.Handled = true;
    }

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
        void Mark(float x, float y)
        {
            paint.Color = SKColor.Parse("#FFD185");
            c.Save();
            c.Translate(x, y);
            c.RotateDegrees(45);
            c.DrawRect(-3.6f, -3.6f, 7.2f, 7.2f, paint);
            c.Restore();
        }
        Label(Count > MaxRows ? $"트랙    {first + 1}–{first + MaxRows} / {Count}   휠 ↕" : "트랙   /   사용 길이", 16, 21, Ui.Quiet);
        for (int i = first; i < Math.Min(first + MaxRows, Count); i++)
        {
            float y = Top + Row * (i - first);
            bool effect = i == Plan.Shots.Length;
            bool selected = effect ? Host.EditingScreen : !Host.EditingScreen && Plan.Shots[i] == S.CurrentShot;
            paint.Color = SKColor.Parse(selected ? "#22343D" : Ui.SurfaceColor);
            c.DrawRect(0, y, width, Row - 2, paint);
            if (effect)
            {
                var e = draft ?? proposal?.Screen ?? Plan.Screen!;
                bool cover = e.Mode == ScreenMode.Cover;
                Label("FX", 16, y + 27, "#D7AFF7");
                Label(cover ? "가림 전환" : e.Mode == ScreenMode.Flash ? "플래시" : "틴트", 45, y + 27, Ui.Ink);
                Label("24f", Left - 16, y + 27, Ui.Quiet, SKTextAlign.Right);
                float left = X(e.Start), right = X(e.Start + ScreenEdit.Length);
                paint.Color = SKColor.Parse("#8868A8");
                c.DrawRoundRect(left, y + 7, right - left, Row - 16, 5, 5, paint);
                if (cover)
                {
                    float a = X(e.Start + ScreenEdit.Covered), b = X(e.Start + ScreenEdit.Release);
                    paint.Color = SKColor.Parse(e.Warning == null ? "#CFB3F2" : Ui.Orange);
                    c.DrawRect(a, y + 7, b - a, Row - 16, paint);
                    if (b - a > 48) Label("가림", (a + b) / 2, y + 27, Ui.Deep, SKTextAlign.Center);
                    Mark(X(e.Cut), y + 7);
                    if (a - left > 30)
                    {
                        Label("A", (a + left) / 2, y + 27, Ui.Ink, SKTextAlign.Center);
                        Label("B", (b + right) / 2, y + 27, Ui.Ink, SKTextAlign.Center);
                    }
                }
                continue;
            }
            var shot = (proposal ?? Plan).Shots[i];
            Label(NameOf(i), 16, y + 27, selected ? Ui.Accent : Ui.Quiet);
            c.Save();
            c.ClipRect(new(36, y, Left - 62, y + Row));
            Label(shot.Name, 38, y + 27, Ui.Ink);
            c.Restore();
            Label(shot.Length + "f", Left - 16, y + 27, Ui.Quiet, SKTextAlign.Right);
            float start = X(shot.Start), end = X(shot.Start + shot.Length);
            var t = shot.Timing(S.Document);
            float hold = Math.Clamp(X(t.Hold * S.Fps), start, end);
            float exit = Math.Clamp(X(t.Leave * S.Fps), hold, end);
            bool group = shot.CompositionId != null;
            bool valid = group || shot.Uniform || shot.FullLength >= Shot.Minimum;
            if (group) { hold = start; exit = end; }
            paint.Color = SKColor.Parse(!valid ? Ui.Orange : selected ? Ui.Accent : "#92B7ED");
            c.DrawRoundRect(start, y + 7, Math.Max(1, end - start), Row - 16, 5, 5, paint);
            if (!valid) continue;
            paint.Color = SKColor.Parse(group ? selected ? "#277970" : "#385F87" : selected ? "#367F77" : "#426497");
            c.DrawRect(hold, y + 7, exit - hold, Row - 16, paint);
            if (hold - start >= 46) Label("진입", (start + hold) / 2, y + 27, Ui.Deep, SKTextAlign.Center);
            if (end - exit >= 46) Label("퇴장", (exit + end) / 2, y + 27, Ui.Deep, SKTextAlign.Center);
            if (exit - hold >= 85)
            {
                string caption = group ? $"합성  ·  {S.Data.Composition(shot.CompositionId!).Shots.Length}컷" : shot.Uniform ? $"속도  {100 * t.SourceDuration * S.Fps / shot.FullLength:0.#}%" :
                    $"유지  {Math.Round((exit - hold) / Unit)}f";
                if (shot.Cycle != null && exit - hold > 160) caption += "    ·    반복 12f";
                Label(caption, (hold + exit) / 2, y + 27, "#FFFFFF", SKTextAlign.Center);
            }
            if (shot.Cycle != null && Unit * ShotTime.Period > 10)
            {
                paint.Color = SKColor.Parse("#BDF5FFEB");
                for (double f = t.Hold * S.Fps + ShotTime.Period; X(f) < exit - 1; f += ShotTime.Period)
                    if (X(f) > hold) c.DrawRect(X(f), y + Row - 14, 1, 5, paint);
            }
            if (end - start > 24)
            {
                paint.Color = SKColor.Parse(Ui.Deep);
                c.DrawRect(start + 4, y + 15, 2, 14, paint);
                c.DrawRect(end - 6, y + 15, 2, 14, paint);
            }
            foreach (var band in shot.Bands ?? [])
            {
                int left = Math.Max(shot.TrimIn, band.Start), right = Math.Min(shot.TrimIn + shot.Length, band.End);
                if (left >= right) continue;
                paint.Color = SKColor.Parse(band.Bypass ? "#68748B" : "#DEA9FF");
                c.DrawRoundRect(X(shot.Start - shot.TrimIn + left), y + Row - 10, (float)(Unit * (right - left)), 4, 2, 2, paint);
            }
            foreach (var marker in S.Markers(shot)) Mark(X(marker.Frame), y + 7);
        }
        int step = 1;
        while (step < 1_000_000 && step * Unit < 52) step *= 2;
        for (int f = 0; f <= 1_000_000 && X(f) < width - 12; f += step)
        {
            Label(f.ToString(), X(f), 20, Ui.Quiet, SKTextAlign.Center);
            paint.Color = SKColor.Parse("#29ACBCD0");
            c.DrawLine(X(f), Top - 5, X(f), height - 4, paint);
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
        int row = p.Y < Top ? -1 : first + (int)Math.Floor((p.Y - Top) / Row);
        tool = Tool.Scrub;
        if (row >= 0 && row < Count)
        {
            bool fx = row == Plan.Shots.Length;
            if (!fx) S.SelectShot(Plan.Shots[row].Id);
            Host.ShowTrack(fx);
            if (p.X < Left) return;
            if (fx)
            {
                var track = Plan.Screen!;
                if (track.Mode == ScreenMode.Cover && Math.Abs(p.X - X(track.Cut)) < 9)
                    tool = Tool.Cut;
                else if (p.X >= X(track.Start) && p.X <= X(track.Start + ScreenEdit.Length)) tool = Tool.Screen;
                if (tool != Tool.Scrub) screen = track;
            }
            else
            {
                var shot = Plan.Shots[row];
                double start = X(shot.Start), end = X(shot.Start + shot.Length);
                double grip = Math.Min(11, Unit * shot.Length * .35);
                if (p.X >= start - 3 && p.X <= end + 3)
                {
                    origin = shot;
                    bool trim = shot.CompositionId != null || TrimEdges || e.KeyModifiers.HasFlag(KeyModifiers.Control);
                    bool slip = SlipMode || e.KeyModifiers.HasFlag(KeyModifiers.Alt);
                    tool = p.X - start < grip ? Tool.TrimLeft : end - p.X < grip ?
                        (trim ? Tool.TrimRight : Tool.Retime) : slip ? Tool.Slip : Tool.Move;
                }
            }
        }
        if (p.X < Left && tool == Tool.Scrub) return;
        pressX = p.X;
        pointer = e.Pointer;
        pointer.Capture(this);
        Update(p, e.KeyModifiers);
    }

    private IEnumerable<double> Anchors()
    {
        yield return S.Time * S.Fps;
        foreach (var other in Plan.Shots)
        {
            if (origin?.Id == other.Id) continue;
            yield return other.Start;
            yield return other.Start + other.Length;
            foreach (var m in S.Markers(other)) yield return m.Frame;
        }
        if (screen == null && Plan.Screen is { } fx)
        {
            yield return fx.Start;
            yield return fx.Start + ScreenEdit.Length;
            if (fx.Mode == ScreenMode.Cover) yield return fx.Cut;
        }
    }

    private int Snapped(int delta, KeyModifiers modifiers)
    {
        if (tool == Tool.Slip || delta == 0 || !Snap || modifiers.HasFlag(KeyModifiers.Shift)) return delta;
        IEnumerable<double> moving = tool switch
        {
            Tool.Move => new double[] { origin!.Start, origin.Start + origin.Length }.Concat(S.Markers(origin).Select(m => m.Frame)),
            Tool.TrimLeft => [origin!.Start],
            Tool.Screen => screen!.Mode == ScreenMode.Cover && screen.Linked ?
                [screen.Start, screen.Start + 12, screen.Start + ScreenEdit.Length, screen.Cut] :
                [screen.Start, screen.Start + 12, screen.Start + ScreenEdit.Length],
            Tool.Cut => [screen!.Cut],
            _ => [origin!.Start + origin.Length]
        };
        double nearest = 6 / Unit;
        int result = delta;
        var anchors = Anchors().ToArray();
        foreach (var at in moving)
            foreach (var target in anchors)
            {
                double distance = Math.Abs(at + delta - target);
                if (distance >= nearest || distance > 3) continue;
                nearest = distance;
                result = (int)Math.Round(target - at);
            }
        return result;
    }

    private void Update(Point p, KeyModifiers modifiers)
    {
        if (tool == Tool.Scrub)
        {
            S.Seek(S.Snap((p.X - Left) / Unit / S.Fps));
            Host.Sample();
            return;
        }
        int delta = Snapped((int)Math.Round((p.X - pressX) / Unit), modifiers);
        if (screen != null)
        {
            draft = tool == Tool.Cut ? screen with { Cut = Math.Max(0, screen.Cut + delta) } : screen.Move(Math.Max(0, screen.Start + delta));
            Host.Notify(draft.Warning ?? $"화면 시작 {draft.Start}f    끝 {draft.Start + ScreenEdit.Length}f    ·    놓아서 적용", draft.Warning != null);
        }
        else if (origin is { } shot)
        {
            var next = tool switch
            {
                Tool.Slip => shot.Slip(Math.Clamp(delta, -shot.TrimIn, shot.TrimOut)),
                Tool.TrimLeft => shot.Trim(true, Math.Clamp(delta, -(S.Ripple ? shot.TrimIn : Math.Min(shot.TrimIn, shot.Start)), shot.Length - 1)),
                Tool.TrimRight => shot.Trim(false, Math.Clamp(-delta, -shot.TrimOut, shot.Length - 1)),
                Tool.Retime => shot with { Length = Math.Max(1, shot.Length + delta) },
                _ => shot with { Start = Math.Max(0, shot.Start + delta) }
            };
            if (next == proposed) return;
            proposed = next;
            proposal = Plan.Edit(shot, next, S.Ripple);
            var visible = proposal.Shots.Single(s => s.Id == shot.Id);
            try
            {
                if (next == shot) S.CancelPreview();
                else S.PreviewPlan(proposal);
                Host.Sample();
                string state = tool == Tool.Slip ? $"슬립 {next.TrimIn - shot.TrimIn:+0;-0;0}f    앞 {next.TrimIn}f · 뒤 {next.TrimOut}f" :
                    $"시작 {visible.Start}f    길이 {visible.Length}f" + (S.Ripple ? "    ·    리플" : "");
                Host.Notify($"{shot.Name}    ·    {state}    ·    놓아서 적용     Esc  취소");
            }
            catch (Exception ex)
            {
                S.CancelPreview();
                Host.Sample();
                Host.Notify(ex.Message, true);
            }
        }
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pointer == e.Pointer) Update(e.GetPosition(this), e.KeyModifiers);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (pointer != e.Pointer) return;
        Update(e.GetPosition(this), e.KeyModifiers);
        var shot = proposed == origin ? null : proposed;
        var fx = draft;
        Cancel();
        if (shot != null) Host.Change(() => S.UpdateShot(shot));
        if (fx != null) Host.Change(() => S.SetScreen(fx));
    }

    public void Cancel()
    {
        var held = pointer;
        pointer = null;
        if (proposal != null && S.Arranging) { S.CancelPreview(); Host.Sample(); }
        proposal = null;
        origin = proposed = null;
        screen = draft = null;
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
