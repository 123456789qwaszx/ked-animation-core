using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private Control Workspace()
    {
        var brand = Across(Label("KED", Accent, 16, true), Label("Motion Studio", Ink, 16, true));
        switchView = Btn("", () => Change(SwitchView), "공통 키는 원본에서만 편집합니다.", Active, Accent);
        var examples = new ComboBox
        {
            Name = "ProductionExamples", ItemsSource = Demo.Examples.Select(ex => ex.Title).Append(Demo.OrbitTitle).Append(Demo.AccentTitle).Append(Demo.RelayTitle).ToArray(),
            PlaceholderText = "제작 예제", Height = 29, MinHeight = 0, Width = 106, FontSize = 12,
            Foreground = Brush(Accent), Background = Brush(Active), Padding = new Thickness(8, 3)
        };
        examples.SelectionChanged += async (_, _) =>
        {
            int index = examples.SelectedIndex;
            if (index < 0) return;
            examples.SelectedIndex = -1;
            if (!await MayLeave()) return;
            if (index == Demo.Examples.Length + 2)
            {
                Switch(Demo.Relay(), Demo.RelayTitle);
                SetPlacementTab(2);
                Notify("보라색은 효과 구간입니다. 슬립으로 첫 컷의 타이밍을 바꾸거나 하위 합성을 열어 두 곳을 함께 편집하세요.");
                return;
            }
            if (index == Demo.Examples.Length + 1)
            {
                Switch(Demo.Accent(), Demo.AccentTitle);
                openSections.Remove("모션 경로");
                timeline.Graph = true;
                Refresh();
                Notify("18f에서 ‘반동’과 ‘기울기’를 차례로 꺼 보세요. 원본에서 ‘강조’를 바꾸면 별 둘이 반응합니다.");
                return;
            }
            if (index == Demo.Examples.Length)
            {
                Switch(Demo.Orbit(), Demo.OrbitTitle);
                treeMode = 3;
                stage.Trail = stage.Ghosts = timeline.Graph = true;
                stage.GhostFrames = 6;
                Refresh();
                Notify("궤적 고정 후 가속을 눌러 보세요. 피커에서 별 둘을 고르면 별만 포즈가 바뀝니다.");
                return;
            }
            var example = Demo.Examples[index];
            var session = example.Create();
            session.Seek(session.Document.Seconds(example.Frame));
            if (session.Property.StartsWith("fx.")) openSections.Add("부분 합성");
            Switch(session, example.Title);
            if (session.Data.Arrangement?.Screen != null) ShowTrack(true);
        };
        var files = Across(Btn("새 작업", () => _ = Replace(false)), Btn("열기", () => _ = Open()), Btn("저장", () => _ = Save()),
            Btn("다른 이름으로", () => _ = Save(true)), Btn("예제", () => _ = Replace(true)), Btn("리그 예제", () => _ = Replace(true, true)),
            Btn("컷인 예제", () => _ = OpenCounter()), examples, switchView);
        var top = Line("170,Auto,*,Auto", brand, files, Box(file, SurfaceColor, 8),
            Across(undo, redo, Btn("Unity 내보내기", () => _ = Export(), "Ctrl + E", "#3B536E", "#EEF6FF")));
        SizeChanged += (_, _) =>
        {
            bool compact = Bounds.Width < 1230;
            top.ColumnDefinitions[0].Width = new GridLength(compact ? 45 : 170);
            brand.Children[1].IsVisible = !compact;
        };
        var add = Across(Btn("+ PNG", () => _ = Import(PictureEdit.Add), "그림을 새 노드로 가져오기", Active, Accent),
            Btn("단색", () => Change(() => Session.Add(Motion.Node("단색", Motion.Solid)))),
            Btn("그룹", () => Change(() => Session.Add(Motion.Node("그룹")))));
        layerTools = LayerTools();
        var scene = Rows("39,36,36,Auto,*,38", Line("*,Auto", Across(Label("장면", Ink, 14, true), count), Btn("전환 추가", AddWipe)), add, TreeTabs(), layerTools,
            new ScrollViewer { Content = nodes, Margin = new Thickness(0, 6) },
            Line("*,6,*", Btn("복제", CopyNode), new Border(), Btn("노드 삭제", () => Change(() =>
            {
                Session.RequireWritable();
                Session.Edit(d => Motion.RemoveNode(d, Session.NodeId));
            }), "선택 노드와 해당 키 삭제")));
        var viewport = Rows("40,*", ViewportBar(), stage);
        var properties = Rows("40,*", Box(Line("*,Auto", Label("속성", Ink, 14, true), recording)),
            Box(new ScrollViewer { Content = inspector, Padding = new Thickness(0, 0, 5, 0) }, SurfaceColor, 10, 2));
        alert.Margin = new Thickness(0, 0, 15, 0);
        var transport = Line("Auto,*,Auto", Across(sheet, graph, Btn("전체", timeline.Fit, "시간과 값 축 초기화"), pin, compare, markers),
            Box(time, SurfaceColor, 14), Across(Btn("처음", () => Jump(Session.In), "구간 처음"), Btn("◀", () => Step(-1), "이전 프레임"),
                play, Btn("▶", () => Step(1), "다음 프레임"), loop, timing, auto, Btn("◇  키", Keyframe, "현재 속성에 키 기록   K")));
        var tools = Line("154,*", keyCount, keyTools);
        curveTools = CurveBar();
        var timelineArea = Rows("42,37,Auto,*", Box(transport), Box(tools, Deep), curveTools, timeline);
        var workspace = Rows("*,5,0.58*", Line("222,2,*,2,276", Box(scene, SurfaceColor, 8, 5), new Border(), viewport, new Border(), properties),
            new GridSplitter
            {
                Background = Brush("#343D4B"),
                ResizeDirection = GridResizeDirection.Rows,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            }, timelineArea);
        workspace.RowDefinitions[0].MinHeight = 300;
        workspace.RowDefinitions[2].MinHeight = 237;
        sourcePanel = Rows("41,2,*", RigBar(), new Border(), workspace);
        placementPanel = PlacementWorkspace();
        return Rows("48,*,28", Box(top, SurfaceColor, 16), editorBody,
            Box(Line("*,Auto", Line("Auto,*", alert, status), shortcuts), Deep));
    }

    private static Button SwitchIcon(HashSet<string> state, string id, string on, string off, string tip, Action refresh)
    {
        bool active = state.Contains(id);
        var button = Btn("", () =>
        {
            if (!state.Remove(id)) state.Add(id);
            refresh();
        }, tip, SurfaceColor, active ? "#FFC879" : Quiet);
        button.Padding = new Thickness(4);
        button.Content = new PathIcon { Width = 14, Height = 14, Data = StreamGeometry.Parse(active ? on : off) };
        return button;
    }

    private void BuildHierarchy()
    {
        nodes.Children.Clear();
        layerRows.Clear();
        layerTools.IsVisible = treeMode == 1;
        Highlight(solo, Session.Solo != null);
        solo.Content = Session.Solo != null ? "해제" : "단독";
        count.Text = "  " + Session.Document.Nodes.Count;
        Highlight(rigTab, treeMode == 0);
        Highlight(displayTab, treeMode == 1);
        Highlight(setsTab, treeMode == 2);
        Highlight(pickerTab, treeMode == 3);
        Highlight(correctionTab, treeMode == 4);
        correctionValue = null;
        mixedValue = null;
        if (treeMode == 4) { ShowCorrections(); return; }
        if (treeMode == 3) { ShowPicker(); return; }
        if (treeMode == 2) { ShowSets(); return; }
        bool display = treeMode == 1;
        var tree = Session.Document.Nodes.ToLookup(n => display ? Session.Data.Links[n.Id].Group : n.ParentId ?? "");
        string filter = display ? search.Text?.Trim() ?? "" : "";
        var matches = new HashSet<string>();
        if (filter.Length > 0)
            foreach (var item in Session.Document.Nodes.Where(n => n.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                for (string id = item.Id; id != "" && matches.Add(id); id = Session.Data.Links[id].Group) { }
        void Tree(string parent, int depth)
        {
            var children = tree[parent].Reverse();
            if (display) children = children.OrderByDescending(n => Session.Original(n.Id, "drawOrder"));
            foreach (var n in children)
            {
                if (filter.Length != 0 && !matches.Contains(n.Id)) continue;
                bool selected = Session.Includes(n.Id);
                bool hidden = Session.Hidden.Contains(n.Id);
                int tracks = Session.KeyDocument.Clips[0].Tracks.Count(t => t.Channel.Node == n.Id);
                string icon = n.Rest.ContainsKey("shader.wipe") ? "◩" : n.Rest.ContainsKey("sprite") ? "▧" : "□";
                if (Session.Data.Guides.TryGetValue(n.Id, out var guide)) icon = guide.Shape switch { Symbol.Cross => "+", Symbol.Box => "□", Symbol.Circle => "○", _ => "→" };
                var row = SelectButton("", extend =>
                {
                    Session.Select(n.Id, extend);
                    if (!extend) Session.Property = Session.KeyDocument.Clips[0].Tracks.Find(t => t.Channel.Node == n.Id)?.Channel.Property ?? "position.x";
                    Refresh();
                }, n.Name + "   ·   Ctrl로 다중 선택");
                row.Name = "Node_" + n.Id;
                row.Background = Brush(n.Id == Session.NodeId ? Active : selected ? "#26405B" : SurfaceColor);
                row.Padding = new Thickness(3, 0, 6, 0);
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                string color = hidden ? "#778190" : selected ? Accent : Ink;
                row.Content = Line("19,*,Auto", Label(icon, guide?.Color ?? (selected ? Accent : Quiet)), Label(n.Name, color),
                    Label(tracks > 0 ? tracks.ToString() : "", Quiet, 11));
                if (display && n.Rest.ContainsKey("sprite") && Session.Original(n.Id, "size.x") > 0 &&
                    Session.Player.Frame.Pose[new(n.Id, "sprite")].Token is not ("" or Motion.Solid))
                    row.Content = Line("29,4,*", new Thumbnail(this, n.Id) { Height = 23, IsHitTestVisible = false },
                        new Border(), Label(n.Name, color, 12));
                var fold = SwitchIcon(Session.Collapsed, n.Id, "M5 4 L15 10 L5 16 Z", "M4 5 L10 15 L16 5 Z", "하위 노드 접기 / 펼치기", Refresh);
                fold.IsVisible = tree.Contains(n.Id);
                fold.Padding = new Thickness(5);
                var eye = SwitchIcon(Session.Hidden, n.Id,
                    "M1 1 L3 0 L20 18 L18 20 Z M1 10 Q5 3 10 3 Q16 3 20 10 L18 11 Q14 5 10 5 Q6 5 3 11 Z",
                    "M0 10 Q10 -4 20 10 Q10 24 0 10 Z M3 10 Q10 0 17 10 Q10 20 3 10 Z M7 10 A3 3 0 1 0 13 10 A3 3 0 1 0 7 10",
                    "표시 그룹 단위로 편집기에서 숨기기 / 표시", Refresh);
                var locked = SwitchIcon(Session.Locked, n.Id,
                    "M3 8 H5 V5 A5 5 0 0 1 15 5 V8 H17 V20 H3 Z M7 8 H13 V5 A3 3 0 0 0 7 5 Z",
                    "M3 8 H13 V5 A3 3 0 0 0 7 5 H5 A5 5 0 0 1 15 5 V8 H17 V20 H3 Z M5 10 H15 V18 H5 Z",
                    "이 노드의 편집과 캔버스 선택 잠금 / 해제", Refresh);
                var line = Line($"{17 + Math.Min(depth, 5) * 9},*,25,24", fold, row, eye, locked);
                nodes.Children.Add(display ? LayerRow(n.Id, line) : line);
                if (filter.Length != 0 || !Session.Collapsed.Contains(n.Id)) Tree(n.Id, depth + 1);
            }
        }
        Tree("", 0);
    }
}
