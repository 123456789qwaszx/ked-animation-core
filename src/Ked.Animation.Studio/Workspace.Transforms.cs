using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using static Ked.Animation.Studio.Stage;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly Dictionary<Tool, Button> toolButtons = [];
    private Button pinSelection = null!;
    private Tool beforePivot;
    private bool pivotKeyDown;

    private Control ViewportBar()
    {
        Button ActionButton(string label, Action run, string tip)
        {
            var button = Btn(label, run, tip);
            button.Padding = new Thickness(6, 3);
            return button;
        }

        Button Mode(Tool mode, string label, string tip)
        {
            var button = ActionButton(label, () => SetTool(mode), tip);
            button.Name = "Tool" + mode;
            toolButtons.Add(mode, button);
            return button;
        }

        pinSelection = ActionButton("선택 고정", () =>
        {
            stage.SelectionPinned = !stage.SelectionPinned;
            if (stage.SelectionPinned && stage.Mode == Tool.Select) stage.Mode = Tool.Free;
            stage.Focus();
            Sample();
            Notify(stage.SelectionPinned ? "캔버스 선택 고정   ·   레이어 목록에서 대상을 바꾸거나 Q로 해제하세요." : "캔버스 선택 고정 해제");
        }, "캔버스에서 다른 그림을 집지 않고 현재 선택만 조작합니다. Q로 해제합니다.");
        pinSelection.Name = "PinSelection";
        var tools = Across(
            Mode(Tool.Free, "자유", "그림 이동 · 모서리 균등 배율 · 위쪽 원 회전"),
            Mode(Tool.Select, "Q 선택", "Q   그림을 움직이지 않고 선택합니다."),
            Mode(Tool.Move, "W 이동", "W   몸체 이동 · X / Y 화살표로 한 축만 이동"),
            Mode(Tool.Rotate, "E 회전", "E   피벗을 중심으로 회전 · Shift 15도 단위"),
            Mode(Tool.Scale, "R 배율", "R   몸체는 균등 배율 · 끝 사각형은 로컬 X / Y 배율"),
            Mode(Tool.Pivot, "피벗", "D   현재 포즈를 유지하며 피벗 이동 · 다시 누르면 이전 도구"),
            pinSelection);
        tools.Spacing = 3;
        var options = Across(axes, ghosts, trail, guides, fit);
        options.Spacing = 3;
        foreach (var button in options.Children.OfType<Button>()) button.Padding = new Thickness(6, 3);
        SizeChanged += (_, _) =>
        {
            bool compact = Bounds.Width < 1340;
            toolButtons[Tool.Select].Content = compact ? "Q" : "Q 선택";
            toolButtons[Tool.Move].Content = compact ? "W" : "W 이동";
            toolButtons[Tool.Rotate].Content = compact ? "E" : "E 회전";
            toolButtons[Tool.Scale].Content = compact ? "R" : "R 배율";
        };
        AddHandler(KeyUpEvent, (_, e) => { if (e.Key == Key.D) pivotKeyDown = false; },
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Deactivated += (_, _) => pivotKeyDown = false;
        target.Margin = new Thickness(8, 0);
        return Box(Line("Auto,*,Auto", tools, target, options), Deep, 6);
    }

    private void SetTool(Tool next)
    {
        if (stage.Busy || Session.Arranging) return;
        if (next == Tool.Pivot)
        {
            if (stage.Mode == Tool.Pivot) next = beforePivot;
            else beforePivot = stage.Mode;
        }
        stage.Mode = next;
        if (next == Tool.Select) stage.SelectionPinned = false;
        if (next != Tool.Select) stage.Guides = true;
        stage.Focus();
        Sample();
        Notify(next switch
        {
            Tool.Select => "선택만   ·   Ctrl 다중 선택   ·   Alt 겹친 대상 순환   ·   우클릭 목록",
            Tool.Move => "이동   ·   화살표로 축 고정   ·   Shift로 주축 고정",
            Tool.Rotate => "회전 Z   ·   링 또는 그림을 드래그   ·   Shift 15° 단위",
            Tool.Scale => "배율   ·   몸체는 균등   ·   X / Y는 한 축만   ·   Shift 10% 단위",
            Tool.Pivot => "피벗 이동   ·   현재 프레임 유지   ·   D로 이전 도구",
            _ => "자유   ·   몸체 이동   ·   모서리 배율   ·   위쪽 원 회전"
        });
    }

    private bool ToolShortcut(KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None) return false;
        Tool? next = e.Key switch
        {
            Key.Q => Tool.Select, Key.W => Tool.Move, Key.E => Tool.Rotate,
            Key.R => Tool.Scale, Key.D => Tool.Pivot, _ => null
        };
        if (next == null) return false;
        if (e.Key == Key.D && pivotKeyDown) return true;
        if (e.Key == Key.D) pivotKeyDown = true;
        SetTool(next.Value);
        return true;
    }

    private void ShowTool()
    {
        var label = stage.Mode switch
        {
            Tool.Move => stage.ParentAxes ? "부모 축 이동" : "화면 축 이동",
            Tool.Rotate => "회전 Z",
            Tool.Scale => "로컬 배율",
            Tool.Pivot => "피벗",
            Tool.Select => "선택",
            _ => Motion.Labels[Session.Property]
        };
        target.Text = Bounds.Width < 1230 ? Session.Selected.Name : $"{Session.Selected.Name}    /    {label}";
        foreach (var (mode, button) in toolButtons) Highlight(button, mode == stage.Mode);
        Highlight(pinSelection, stage.SelectionPinned);
        pinSelection.Content = stage.SelectionPinned ? "고정 해제" : "선택 고정";
    }
}
