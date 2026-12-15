using Avalonia.Controls;
using Avalonia.Layout;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly ContentControl editorBody = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private Control sourcePanel = null!, placementPanel = null!;
    private readonly Stage shotStage;
    private readonly PlacementTimeline shots;
    private readonly TextBlock shortcuts = Label("", Quiet, 11);
    private Button switchView = null!;
    private readonly TextBlock sourceInfo = Label("", Ink, 14, true);
    private readonly TextBlock shotTime = Label("", Orange, 13, true);
    private readonly TextBlock shotBreakdown = Label("", Accent, 12, true);
    private readonly TextBlock shotSlot = Label("", Quiet, 12);
    private TextBox shotFrame = null!, shotStart = null!, shotLength = null!, shotX = null!, shotY = null!, shotName = null!;
    private Button shotPlay = null!, shotLoop = null!, firstShot = null!, secondShot = null!, resetSlot = null!;

    private async Task OpenCounter()
    {
        if (await MayLeave()) Switch(Demo.Counter(), "반격 컷인");
    }

    private async Task OpenComposite()
    {
        if (await MayLeave()) Switch(Demo.Composite(), "사선 컷인");
    }

    private async Task OpenLanding()
    {
        if (await MayLeave()) Switch(Demo.Landing(), "착지 컷인");
    }

    private void FocusEditor()
    {
        if (Session.Arranging) shots.Focus();
        else stage.Focus();
    }

    private void SwitchView()
    {
        if (Session.Arranging) Session.ShowSource();
        else if (Session.Data.Arrangement == null) Session.CreatePair();
        else Session.ShowArrangement();
    }

    private void ShowWorkspace()
    {
        bool arrange = Session.Arranging;
        switchView.Content = arrange ? "원본 편집 · 2곳" : Session.Data.Arrangement == null ? "두 배치 만들기" : "배치 보기";
        shortcuts.Text = arrange ? "Space   재생     ←  →   프레임     막대   이동     오른쪽 끝   길이     Esc   취소"
            : "Space   재생     ←  →   프레임     K   키     F   선택 맞춤     Esc   취소";
        var panel = arrange ? placementPanel : sourcePanel;
        if (editorBody.Content != panel) editorBody.Content = panel;
    }

    private void PickShot(int index)
    {
        var s = Session;
        var shot = s.Data.Arrangement!.Shots[index];
        s.SelectShot(shot.Id);
        double frame = s.Time * s.Fps;
        if (frame < shot.Start || frame >= shot.Start + shot.Length) s.Seek((shot.Start + Shot.Entry) / (double)s.Fps);
        Refresh();
    }

    private Control PlacementWorkspace()
    {
        TextBox Input(string id, Func<Shot, string, Shot> change)
        {
            var field = Field("", text => Session.UpdateShot(change(Session.CurrentShot, text)), id != "ShotName");
            field.Name = id;
            return field;
        }
        static int Frames(string text) => int.TryParse(text, out int value) ? value :
            throw new FormatException("프레임은 정수로 입력하세요.");
        shotName = Input("ShotName", (s, text) => s with { Name = text });
        shotStart = Input("ShotStart", (s, text) => s with { Start = Frames(text) });
        shotLength = Input("ShotLength", (s, text) => s with { Length = Frames(text) });
        shotX = Input("ShotX", (s, text) => s with { X = (float)Parse(text) });
        shotY = Input("ShotY", (s, text) => s with { Y = (float)Parse(text) });
        firstShot = Btn("배치 A", () => PickShot(0));
        secondShot = Btn("배치 B", () => PickShot(1));
        resetSlot = Btn("원본 그림 복원", () => Change(() => Session.UpdateShot(Session.CurrentShot with { Picture = null })));
        var fields = Rows("40,36,34,36,30,34,36,34,31,35,35,39",
            Line("*,Auto", Label("배치 편집", Ink, 16, true), Across(firstShot, secondShot)),
            Line("48,*", Label("이름", Quiet), shotName),
            Line("*,Auto", Label("시간", Ink, 14, true), Label("프레임  ·  최소 14", Quiet, 12)),
            Line("41,*,12,41,*", Label("시작", Quiet), shotStart, new Border(), Label("길이", Quiet), shotLength),
            shotBreakdown,
            Line("*,Auto", Label("위치 보정", Ink, 14, true), Label("px", Quiet)),
            Line("26,*,12,26,*", Label("X", Quiet), shotX, new Border(), Label("Y", Quiet), shotY),
            Label("그림 슬롯", Ink, 14, true), shotSlot,
            Line("*,6,*", Btn("PNG 교체", () => _ = Import(PictureEdit.Shot)), new Border(), Btn("그림 목록", () => _ = PickSprite())),
            resetSlot, Line("*,6,*", Btn("착지 예제 열기", () => _ = OpenLanding(), "원화 등록점과 곡선 편집 예제", Active, Accent),
                new Border(), Btn("합성 예제 열기", () => _ = OpenComposite(), "알파 매트와 효과 순서", Active, Accent)));
        var inspectorArea = Box(new ScrollViewer { Content = new StackPanel { Children = { fields, instanceEffects } } }, SurfaceColor, 16, 8);
        var monitor = Rows("42,*", Box(Line("*,Auto", Across(Label("공유 원본", Accent, 12, true), sourceInfo),
            Label("선택한 배치만 수정됩니다", Quiet, 12)), Deep, 16), shotStage);
        shotPlay = Btn("▶  재생", TogglePlay, "Space", "#D2DFF1", Deep);
        shotPlay.Width = 75;
        shotLoop = Btn("반복", () => { repeat = !repeat; Sample(); });
        shotFrame = Field("", value => Session.Seek(Frames(value) / (double)Session.Fps), true);
        shotFrame.Name = "ShotFrame";
        shotFrame.Width = 70;
        var bar = Line("170,Auto,*,Auto", Label("배치 타임라인", Ink, 14, true),
            Across(Label("장면", Quiet), shotFrame), shotTime,
            Across(Btn("처음", () => Jump(0)), Btn("◀", () => Step(-1)), shotPlay, Btn("▶", () => Step(1)), shotLoop));
        return Rows("*,44,162", Line("*,2,294", monitor, new Border(), inspectorArea), Box(bar, SurfaceColor, 16), shots);
    }

    private void RefreshShots()
    {
        var s = Session;
        var pair = s.Data.Arrangement!;
        var current = s.CurrentShot;
        var a = current == pair.Shots[0];
        Highlight(firstShot, a);
        Highlight(secondShot, !a);
        sourceInfo.Text = $"   {s.Document.Clips[0].Name}    /    {s.Document.Clips[0].Duration * s.Fps:0.##}f    ·    {s.Fps} fps    ·    2곳 사용";
        shotName.Text = current.Name;
        shotStart.Text = Number(current.Start);
        shotLength.Text = Number(current.Length);
        shotX.Text = Number(current.X);
        shotY.Text = Number(current.Y);
        shotBreakdown.Text = $"진입 {Shot.Entry}f     +     유지 {current.Length - Shot.Minimum}f     +     퇴장 {Shot.Exit}f";
        resetSlot.IsEnabled = current.Picture != null;
        ShowInstanceEffects();
        var slot = s.Document.Nodes.Single(n => n.Id == pair.Slot);
        shotSlot.Text = slot.Name + (current.Picture == null ? "    /    원본 그림 사용" : "    /    개별 그림 사용");
    }

    private void SampleShots()
    {
        var s = Session;
        alert.IsVisible = s.Warning != null;
        alert.Text = s.Warning ?? "";
        shotPlay.Content = s.Player.Playing ? "Ⅱ  정지" : "▶  재생";
        Highlight(shotLoop, repeat);
        var shot = s.CurrentShot;
        double frame = s.Time * s.Fps;
        double local = frame - shot.Start;
        string mapping = local >= 0 && local < shot.Length ? $"배치  {local:0.##}f      원본  {s.SourceTime * s.Fps:0.##}f" : "선택한 배치 밖";
        if (!shotFrame.IsFocused) shotFrame.Text = Number(Math.Round(frame));
        shotTime.Text = $"   /   {s.Duration * s.Fps:0}f        {mapping}";
        shotStage.InvalidateVisual();
        shots.InvalidateVisual();
    }
}
