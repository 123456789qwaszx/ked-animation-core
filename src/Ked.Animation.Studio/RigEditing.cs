using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal static class RigEditing
{
    public static bool Numeric(string property) => Session.Continuous(property) && property != "shader.wipe";

    public static RuleDocument? Driver(this AnimationDocument d, ChannelRef target) =>
        d.Rules.Find(r => r.Target == target && r.Kind != RuleKind.Limit);

    public static void ValidateRules(AnimationDocument d)
    {
        foreach (var rule in d.Rules.Where(r => !MotionPath.IsPathRule(r)))
        {
            if (!Numeric(rule.Target.Property) || rule.Target.Property == MotionPath.Progress ||
                rule.Source != null && !Numeric(rule.Source.Property))
                throw new InvalidDataException("리그 연결에는 연속 숫자 채널을 사용하세요.");
            bool valid = rule.Kind switch
            {
                RuleKind.Follow => rule.Source != null && rule.Mapping == null,
                RuleKind.Limit => rule.Source == null && rule.Mapping == null && rule.Minimum <= rule.Maximum,
                RuleKind.DrivenKey => rule.Source != null && rule.Mapping is { Keys.Count: >= 2 } curve &&
                    curve.Keys.Select(k => (float)k.Input).Distinct().Count() == curve.Keys.Count,
                _ => false
            };
            if (!valid) throw new InvalidDataException("제약 범위와 연결을 확인하세요. 드리븐 키는 서로 다른 입력값이 두 개 이상 필요합니다.");
        }
    }

    public static CurveDocument CopyCurve(CurveDocument curve, bool fresh)
    {
        var copy = new CurveDocument { Before = curve.Before, After = curve.After, Keys = curve.Keys.Select(KeyEdits.Copy).ToList() };
        if (fresh)
            foreach (var key in copy.Keys) key.Id = Guid.NewGuid().ToString("N");
        return copy;
    }

    // A shot remaps every node. A single-node duplicate keeps links to external controllers.
    public static RuleDocument CopyRule(RuleDocument r, Func<string, string>? map = null)
    {
        ChannelRef Remap(ChannelRef c) => map == null ? c : new(map(c.Node), c.Property);
        return new()
        {
            Id = map == null ? r.Id : Guid.NewGuid().ToString("N"),
            Kind = r.Kind, Source = r.Source == null ? null : Remap(r.Source), Target = Remap(r.Target),
            Factor = r.Factor, Offset = r.Offset, Minimum = r.Minimum, Maximum = r.Maximum,
            Mapping = r.Mapping == null ? null : CopyCurve(r.Mapping, map != null)
        };
    }
}

internal sealed partial class Session
{
    public ChannelRef Channel => new(NodeId, Property);

    public void RequireBase()
    {
        RequireWritable();
        if (ActiveCorrection != null) throw new InvalidOperationException("보정 탭에서 원본을 선택하세요.");
    }

    private void RequireSingle()
    {
        RequireBase();
        if (Multi) throw new InvalidOperationException("리그를 편집할 대상을 하나 선택하세요.");
    }

    public void AddAttribute(string name, float initial)
    {
        RequireSingle();
        var property = "user." + name.Trim();
        if (!Motion.IsCustom(property) || Selected.Rest.ContainsKey(property) || !float.IsFinite(initial))
            throw new InvalidOperationException("속성 이름은 중복 없이 문자, 숫자, 공백, _, -로 1~32자까지 입력하세요.");
        Edit(d => d.Nodes.Single(n => n.Id == NodeId).Rest.Add(property, initial));
        SelectChannel(property, false);
    }

    public void RemoveAttribute()
    {
        RequireSingle();
        if (!Motion.IsCustom(Property) || Document.Rules.Any(r => r.Target == Channel || r.Source == Channel) ||
            HasTrack(Channel) || Data.Sets.Any(s => s.Nodes.Contains(NodeId) && s.Channels.Contains(Property)) ||
            Data.Poses.Any(p => p.Values.Any(v => v.Node == NodeId && v.Property == Property)))
            throw new InvalidOperationException("키, 연결, 포즈 및 선택 세트의 참조를 먼저 정리하세요.");
        Edit(d => d.Nodes.Single(n => n.Id == NodeId).Rest.Remove(Property));
    }

    private bool HasTrack(ChannelRef channel) => Document.Track(channel.Node, channel.Property) != null ||
        Data.Adjustments.Any(a => a.Tracks.Any(t => t.Channel == channel));

    public void SetRule(RuleDocument rule)
    {
        RequireSingle();
        if (rule.Target != Channel || MotionPath.IsPathRule(rule) ||
            Selected.HasPath() && MotionPath.IsAxis(Property))
            throw new InvalidOperationException("경로 축과 리그 출력을 함께 편집할 수 없습니다.");
        bool limit = rule.Kind == RuleKind.Limit;
        if (limit && rule.Minimum > rule.Maximum) throw new InvalidOperationException("최소값을 최대값 이하로 입력하세요.");
        if (!limit && HasTrack(Channel))
            throw new InvalidOperationException("출력에 원본 또는 보정 키가 있습니다. 다른 채널을 선택하거나 키를 먼저 정리하세요.");
        // Follow the input chain before committing so even indirect cycles leave no history.
        for (var source = rule.Source; source != null; source = Document.Driver(source)?.Source)
            if (source == Channel) throw new InvalidOperationException("입력이 다시 자기 자신을 참조합니다.");
        Edit(d =>
        {
            d.Rules.RemoveAll(r => r.Target == Channel && (r.Kind == RuleKind.Limit) == limit);
            d.Rules.Add(RigEditing.CopyRule(rule));
        });
    }

    public void Disconnect(bool limit)
    {
        RequireSingle();
        Edit(d => d.Rules.RemoveAll(r => r.Target == Channel && !MotionPath.IsPathRule(r) && (r.Kind == RuleKind.Limit) == limit));
    }

    public void EditMapping(Action<List<EditableKey>> edit)
    {
        RequireSingle();
        var rule = Document.Driver(Channel);
        if (rule?.Mapping == null || MotionPath.IsPathRule(rule)) throw new InvalidOperationException("드리븐 키 출력을 선택하세요.");
        var copy = RigEditing.CopyRule(rule);
        var keys = copy.Mapping!.Keys;
        edit(keys);
        keys.Sort((a, b) => a.Input.CompareTo(b.Input));
        SetRule(copy);
    }
}
