using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private Button pickerTab = null!;
    private bool editingPicker, storeChannels;
    private string regionName = "", poseName = "";
    private PoseScope poseScope;
    private double poseStrength = 100;

    private void ResetPicker()
    {
        regionName = poseName = "";
        editingPicker = storeChannels = false;
        poseStrength = 100;
        poseScope = PoseScope.Selection;
    }

    private void ShowPicker()
    {
        var s = Session;
        void Add(Control c) => nodes.Children.Add(c);
        var edit = Btn(editingPicker ? "완료" : "배치 편집", () => { editingPicker = !editingPicker; BuildHierarchy(); },
            "영역과 대상 연결 · 기존 영역을 우클릭하면 비웁니다.");
        edit.Name = "EditPicker";
        Highlight(edit, editingPicker);
        Add(Line("*,Auto", Label("Anim Picker", Accent, 12, true), edit));
        TextBox Name(string id, string prompt, string initial, Action<string> update)
        {
            var input = new TextBox { Name = id, Text = initial, PlaceholderText = prompt, FontSize = 12,
                MinHeight = 0, Height = 29, Padding = new Thickness(5, 3) };
            input.TextChanged += (_, _) => { if (input.Parent != null && Session == s) update(input.Text ?? ""); };
            return input;
        }
        var label = Name("RegionName", "영역 이름 · 기본은 대상 이름", regionName, value => regionName = value);
        if (editingPicker)
        {
            Add(label);
            Add(Label("클릭 연결 · 우클릭 비우기", Quiet, 11));
        }
        else if (s.Data.Picker.Count == 0)
            Add(Label("그림 선택 후 배치 편집으로 연결", Quiet, 11));
        var names = s.Document.Nodes.ToDictionary(n => n.Id, n => n.Name);
        int rows = Math.Max(3, 1 + s.Data.Picker.Select(p => p.Cell).DefaultIfEmpty(0).Max() / 3);
        if (editingPicker && rows < 12) ++rows;
        Button Region(int index)
        {
            var r = s.Data.Picker.Find(r => r.Cell == index);
            var button = SelectButton("", extend =>
            {
                if (editingPicker)
                {
                    Change(() => { s.BindRegion(index, label.Text ?? ""); regionName = ""; });
                }
                else if (r != null)
                {
                    s.PickRegion(index, extend);
                    Refresh();
                    Notify($"피커   ·   {r.Label}   ·   {s.SelectedIds.Count}개 선택");
                }
            }, r == null ? "현재 선택 연결" : string.Join(" · ", r.Nodes.Select(id => names[id])));
            button.Name = "Region_" + index;
            button.Padding = new Thickness(3, 1);
            button.IsEnabled = editingPicker || r != null;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            bool active = r != null && r.Nodes.All(s.Includes);
            bool partial = r != null && !active && r.Nodes.Any(s.Includes);
            button.Background = Brush(r == null ? Deep : active ? Active : partial ? "#374461" : ButtonFill);
            var text = Label(r?.Label ?? (editingPicker ? "+" : "·"), active ? Accent : r == null ? Quiet : Ink, 12, active);
            text.TextAlignment = Avalonia.Media.TextAlignment.Center;
            button.Content = text;
            button.PointerPressed += (_, e) =>
            {
                if (!editingPicker || r == null || !e.GetCurrentPoint(button).Properties.IsRightButtonPressed) return;
                e.Handled = true;
                Change(() => s.EditScene((_, data) => data.Picker.RemoveAll(region => region.Cell == index)));
            };
            return button;
        }
        for (int i = 0; i < rows; i++)
            Add(Line("*,3,*,3,*", Region(3 * i), new Border(), Region(3 * i + 1), new Border(), Region(3 * i + 2)));
        if (editingPicker) return;

        var mode = Btn(storeChannels ? "선택 채널" : "변환 저장", () => { storeChannels = !storeChannels; BuildHierarchy(); },
            "기본은 위치·회전·배율. 선택 채널로 바꾸면 활성 숫자 채널만 저장합니다. 경로의 위치는 제외합니다.");
        mode.Name = "CaptureMode";
        Highlight(mode, storeChannels);
        Add(Line("*,Auto", Label("포즈 라이브러리", Ink, 12, true), mode));
        var input = Name("PoseName", "새 포즈 이름", poseName, value => poseName = value);
        void SavePose() => Change(() => { s.StorePose(input.Text ?? "", storeChannels); poseName = ""; });
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SavePose(); } };
        var save = Btn("저장", SavePose, "현재 포즈를 이 문서에 저장", Active, Accent);
        save.Name = "SavePose";
        Add(Line("*,4,48", input, new Border(), save));
        if (s.Data.Poses.Count == 0) return;

        var pick = Choice(["선택 대상", "선택 채널", "포즈 전체"], (int)poseScope, i => poseScope = (PoseScope)i);
        pick.Name = "PoseScope";
        var strength = Field(Number(poseStrength), v =>
        {
            var value = Parse(v);
            if (value <= 0 || value > 100) throw new InvalidOperationException("강도는 0% 초과 100% 이하입니다.");
            poseStrength = value;
        }, true);
        strength.Name = "PoseStrength";
        ToolTip.SetTip(strength, "현재 포즈에서 저장한 포즈로 이동할 비율");
        Add(Line("*,4,55,16", pick, new Border(), strength, Label(" %", Quiet, 11)));
        Add(Label("이름 클릭 시 현재 프레임에 키 기록", Quiet, 11));
        foreach (var pose in s.Data.Poses)
        {
            var apply = Btn("", () =>
            {
                int count = 0;
                Change(() => count = s.ApplyPose(pose.Name, poseScope, poseStrength / 100));
                if (count > 0) Notify($"{pose.Name}   ·   {count}채널   ·   {poseStrength:0.#}% 키 기록");
            }, string.Join("\n", pose.Values.GroupBy(v => v.Node).Select(g =>
                names[g.Key] + "   " + string.Join(", ", g.Select(v => Motion.Labels[v.Property])))));
            apply.Name = "ApplyPose_" + pose.Name;
            apply.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            apply.Content = Line("*,Auto", Label(pose.Name, Ink, 12), Label($"  {pose.Values.Select(v => v.Node).Distinct().Count()}개", Quiet, 11));
            var update = Btn("↻", () => Change(() => s.StorePose(pose.Name, storeChannels, true)), "현재 선택으로 포즈 갱신");
            var remove = Btn("×", () => Change(() => s.EditScene((_, data) => data.Poses.RemoveAll(p => p.Name == pose.Name))), "저장한 포즈 삭제");
            update.Padding = remove.Padding = new Thickness(0);
            Add(Line("*,3,27,3,27", apply, new Border(), update, new Border(), remove));
        }
    }
}
