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
    private bool showExtra;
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
                ShowKeyTools();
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
                ShowKeyTools();
                Sample();
                // Do not replace the next focused field while tabbing through the inspector.
                if (box.Name == "NodeName") BuildHierarchy();
            }
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Submit(true); stage.Focus(); }
            else if (e.Key == Key.Escape) { box.Text = original; stage.Focus(); e.Handled = true; }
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
            if (combo.SelectedIndex >= 0 && combo.SelectedIndex != selected) change(combo.SelectedIndex);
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
        void Header(string title) => Add(Box(Label(title, Quiet, 12, true), SurfaceColor, 0, 5));
        var s = Session;
        var n = s.Selected;
        var parents = s.Document.Nodes.Where(parent => parent.Id != n.Id).ToArray();
        var nameBox = Field(n.Name, text => s.Edit(d => d.Nodes.Single(x => x.Id == n.Id).Name = text));
        nameBox.Name = "NodeName";
        Add(Line("54,*", Label("이름", Quiet), nameBox));
        Add(Line("54,*", Label("부모", Quiet), Choice(parents.Select(x => x.Name).Prepend("장면 루트").ToArray(),
            Array.FindIndex(parents, p => p.Id == n.ParentId) + 1,
            i => Change(() => s.Edit(d => d.Nodes.Single(x => x.Id == n.Id).ParentId = i == 0 ? null : parents[i - 1].Id)))));

        if (n.Rest.ContainsKey("sprite"))
        {
            spriteToggle = Btn("◇", () => Change(() => s.ToggleKey("sprite")), "그림 교체 키");
            Add(Line("*,5,54,5,54,5,32", Btn("PNG 교체", () => _ = Import(true)), new Border(),
                Btn("목록", () => _ = PickSprite(), "프로젝트의 그림 선택"), new Border(),
                Btn("숨김", () => Change(() => s.Set("sprite", "")), "빈 이미지로 변경합니다."), new Border(), spriteToggle));
        }

        Header("변환과 표시");
        foreach (string property in Motion.Labels.Keys)
        {
            if (property == "position.z")
            {
                Add(Btn(showExtra ? "−   3D 속성 접기" : "+   3D 속성 펼치기", () => { showExtra = !showExtra; Refresh(); }));
                if (!showExtra) break;
            }
            if (property == "sprite" || !n.Rest.ContainsKey(property)) continue;
            var title = Btn(Motion.Labels[property], () => { s.Property = property; Refresh(); }, property, SurfaceColor, Quiet);
            title.HorizontalContentAlignment = HorizontalAlignment.Left;
            title.Padding = new Thickness(5, 0);
            var box = Field(Number(s.Number(property)), text => s.Set(property, (float)Parse(text)), true);
            var key = Btn("◇", () => Change(() => s.ToggleKey(property)), "키 추가 또는 삭제");
            box.Name = "Edit_" + property.Replace('.', '_');
            fields[property] = (title, box, key);
            Add(Line("94,*,6,34", title, box, new Border(), key));
        }

        timing.Children.Clear();
        timing.Children.Add(Box(Label("장면 시간", Quiet, 12, true), SurfaceColor, 0, 4));
        frame = Field(Number(s.Time * s.Fps), text => s.Seek(s.Document.Seconds(Parse(text))), true);
        frame.Name = "CurrentFrame";
        timing.Children.Add(Line("34,*,26,*", Label("현재", Quiet), frame, Label("  끝", Quiet),
            Field(Number(s.Duration * s.Fps), text => s.Edit(d => Motion.SetLength(d, d.Seconds(Parse(text)))), true)));
        timing.Children.Add(Line("34,*", Label("FPS", Quiet), Field(s.Fps.ToString(), text =>
            s.Edit(d => d.FramesPerSecond = int.Parse(text, CultureInfo.InvariantCulture)), true)));

        Header("마커   ·   프레임");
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
        if (frame != null && !frame.IsFocused) frame.Text = Number(s.Time * s.Fps);
        foreach (var (property, widgets) in fields)
        {
            if (!widgets.Box.IsFocused) widgets.Box.Text = Number(s.Number(property));
            bool selected = property == s.Property;
            widgets.Title.Foreground = Brush(selected ? Accent : Quiet);
            widgets.Title.Background = Brush(selected ? Active : SurfaceColor);
            IndicateKey(widgets.Toggle, property);
        }
        if (spriteToggle != null) IndicateKey(spriteToggle, "sprite");
    }

    private void IndicateKey(Button button, string property)
    {
        var track = Session.Document.Track(Session.NodeId, property);
        bool here = Motion.Keys(track).Any(k => Motion.Same(k.Time, Session.Time));
        button.Content = here ? "◆" : "◇";
        button.Foreground = Brush(here ? Orange : track == null ? Quiet : Accent);
        button.Background = Brush(here ? "#49302F" : ButtonFill);
    }

    private readonly StackPanel keyTools = new() { Orientation = Orientation.Horizontal, Spacing = 5 };

    private void ShowKeyTools()
    {
        keyTools.Children.Clear();
        if (Session.Key is not { } key || Session.Player.Playing)
        {
            keyTools.Children.Add(Label("키를 선택해 보간과 접선을 편집하세요.", Quiet, 12));
            return;
        }
        var mode = Choice(["계단", "선형", "곡선"], (int)key.Interpolation,
            index => Change(() => Session.EditKey(k => k.Interpolation = (Interpolation)index)));
        mode.Width = 93;
        var tangent = Choice(["수동", "자동", "극점 제한", "직선", "수평"], key.InMode == key.OutMode ? (int)key.InMode : -1,
            index => Change(() => Session.EditKey(k => k.InMode = k.OutMode = (TangentMode)index)));
        tangent.Width = 105;
        var link = Btn(key.Linked ? "접선 분리" : "접선 연결", () => Change(() =>
        {
            if (key.Linked) Session.EditKey(k => k.Linked = false);
            else Session.Edit(d => d.Track(Session.NodeId, Session.Property)!.Curve!.Unify(key.Id, Handle.Out));
        }));
        keyTools.Children.AddRange([Label("보간", Quiet, 12), mode, Label("   접선", Quiet, 12), tangent, link]);
    }
}
