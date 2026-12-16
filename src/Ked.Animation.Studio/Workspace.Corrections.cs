using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Ked.Animation.Core;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private Button correctionTab = null!;
    private TextBox? correctionValue;
    private TextBlock? mixedValue;

    private void ShowCorrections()
    {
        var s = Session;
        void Add(Control c) => nodes.Children.Add(c);
        var layers = s.Data.Adjustments;
        var active = s.ActiveCorrection;
        void Select(string? id)
        {
            s.PickCorrection(id);
            timeline.Fit();
            Refresh();
        }
        Button New(string title, MixMode mode)
        {
            var button = Btn("+ " + title, () => Change(() =>
            {
                int number = 1;
                while (layers.Any(a => a.Name == title + " " + number)) number++;
                s.AddCorrection(title + " " + number, mode);
                timeline.Fit();
            }), mode == MixMode.Add ? "아래 결과에 차이를 더합니다." : "키가 있는 속성을 절대값으로 섞습니다.");
            button.Name = "New" + mode;
            return button;
        }
        Add(Label("애니메이션 레이어", Ink, 13, true));
        Add(Line("*,4,1.25*", New("가산", MixMode.Add), new Border(), New("덮어쓰기", MixMode.Override)));
        Add(Label("위에 있는 보정이 마지막에 적용됩니다", Quiet, 11));
        for (int index = layers.Count - 1; index >= 0; index--)
        {
            var item = layers[index];
            var toggle = Btn(item.Mute ? "끔" : "켬", () => Change(() => s.ConfigureCorrection(item.Id, mute: !item.Mute)),
                "보정 사용 여부 · 내보내기에도 반영", item.Mute ? Deep : Active, item.Mute ? Quiet : Accent);
            toggle.Name = "Mute_" + index;
            var select = Btn("", () => Select(item.Id), item.Name + $" · {item.Tracks.Count}개 채널");
            select.Name = "SelectLayer_" + index;
            select.Padding = new Thickness(5, 0);
            select.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            select.Content = Line("*,Auto", Label((item.Mode == MixMode.Add ? "＋  " : "＝  ") + item.Name,
                active == item ? Accent : Ink, 12), Label(Number(item.Weight * 100) + "%", item.Mute ? Quiet : Ink, 11));
            Highlight(select, item == active);
            var protect = Btn(item.Locked ? "잠김" : "잠금", () => Change(() => s.ConfigureCorrection(item.Id, locked: !item.Locked)),
                "키 편집 잠금", ButtonFill, item.Locked ? Orange : Quiet);
            protect.Padding = toggle.Padding = new Thickness(2, 0);
            protect.Name = "LayerLock_" + index;
            Add(Line("32,3,*,3,36", toggle, new Border(), select, new Border(), protect));
        }
        var original = Btn("원본 모션", () => Select(null), "원본의 시간 키를 편집합니다. 보정은 켠 상태로 유지됩니다.");
        original.Name = "BaseMotion";
        Highlight(original, active == null);
        Add(original);
        if (active == null)
        {
            Add(Label("원본을 편집 중입니다", Accent, 12));
            Add(Label("비교하려면 보정을 꺼 보세요", Quiet, 12));
            return;
        }

        Add(Label(active.Mode == MixMode.Add ? "가산  ·  변화량" : "덮어쓰기  ·  절대값", Accent, 13, true));
        var name = Field(active.Name, text => s.ConfigureCorrection(active.Id, name: text));
        name.Name = "LayerName";
        var weight = Field(Number(active.Weight * 100), text => s.ConfigureCorrection(active.Id, weight: Parse(text) / 100), true);
        weight.Name = "LayerWeight";
        name.IsEnabled = weight.IsEnabled = !active.Locked;
        Add(Line("*,4,54,17", name, new Border(), weight, Label(" %", Quiet, 11)));
        var up = Btn("위로", () => Change(() => s.MoveCorrection(1)));
        var down = Btn("아래로", () => Change(() => s.MoveCorrection(-1)));
        var delete = Btn("삭제", () => Change(s.RemoveCorrection), "활성 보정과 소속 키 삭제 · Ctrl+Z로 복원");
        int current = layers.IndexOf(active);
        up.IsEnabled = !active.Locked && current < layers.Count - 1;
        down.IsEnabled = !active.Locked && current > 0;
        delete.IsEnabled = !active.Locked;
        Add(Line("*,3,1.2*,3,*", up, new Border(), down, new Border(), delete));
        if (active.Locked || active.Mute || active.Weight == 0)
        {
            Add(Label(active.Locked ? "잠겨 있습니다" : "보정이 꺼져 있습니다", Orange, 12));
            return;
        }
        if (s.Multi || !RigEditing.Numeric(s.Property) || s.Document.Driver(s.Channel) != null)
        {
            Add(Label("숫자 입력 채널 하나를 선택하세요", Quiet, 11));
            return;
        }
        mixedValue = Label("", Accent, 12);
        Add(Line("*,Auto", Label(s.Selected.Name + "   /   " + Motion.Label(s.Property), Ink, 12, true), mixedValue));
        correctionValue = Field("", text => s.SetRaw((float)(Parse(text) / (Percent(s.Property) ? 100 : 1))), true);
        correctionValue.Name = "LayerValue";
        correctionValue.IsEnabled = !s.ReadOnly;
        Add(Line("56,*,23", Label(active.Mode == MixMode.Add ? "가산값" : "목표값", Quiet, 12), correctionValue, Label(" " + Unit(s.Property), Quiet, 11)));
    }

    private void SampleCorrection()
    {
        if (correctionValue == null || mixedValue == null) return;
        var s = Session;
        var raw = s.VisibleKeys.Track(s.NodeId, s.Property)?.Curve?.Build().Evaluate(s.Time);
        if (!correctionValue.IsFocused)
        {
            correctionValue.Text = raw.HasValue ? Number(raw.Value * (Percent(s.Property) ? 100d : 1)) : "";
            correctionValue.PlaceholderText = raw.HasValue ? null : "키 없음";
        }
        mixedValue.Text = "결과   " + DisplayValue(s.Property) + Unit(s.Property);
    }
}
