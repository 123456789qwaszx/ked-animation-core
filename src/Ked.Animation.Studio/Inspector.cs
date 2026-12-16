using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly Dictionary<string, (Button Title, TextBox Box, Button Toggle)> fields = [];
    private bool rebuilding;
    private readonly HashSet<string> openSections = ["변환", "정렬과 맞추기", "컨트롤 표시"];
    private readonly TextBlock keyCount = Label("", Accent, 12, true);
    private static bool Percent(string property) => property.StartsWith("fx.") || property.StartsWith("scale.") || property.StartsWith("color.") || property is "opacity" or "shader.wipe";
    private static string Unit(string property) => Percent(property) || property == MotionPath.Progress ? "%" : property.StartsWith("rotation.") ? "°" :
        property.StartsWith("size.") || property.StartsWith("position.") || property.StartsWith("pivot.") ? "px" : "";
    private string DisplayValue(string property) => Number(Session.Number(property) * (Percent(property) ? 100d : 1));
    private TextBox? frame;
    private Button? spriteToggle;

    private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static double Parse(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
        && double.IsFinite(v) ? v : throw new FormatException("숫자를 입력하세요.");

    private TextBox Field(string initial, Action<string> apply, bool numeric = false)
    {
        var box = new TextBox
        {
            Text = initial,
            FontSize = 12,
            Height = 30,
            MinHeight = 0,
            MinWidth = 0,
            TextAlignment = numeric ? TextAlignment.Right : TextAlignment.Left,
            Background = Brush(Deep),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush("#333c4b"),
            Padding = new Thickness(7, 3),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        string original = initial;
        box.GotFocus += (_, _) =>
        {
            if (Session.Player.Playing)
            {
                Session.Seek(Session.Snap(Session.Time));
                Sample();
                if (!Session.Arranging) ShowKeyTools();
            }
            original = box.Text ?? "";
            box.SelectAll();
        };
        void Submit(bool enter)
        {
            if (rebuilding || box.Text == original) return;
            string input = box.Text?.Trim() ?? "";
            var before = original;
            original = input;
            try { apply(input); Notify("수정했습니다."); }
            catch (Exception ex)
            {
                box.Text = original = before;
                Notify(ex.Message, true);
            }
            if (enter) Refresh();
            else
            {
                RefreshTitle();
                if (!Session.Arranging) ShowKeyTools(); else RefreshShots();
                Sample();
                // Do not replace the next focused field while tabbing through the inspector.
                if (box.Name is "NodeName" or "LayerName" or "LayerWeight" || box.Name?.StartsWith("Edit_") == true) BuildHierarchy();
            }
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Submit(true);
                FocusEditor();
                if (Session.Arranging) SampleShots();
            }
            else if (e.Key == Key.Escape) { box.Text = original; FocusEditor(); e.Handled = true; }
        };
        box.LostFocus += (_, _) => Submit(false);
        return box;
    }

    private static ComboBox Choice(string[] items, int selected, Action<int> change)
    {
        var combo = new ComboBox
        {
            ItemsSource = items,
            SelectedIndex = selected,
            FontSize = 12,
            MinHeight = 0,
            Height = 31,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(7, 3),
            Background = Brush(Deep)
        };
        combo.SelectionChanged += (_, _) =>
        {
            int next = combo.SelectedIndex;
            if (next < 0 || next == selected) return;
            selected = next;
            change(next);
        };
        return combo;
    }

    private void BuildInspector()
    {
        rebuilding = true;
        try { FillInspector(); }
        finally { rebuilding = false; }
    }

    private void FillInspector()
    {
        fields.Clear();
        spriteToggle = null;
        inspector.Children.Clear();
        void Add(Control control) => inspector.Children.Add(control);
        bool Section(string title)
        {
            bool open = openSections.Contains(title);
            var toggle = Btn((open ? "−   " : "+   ") + title, () =>
            {
                if (!openSections.Remove(title)) openSections.Add(title);
                BuildInspector();
            }, null, "#252E3A", Ink);
            toggle.HorizontalContentAlignment = HorizontalAlignment.Left;
            Add(toggle);
            return open;
        }
        var s = Session;
        var n = s.Selected;

        var nameBox = Field(n.Name, text => s.Edit(d => d.Nodes.Single(x => x.Id == n.Id).Name = text));
        nameBox.Name = "NodeName";
        nameBox.IsEnabled = !s.ReadOnly;
        Add(Line("54,*", Label("이름", Quiet), nameBox));
        if (n.Rest.ContainsKey("sprite") && s.Sprite is not ("" or Motion.Solid))
        {
            var source = s.SourceOf(s.Sprite);
            Add(Line("*,6,*", Btn("원본 갱신", () => _ = ReviewArt(false), "등록점 맞추기와 공유 원화 수정", Active, Accent),
                new Border(), Btn("다시 연결", () => _ = ReviewArt(true), source.File)));
            Add(Label($"원화 v{source.Version}    ·    {source.Width} × {source.Height}    ·    {s.Uses(s.Sprite).Count()}곳 참조", Quiet, 11));
        }
        if (s.Multi && Section("정렬과 맞추기")) AddAlignment(Add);
        if (s.Data.Guides.TryGetValue(n.Id, out var guide) && Section("컨트롤 표시")) AddGuide(Add, guide);
        if (Section("계층과 이미지"))
        {
            AddRelations(Add);
            if (n.Rest.ContainsKey("sprite"))
            {
                spriteToggle = Btn("◇", () => Change(() => s.PutKey("sprite")), "그림 교체 키");
                Add(Line("*,5,52,5,52,5,30", Btn("기본 PNG", () => _ = Import(PictureEdit.Default)), new Border(),
                    Btn("목록", () => _ = PickSprite(PictureEdit.Default)), new Border(),
                    Btn("숨김", () => Change(() => s.ApplyPicture("", PictureEdit.Default))), new Border(), spriteToggle));
                Add(Line("*,5,52,5,52", Btn("이미지 키 기록", () => _ = PickSprite(PictureEdit.Key)), new Border(),
                    Btn("PNG", () => _ = Import(PictureEdit.Key)), new Border(),
                    Btn("빈 키", () => Change(() => s.ApplyPicture("", PictureEdit.Key)))));

            }

        }

        void Property(string property)
        {
            if (!n.Rest.ContainsKey(property)) return;
            var title = SelectButton(Motion.Label(property), extend => { s.SelectChannel(property, extend); Refresh(); }, property + "   ·   Ctrl로 채널 추가");
            title.Name = "Channel_" + property.Replace('.', '_');
            title.HorizontalContentAlignment = HorizontalAlignment.Left;
            title.Padding = new Thickness(5, 0);
            var box = Field(DisplayValue(property), text => s.Set(property, (float)(Parse(text) / (Percent(property) ? 100 : 1))), true);
            bool editable = !s.ReadOnly && (s.Document.Driver(new(n.Id, property)) is not { } rule ||
                MotionPath.IsPathRule(rule) && s.ActiveCorrection == null) &&
                (s.ActiveCorrection == null || s.ActiveCorrection is { Mute: false, Locked: false, Weight: > 0 } && RigEditing.Numeric(property));
            box.IsEnabled = editable;
            var key = Btn("◇", () => Change(() => s.PutKey(property)), "키 생성 또는 선택   K");
            if (n.HasPath() && MotionPath.IsAxis(property))
            {
                ToolTip.SetTip(box, "현재 진행률의 경로 지점입니다. 같은 진행률을 지나는 모든 시각에 반영됩니다.");
                ToolTip.SetTip(key, "현재 경로에 지점 삽입");
            }
            key.IsEnabled = editable;
            box.Name = "Edit_" + property.Replace('.', '_');
            fields[property] = (title, box, key);
            Add(Line("85,*,28,32", title, box, Label(" " + Unit(property), Quiet, 11), key));
        }
        if (Section("리그 · 사용자 속성")) RigControls(Add, Property);
        if (n.HasPath() && Section("모션 경로")) PathTools(Add, Property);
        if (Section("부분 합성")) AddMix(Add, Property);
        if (n.Rest.ContainsKey("shader.wipe")) Property("shader.wipe");
        if (Section("변환"))
            foreach (string property in new[] { "position.x", "position.y", "rotation.z", "scale.x", "scale.y", "opacity" }) Property(property);
        if (!n.HasPath() && Section("모션 경로")) PathTools(Add, Property);
        if (Section("크기 · 피벗 · 마스크"))
            foreach (string property in new[] { "size.x", "size.y", "pivot.x", "pivot.y", "drawOrder", "mask" }) Property(property);
        if (n.Rest.ContainsKey("color.r") && Section("색상과 알파"))
            foreach (string property in new[] { "color.r", "color.g", "color.b", "color.a" }) Property(property);
        if (Section("3D 속성"))
            foreach (string property in new[] { "position.z", "rotation.x", "rotation.y", "scale.z", "pivot.z" }) Property(property);
        timing.Children.Clear();
        frame = Field(Number(s.Time * s.Fps), text => s.Seek(s.Document.Seconds(Parse(text))), true);
        frame.Name = "CurrentFrame";
        frame.Width = 59;
        frame.Foreground = Brush(Orange);
        var start = Field(Number(s.In * s.Fps), text => s.SetRange(s.Document.Seconds(Parse(text)), s.Out), true);
        var end = Field(Number(s.Out * s.Fps), text => s.SetRange(s.In, s.Document.Seconds(Parse(text))), true);
        start.Width = end.Width = 50;
        ToolTip.SetTip(start, "반복 구간 시작 프레임");
        ToolTip.SetTip(end, "반복 구간 끝 프레임");
        timing.Children.AddRange([frame,Label($"/ {s.Duration*s.Fps:0.##} f   {s.Fps} fps",Quiet,12),
            Btn("시작",()=>Change(()=>s.SetRange(s.Time,s.Out)),"I"),start,
            Btn("끝",()=>Change(()=>s.SetRange(s.In,s.Time)),"O"),end,Btn("↺",()=>Change(()=>s.SetRange(0,s.Duration)),"재생 구간 초기화")]);
        if (Section("장면 시간"))
        {
            Add(Line("38,*,42,*", Label("길이", Quiet), Field(Number(s.Duration * s.Fps), text => s.Edit(d => Motion.SetLength(d, d.Seconds(Parse(text)))), true),
                Label("  FPS", Quiet), Field(s.Fps.ToString(), text => s.Edit(d => d.FramesPerSecond = int.Parse(text, CultureInfo.InvariantCulture)), true)));
            var stretch = Field(Number(s.Duration * s.Fps), text => s.ScaleDuration(int.Parse(text, CultureInfo.InvariantCulture)), true);
            stretch.Name = "StretchDuration";
            Add(Line("112,*,20", Label("전체 키 비례 조절", Quiet), stretch, Label("  f", Quiet)));
        }
        if (!Section("마커 · 프레임")) return;
        var markerName = new TextBox { PlaceholderText = "마커 이름", FontSize = 12, Height = 31, MinHeight = 0 };
        Add(Line("*,6,60", markerName, new Border(), Btn("추가", () => Change(() =>
        {
            string label = markerName.Text?.Trim() ?? "";
            if (label.Length == 0 || label == "end") throw new InvalidOperationException("end 이외의 이름을 입력하세요.");
            s.Edit(d => d.Clips[0].Markers.Add(new() { Name = label, Time = s.Time }));
        }))));
        foreach (var marker in s.Document.Clips[0].Markers.OrderBy(m => m.Time))
        {
            var jump = Btn($"{marker.Time * s.Fps:0.#} f     {marker.Name}", () => Jump(marker.Time), marker.Name);
            jump.HorizontalContentAlignment = HorizontalAlignment.Left;
            if (marker.Name == "end") Add(jump);
            else
            {
                jump.Content = marker.Name;
                var at = Field(Number(marker.Time * s.Fps), text => s.Edit(d =>
                    d.Clips[0].Markers.Single(m => m.Id == marker.Id).Time = d.Seconds(Parse(text))), true);
                Add(Line("*,5,68,5,34", jump, new Border(), at, new Border(), Btn("×", () => Change(() =>
                s.Edit(d => d.Clips[0].Markers.RemoveAll(m => m.Id == marker.Id))), "마커 삭제")));
            }
        }
    }

    private void SampleInspector()
    {
        var s = Session;
        if (frame != null && !frame.IsFocused) frame.Text = s.Player.Playing ? Math.Round(s.Time * s.Fps).ToString(CultureInfo.InvariantCulture) : Number(s.Time * s.Fps);
        foreach (var (property, widgets) in fields)
        {
            if (!widgets.Box.IsFocused)
            {
                bool mixed = s.Multi && s.SelectedIds.Any(id => !s.Player.Frame.Pose.TryGet(new(id, property), out var v) || v.Number != s.Number(property));
                widgets.Box.Text = mixed ? "" : DisplayValue(property);
                widgets.Box.PlaceholderText = mixed ? "여러 값" : null;
            }
            bool selected = s.ActiveChannels.Contains(property);
            widgets.Title.Foreground = Brush(selected ? Accent : Quiet);
            widgets.Title.Background = Brush(selected ? Active : SurfaceColor);
            IndicateKey(widgets.Toggle, property);
        }
        if (spriteToggle != null) IndicateKey(spriteToggle, "sprite");
    }

    private void IndicateKey(Button button, string property)
    {
        if (Session.Selected.HasPath() && MotionPath.IsAxis(property))
        {
            float progress = Math.Clamp(Session.Number(MotionPath.Progress), 0, 100);
            var path = Session.Display.Rules.Single(r => MotionPath.IsPathRule(r) && r.Target.Node == Session.NodeId && r.Target.Property == property);
            bool point = path.Mapping!.Keys.Any(k => (float)k.Input == progress);
            button.Content = point ? "●" : "○";
            button.Foreground = Brush(point ? "#FFCC83" : Accent);
            button.Background = Brush(point ? "#49302F" : ButtonFill);
            return;
        }
        if (Session.Document.Driver(new(Session.NodeId, property)) != null)
        {
            button.Content = "↗";
            button.Foreground = Brush(Accent);
            return;
        }
        var track = Session.VisibleKeys.Track(Session.NodeId, property);
        bool here = Motion.Keys(track).Any(k => Motion.Same(k.Time, Session.Time));
        button.Content = here ? "◆" : "◇";
        button.Foreground = Brush(here ? "#FFCC83" : track == null ? Quiet : Accent);
        button.Background = Brush(here ? "#49302F" : ButtonFill);
    }

    private readonly StackPanel keyTools = new() { Orientation = Orientation.Horizontal, Spacing = 5 };

    private void ShowKeyTools()
    {
        UpdateCurveBar();
        keyTools.Children.Clear();
        var s = Session;
        var count = s.Selection.Count;
        keyCount.Text = count > 0 ? $"선택한 키   {count}" : "선택한 키 없음";
        if (count == 0 || s.Player.Playing || s.ReadOnly)
        {
            keyTools.Children.Add(Btn("붙여넣기", () => Change(s.PasteKeys), "Ctrl + V"));
            keyTools.Children[^1].IsVisible = s.HasClipboard && !s.Player.Playing && !s.ReadOnly;
            keyTools.Children.Add(Label(s.ReadOnly ? "잠금 해제 후 편집할 수 있습니다." : s.Player.Playing ? "Space로 일시 정지" :
                timeline.Graph ? "키 선택 후 접선을 드래그하세요.  Shift  축 고정     Ctrl + 휠  값 확대" :
                "전체 포즈를 끌어 함께 이동하세요.    Ctrl  다중 선택     드래그  영역 선택     휠  확대", Quiet, 12));
            return;
        }
        void Retime(double frames, double factor = 1) => Change(() => s.EditMotion(d => s.Adjust(d, frames / s.Fps, factor)));
        keyTools.Children.AddRange([Btn("−1 f", () => Retime(-1)), Btn("+1 f", () => Retime(1))]);
        if (count > 1)
            keyTools.Children.AddRange([Btn("×0.8",()=>Retime(0,.8),"첫 선택 키 기준으로 시간 축소"),
                Btn("×1.25",()=>Retime(0,1.25),"첫 선택 키 기준으로 시간 확대")]);
        keyTools.Children.AddRange([Btn("복사",()=>Change(s.CopyKeys),"Ctrl + C"),Btn("붙여넣기",()=>Change(s.PasteKeys),"Ctrl + V"),
            Btn("삭제",()=>Change(s.DeleteKeys),"Delete")]);
        var selected = s.KeyDocument.Clips[0].Tracks.Where(t => s.Includes(t.Channel.Node))
            .SelectMany(t => t.Curve?.Keys ?? []).Where(k => s.Selection.Contains(k.Id)).ToArray();
        if (selected.Length == 0) return;
        int Common(Func<EditableKey, int> get) => selected.All(k => get(k) == get(selected[0])) ? get(selected[0]) : -1;
        var mode = Choice(["계단", "선형", "곡선"], Common(k => (int)k.Interpolation),
            index => Change(() => s.EditKeys(k => k.Interpolation = (Interpolation)index)));
        mode.Width = 86;
        ComboBox Tangent(bool incoming)
        {
            var combo = Choice(["수동", "자동", "극점 제한", "직선", "수평"], Common(k => (int)(incoming ? k.InMode : k.OutMode)),
                index => Change(() => s.EditKeys(k =>
                {
                    if (incoming || k.Linked) k.InMode = (TangentMode)index;
                    if (!incoming || k.Linked) k.OutMode = (TangentMode)index;
                })));
            combo.Width = 103;
            return combo;
        }
        bool linked = selected.All(k => k.Linked);
        var link = Btn(linked ? "접선 분리" : "접선 연결", () => Change(() =>
        {
            s.RequireWritable();
            if (linked) s.EditKeys(k => k.Linked = false);
            else s.EditMotion(d =>
            {
                foreach (var t in d.Clips[0].Tracks.Where(t => s.Includes(t.Channel.Node) && t.Curve != null))
                    foreach (var k in t.Curve!.Keys.Where(k => s.Selection.Contains(k.Id))) t.Curve.Unify(k.Id, Handle.Out);
            });
        }));
        keyTools.Children.AddRange([Label("    보간",Quiet,12),mode,Label("  진입",Quiet,12),Tangent(true),
            Label("  진출",Quiet,12),Tangent(false),link]);
    }
}
