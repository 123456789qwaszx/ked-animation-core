using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed record EffectStep(string Kind, string Color, float Amount, bool Bypass = false);

internal sealed record EffectPreset(string Id, string Name, EffectStep[] Steps)
{
    public void Validate()
    {
        var kinds = new HashSet<string>();
        if (Steps is not { Length: > 0 and <= 3 } || Steps.Any(s => s == null ||
            s.Kind is not ("tint" or "flash" or "wipe") || !kinds.Add(s.Kind) || !(s.Amount >= 0 && s.Amount <= 1) ||
            s.Color is not { Length: 7 } || s.Color[0] != '#' || !s.Color.Skip(1).All(Uri.IsHexDigit)))
            throw new InvalidDataException("틴트·플래시·와이프는 각각 한 번, 색은 #RRGGBB, 강도는 0~100%로 입력하세요.");
    }
}

// Range is measured on the untrimmed instance clock, so a slip also moves its effect envelope.
internal sealed record EffectBand(string PresetId, int Start, int Length, int FadeIn = 0, int FadeOut = 0,
    float Gain = 1, string? Target = null, bool Bypass = false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int End => checked(Start + Length);

    public static bool CanTarget(SceneLayout.Layer target) => !target.MatteOnly && target.Style?.additive != true &&
        (target.Children.Count == 0 || target.Style?.isolate == true);

    public void Validate(StudioData data, Shot shot, AnimationDocument source, SceneLayout layout)
    {
        data.Preset(PresetId);
        if (Start < 0 || Length < 1 || (long)Start + Length > 3600L * source.FramesPerSecond ||
            FadeIn < 0 || FadeIn >= Length || FadeOut < 0 || (long)FadeIn + FadeOut > Length || !(Gain >= 0 && Gain <= 4))
            throw new InvalidDataException("길이는 페이드 인보다 길게, 페이드 합계는 길이 이내, 배율은 0~400%로 입력하세요.");
        if (Target != null && (shot.CompositionId != null || !data.Links.ContainsKey(Target) ||
            !CanTarget(layout.Get(Target)) || !source.Nodes.Any(n => n.Id == Target &&
                (n.Rest.ContainsKey("sprite") || layout.Get(Target).Style?.isolate == true))))
            throw new InvalidDataException("구간 효과 대상에는 일반 그림 또는 격리 그룹을 지정하세요.");
    }

    public CurveDocument Envelope(Shot shot, int fps, float amount)
    {
        int first = shot.TrimIn, last = first + shot.Length;
        var curve = new CurveDocument();
        int[] points = [first, Start, Start + FadeIn, End - FadeOut, End, last];
        foreach (var f in points.Where(f => f >= first && f <= last).Distinct().Order())
        {
            bool active = f >= Start && f < End;
            bool rising = active && f < Start + FadeIn;
            bool falling = active && f >= End - FadeOut;
            float weight = !active ? 0 : rising ? (float)(f - Start) / FadeIn :
                falling ? (float)(End - f) / FadeOut : 1;
            curve.Keys.Add(new()
            {
                Input = (f - first) / (double)fps, Value = weight * amount,
                Interpolation = rising || falling ? Interpolation.Linear : Interpolation.Step
            });
        }
        return curve;
    }
}

internal static partial class ArrangementCompiler
{
    // Wrap only the display link. None of the original transform parents, masks or rig rules are rewritten.
    private static void ApplyBands(Shot shot, StudioData data, AnimationDocument result, List<VisualLink> links,
        List<CompositeLayer> composition, ClipDocument visibility, NodeDocument target, VisualLink display, string? sourceId)
    {
        if (shot.Bands is not { } bands) return;
        for (int i = bands.Length - 1; i >= 0; --i)
        {
            var band = bands[i];
            if (band.Target != sourceId || band.Bypass || band.Gain == 0 ||
                band.Start >= shot.TrimIn + shot.Length || band.End <= shot.TrimIn) continue;
            var preset = data.Preset(band.PresetId);
            if (preset.Steps.All(s => s.Bypass || s.Amount == 0)) continue;
            var wrapper = Motion.Node(preset.Name, null, Motion.Width, Motion.Height);
            wrapper.Id = shot.Target("band" + i);
            wrapper.ParentId = target.Id;
            result.Nodes.Add(wrapper);
            links.Add(new() { node = wrapper.Id, group = display.group });
            display.group = wrapper.Id;
            if (sourceId != null)
                foreach (var key in new[] { "drawOrder", "size.x", "size.y" })
                    if (target.Rest.ContainsKey(key))
                        result.Rules.Add(new() { Kind = RuleKind.Follow, Source = new(target.Id, key), Target = new(wrapper.Id, key) });
            composition.Add(new()
            {
                node = wrapper.Id,
                effects = preset.Steps.Select(s => new CompositeEffect
                {
                    kind = s.Kind, rgb = Convert.ToInt32(s.Color[1..], 16), gain = band.Gain, bypass = s.Bypass
                }).ToArray()
            });
            foreach (var step in preset.Steps)
            {
                string property = "fx." + step.Kind;
                wrapper.Rest[property] = 0;
                visibility.Tracks.Add(new()
                {
                    Channel = new(wrapper.Id, property),
                    Curve = band.Envelope(shot, result.FramesPerSecond, step.Amount)
                });
            }
        }
    }
}
