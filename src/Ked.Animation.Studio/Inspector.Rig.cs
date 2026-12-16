using Avalonia;
using Avalonia.Controls;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private ChannelRef? rigInput;

    private void RigControls(Action<Control> add, Action<string> property)
    {
        var s = Session;
        foreach (var p in s.Selected.Rest.Keys.Where(Motion.IsCustom)) property(p);
        if (s.Multi || s.ReadOnly || s.ActiveCorrection != null)
        {
            add(Label("리그 설정은 원본에서 대상 하나를 선택하세요", Quiet, 11));
            return;
        }
        var name = new TextBox { Name = "AttributeName", PlaceholderText = "새 속성 이름", MinHeight = 0, Height = 30, FontSize = 12 };
        var initial = Input("InitialValue", 0);
        var create = Btn("추가", () => Change(() => s.AddAttribute(name.Text ?? "", Read(initial))), "이름과 기본값으로 숫자 속성을 만듭니다.");
        create.Name = "AddAttribute";
        add(Line("*,4,58,4,52", name, new Border(), initial, new Border(), create));
        var output = s.Channel;
        if (!RigEditing.Numeric(output.Property)) return;

        string Describe(ChannelRef c) => s.Document.Nodes.Single(n => n.Id == c.Node).Name + "  ·  " + Motion.Label(c.Property);
        void Go(ChannelRef c)
        {
            s.Select(c.Node);
            s.SelectChannel(c.Property, false);
            Refresh();
        }
        var pinInput = Btn("입력 지정", () => { rigInput = output; BuildInspector(); }, "이 채널을 기억한 뒤 다른 노드 또는 채널을 선택하세요.");
        pinInput.Name = "PinDriver";
        add(Line("*,83", Label(Describe(output), Accent, 12, true), pinInput));
        foreach (var r in s.Document.Rules.Where(r => r.Source == output && !MotionPath.IsPathRule(r)))
            add(Btn("→    " + Describe(r.Target), () => Go(r.Target), "연결된 출력으로 이동"));

        if (rigInput is { } pending && !s.Document.Nodes.Any(n => n.Id == pending.Node && n.Rest.ContainsKey(pending.Property)))
            rigInput = null;
        if (rigInput == output) add(Label("이제 연결할 출력 채널을 선택하세요", Accent, 11));
        if (s.Selected.HasPath() && MotionPath.IsAxis(s.Property) || s.Property == MotionPath.Progress) return;
        var driver = s.Document.Driver(output);
        if (driver?.Source is { } input)
        {
            var remove = Btn("해제", () => Change(() => s.Disconnect(false)), "연결을 끊으면 저장된 기본값으로 돌아갑니다.");
            remove.Name = "Disconnect";
            add(Line("*,4,52", Btn("←    " + Describe(input), () => Go(input), "연결된 입력으로 이동"), new Border(), remove));
            if (driver.Mapping != null) MappingControls(add, driver);
            else
            {
                add(Label("따라가기    ·    입력 × 배율 + 오프셋", Quiet, 12));
                var factor = Input("FollowFactor", driver.Factor);
                var offset = Input("FollowOffset", driver.Offset);
                add(Line("*,4,*,4,52", factor, new Border(), offset, new Border(), Btn("적용", () => Change(() => s.SetRule(new()
                {
                    Target = output, Source = input, Kind = RuleKind.Follow, Factor = Read(factor), Offset = Read(offset)
                })))));
            }
        }
        else if (rigInput is { } source && source != output)
        {
            add(Label("입력    " + Describe(source), Quiet, 12));
            var follow = Btn("따라가기", () => Change(() => s.SetRule(new() { Kind = RuleKind.Follow, Target = output, Source = source })));
            follow.Name = "Follow";
            var driven = Btn("Set Driven Key", () => Change(() => s.SetRule(new()
            {
                Kind = RuleKind.DrivenKey, Target = output, Source = source, Mapping = new() { Keys =
                    [new() { Input = 0, Value = 0 }, new() { Input = 1, Value = 1 }] }
            })), "입력값과 출력값 쌍으로 곡선을 만듭니다.", Active, Accent);
            driven.Name = "DrivenKey";
            add(Line("*,4,1.45*", follow, new Border(), driven));
        }
        else if (rigInput == null) add(Label("입력 지정 후 출력 채널을 선택하세요", Quiet, 11));

        var limit = s.Document.Rules.Find(r => r.Target == output && r.Kind == RuleKind.Limit);
        var min = Input("LowerLimit", limit?.Minimum ?? 0);
        var max = Input("UpperLimit", limit?.Maximum ?? 1);
        var constrain = Btn(limit == null ? "제한" : "갱신", () => Change(() =>
            s.SetRule(new() { Kind = RuleKind.Limit, Target = output, Minimum = Read(min), Maximum = Read(max) })));
        constrain.Name = "Limit";
        add(Label("최소값          최대값    ·    원시 단위 (1 = 100%)", Quiet, 11));
        add(Line("*,4,*,4,56", min, new Border(), max, new Border(), constrain));
        if (limit != null) add(Btn("범위 제한 해제", () => Change(() => s.Disconnect(true))));
        if (Motion.IsCustom(s.Property)) add(Btn("선택한 사용자 속성 삭제", () => Change(s.RemoveAttribute)));
    }

    private TextBox Input(string id, double value)
    {
        var input = new TextBox
        {
            Name = id, Text = Number(value), MinHeight = 0, MinWidth = 0, Height = 30, FontSize = 12,
            Background = Brush(Deep), Padding = new Thickness(6, 4)
        };
        return input;
    }

    private static float Read(TextBox input) => (float)Parse(input.Text ?? "");

    private void MappingControls(Action<Control> add, RuleDocument driver)
    {
        var s = Session;
        var curve = driver.Mapping!;
        add(Label("입력            출력           구간 보간", Quiet, 12));
        foreach (var point in curve.Keys.OrderBy(k => k.Input))
        {
            void Update(Action<EditableKey> edit) => s.EditMapping(keys => edit(keys.Single(k => k.Id == point.Id)));
            var x = Field(Number(point.Input), text => Update(k => k.Input = (float)Parse(text)), true);
            var y = Field(Number(point.Value), text => Update(k => k.Value = (float)Parse(text)), true);
            var mode = Choice(["선형", "고정", "곡선"], point.Interpolation switch { Interpolation.Linear => 0, Interpolation.Step => 1, _ => 2 },
                i => Change(() => Update(k =>
                {
                    k.Interpolation = i switch { 0 => Interpolation.Linear, 1 => Interpolation.Step, _ => Interpolation.Cubic };
                    k.InMode = k.OutMode = TangentMode.Clamped;
                })));
            var remove = Btn("×", () => Change(() => s.EditMapping(keys => keys.RemoveAll(k => k.Id == point.Id))), "매핑 지점 삭제");
            remove.IsEnabled = curve.Keys.Count > 2;
            add(Line("*,3,*,3,77,3,29", x, new Border(), y, new Border(), mode, new Border(), remove));
        }
        var source = driver.Source!;
        var insert = Btn("현재 입력값에 지점 추가", () => Change(() =>
        {
            float t = s.Original(source.Node, source.Property);
            s.EditMapping(keys =>
            {
                if (keys.Any(k => (float)k.Input == t)) throw new InvalidOperationException("이미 있는 입력값입니다. 기존 지점을 수정하세요.");
                var shape = new CurveDocument { Keys = keys };
                if (t > keys.Min(k => k.Input) && t < keys.Max(k => k.Input)) shape.InsertPreserving(t);
                else keys.Add(new() { Input = t, Value = shape.Build().Evaluate(t) });
            });
        }), "시간을 이동하거나 입력값을 조절한 뒤 지점을 찍으세요.");
        insert.Name = "InsertMapping";
        add(insert);
    }
}
