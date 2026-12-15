using Avalonia.Controls;
using Avalonia.Layout;
using SkiaSharp;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly ScrollViewer trackInspector = new() { Padding = new Avalonia.Thickness(0, 0, 6, 0) };
    private readonly ContentControl shotChoices = new();
    private readonly ContentControl cyclePicker = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly StackPanel screenProperties = new() { Spacing = 5 };
    private StackPanel placementProperties = null!;
    private TextBox trimIn = null!, trimOut = null!;
    private Button screenTab = null!, protect = null!, uniform = null!;
    private readonly TextBlock plateState = Label("", Accent, 13, true);
    internal bool EditingScreen { get; private set; }
    private ScreenEdit ScreenTrack => Session.Data.Arrangement!.Screen!;

    internal void ShowTrack(bool screen)
    {
        EditingScreen = screen;
        Refresh();
    }

    private void ToggleScreen()
    {
        if (Session.Data.Arrangement!.Screen == null)
        {
            int frame = (int)Math.Round(Session.Time * Session.Fps);
            Change(() => Session.SetScreen(new(frame, frame + 12)));
            if (Session.Data.Arrangement!.Screen == null) return;
        }
        ShowTrack(!EditingScreen);
    }

    private async Task LoadPlate(bool after)
    {
        try
        {
            var path = await PickPng();
            if (path == null) return;
            var hash = Session.Pictures.Add(File.ReadAllBytes(path));
            Change(() => Session.SetPlate(after, hash, path));
        }
        catch (Exception ex) { Notify(ex.Message, true); }
    }

    private void BuildScreenInspector()
    {
        var panel = screenProperties.Children;
        panel.Clear();
        var screen = ScreenTrack;
        bool cover = screen.Mode == ScreenMode.Cover;
        void Edit(Func<ScreenEdit, ScreenEdit> change) => Change(() => Session.SetScreen(change(ScreenTrack)));
        void Frame(string name, string caption, int value, Func<ScreenEdit, int, ScreenEdit> apply)
        {
            var box = Field(Number(value), text =>
            {
                if (!int.TryParse(text, out int f)) throw new FormatException("정수 프레임을 입력하세요.");
                Session.SetScreen(apply(ScreenTrack, f));
            }, true);
            box.Name = name;
            panel.Add(Line("100,*,25", Label(caption, Quiet), box, Label("  f", Quiet)));
        }
        panel.Add(Line("*,Auto", Label("화면 트랙", Ink, 16, true), Btn("트랙 제거", () => Change(() => Session.SetScreen(null)))));
        panel.Add(Btn("화면만 내보내기  ·  24f", () => _ = Export(screenOnly: true), "선택한 효과와 입력만 0f부터 실행하는 Unity 파일", Active, Accent));
        panel.Add(Choice(["가림 전환", "플래시", "틴트"], (int)screen.Mode, i =>
            Edit(e => e with { Mode = (ScreenMode)i })));
        panel.Add(plateState);
        panel.Add(new PlatePreview(this) { Height = 76 });
        var openB = Btn("B  그림 열기", () => _ = LoadPlate(true));
        openB.IsEnabled = cover;
        panel.Add(Line("*,5,*", Btn("A  그림 열기", () => _ = LoadPlate(false)), new Border(), openB));
        panel.Add(Line("*,5,*", Btn("A  비우기", () => Edit(e => e with { Before = "" })), new Border(),
            Btn("B  비우기", () => Edit(e => e with { After = "" }))));
        Frame("ScreenStart", "시작", screen.Start, (e, f) => e.Move(f));
        if (cover)
        {
            Frame("ScreenCut", "교체 마커", screen.Cut, (e, f) => e with { Cut = f });
            panel.Add(Label($"교체 가능   {screen.Start + 8}f 이상   {screen.Start + 16}f 미만", screen.Warning == null ? Accent : Orange, 12));
            var link = Btn(screen.Linked ? "마커 연동" : "마커 고정", () => Edit(e => e with { Linked = !e.Linked }),
                "시작을 움직일 때 교체 시각도 함께 옮깁니다.");
            Highlight(link, screen.Linked);
            panel.Add(Line("*,5,*", link, new Border(), Btn("중앙으로 복원", () => Edit(e => e with { Cut = e.Start + 12 }))));
        }
        else
        {
            var gain = Field(Number(screen.Strength * 100), text => Session.SetScreen(ScreenTrack with { Strength = (float)Parse(text) / 100 }), true);
            panel.Add(Line("100,*,25", Label("최대 강도", Quiet), gain, Label(" %", Quiet)));
        }
        var color = Field(screen.Color, text => Session.SetScreen(ScreenTrack with { Color = text }));
        panel.Add(Line("100,*", Label(cover ? "덮개 색" : "효과 색", Quiet), color));
        panel.Add(Label("재생 헤드에 맞추기", Ink, 13, true));
        Button Align(string text, int offset) => Btn(text, () => Edit(e => e.Move((int)Math.Round(Session.Time * Session.Fps) - offset)));
        var alignCut = Align("마커", screen.Cut - screen.Start);
        alignCut.IsEnabled = cover && screen.Linked;
        panel.Add(Line("*,4,*,4,*,4,*", Align("시작", 0), new Border(), Align("중앙", 12), new Border(),
            Align("끝", 24), new Border(), alignCut));
        if (cover)
        {
            panel.Add(Label("경계 확인", Ink, 13, true));
            Button Go(string text, int at) => Btn(text, () => Jump(Session.Document.Seconds(at)));
            panel.Add(Line("*,4,*,4,*", Go("가림", screen.Start + 8), new Border(), Go("교체", screen.Cut),
                new Border(), Go("공개", screen.Start + 16)));
        }
    }

    private string SampleScreen(double frame)
    {
        var e = ScreenTrack;
        string value;
        if (e.Mode == ScreenMode.Cover)
        {
            bool next = Session.Player.Frame.Pose[new(ScreenEdit.Stage, "screen.side")].Number > .5;
            string phase = frame < e.Start ? "대기" : frame < e.Start + 8 ? "닫는 중" :
                frame < e.Start + 16 ? "완전 가림" : frame < e.Start + 24 ? "여는 중" : "종료";
            value = $"현재 입력  {(next ? "B" : "A")}    ·    {phase}    ·    교체 {e.Cut}f";
        }
        else value = $"단일 입력  A    ·    {e.Start} ~ {e.Start + 24}f";
        plateState.Text = value;
        return value;
    }

    private sealed class PlatePreview(MainWindow host) : Surface(host)
    {
        protected override void Paint(SKCanvas canvas, float width, float height)
        {
            canvas.Clear(SKColor.Parse(Deep));
            if (S.Data.Arrangement?.Screen is not { } screen) return;
            float w = (width - 6) / 2;
            void Draw(string id, float x)
            {
                if (id == "") return;
                using var image = SKImage.FromBitmap(S.Bitmap(id));
                canvas.DrawImage(image, SKRect.Create(x, 0, w, height), new SKSamplingOptions(SKFilterMode.Linear));
            }
            Draw(screen.Before, 0);
            if (screen.Mode == ScreenMode.Cover) Draw(screen.After, w + 6);
        }
    }
}
