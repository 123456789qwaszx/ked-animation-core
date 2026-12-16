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
    private StackPanel pairButtons = null!;
    private readonly ContentControl sizing = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private Button editCycle = null!;
    private Button shotPlay = null!, shotLoop = null!, firstShot = null!, secondShot = null!, resetSlot = null!;

    private async Task OpenCounter()
    {
        if (await MayLeave()) Switch(Demo.Counter(), "반격 컷인");
    }

    private async Task OpenSequence()
    {
        if (await MayLeave()) Switch(Demo.Composite(sequence: true), "시간과 전환");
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
        switchView.Content = arrange ? Session.CurrentShot.CompositionId != null ? "합성 열기" :
            $"원본 편집 · {Session.Data.CountUses(s => s.CompositionId == null)}곳" : Session.Data.Arrangement == null ? "두 배치 만들기" : "배치 보기";
        shortcuts.Text = arrange ? "막대   이동     Alt   슬립     Ctrl   트림     Shift   스냅 해제     Esc   취소"
            : "Q W E R   도구     D   피벗     Space   재생     K   키     Esc   취소";
        var panel = arrange ? placementPanel : sourcePanel;
        if (editorBody.Content != panel) editorBody.Content = panel;
    }

    private void PickShot(int index)
    {
        var s = Session;
        var shot = s.Plan.Shots[index];
        EditingScreen = false;
        s.SelectShot(shot.Id);
        double frame = s.Time * s.Fps;
        if (frame < shot.Start || frame >= shot.Start + shot.Length) s.Seek(Math.Clamp(shot.Timing(s.Document).Hold, s.Document.Seconds(shot.Start), s.Document.Seconds(shot.Start + shot.Length - 1)));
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
        pairButtons = Across(firstShot, secondShot);
        editCycle = Btn("키", () => Change(Session.OpenCycle), "현재 반복 시각의 원본 키 편집");
        resetSlot = Btn("원본 그림 복원", () => Change(() => Session.UpdateShot(Session.CurrentShot with { Picture = null, Sizing = SlotSizing.Stretch })));
        trimIn = Input("ShotTrimIn", (s, text) => s.Trim(true, Frames(text) - s.TrimIn));
        trimOut = Input("ShotTrimOut", (s, text) => s.Trim(false, Frames(text) - s.TrimOut));
        uniform = Btn("전체 비례", () => Change(() => Session.UpdateShot(Session.CurrentShot with { Uniform = true })),
            "진입과 퇴장을 포함한 전체 원본의 속도를 변경합니다.");
        protect = Btn("유지 연장", () => Change(() => Session.UpdateShot(Session.CurrentShot with { Uniform = false })),
            "진입 8f와 퇴장 6f의 속도를 고정합니다.");
        timingKind = Line("*,5,*", protect, new Border(), uniform);
        repeatRow = Line("62,*,4,34", Label("유지 반복", Quiet, 12), cyclePicker, new Border(), editCycle);
        var header = Line("*,Auto", Label("배치 편집", Ink, 16, true), shotChoices);
        basicFields.Children.AddRange([
            Line("48,*", Label("이름", Quiet), shotName),
            timingKind,
            Line("41,*,12,41,*", Label("시작", Quiet), shotStart, new Border(), Label("길이", Quiet), shotLength),
            shotBreakdown,
            Line("55,*,10,55,*", Label("앞 트림", Quiet, 12), trimIn, new Border(), Label("뒤 트림", Quiet, 12), trimOut),
            repeatRow,
            Line("*,5,*", Btn("배치 복제", () => Change(Session.DuplicateShot)), new Border(),
                Across(Btn("↑", () => Change(() => Session.MoveLane(-1)), "이전 트랙으로"), Btn("↓", () => Change(() => Session.MoveLane(1)), "다음 트랙으로"),
                    Btn("삭제", () => Change(Session.RemoveShot), "현재 배치 삭제"))),
            Line("26,*,12,26,*", Label("X", Quiet), shotX, new Border(), Label("Y", Quiet), shotY)
        ]);
        pictureRows.Children.AddRange([
            Line("*,6,*", Btn("착지 예제 열기", () => _ = OpenLanding(), "원화 등록점과 곡선 편집 예제", Active, Accent),
                new Border(), Btn("합성 예제 열기", () => _ = OpenComposite(), "알파 매트와 효과 순서", Active, Accent)),
            shotSlot,
            Line("*,6,*", Btn("PNG 교체", () => _ = Import(PictureEdit.Shot)), new Border(), Btn("그림 목록", () => _ = PickSprite())),
            Line("*,5,*", resetSlot, new Border(), sizing), instanceEffects
        ]);
        placementProperties = new StackPanel { Spacing = 6, Children =
            { header, PlacementTabs(), basicFields, pictureRows, sequenceFields } };
        var inspectorArea = Box(trackInspector, SurfaceColor, 14, 8);
        screenTab = Btn("화면 트랙", ToggleScreen, "화면 전환과 단일 화면 효과");
        upScope = Btn("↑ 상위", () => Change(Session.LeaveComposition), "원래 배치의 장면 시각으로 돌아갑니다.", Active, Accent);
        upScope.Name = "LeaveComposition";
        var monitor = Rows("42,*", Box(Line("Auto,*,Auto", upScope, sourceInfo,
            Across(Btn("편집 예제", () => _ = OpenSequence(), "세 배치와 24f 전환", Active, Accent), screenTab)), Deep, 16), shotStage);
        shotPlay = Btn("▶  재생", TogglePlay, "Space", "#D2DFF1", Deep);
        shotPlay.Width = 75;
        shotLoop = Btn("반복", () => { repeat = !repeat; Sample(); });
        shotFrame = Field("", value => Session.Seek(Frames(value) / (double)Session.Fps), true);
        shotFrame.Name = "ShotFrame";
        shotFrame.Width = 70;
        var snap = Btn("스냅", () => { shots.Snap = !shots.Snap; Sample(); }, "재생 헤드와 다른 배치의 양 끝 및 마커에 맞춤");
        snap.Click += (_, _) => Highlight(snap, shots.Snap);
        Highlight(snap, shots.Snap);
        var trim = Btn("트림", () => shots.TrimEdges = !shots.TrimEdges, "오른쪽 끝을 끌어 속도를 유지하며 잘라냅니다. Ctrl로 일시 전환");
        trim.Click += (_, _) => Highlight(trim, shots.TrimEdges);
        slipButton = Btn("슬립", () => { shots.SlipMode = !shots.SlipMode; Sample(); }, "막대 안쪽을 끌어 앞뒤 트림 여유 안에서 원본 시각을 옮깁니다. Alt로 일시 전환");
        slipButton.Name = "SlipMode";
        rippleButton = Btn("리플", () => { Session.Ripple = !Session.Ripple; Sample(); }, "길이 변경·트림·삭제 시 기존 끝 이후에 시작하는 배치와 화면 트랙을 함께 이동합니다.");
        rippleButton.Name = "RippleMode";
        var bar = Line("Auto,Auto,*,Auto", Across(snap, trim, slipButton, rippleButton, new Border { Width = 10 }),
            Across(Label("장면", Quiet), shotFrame), shotTime,
            Across(Btn("처음", () => Jump(0)), Btn("◀", () => Step(-1)), shotPlay, Btn("▶", () => Step(1)), shotLoop));
        return Rows("*,44,Auto", Line("*,2,308", monitor, new Border(), inspectorArea), Box(bar, SurfaceColor, 16), shots);
    }

    private void RefreshShots()
    {
        var s = Session;
        var pair = s.Plan;
        var current = s.CurrentShot;
        upScope.IsVisible = s.Nested;
        screenTab.IsVisible = !s.Nested;
        if (pair.Screen == null) EditingScreen = false;
        shots.FitLanes();
        screenTab.Content = EditingScreen ? "배치 속성" : pair.Screen == null ? "+ 화면 트랙" : "화면 트랙";
        Highlight(screenTab, EditingScreen);
        sourceInfo.Text = s.Nested
            ? $"   /   {s.ScopeSource.Name}    ·    {s.ScopeSource.Duration}f    ·    공유 편집 {s.CompositionUses(s.ScopeSource.Id)}곳 반영"
            : $"{s.Document.Clips[0].Name}    /    {s.Document.Clips[0].Duration * s.Fps:0.##}f    ·    {s.Fps} fps    ·    {pair.Shots.Length}개 배치";
        var content = EditingScreen ? screenProperties : placementProperties;
        if (trackInspector.Content != content)
        {
            trackInspector.Content = content;
            trackInspector.Offset = default;
        }
        if (EditingScreen) { BuildScreenInspector(); return; }
        int index = Array.IndexOf(pair.Shots, current);
        if (pair.Shots.Length == 2)
        {
            Highlight(firstShot, index == 0);
            Highlight(secondShot, index == 1);
            shotChoices.Content = pairButtons;
        }
        else
        {
            var list = Choice(pair.Shots.Select((shot, i) => $"{PlacementTimeline.NameOf(i)}   {shot.Name}").ToArray(), index, PickShot);
            list.Width = 154;
            shotChoices.Content = list;
        }
        Highlight(uniform, current.Uniform);
        Highlight(protect, !current.Uniform);
        trimIn.Text = Number(current.TrimIn);
        trimOut.Text = Number(current.TrimOut);
        var tracks = s.Document.Clips[0].Tracks.Where(t => t.Curve != null).Select(t => t.Channel).ToList();
        string Title(Ked.Animation.Authoring.ChannelRef c) => s.Document.Nodes.Single(n => n.Id == c.Node).Name + " · " + Motion.Label(c.Property);
        cyclePicker.Content = Choice(["반복 없음", .. tracks.Select(Title)], current.Cycle == null ? 0 : tracks.IndexOf(current.Cycle) + 1,
            i => Change(() => s.UpdateShot(s.CurrentShot with { Cycle = i == 0 ? null : tracks[i - 1] })));
        shotName.Text = current.Name;
        shotStart.Text = Number(current.Start);
        shotLength.Text = Number(current.Length);
        shotX.Text = Number(current.X);
        shotY.Text = Number(current.Y);
        ShowSequenceFields(s, current, index);
        if (current.CompositionId is { } groupId)
        {
            shotBreakdown.Text = $"{s.Data.Composition(groupId).Name}    ·    원본 {s.Data.Composition(groupId).Duration}f    ·    {s.CompositionUses(groupId)}곳 공유";
            return;
        }
        shotBreakdown.Text = current.Uniform
            ? $"전체 속도  {s.Document.Clips[0].Duration * s.Fps * 100 / current.FullLength:0.##}%    ·    트림 전 {current.FullLength}f"
            : $"진입 8f   +   유지 {current.FullLength - Shot.Minimum}f   +   퇴장 6f  =  {current.FullLength}f";
        resetSlot.IsEnabled = current.Picture != null;
        var fitMode = Choice(["늘이기", "맞춤", "채우기"], (int)current.Sizing, i =>
            Change(() => s.UpdateShot(s.CurrentShot with { Sizing = (SlotSizing)i })));
        fitMode.IsEnabled = current.Picture is not (null or Motion.Solid);
        ToolTip.SetTip(fitMode, "교체한 PNG를 슬롯 기본 크기에 맞춥니다. 맞춤은 전체 표시, 채우기는 중앙 자르기입니다.");
        sizing.Content = fitMode;
        ShowInstanceEffects();
        var slot = s.Document.Nodes.Single(n => n.Id == pair.Slot);
        shotSlot.Text = slot.Name + (current.Picture == null ? "    /    원본 그림 사용" : "    /    개별 그림 사용");
    }

    private void SampleShots()
    {
        var s = Session;
        var warning = s.Data.Arrangement!.Screen?.Warning ?? s.Warning;
        alert.IsVisible = warning != null;
        alert.Text = warning ?? "";
        shotPlay.Content = s.Player.Playing ? "Ⅱ  정지" : "▶  재생";
        Highlight(shotLoop, repeat);
        Highlight(slipButton, shots.SlipMode);
        Highlight(rippleButton, s.Ripple);
        var shot = s.CurrentShot;
        double frame = s.Time * s.Fps;
        double local = frame - shot.Start;
        string mapping = local >= 0 && local < shot.Length ? $"배치  {local:0.##}f      원본  {s.SourceTime * s.Fps:0.##}f" : "선택한 배치 밖";
        if (shot.CompositionId != null) mapping = mapping.Replace("원본", "합성");
        editCycle.IsEnabled = shot.Timing(s.Document).CycleSource(s.Time) != null;
        if (EditingScreen) mapping = SampleScreen(frame);
        else if (shot.Timing(s.Document).CycleSource(s.Time) is { } phase) mapping += $"      반복  {(phase * s.Fps - Shot.Entry):0.##}/12f";
        if (!shotFrame.IsFocused) shotFrame.Text = Number(Math.Round(frame));
        shotTime.Text = $"   /   {s.Duration * s.Fps:0}f        {mapping}";
        shotStage.InvalidateVisual();
        shots.InvalidateVisual();
    }
}
