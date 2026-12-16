using Avalonia;
using Avalonia.Controls;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private (string Node, float Progress)? editingPoint;

    private void PathPointTools(Action<Control> add)
    {
        var s = Session;
        var node = s.NodeId;
        var inputs = s.PathPoints();
        int selected = editingPoint is { } p && p.Node == node ? Array.IndexOf(inputs, p.Progress) : -1;
        string[] options = ["경로 지점 편집", .. inputs.Select(t => Number(t) + "% 지점")];
        var points = Choice(options, selected + 1, i =>
        {
            editingPoint = i == 0 ? null : (node, inputs[i - 1]);
            BuildInspector();
        });
        points.Name = "PathPoints";
        var insert = Btn("현재 추가", () => Change(() =>
        {
            float t = Math.Clamp(s.Original(MotionPath.Progress), 0, 100);
            s.EditPoint(t, s.Original("position.x"), s.Original("position.y"));
            editingPoint = (node, t);
        }), "현재 진행률에 공간 지점을 추가합니다. 시간 키는 변경하지 않습니다.");
        insert.Name = "InsertPoint";
        insert.IsEnabled = !s.ReadOnly;
        add(Line("*,4,82", points, new Border(), insert));
        if (selected < 0) return;
        float progress = inputs[selected];
        TextBox Coordinate(string property)
        {
            var rule = s.Document.Rules.Single(r => MotionPath.IsPathRule(r) && r.Target.Node == node && r.Target.Property == property);
            var value = rule.Mapping!.Build().Evaluate(progress);
            var field = Field(Number(value), input =>
            {
                float v = (float)Parse(input);
                if (!float.IsFinite(v)) throw new InvalidOperationException("좌표 범위를 확인하세요.");
                s.EditPoint(progress, property == "position.x" ? v : null, property == "position.y" ? v : null);
            }, true);
            field.Name = property == "position.x" ? "PointX" : "PointY";
            field.IsEnabled = !s.ReadOnly;
            return field;
        }
        var delete = Btn("×", () => Change(() =>
        {
            s.EditPoint(progress, null, null);
            editingPoint = null;
        }), "현재 공간 지점 삭제");
        delete.Name = "DeletePoint";
        delete.IsEnabled = !s.ReadOnly && progress is > 0 and < 100;
        add(Line("16,*,5,16,*,4,32", Label("X", Quiet), Coordinate("position.x"), new Border(),
            Label("Y", Quiet), Coordinate("position.y"), new Border(), delete));
    }

    private void PathTools(Action<Control> add, Action<string> property)
    {
        var s = Session;
        void PaceButton(Pace pace) => Change(() =>
        {
            s.EditPath(pace);
            timeline.Graph = stage.Trail = true;
        });

        if (!s.Selected.HasPath())
        {
            var convert = Btn("위치 X·Y를 경로로 전환", () => PaceButton(Pace.Linear),
                "처음과 마지막 위치 키 사이를 0~100%에 연결합니다. 기존 궤적과 타이밍을 유지합니다.", Active, Accent);
            convert.Name = "CreatePath";
            convert.IsEnabled = !s.Multi && !s.ReadOnly;
            add(convert);
        }
        else
        {
            property(MotionPath.Progress);
            Button Preset(string name, Pace pace)
            {
                var b = Btn(name, () => PaceButton(pace), "각 진행률 키 사이의 속도를 바꿉니다. 공간 경로는 유지됩니다.");
                b.Padding = new Thickness(3);
                b.IsEnabled = !s.Multi && !s.ReadOnly;
                b.Name = "Pace" + pace;
                return b;
            }
            add(Line("*,3,*,3,*,3,*", Preset("선형", Pace.Linear), new Border(), Preset("가속", Pace.Accelerate),
                new Border(), Preset("감속", Pace.Decelerate), new Border(), Preset("완급", Pace.Smooth)));
            var bake = Btn("위치 키 변환", () => Change(s.BakePath), "매 프레임에 X·Y 키를 기록하고 경로를 해제합니다. 프레임 사이의 값은 달라질 수 있습니다.");
            bake.IsEnabled = !s.ReadOnly && !s.Multi;
            bake.Name = "BakePath";
            add(Line("*,4,*", Btn("진행률 곡선", () => { s.SelectChannel(MotionPath.Progress, false); timeline.Graph = true; Refresh(); }),
                new Border(), bake));
            add(Label("W로 현재 진행률의 경로 지점을 고칩니다.", Quiet, 11));
        }
        var interval = Choice(["이웃 키", "± 1 f", "± 3 f", "± 6 f", "± 12 f"], Array.IndexOf(Stage.GhostSteps, stage.GhostFrames),
            i => { stage.GhostFrames = Stage.GhostSteps[i]; stage.Ghosts = true; Sample(); });
        interval.Name = "GhostSpacing";
        var reference = Btn(stage.HasReference ? "기준 해제" : "궤적 고정", () =>
        {
            stage.ToggleReference();
            stage.Trail = true;
            Refresh();
        }, "변경 전 궤적과 같은 시각의 위치를 보라색으로 표시합니다.");
        reference.Name = "HoldTrail";
        Highlight(reference, stage.HasReference);
        add(Line("34,*,4,88", Label("잔상", Quiet, 12), interval, new Border(), reference));
        if (s.Selected.HasPath() && !s.Multi) PathPointTools(add);
    }
}
