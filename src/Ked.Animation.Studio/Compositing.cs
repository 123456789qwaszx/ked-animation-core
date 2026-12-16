using Ked.Animation.Authoring;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed record EffectSetting(string Kind, string Color, bool Bypass = false);
internal sealed record EffectOverride(string Node, string Kind, string Color, float Gain);
internal sealed record LayerMix
{
    public bool Isolate { get; init; }
    public bool Additive { get; init; }
    public string Matte { get; init; } = "";
    public bool Inverted { get; init; }
    public EffectSetting[] Stack { get; init; } = [];
}

internal sealed partial class StudioData
{
    public Dictionary<string, LayerMix> Mixing { get; set; } = [];

    public CompositeLayer[] CompileMix(Shot? shot = null)
    {
        string Target(string id) => id.Length == 0 || shot == null ? id : shot.Target(id);
        static int Rgb(string text) => text is { Length: 7 } && text[0] == '#' && text.Skip(1).All(Uri.IsHexDigit)
            ? Convert.ToInt32(text[1..], 16) : throw new InvalidDataException("색은 #RRGGBB 형식으로 입력하세요.");
        if (Mixing == null || Mixing.Values.Any(m => m?.Stack == null || m.Matte == null ||
            m.Stack.Any(f => f == null) || m.Inverted && m.Matte.Length == 0))
            throw new InvalidDataException("합성 대상과 효과 목록을 확인하세요.");
        var edits = new Dictionary<(string, string), EffectOverride>();
        foreach (var change in shot?.Effects ?? [])
            if (change == null || !edits.TryAdd((change.Node, change.Kind), change) ||
                !Mixing.TryGetValue(change.Node, out var mix) || !mix.Stack.Any(f => f.Kind == change.Kind))
                throw new InvalidDataException("배치에서 바꾼 효과를 먼저 초기화하세요.");
        CompositeEffect ConvertEffect(string node, EffectSetting fx)
        {
            var edit = edits.GetValueOrDefault((node, fx.Kind));
            return new() { kind = fx.Kind, bypass = fx.Bypass, rgb = Rgb(edit?.Color ?? fx.Color), gain = edit?.Gain ?? 1 };
        }
        return Mixing.Select(pair => new CompositeLayer
        {
            node = Target(pair.Key), additive = pair.Value.Additive, isolate = pair.Value.Isolate,
            matte = Target(pair.Value.Matte), inverted = pair.Value.Inverted,
            effects = pair.Value.Stack.Select(fx => ConvertEffect(pair.Key, fx)).ToArray()
        }).ToArray();
    }

    public void SetMix(AnimationDocument d, string node, LayerMix next)
    {
        var rest = d.Nodes.Single(n => n.Id == node).Rest;
        foreach (var fx in next.Stack) rest.TryAdd("fx." + fx.Kind, 0f);
        foreach (var old in Mixing.GetValueOrDefault(node)?.Stack ?? [])
        {
            if (next.Stack.Any(fx => fx.Kind == old.Kind)) continue;
            var property = "fx." + old.Kind;
            var channel = new ChannelRef(node, property);
            if (Adjustments.Any(a => a.Track(channel) != null) || d.Rules.Any(r => r.Target == channel || r.Source == channel))
                throw new InvalidOperationException("보정 키와 연결을 정리하거나 효과를 우회하세요.");
            if (d.Track(node, property) != null)
                throw new InvalidOperationException("강도 키를 지우거나 효과를 우회하세요.");
            rest.Remove(property);
        }
        if (!next.Additive && !next.Isolate && next.Stack.Length == 0 && next.Matte == "") Mixing.Remove(node);
        else Mixing[node] = next;
    }
}

internal sealed partial class Session
{
    public LayerMix Mix => Data.Mixing.GetValueOrDefault(NodeId) ?? new();

    public void SetMix(LayerMix mix)
    {
        RequireWritable();
        EditScene((d, data) => data.SetMix(d, NodeId, mix));
    }

    public void OverrideEffect(string node, string kind, EffectOverride? value)
    {
        var shot = CurrentShot;
        var edits = (shot.Effects ?? []).Where(e => e.Node != node || e.Kind != kind).ToList();
        if (value != null) edits.Add(value);
        UpdateShot(shot with { Effects = edits.Count > 0 ? [.. edits] : null });
    }
}
