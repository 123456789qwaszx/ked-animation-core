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
    private readonly TextBlock time = Label("", Orange, 13, true);
    private readonly TextBlock target = Label("", Ink, 13, true);
    private readonly StackPanel timing = Across();
    private readonly StackPanel nodes = new() { Spacing = 3 };
    private readonly StackPanel inspector = new() { Spacing = 5 };
    private readonly Button undo, redo, play, loop, sheet, graph, auto, guides;
    private readonly Button axes, ghosts, trail, compare, pin, markers, fit;
    private readonly TextBlock alert = Label("", Orange, 12, true);
    private readonly TextBlock count = Label("", Quiet, 12);
    private readonly TextBlock recording = Label("", Quiet, 12, true);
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
        play = Btn("▶  재생", TogglePlay, "Space", "#D2DFF1", Deep);
        play.Width = 75;
        loop = Btn("반복", () => { repeat = !repeat; Sample(); });
        auto = Btn("", () => { Session.AutoKey = !Session.AutoKey; Sample(); },
            "기본 배치는 키 없는 속성만 수정합니다. 포즈 키는 변경한 속성을 현재 시각에 기록합니다.");
        auto.Width = 91;
        guides = Btn("가이드", () => { stage.Guides = !stage.Guides; Sample(); }, "조작점과 마스크 경계 표시");
        axes = Btn("", () => { stage.ParentAxes = !stage.ParentAxes; Sample(); }, "이동 화살표와 Shift 이동에 적용합니다. 배율은 그림의 로컬 축을 사용합니다.");
        ghosts = Btn("잔상", () => { stage.Ghosts = !stage.Ghosts; Sample(); }, "직전과 다음 포즈 표시");
        trail = Btn("궤적", () => { stage.Trail = !stage.Trail; Sample(); }, "재생 구간의 이동 경로 표시");
        fit = Btn("", () => { stage.Fit(); Sample(); }, "캔버스를 화면에 맞춥니다.");
        compare = Btn("곡선 비교", () => { timeline.Compare = !timeline.Compare; Sample(); }, "Ctrl로 고른 채널을 정규화합니다. 선택 범위가 없으면 현재 노드의 숫자 곡선을 모두 표시합니다.");
        pin = Btn("시간 고정", () => { timeline.PinTime = !timeline.PinTime; Sample(); }, "켜면 키를 선택해도 재생 헤드는 유지됩니다. 더블 클릭으로 이동합니다.");
        markers = Btn("마커 연동", () => { Session.LinkMarkers = !Session.LinkMarkers; Sample(); },
            "와이프 키와 같은 시각의 covered, release를 함께 이동합니다.");
        graph = Btn("곡선", () => { timeline.Graph = true; Refresh(); });
        sheet = Btn("키 시트", () => { timeline.Graph = false; Refresh(); });
        tween = new(this) { Name = "Tween", Focusable = true, ClipToBounds = true };
        shots = new(this) { Name = "PlacementTimeline", ClipToBounds = true, Focusable = true };
        shotStage = new(this) { Name = "PlacementStage", Guides = false, IsHitTestVisible = false, ClipToBounds = true };
        Content = Workspace();
        SizeChanged += (_, _) =>
        {
            time.IsVisible = Bounds.Width >= 1250;
            if (!Session.Arranging) ShowTool();
        };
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
        Notify("자유   ·   그림 이동   ·   모서리 배율   ·   위쪽 원 회전   ·   우클릭으로 겹친 레이어 선택");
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
        Session.EditScene((d, data) =>
        {
            data.Links[id] = data.Links[duplicate.Id];
            if (data.Mixing.TryGetValue(duplicate.Id, out var mix)) data.Mixing[id] = mix;
            if (data.Guides.TryGetValue(duplicate.Id, out var guide)) data.Guides[id] = guide;
            var copy = AnimationDocument.Load(d.Save());
            var n = copy.Nodes.Single(n => n.Id == duplicate.Id);
            n.Name += " 복사본";
            n.Id = id;
            d.Nodes.Add(n);
            foreach (var rule in copy.Rules.Where(r => r.Target.Node == duplicate.Id))
                d.Rules.Add(RigEditing.CopyRule(rule, node => node == duplicate.Id ? id : node));
            foreach (var layer in data.Adjustments)
                foreach (var track in layer.Tracks.Where(t => t.Channel.Node == duplicate.Id).ToArray())
                    layer.Tracks.Add(new() { Channel = new(id, track.Channel.Property), Curve = RigEditing.CopyCurve(track.Curve!, true) });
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

    internal void Notify(string text, bool error = false)
    {
        status.Text = text;
        status.Foreground = Brush(error ? Orange : Quiet);
        ToolTip.SetTip(status, text);
    }

    public void Preview(Action<AnimationDocument>? change, bool poseOnly = false)
    {
        try
        {
            if (change == null && !Session.Previewing) return;
            if (change == null) Session.CancelPreview();
            else if (poseOnly) Session.PreviewPose(change);
            else Session.Preview(change);
            Notify(change == null ? "원래 위치" : "미리보기     ·     놓아서 확정     Esc   취소");
        }
        catch (Exception ex) { Session.CancelPreview(); Notify(ex.Message, true); }
        Sample();
    }

    public void Change(Action action)
    {
        try { action(); Notify("편집 내용이 반영되었습니다."); }
        catch (Exception ex) { Notify(ex.Message, true); }
        Refresh();
    }

    private void Keyframe() => Change(Session.PutSelection);

    public void Refresh()
    {
        RefreshTitle();
        ShowWorkspace();
        if (Session.Arranging)
        {
            RefreshShots();
            Sample();
            return;
        }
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

    public void Sample()
    {
        var s = Session;
        if (s.Arranging) { SampleShots(); return; }
        time.Text = $"{s.Time:0.000} s";
        ShowEditScope();
        play.Content = s.Player.Playing ? "Ⅱ  정지" : "▶  재생";
        alert.Text = s.Warning ?? "";
        alert.IsVisible = s.Warning != null;
        time.IsVisible = Bounds.Width >= 1250;
        compare.IsVisible = timeline.Graph && !s.Selected.Rest.ContainsKey("shader.wipe");
        SampleCorrection();
        recording.Text = s.ReadOnly ? "잠김" : s.ActiveCorrection != null ? "보정 결과" : s.AutoKey ? "포즈 키" : "기본 배치";
        recording.Foreground = Brush(s.AutoKey && !s.ReadOnly ? "#FFC879" : Quiet);
        auto.IsEnabled = s.ActiveCorrection == null;
        auto.Content = s.ActiveCorrection != null ? "◆  보정 키" : s.AutoKey ? "◆  포즈 키" : "◇  기본 배치";
        auto.Foreground = Brush(s.AutoKey ? "#FFD28C" : Ink);
        auto.Background = Brush(s.AutoKey ? "#523F2A" : ButtonFill);
        axes.Content = stage.ParentAxes ? "부모 축" : "화면 축";
        fit.Content = $"맞춤  {stage.Zoom:0%}";

        markers.IsVisible = s.Selected.Rest.ContainsKey("shader.wipe");
        Highlight(axes, stage.ParentAxes);
        Highlight(ghosts, stage.Ghosts);
        Highlight(trail, stage.Trail);
        ShowTool();
        Highlight(pin, timeline.PinTime);
        Highlight(compare, timeline.Compare);
        Highlight(markers, s.LinkMarkers);
        Highlight(loop, repeat);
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
        if (p.Playing) { Jump(Math.Clamp(Session.Snap(p.Time), Session.In, Session.Out)); return; }
        if (p.Time >= Session.Out || p.Time < Session.In) p.Seek(Session.In);
        p.Play();
        watch.Restart();
        if (!Session.Arranging) ShowKeyTools();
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
            double remaining = Math.Max(0, Session.Out - p.Time);
            p.Advance(Math.Min(remaining, delta), hits);
            if (delta >= remaining || !p.Playing)
            {
                if (repeat)
                {
                    p.Seek(Session.In);
                    p.Play();
                    p.Advance(Math.Max(0, delta - remaining) % (Session.Out - Session.In), hits);
                }
                else p.Pause();
            }
            if (hits.Count > 0) Notify("마커   ·   " + string.Join("   ", hits.Select(h => h.Marker.Name)));
            if (!p.Playing) Refresh();
            else Sample();
        }
        catch (Exception ex) { p.Pause(); Notify(ex.Message, true); }
    }

    private void Shortcut(object? sender, KeyEventArgs e)
    {
        if (e.Handled || FocusManager?.GetFocusedElement() is ComboBox { IsDropDownOpen: true }) return;
        if (stage.Busy || timeline.Busy || tween.Busy || shots.Busy || layerPointer != null)
        {
            if (e.Key == Key.Escape) { stage.Cancel(); timeline.Cancel(); tween.Cancel(); shots.Cancel(); CancelLayerDrag(); Refresh(); Notify("드래그를 취소했습니다."); }
            e.Handled = true;
            return;
        }
        if (FocusManager?.GetFocusedElement() is TextBox)
        {
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Key is not (Key.S or Key.E or Key.O or Key.N)) return;
            FocusEditor();
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (Session.Arranging && e.Key is Key.C or Key.V or Key.A) return;
            switch (e.Key)
            {
                case Key.S: _ = Save(e.KeyModifiers.HasFlag(KeyModifiers.Shift)); break;
                case Key.O: _ = Open(); break;
                case Key.N: _ = Replace(false); break;
                case Key.E: _ = Export(); break;
                case Key.C: Change(Session.CopyKeys); break;
                case Key.V: Change(Session.PasteKeys); break;
                case Key.A: Session.SelectKeys(Session.Keys().Select(k => k.Id)); Refresh(); break;
                case Key.Z: Change(() => Session.Undo(e.KeyModifiers.HasFlag(KeyModifiers.Shift))); break;
                case Key.Y: Change(() => Session.Undo(true)); break;
                default: return;
            }
        }
        else if (Session.Arranging && e.Key is not (Key.Space or Key.Left or Key.Right or Key.Home or Key.End)) return;
        else if (!Session.Arranging && ToolShortcut(e)) { e.Handled = true; return; }
        else switch (e.Key)
            {
                case Key.Space: TogglePlay(); break;
                case Key.Left: Step(-1); break;
                case Key.Right: Step(1); break;
                case Key.Home: Jump(0); break;
                case Key.End: Jump(Session.Duration); break;
                case Key.Escape: Session.Selection.Clear(); Refresh(); break;
                case Key.F: timeline.FrameSelection(); break;
                case Key.I: Change(() => Session.SetRange(Session.Time, Session.Out)); break;
                case Key.O: Change(() => Session.SetRange(Session.In, Session.Time)); break;
                case Key.K: Keyframe(); break;
                case Key.Delete: Change(Session.DeleteKeys); break;
                default: return;
            }
        e.Handled = true;
    }
}
