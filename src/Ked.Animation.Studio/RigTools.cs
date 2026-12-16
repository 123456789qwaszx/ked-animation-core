using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly TweenStrip tween;
    private readonly TextBlock scope = Label("", Accent, 12, true);
    private bool keepWorld = true;
    private int treeMode = 1;
    private Button rigTab = null!, displayTab = null!, setsTab = null!;
    private string setName = "";

    private static Button SelectButton(string text, Action<bool> action, string tip)
    {
        bool extend = false;
        var button = Btn(text, () => action(extend), tip);
        button.AddHandler(PointerPressedEvent, (_, e) => extend = e.KeyModifiers.HasFlag(KeyModifiers.Control), RoutingStrategies.Tunnel);
        button.AddHandler(KeyDownEvent, (_, e) => extend = e.KeyModifiers.HasFlag(KeyModifiers.Control), RoutingStrategies.Tunnel);
        return button;
    }

    private void ShowEditScope()
    {
        var s = Session;
        int locked = s.SelectedIds.Count(s.Locked.Contains);
        string channels = s.Channels.Count > 1 ? $"{s.Channels.Count}채널" : Motion.Label(s.Property);
        string label = locked == 0 ? s.ActiveCorrection?.Name ?? "원본" : $"잠금 {locked}";
        if (s.Data.Arrangement != null) label += $" · {s.Data.CountUses(shot => shot.CompositionId == null)}곳 반영";
        scope.Text = $"{label}  ·  {s.SelectedIds.Count}개 선택  ·  {channels}";
        scope.Foreground = Brush(locked > 0 ? Orange : Accent);
        string properties = string.Join(", ", s.ActiveChannels.Select(p => Motion.Label(p)));
        string action = locked > 0 ? "잠긴 대상을 제외하거나 잠금을 해제하세요." : s.ActiveCorrection is { } a ? $"K와 트윈은 ‘{a.Name}’에 기록합니다." : "K와 트윈은 원본 클립에 키를 기록합니다.";
        ToolTip.SetTip(scope, $"원본 클립  {s.Document.Clips[0].Name}\n활성  {s.Selected.Name} / {Motion.Label(s.Property)}\n선택 채널  {properties}\n{action}");
    }

    private Control RigBar()
    {
        scope.Name = "EditScope";
        var mode = Choice(["트윈", "푸시", "릴랙스", "이웃 키", "기본값", "홀드"], 0, index => { tween.Mode = (TweenMode)index; tween.Reset(); });
        var basis = Choice(["채널별 키", "공통 시각"], 0, index => tween.Common = index == 1);
        ToolTip.SetTip(basis, "각 속성의 앞뒤 키 또는 선택 채널 전체에서 가장 가까운 공통 시각을 사용합니다.");
        ToolTip.SetTip(tween, "끌어서 미리보기 · Shift 25% 단위 · 놓으면 현재 시각에 키 기록 · Esc 취소");
        var snap = Btn("스냅", () => { }, "장면 기준 24px 이내 조작점 우선, 그 외 10px 격자 · Shift는 이동 축 유지");
        snap.Click += (_, _) => { stage.SnapEnabled = !stage.SnapEnabled; Highlight(snap, stage.SnapEnabled); };
        return Box(Line("Auto,14,*,104,6,113,10,1.8*,10,Auto",
            Across(Btn("+ 로케이터", () => Change(() => Session.AddControl(Symbol.Cross)), "활성 노드의 피벗 위치에 추가", Active, Accent),
                   Btn("+ 컨트롤러", () => Change(() => Session.AddControl(Symbol.Circle))), snap),
            new Border(), scope, mode, new Border(), basis, new Border(), tween, new Border(),
            Btn("변환 전체", () =>
            {
                Session.Selection.Clear();
                Session.Channels.Clear();
                Session.Channels.UnionWith(Session.Planar);
                Session.Property = "position.x";
                Refresh();
            }, "위치·회전·배율 5채널 선택")), Deep);
    }

    private Control TreeTabs()
    {
        Button Tab(string text, int index)
        {
            var tab = Btn(text, () => { treeMode = index; BuildHierarchy(); });
            tab.Padding = new Thickness(1, 4);
            tab.FontSize = 11;
            return tab;
        }
        rigTab = Tab("변환", 0); displayTab = Tab("레이어", 1); setsTab = Tab("선택 세트", 2);
        pickerTab = Tab("피커", 3);
        correctionTab = Tab("보정", 4);
        correctionTab.Name = "Corrections";
        return Line("1.22*,2,*,2,1.6*,2,*,2,*", displayTab, new Border(), rigTab, new Border(), setsTab, new Border(), pickerTab, new Border(), correctionTab);
    }

    private void ShowSets()
    {
        var input = new TextBox { PlaceholderText = "새 세트 이름", Text = setName, MinHeight = 0, Height = 30, FontSize = 12 };
        input.TextChanged += (_, _) => setName = input.Text ?? "";
        void Create() => Change(() => { Session.SaveSet(input.Text ?? ""); setName = ""; });
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Create(); } };
        nodes.Children.Add(Line("*,5,48", input, new Border(), Btn("저장", Create)));
        nodes.Children.Add(Box(Label("노드, 채널과 활성 속성을 함께 저장", Quiet, 11), SurfaceColor, 2, 5));
        foreach (var set in Session.Data.Sets)
        {
            var restore = Btn(set.Name, () => { Session.Recall(set); Refresh(); }, string.Join(" · ", set.Channels.Select(p => Motion.Label(p))));
            restore.Content = Line("*,Auto", Label(set.Name), Label($"{set.Nodes.Length} 개", Quiet, 11));
            restore.HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            nodes.Children.Add(Line("*,4,32", restore, new Border(), Btn("×", () => Change(() =>
                Session.EditScene((_, data) => data.Sets.RemoveAll(s => s.Name == set.Name))), "선택 세트 삭제")));
        }
    }

    private void AddAlignment(Action<Control> add)
    {
        Button Align(string name, AlignmentOp kind) => Btn(name, () => Change(() => Session.Align(kind)));
        add(Label("기준    " + Session.Selected.Name + "   ·   마지막 선택", Accent, 12, true));
        add(Line("*,4,*,4,*", Align("왼쪽", AlignmentOp.Left), new Border(), Align("가운데", AlignmentOp.CenterX), new Border(), Align("오른쪽", AlignmentOp.Right)));
        add(Line("*,4,*,4,*", Align("위", AlignmentOp.Top), new Border(), Align("중앙", AlignmentOp.CenterY), new Border(), Align("아래", AlignmentOp.Bottom)));
        add(Line("*,4,*", Align("가로 분배", AlignmentOp.SpreadX), new Border(), Align("세로 분배", AlignmentOp.SpreadY)));
        add(Line("*,4,*,4,*", Align("위치 일치", AlignmentOp.Match), new Border(), Align("피벗 이동", AlignmentOp.MatchPivot), new Border(), Align("변환 일치", AlignmentOp.MatchAll)));
    }

    private void AddGuide(Action<Control> add, Guide guide)
    {
        Guide Current() => Session.Data.Guides[Session.NodeId];
        add(Line("52,*", Label("모양", Quiet), Choice(["십자", "원", "사각", "화살표"], (int)guide.Shape,
            index => Change(() => Session.ChangeGuide(Current() with { Shape = (Symbol)index })))));
        var size = Field(guide.Size.ToString(), text => Session.ChangeGuide(Current() with { Size = int.Parse(text) }), true);
        add(Line("52,*,28,88", Label("크기", Quiet), size, Label(" px", Quiet), Btn(guide.ShowName ? "이름 숨김" : "이름 표시",
            () => Change(() => Session.ChangeGuide(Current() with { ShowName = !guide.ShowName })))));
        var swatches = Across(Label("색상    ", Quiet));
        foreach (string hex in new[] { "#FFC366", "#6ED7FF", "#86DF92", "#F292AC", "#B194FF" })
            swatches.Children.Add(Btn(hex == guide.Color ? "●" : " ", () => Change(() => Session.ChangeGuide(Current() with { Color = hex })), hex, hex, Deep));
        add(swatches);
    }

    private void AddRelations(Action<Control> add)
    {
        var s = Session;
        var n = s.Selected;
        var links = s.Data.Links[n.Id];
        var others = s.Document.Nodes.Where(v => v.Id != n.Id).ToList();
        Control Link(string label, string empty, string value, Action<string> action)
        {
            var items = others.Select(m => m.Name).Prepend(empty).ToArray();
            return Line("81,*", Label(label, Quiet, 12), Choice(items, others.FindIndex(m => m.Id == value) + 1,
                i => Change(() => action(i == 0 ? "" : others[i - 1].Id))));
        }
        add(Link("변환 부모", "장면 루트", n.ParentId ?? "", id => s.Reparent(id == "" ? null : id, keepWorld)));
        add(Btn(keepWorld ? "부모 변경 시 월드 유지" : "부모 변경 시 로컬 유지", () => { keepWorld = !keepWorld; BuildInspector(); },
            "월드는 현재 시각의 평면 변환을 유지합니다.", keepWorld ? Active : ButtonFill, keepWorld ? Accent : Ink));
        add(Link("표시 그룹", "최상위", links.Group, id => s.SetLinks(id, links.Clip)));
        add(Link("클리핑 원본", "없음", links.Clip, id => s.SetLinks(links.Group, id)));
        if (links.Clip != "" && s.Player.Frame.Pose[new(links.Clip, "mask")].Number < .5f)
            add(Label("원본의 마스크가 꺼져 있습니다.", Quiet, 11));
        add(Line("*,4,*", Btn("맨 뒤로", () => Change(() => s.ToEdge(false))), new Border(), Btn("맨 앞으로", () => Change(() => s.ToEdge(true)))));
    }
}
