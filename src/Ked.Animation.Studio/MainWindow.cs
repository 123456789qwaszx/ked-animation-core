using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow : Window
{
    public Session Session { get; private set; } = Demo.Create();
    private readonly Stage stage;
    private readonly Timeline timeline;
    private readonly TextBlock status = Label("", Quiet, 12);
    private readonly TextBlock file = Label("", Quiet, 12);
    private readonly TextBlock time = Label("", Accent, 14, true);
    private readonly TextBlock target = Label("", Ink, 13, true);
    private readonly StackPanel timing = new() { Spacing = 4 };
    private readonly StackPanel nodes = new() { Spacing = 3 };
    private readonly StackPanel inspector = new() { Spacing = 5 };
    private readonly Button undo, redo, play, loop, sheet, graph, auto, guides;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch watch = new();
    private bool repeat = true;
    private string name = "Golden Hour";
    private readonly List<MarkerHit> hits = [];

    public MainWindow()
    {
        Width = 1440;
        Height = 908;
        MinWidth = 1100;
        MinHeight = 705;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily(OperatingSystem.IsWindows() ? "Malgun Gothic" : "Noto Sans CJK KR");
        Background = Brush("#0E1118");
        stage = new(this) { Name = "Stage", ClipToBounds = true, Focusable = true };
        timeline = new(this) { Name = "Timeline", ClipToBounds = true, Focusable = true };
        undo = Btn("실행 취소", () => Change(() => Session.Undo()), "Ctrl + Z");
        redo = Btn("다시 실행", () => Change(() => Session.Undo(true)), "Ctrl + Y");
        play = Btn("▶  재생", TogglePlay, "Space", Accent, Deep);
        play.Width = 75;
        loop = Btn("반복", () => { repeat = !repeat; Sample(); });
        auto = Btn("자동 키", () => { Session.AutoKey = !Session.AutoKey; Sample(); }, "켜면 새 속성도 현재 시각에 키로 기록합니다.");
        guides = Btn("선택 표시", () => { stage.Guides = !stage.Guides; Sample(); });
        graph = Btn("곡선", () => { timeline.Graph = true; Sample(); });
        sheet = Btn("키 시트", () => { timeline.Graph = false; Sample(); });

        var brand = Across(Label("KED", Accent, 16, true), Label("Motion Studio", Ink, 16, true));
        var files = Across(Btn("새 작업", () => _ = Replace(false)), Btn("열기", () => _ = Open()),
            Btn("저장", () => _ = Save()), Btn("다른 이름으로", () => _ = Save(true)),
            Btn("예제", () => _ = Replace(true)), undo, redo);
        var top = Line("190,Auto,*,Auto", brand, files, Box(file, SurfaceColor, 16), Btn("Unity 내보내기", () => _ = Export(), "Ctrl + E", Accent, Deep));
        var add = Across(Btn("+ PNG", () => _ = Import(false), "그림을 새 노드로 가져오기", Active, Accent),
            Btn("단색", () => Change(() => Session.Add(Motion.Node("단색", Motion.Solid)))),
            Btn("그룹", () => Change(() => Session.Add(Motion.Node("그룹")))));
        var scene = Rows("39,36,*,40,Auto", Line("*,Auto", Label("장면 계층", Ink, 14, true), Btn("전환 추가", AddWipe)), add,
            new ScrollViewer { Content = nodes, Margin = new Thickness(0, 6) },
            Line("*,6,*", Btn("복제", CopyNode), new Border(), Btn("노드 삭제", () => Change(() => Session.Edit(d => Motion.RemoveNode(d, Session.NodeId))), "선택 노드와 해당 키 삭제")), timing);
        var viewport = Rows("38,*", Box(Line("*,Auto", target,
            Across(Label("1600 × 900   ", Quiet, 12), guides, Btn("화면 맞춤", stage.Fit))), Deep), stage);
        var transport = Line("Auto,*,Auto",
            Across(sheet, graph, Btn("전체 범위", timeline.Fit, "휠로 확대, Shift + 휠로 이동")),
            Box(time, SurfaceColor, 15), Across(Btn("처음", () => Jump(0), "Home"), Btn("◀", () => Step(-1), "한 프레임 전"),
                play, Btn("▶", () => Step(1), "한 프레임 뒤"), loop, auto, Btn("◇   키", Keyframe, "현재 속성 키 추가 또는 삭제   K")));
        var timelineArea = Rows("44,36,*", Box(transport), Box(Line("160,*,Auto", Label("키 속성", Quiet, 12), keyTools, Label("휠 확대    Shift + 휠 이동", Quiet, 11)), Deep), timeline);
        var workspace = Rows("*,5,0.62*", Line("212,2,*", Box(scene, SurfaceColor, 10, 6), new Border(), viewport),
            new GridSplitter
            {
                Background = Brush("#343D4B"),
                ResizeDirection = GridResizeDirection.Rows,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            }, timelineArea);
        workspace.RowDefinitions[0].MinHeight = 300;
        workspace.RowDefinitions[2].MinHeight = 188;
        var properties = Rows("42,*", Box(Label("속성 편집", Ink, 14, true)), Box(new ScrollViewer { Content = inspector }, SurfaceColor, 12, 4));
        Content = Rows("56,2,*,29", Box(top, SurfaceColor, 16), new Border(), Line("*,2,274", workspace, new Border(), properties),
            Box(Line("*,Auto", status, Label("Space   재생     ←  →   프레임     K   키     Ctrl Z   취소", Quiet, 11)), Deep));

        AddHandler(KeyDownEvent, Shortcut, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        timer.Tick += (_, _) =>
        {
            if (!Session.Player.Playing) return;
            var delta = watch.Elapsed.TotalSeconds;
            watch.Restart();
            Advance(delta);
        };
        Closing += ClosingWindow;
        Closed += (_, _) => { timer.Stop(); Session.Dispose(); };
        Refresh();
        Notify("캔버스에서 그림을 옮기거나 아래의 키를 드래그하세요. 곡선 탭에서 접선을 조절할 수 있습니다.");
    }

    private void AddWipe() => Change(() =>
    {
        var wipe = Motion.Node("대각선 전환", Motion.Solid, Motion.Width, Motion.Height);
        wipe.Rest["shader.wipe"] = 0;
        wipe.Rest["drawOrder"] = 100;
        wipe.Rest["color.r"] = .16f;
        wipe.Rest["color.g"] = .12f;
        wipe.Rest["color.b"] = .32f;
        Session.Edit(d =>
        {
            d.Nodes.Add(wipe);
            foreach (var (t, value) in new[] { (0d, 0f), (.4, 1f), (.6, 1f), (1d, 0f) })
                Motion.Set(d, wipe.Id, "shader.wipe", d.Clips[0].Duration * t, value, true);
            if (d.Clips[0].Markers.All(m => m.Name is not ("covered" or "release")))
            {
                d.Clips[0].Markers.Add(new() { Name = "covered", Time = d.Clips[0].Duration * .4 });
                d.Clips[0].Markers.Add(new() { Name = "release", Time = d.Clips[0].Duration * .6 });
            }
        });
        Session.Select(wipe.Id);
        Session.Property = "shader.wipe";
        Session.Seek(Session.Duration * .4);
    });

    private void CopyNode() => Change(() =>
    {
        var duplicate = Session.Selected;
        var id = Guid.NewGuid().ToString("N");
        Session.Edit(d =>
        {
            var copy = AnimationDocument.Load(d.Save());
            var n = copy.Nodes.Single(n => n.Id == duplicate.Id);
            n.Name += " 복사본";
            n.Id = id;
            d.Nodes.Add(n);
            foreach (var track in copy.Clips[0].Tracks.Where(t => t.Channel.Node == duplicate.Id))
            {
                track.Id = Guid.NewGuid().ToString("N");
                track.Channel = new(id, track.Channel.Property);
                foreach (DocumentItem k in track.Keys.Cast<DocumentItem>().Concat(track.Curve?.Keys ?? []))
                    k.Id = Guid.NewGuid().ToString("N");
                d.Clips[0].Tracks.Add(track);
            }
        });
        Session.Select(id);
    });

    private void Notify(string text, bool error = false)
    {
        status.Text = text;
        status.Foreground = Brush(error ? Orange : Quiet);
        ToolTip.SetTip(status, text);
    }

    public void Change(Action action)
    {
        try { action(); Notify("편집 내용이 반영되었습니다."); }
        catch (Exception ex) { Notify(ex.Message, true); }
        Refresh();
    }

    private void Keyframe() => Change(() => Session.ToggleKey(Session.Property));

    public void Refresh()
    {
        RefreshTitle();
        BuildHierarchy();
        BuildInspector();
        ShowKeyTools();
        Sample();
    }

    private void RefreshTitle()
    {
        file.Text = (Session.Dirty ? "●  " : "") + name;
        Title = file.Text + "    ·    KED Motion Studio";
        undo.IsEnabled = Session.CanUndo;
        redo.IsEnabled = Session.CanRedo;
    }

    private void BuildHierarchy()
    {
        nodes.Children.Clear();
        void Tree(string? parent, int depth)
        {
            foreach (var n in Session.Document.Nodes.Where(n => n.ParentId == parent).Reverse())
            {
                int count = Session.Document.Clips[0].Tracks.Count(t => t.Channel.Node == n.Id);
                var icon = n.Rest.ContainsKey("shader.wipe") ? "◩" : n.Rest.ContainsKey("sprite") ? "▧" : "□";
                var b = Btn("", () =>
                {
                    Session.Select(n.Id);
                    Session.Property = Session.Document.Clips[0].Tracks.Find(t => t.Channel.Node == n.Id)?.Channel.Property ?? "position.x";
                    timeline.Fit();
                    Refresh();
                }, n.Name);
                bool selected = n.Id == Session.NodeId;
                b.Background = Brush(selected ? Active : SurfaceColor);
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.Padding = new Thickness(8 + 12 * Math.Min(6, depth), 0, 8, 0);
                b.Content = Line("22,*,Auto", Label(icon, selected ? Accent : Quiet), Label(n.Name, selected ? Accent : Ink),
                    Label(count > 0 ? count.ToString() : "", Quiet, 11));
                nodes.Children.Add(b);
                Tree(n.Id, depth + 1);
            }
        }
        Tree(null, 0);
    }

    public void Sample()
    {
        var s = Session;
        time.Text = $"{Math.Round(s.Time * s.Fps):000} / {Math.Round(s.Duration * s.Fps)} f    ·    {s.Time:0.000} s    ·    {s.Fps} fps";
        target.Text = s.Selected.Name + "    /    " + Motion.Labels[s.Property];
        play.Content = s.Player.Playing ? "Ⅱ  정지" : "▶  재생";
        Highlight(loop, repeat);
        Highlight(auto, s.AutoKey);
        Highlight(sheet, !timeline.Graph);
        Highlight(graph, timeline.Graph);
        Highlight(guides, stage.Guides);
        SampleInspector();
        stage.InvalidateVisual();
        timeline.InvalidateVisual();
    }

    private void Step(int direction) => Jump(Session.Snap(Session.Time + (double)direction / Session.Fps));
    private void Jump(double t) { Session.Seek(t); Refresh(); }

    private void TogglePlay()
    {
        var p = Session.Player;
        if (p.Playing) { Jump(Session.Snap(p.Time)); return; }
        if (p.Time >= p.Duration) p.Restart();
        else p.Play();
        watch.Restart();
        ShowKeyTools();
        Sample();
    }

    internal void StartClock() => timer.Start();

    internal void Advance(double delta)
    {
        var p = Session.Player;
        if (!p.Playing) return;
        hits.Clear();
        try
        {
            double before = p.Time;
            p.Advance(delta, hits);
            if (hits.Count > 0) Notify("마커   ·   " + string.Join("   ", hits.Select(h => h.Marker.Name)));
            if (!p.Playing && repeat)
            {
                double extra = (before + delta) % p.Duration;
                p.Restart();
                p.Seek(extra);
            }
            if (!p.Playing) Refresh();
            else Sample();
        }
        catch (Exception ex) { p.Pause(); Notify(ex.Message, true); }
    }

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        if (e.Handled || FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true }) return;
        if (FocusManager?.GetFocusedElement() is TextBox)
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Key is not (Key.S or Key.E or Key.O or Key.N)) return;
            stage.Focus();
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            switch (e.Key)
            {
                case Key.S: _ = Save(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
                case Key.O: _ = Open(); break;
                case Key.N: _ = Replace(false); break;
                case Key.E: _ = Export(); break;
                case Key.Z: Change(() => Session.Undo(e.KeyModifiers.HasFlag(KeyModifiers.Shift))); break;
                case Key.Y: Change(() => Session.Undo(true)); break;
                default: return;
            }
        }
        else switch (e.Key)
            {
                case Key.Space: TogglePlay(); break;
                case Key.Left: Step(-1); break;
                case Key.Right: Step(1); break;
                case Key.Home: Jump(0); break;
                case Key.End: Jump(Session.Duration); break;
                case Key.K: Keyframe(); break;
                case Key.Delete when Session.Keyed: Keyframe(); break;
                default: return;
            }
        e.Handled = true;
    }
}
