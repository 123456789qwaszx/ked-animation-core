using Avalonia.Controls;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly StackPanel instanceEffects = new() { Spacing = 5 };

    private void AddMix(Action<Control> add, Action<string> property)
    {
        var s = Session;
        if (s.Multi) { add(Label("합성할 레이어 하나를 선택하세요.", Quiet, 12)); return; }
        var mix = s.Mix;
        if (s.Layout.Get(s.NodeId).MatteOnly)
        {
            add(Label("매트 입력 전용   ·   화면에는 표시되지 않음", Accent, 12));
            return;
        }
        void Apply(Func<LayerMix, LayerMix> edit) => Change(() => s.SetMix(edit(s.Mix)));
        var mode = Btn(mix.Isolate ? "그룹 불투명도" : "개별 불투명도",
            () => Apply(m => m with { Isolate = !m.Isolate }), "그룹 전체에 한 번 또는 각 자식에 따로 적용");
        var blend = Btn(mix.Additive ? "가산 혼합" : "기본 혼합", () => Apply(m => m with { Additive = !m.Additive }));
        Highlight(mode, mix.Isolate);
        Highlight(blend, mix.Additive);
        add(Line("*,5,*", mode, new Border(), blend));
        var pngs = s.Document.Nodes.Where(n => n.Id != s.NodeId && n.Rest.GetValueOrDefault("sprite")?.Token is { Length: > 0 } token &&
            token != Motion.Solid && s.Layout.Get(n.Id).Children.Count == 0 && !s.Data.Mixing.ContainsKey(n.Id)).ToList();
        var matte = Choice(["매트 없음", .. pngs.Select(n => n.Name)], pngs.FindIndex(n => n.Id == mix.Matte) + 1,
            i => Apply(m => m with { Matte = i == 0 ? "" : pngs[i - 1].Id, Inverted = false }));
        var invert = Btn("반전", () => Apply(m => m with { Inverted = !m.Inverted }));
        Highlight(invert, mix.Inverted);
        invert.IsEnabled = mix.Matte != "";
        add(Line("38,*,5,50", Label("알파", Quiet), matte, new Border(), invert));
        if (s.Data.Arrangement is { } pair && s.Selected.Rest.ContainsKey("sprite") && pair.Slot != s.NodeId)
        {
            var detail = Btn(pair.DetailSlot == s.NodeId ? "보조 그림 슬롯 해제" : "보조 그림 슬롯으로 지정", () => Change(() =>
            {
                s.RequireWritable();
                if (s.Data.AllShots().Any(shot => shot.DetailPicture != null))
                    throw new InvalidOperationException("보조 그림의 개별 교체를 먼저 초기화하세요.");
                s.EditScene((_, data) => data.Arrangement = pair with { DetailSlot = pair.DetailSlot == s.NodeId ? null : s.NodeId });
            }));
            add(detail);
        }
        Button NewEffect(string kind, string title, string rgb)
        {
            var button = Btn("+ " + title, () => Apply(m => m with { Stack = [.. m.Stack, new(kind, rgb)] }));
            button.IsEnabled = !mix.Stack.Any(e => e.Kind == kind);
            return button;
        }
        if (mix.Stack.Length < 3)
            add(Line("*,3,*,3,*", NewEffect("tint", "틴트", "#70DCFF"), new Border(),
                NewEffect("flash", "플래시", "#FFFFFF"), new Border(), NewEffect("wipe", "와이프", "#FFAC5A")));
        foreach (var (index, fx) in mix.Stack.Index())
        {
            void Edit(Func<EffectSetting, EffectSetting> edit) => s.SetMix(s.Mix with
                { Stack = s.Mix.Stack.Select(e => e.Kind == fx.Kind ? edit(e) : e).ToArray() });
            void Move(int by) => Apply(m =>
            {
                var stack = m.Stack.ToArray();
                (stack[index], stack[index + by]) = (stack[index + by], stack[index]);
                return m with { Stack = stack };
            });
            var up = Btn("↑", () => Move(-1), "앞으로");
            up.Name = "Earlier_" + fx.Kind;
            up.IsEnabled = index > 0;
            var down = Btn("↓", () => Move(1), "뒤로");
            down.IsEnabled = index + 1 < mix.Stack.Length;
            var bypass = Btn(fx.Bypass ? "우회 중" : "적용 중", () => Change(() => Edit(f => f with { Bypass = !f.Bypass })));
            bypass.Name = "Bypass_" + fx.Kind;
            Highlight(bypass, !fx.Bypass);
            var color = Field(fx.Color, text => Edit(f => f with { Color = text }));
            color.Name = "Color_" + fx.Kind;
            add(Line("*,3,62,3,29,29,29", color, new Border(), bypass, new Border(), up, down,
                Btn("×", () => Apply(m => m with { Stack = m.Stack.Where(e => e.Kind != fx.Kind).ToArray() }), "효과 제거")));
            property("fx." + fx.Kind);
        }
        if (mix.Stack.Length > 0)
            add(SequenceButton("CapturePreset", "현재 효과를 프리셋으로 저장", () => Change(s.CapturePreset),
                "현재 프레임의 강도·순서·색·우회 상태를 저장합니다. 배치의 구간 효과에서 사용하세요."));
    }

    private void ShowInstanceEffects()
    {
        var s = Session;
        var pair = s.Data.Arrangement!;
        var fields = instanceEffects.Children;
        fields.Clear();
        if (pair.DetailSlot is { } detail)
        {
            var reset = Btn("복원", () => Change(() => s.UpdateShot(s.CurrentShot with { DetailPicture = null })));
            reset.IsEnabled = s.CurrentShot.DetailPicture != null;
            var name = s.Document.Nodes.Single(n => n.Id == detail).Name;
            fields.Add(Label($"{name}    /    {(reset.IsEnabled ? "개별 그림" : "원본 그림")}", Quiet, 12));
            fields.Add(Line("*,4,*,4,57", Btn("보조 PNG", () => _ = Import(PictureEdit.Detail)), new Border(),
                Btn("보조 목록", () => _ = PickSprite(PictureEdit.Detail)), new Border(), reset));
        }
        foreach (var (node, mix) in s.Data.Mixing)
        {
            if (mix.Stack.Length == 0) continue;
            fields.Add(Label(s.Document.Nodes.Single(n => n.Id == node).Name + "    ·    색과 강도 배율", Ink, 13, true));
            foreach (var fx in mix.Stack)
            {
                EffectOverride? Current() => s.CurrentShot.Effects?.FirstOrDefault(e => e.Node == node && e.Kind == fx.Kind);
                EffectOverride Value() => Current() ?? new(node, fx.Kind, fx.Color, 1);
                void Write(EffectOverride? change) => s.OverrideEffect(node, fx.Kind, change);
                var color = Field(Value().Color, text => Write(Value() with { Color = text }));
                var gain = Field(Number(Value().Gain * 100), text => Write(Value() with { Gain = (float)(Parse(text) / 100) }), true);
                gain.Name = "Gain_" + node + "_" + fx.Kind;
                var reset = Btn("↺", () => Change(() => Write(null)), "원본 색과 강도 복원");
                reset.IsEnabled = Current() != null;
                fields.Add(Line("53,*,4,52,19,32", Label(fx.Kind == "wipe" ? "와이프" : Motion.Label("fx." + fx.Kind),
                    reset.IsEnabled ? Accent : Quiet, 12), color, new Border(), gain, Label(" %", Quiet, 11), reset));
            }
        }
    }
}
