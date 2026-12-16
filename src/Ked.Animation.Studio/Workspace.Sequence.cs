using Avalonia.Controls;
using static Ked.Animation.Studio.Ui;

namespace Ked.Animation.Studio;

internal sealed partial class MainWindow
{
    private readonly StackPanel basicFields = new() { Spacing = 6 };
    private readonly StackPanel pictureRows = new() { Spacing = 6 };
    private readonly StackPanel sequenceFields = new() { Spacing = 6 };
    private Control timingKind = null!, repeatRow = null!;
    private Button upScope = null!, slipButton = null!, rippleButton = null!;
    private Button[] placementTabs = [];
    private int placementTab, bandIndex;
    private string? bandOwner;

    private Control PlacementTabs()
    {
        string[] names = ["배치", "하위 합성", "구간 효과"];
        placementTabs = names.Select((name, i) =>
        {
            var tab = Btn(name, () => SetPlacementTab(i));
            tab.Name = "PlacementTab" + i;
            return tab;
        }).ToArray();
        return Line("*,4,*,4,*", placementTabs[0], new Border(), placementTabs[1], new Border(), placementTabs[2]);
    }

    private void SetPlacementTab(int index)
    {
        placementTab = index;
        trackInspector.Offset = default;
        RefreshShots();
    }

    private static Button SequenceButton(string id, string label, Action action, string? tip = null)
    {
        var button = Btn(label, action, tip);
        button.Name = id;
        return button;
    }

    private void ShowSequenceFields(Session s, Shot shot, int index)
    {
        bool group = shot.CompositionId != null;
        for (int i = 0; i < placementTabs.Length; i++) Highlight(placementTabs[i], placementTab == i);
        timingKind.IsVisible = repeatRow.IsVisible = !group;
        pictureRows.IsVisible = placementTab == 0 && !group;
        basicFields.IsVisible = placementTab == 0;
        if (bandOwner != shot.Id)
        {
            bandOwner = shot.Id;
            bandIndex = 0;
            trackInspector.Offset = default;
        }

        var panel = sequenceFields.Children;
        panel.Clear();
        if (placementTab == 2) { ShowBands(s, shot); return; }
        if (group)
        {
            var source = s.Data.Composition(shot.CompositionId!);
            panel.Add(Label($"{source.Name}   ·   {source.Shots.Length}컷   ·   {s.CompositionUses(source.Id)}곳 반영", Accent, 13, true));
            if (placementTab == 1)
            {
                var rename = Field(source.Name, text => s.RenameComposition(source.Id, text));
                rename.Name = "CompositionName";
                panel.Add(Line("68,*", Label("공유 이름", Quiet), rename));
            }
            panel.Add(Line("*,5,*",
                SequenceButton("EnterComposition", "합성 열기", () => Change(s.EnterComposition)), new Border(),
                SequenceButton("DetachComposition", "독립 복제", () => Change(s.DetachComposition),
                    "이 배치와 모든 하위 합성을 분리합니다. 원본 모션·그림·효과 프리셋은 계속 공유합니다.")));
            panel.Add(SequenceButton("FitComposition", $"원본 전체 사용   {source.Duration}f",
                () => Change(() => s.UpdateShot(s.CurrentShot with { Length = source.Duration, TrimIn = 0, TrimOut = 0 })),
                "시작 위치를 유지하고 합성의 현재 길이에 맞춥니다."));
        }
        if (placementTab == 0)
        {
            if (shot.TrimIn + shot.TrimOut > 0 || group)
            {
                Button Nudge(int by)
                {
                    var button = Btn($"{by:+0;-0}f", () => Change(() => s.UpdateShot(s.CurrentShot.Slip(by))));
                    button.IsEnabled = by >= -shot.TrimIn && by <= shot.TrimOut;
                    return button;
                }
                panel.Add(Line("*,Auto", Label("슬립", Quiet), Across(Nudge(-5), Nudge(-1), Nudge(1), Nudge(5))));
            }
            return;
        }

        panel.Add(Label("연속 트랙 묶기", Ink, 14, true));
        var lanes = s.Plan.Shots;
        int last = lanes.Length - 1;
        var end = Choice(lanes.Skip(index).Select((x, i) =>
            $"{PlacementTimeline.NameOf(index + i)}   {x.Name}").ToArray(), last - index, i => last = index + i);
        end.Name = "NestEnd";
        panel.Add(Line("68,*", Label($"{PlacementTimeline.NameOf(index)}  부터", Quiet), end));
        var name = new TextBox
        {
            Name = "NestName", Text = Session.UniqueName("새 합성", s.Data.Compositions.Select(c => c.Name)),
            FontSize = 12, MinHeight = 0, Height = 31, Background = Brush(Deep)
        };
        panel.Add(Line("68,*", Label("합성 이름", Quiet), name));
        panel.Add(SequenceButton("NestShots", "선택한 트랙까지 묶기", () => Change(() => s.Nest(last, name.Text ?? "")),
            "현재 트랙부터 지정한 끝 트랙까지 기존 시간과 쌓임 순서대로 묶습니다."));
        panel.Add(Label("재생 헤드에 추가", Ink, 14, true));
        var library = s.Data.Compositions;
        int selected = library.FindIndex(c => c.Id == shot.CompositionId) + 1;
        var picker = Choice(["원본 클립", .. library.Select(c => $"{c.Name}   ·   {c.Duration}f")], selected, i => selected = i);
        picker.Name = "CompositionLibrary";
        panel.Add(picker);
        panel.Add(Line("*,5,*", SequenceButton("InsertComposition", "새 배치", () => Change(() =>
            s.InsertComposition(selected == 0 ? null : library[selected - 1].Id))), new Border(),
            Btn("목록에서 삭제", () => Change(() =>
            {
                if (selected == 0) throw new InvalidOperationException("원본 클립은 유지하세요.");
                s.RemoveComposition(library[selected - 1].Id);
            }), "어디에서도 참조하지 않는 하위 합성을 지웁니다.")));
        panel.Add(Label("원본 길이를 바꿔도 상위 컷의 경계는 유지됩니다.", Quiet, 11));
    }

    private void ShowBands(Session s, Shot shot)
    {
        var panel = sequenceFields.Children;
        var bands = shot.Bands ?? [];
        var library = s.Data.Presets;
        int choice = library.Count;
        bandIndex = Math.Clamp(bandIndex, 0, Math.Max(0, bands.Length - 1));
        if (bands.Length > 0)
        {
            int i = bandIndex;
            EffectBand Band() => s.CurrentShot.Bands![i];
            EffectPreset Shared() => s.Data.Preset(Band().PresetId);
            choice = library.FindIndex(p => p.Id == Band().PresetId) + 1;
            void Edit(Func<EffectBand, EffectBand> update) => s.EditBand(i, update(Band()));
            void Click(Func<EffectBand, EffectBand> update) => Change(() => Edit(update));
            var picker = Choice(bands.Select((b, j) => $"{j + 1}   {s.Data.Preset(b.PresetId).Name}").ToArray(), i,
                j => { bandIndex = j; RefreshShots(); });
            picker.Name = "BandPicker";
            var mute = SequenceButton("MuteBand", Band().Bypass ? "켜기" : "우회", () => Click(b => b with { Bypass = !b.Bypass }));
            Highlight(mute, Band().Bypass);
            panel.Add(Line("*,5,Auto", picker, new Border(), Across(mute, Btn("제거", () => Change(() => s.EditBand(i, null))))));
            var targets = s.Document.Nodes.Where(n => shot.CompositionId == null &&
                !s.Data.Mixing.Values.Any(m => m.Matte == n.Id) && s.Data.Mixing.GetValueOrDefault(n.Id)?.Additive != true &&
                (s.Data.Mixing.GetValueOrDefault(n.Id)?.Isolate == true ||
                 n.Rest.ContainsKey("sprite") && !s.Data.Links.Values.Any(l => l.Group == n.Id))).ToList();
            var target = Choice(["배치 전체", .. targets.Select(n => n.Name)], targets.FindIndex(n => n.Id == Band().Target) + 1,
                j => Click(b => b with { Target = j == 0 ? null : targets[j - 1].Id }));
            target.Name = "BandTarget";
            panel.Add(Line("52,*", Label("대상", Quiet), target));
            TextBox Numeric(string id, double value, Func<EffectBand, int, EffectBand> change)
            {
                var box = Field(Number(value), t => Edit(b => change(b, int.TryParse(t, out var v) ? v :
                    throw new FormatException("정수 프레임으로 입력하세요."))), true);
                box.Name = id;
                return box;
            }
            var band = Band();
            int offset = shot.Start - shot.TrimIn;
            bool outside = band.End <= shot.TrimIn || band.Start >= shot.TrimIn + shot.Length;
            panel.Add(Label(outside ? "현재 배치 밖에 있는 효과입니다." :
                $"장면  {Math.Max(shot.Start, offset + band.Start)} – {Math.Min(shot.End, offset + band.End)}f    ·    아래 값은 트림 전 기준", outside ? Orange : "#DDB3FF", 12));
            panel.Add(Line("44,*,9,44,*", Label("시작", Quiet), Numeric("BandStart", band.Start, (b, f) => b with { Start = f }),
                new Border(), Label("길이", Quiet), Numeric("BandLength", band.Length, (b, f) => b with { Length = f })));
            panel.Add(Line("44,*,9,44,*", Label("페이드 인", Quiet, 10), Numeric("BandIn", band.FadeIn, (b, f) => b with { FadeIn = f }),
                new Border(), Label("아웃", Quiet), Numeric("BandOut", band.FadeOut, (b, f) => b with { FadeOut = f })));
            int AtHead() => (int)Math.Round(s.Time * s.Fps) - offset;
            panel.Add(Line("*,4,*,4,*", Btn("시작 맞춤", () => Click(b => b with { Start = AtHead(), Length = b.End - AtHead() }), "시작을 재생 헤드에 맞춥니다."),
                new Border(), Btn("끝 맞춤", () => Click(b => b with { Length = AtHead() - b.Start }), "끝을 재생 헤드에 맞춥니다."),
                new Border(), Btn("배치 전체", () => Click(b => b with { Start = shot.TrimIn, Length = shot.Length,
                    FadeIn = Math.Min(b.FadeIn, shot.Length / 2), FadeOut = Math.Min(b.FadeOut, shot.Length / 2) }))));
            var gain = Field(Number(band.Gain * 100), text => Edit(b => b with { Gain = (float)Parse(text) / 100 }), true);
            gain.Name = "BandGain";
            panel.Add(Line("86,*,25", Label("개별 배율", Quiet), gain, Label("  %", Quiet)));
            var preset = Shared();
            panel.Add(Line("*,Auto", Label($"프리셋  ·  {s.PresetUses(preset.Id)}곳 반영", Accent, 13, true),
                SequenceButton("ForkPreset", "분리", () => Change(() => s.ForkPreset(i)), "이 효과만 별도 프리셋으로 복제합니다.")));
            var title = Field(preset.Name, t => s.EditPreset(Shared() with { Name = t }));
            title.Name = "PresetName";
            panel.Add(title);
            PresetSteps(s, Shared);
        }
        panel.Add(Label("구간 효과 추가", Ink, 14, true));
        var select = Choice(["새 프리셋 만들기", .. library.Select(p => p.Name)], choice, i => choice = i);
        select.Name = "PresetLibrary";
        panel.Add(select);
        panel.Add(Line("*,4,*", SequenceButton("AddBand", "+ 효과 추가", () => Change(() =>
        {
            s.ApplyPreset(choice == 0 ? null : library[choice - 1].Id);
            bandIndex = bands.Length;
        })), new Border(), Btn("목록에서 삭제", () => Change(() =>
        {
            if (choice == 0) throw new InvalidOperationException("삭제할 프리셋을 선택하세요.");
            s.RemovePreset(library[choice - 1].Id);
        }), "사용하지 않는 프리셋을 지웁니다.")));
    }

    private void PresetSteps(Session s, Func<EffectPreset> shared)
    {
        var panel = sequenceFields.Children;
        var steps = shared().Steps;
        static string Name(string kind) => kind switch { "tint" => "틴트", "flash" => "플래시", _ => "와이프" };
        void Update(Action<List<EffectStep>> change)
        {
            var preset = shared();
            var list = preset.Steps.ToList();
            change(list);
            s.EditPreset(preset with { Steps = [.. list] });
        }
        foreach (var (step, i) in steps.Select((step, i) => (step, i)))
        {
            var color = Field(step.Color, t => Update(list => list[i] = list[i] with { Color = t }));
            color.Name = "PresetColor" + i;
            var value = Field(Number(step.Amount * 100), t => Update(list => list[i] = list[i] with { Amount = (float)Parse(t) / 100 }), true);
            value.Name = "PresetAmount" + i;
            var move = Btn("↑", () => Change(() => Update(list => (list[i - 1], list[i]) = (list[i], list[i - 1]))), "한 단계 먼저 적용합니다.");
            move.IsEnabled = i > 0;
            var remove = Btn("×", () => Change(() => Update(list => list.RemoveAt(i))), "효과 단계 삭제");
            remove.IsEnabled = steps.Length > 1;
            var toggle = Btn(Name(step.Kind), () => Change(() => Update(list => list[i] = list[i] with { Bypass = !list[i].Bypass })), "눌러서 이 단계만 켜거나 끕니다.");
            Highlight(toggle, !step.Bypass);
            panel.Add(Line("56,4,*,4,45,16,30,30", toggle, new Border(), color, new Border(), value, Label("%", Quiet, 11), move, remove));
        }
        if (steps.Length < 3)
            panel.Add(Across(new[] { "tint", "flash", "wipe" }.Where(k => steps.All(st => st.Kind != k))
                .Select(k => Btn("+ " + Name(k), () => Change(() => Update(list => list.Add(new(k, "#FFE299", .5f)))))).ToArray()));
    }
}
