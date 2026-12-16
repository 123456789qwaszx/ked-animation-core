using System.Text.Json;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal enum Symbol { Cross, Circle, Box, Arrow }
internal sealed record Guide(Symbol Shape, int Size, string Color, bool ShowName = true);
internal sealed record Links(string Group, string Clip);
internal sealed record SelectionSet(string Name, string[] Nodes, string[] Channels, string? ActiveChannel = null);

// Separate from the portable animation document. IDs, never display names, identify references.
internal sealed partial class StudioData
{
    public Dictionary<string, Links> Links { get; set; } = [];
    public Dictionary<string, Guide> Guides { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Arrangement? Arrangement { get; set; }
    public Dictionary<string, Artwork> Art { get; set; } = [];
    public List<SelectionSet> Sets { get; set; } = [];
    public string Save() => JsonSerializer.Serialize(this);
    public static StudioData Parse(string text) => JsonSerializer.Deserialize<StudioData>(text) ?? throw new InvalidDataException();

    public static StudioData Import(AnimationDocument d)
    {
        var data = new StudioData();
        data.Sync(d);
        return data;
    }

    public void Sync(AnimationDocument d)
    {
        var ids = d.Nodes.Select(n => n.Id).ToHashSet();
        SyncPoses(d, ids);
        foreach (var n in d.Nodes) Links.TryAdd(n.Id, new(n.ParentId ?? "", n.ParentId ?? ""));
        foreach (string id in Links.Keys.Where(k => !ids.Contains(k)).ToArray())
        {
            if (Adjustments.Any(a => a.Locked && a.Tracks.Any(t => t.Channel.Node == id)))
                throw new InvalidOperationException("잠긴 보정 키가 있습니다. 보정 레이어의 잠금을 먼저 해제하세요.");
            foreach (var layer in Adjustments) layer.Tracks.RemoveAll(t => t.Channel.Node == id);
            Links.Remove(id);
            Guides.Remove(id);
            Mixing.Remove(id);
            for (int i = Sets.Count - 1; i >= 0; i--)
            {
                var set = Sets[i];
                if (!set.Nodes.Contains(id)) continue;
                if (set.Nodes.Length == 1) Sets.RemoveAt(i);
                else Sets[i] = set with { Nodes = set.Nodes.Where(n => n != id).ToArray() };
            }
        }
    }

    public VisualLink[] RenderLinks(AnimationDocument d) => d.Nodes.Select(n => new VisualLink
    { node = n.Id, group = Links[n.Id].Group, clip = Links[n.Id].Clip }).ToArray();

    public SceneLayout Validate(AnimationDocument d, AnimationAsset asset)
    {
        if (Links == null || Sets == null || Guides == null || Links.Count != d.Nodes.Count ||
            d.Nodes.Any(n => !Links.TryGetValue(n.Id, out var l) || l?.Group == null || l.Clip == null))
            throw new InvalidDataException("표시 관계가 올바르지 않습니다.");
        foreach (var (id, g) in Guides)
            if (g == null || !Links.ContainsKey(id) || !Enum.IsDefined(g.Shape) || g.Size is < 8 or > 120 ||
                g.Color is not { Length: 7 } || !g.Color.StartsWith('#') || !g.Color.Skip(1).All(Uri.IsHexDigit))
                throw new InvalidDataException("컨트롤러의 모양, 크기 또는 색상을 확인하세요.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in Sets)
            if (set == null || string.IsNullOrWhiteSpace(set.Name) || !names.Add(set.Name) ||
               set.Nodes is not { Length: > 0 } || set.Nodes.Distinct().Count() != set.Nodes.Length ||
               set.Nodes.Any(id => !Links.ContainsKey(id)) || set.Channels is not { Length: > 0 } ||
               set.Channels.Any(p => string.IsNullOrEmpty(p) || !Motion.Labels.ContainsKey(p) && !Motion.IsCustom(p)) ||
               set.ActiveChannel != null && !set.Channels.Contains(set.ActiveChannel))
                throw new InvalidDataException("선택 세트의 이름 또는 참조를 확인하세요.");
        if (Art == null || Art.Any(k => k.Key is "" or Motion.Solid || k.Value == null || string.IsNullOrWhiteSpace(k.Value.Hash)))
            throw new InvalidDataException("원화 ID와 버전을 확인하세요.");
        ValidatePoses(d);
        Arrangement?.Validate(d);
        var layout = new SceneLayout(asset.Rig.Nodes, RenderLinks(d), CompileMix());
        CompositeLayer.CheckChannels(layout.Composition, asset.Rig.RestPose());
        ValidateLibrary(d, layout);
        foreach (var node in d.Nodes)
            foreach (var key in node.Rest.Keys.Where(k => k.StartsWith("fx.")))
                if (layout.Get(node.Id).Style?.effects.Any(f => key == "fx." + f.kind) != true)
                    throw new InvalidDataException("효과 설정이 없습니다. " + node.Name + " / " + key);
        if (Arrangement != null)
            foreach (var shot in AllShots())
                foreach (var effect in CompileMix(shot).SelectMany(m => m.effects))
                    if (!(effect.gain >= 0 && effect.gain <= 4)) throw new InvalidDataException("배치 강도 범위는 0~400%입니다.");
        return layout;
    }
}

internal sealed partial class Session
{
    public List<string> SelectedIds { get; } = [];
    public HashSet<string> Channels { get; } = [];
    public IEnumerable<string> ActiveChannels => Channels.Count > 0 ? Channels : [Property];
    public bool Includes(string id) => SelectedIds.Contains(id);
    public bool Multi => SelectedIds.Count > 1;
    public void Select(string id, bool extend = false)
    {
        if (!Document.Nodes.Any(n => n.Id == id)) throw new ArgumentException("선택할 노드가 없습니다.");
        if (extend && Includes(id))
        {
            if (SelectedIds.Count == 1) return;
            SelectedIds.Remove(id);
        }
        else
        {
            if (!extend) SelectedIds.Clear();
            SelectedIds.Add(id);
        }
        Selection.Clear();
        NodeId = SelectedIds[^1];
        if (!extend) Channels.Clear();
        Channels.RemoveWhere(p => !Selected.Rest.ContainsKey(p));
        if (!Selected.Rest.ContainsKey(Property)) Property = Channels.LastOrDefault() ?? "position.x";
    }

    public void ActivateProperty(string property)
    {
        if (!Channels.Contains(property)) Channels.Clear();
        Property = property;
    }

    public void SelectChannel(string property, bool extend)
    {
        Selection.Clear();
        if (extend)
        {
            if (Channels.Count == 0) Channels.Add(Property);
            if (!Channels.Remove(property)) Channels.Add(property);
            Property = Channels.Contains(property) || Channels.Count == 0 ? property : Channels.Last();
        }
        else { Channels.Clear(); Property = property; }
    }

    public void SaveSet(string name)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("세트 이름을 입력하세요.");
        EditScene((_, data) => data.Sets.Add(new(name, [.. SelectedIds], [.. ActiveChannels], Property)));
    }

    public void Recall(SelectionSet set)
    {
        SelectedIds.Clear();
        SelectedIds.AddRange(set.Nodes);
        NodeId = SelectedIds[^1];
        Channels.Clear();
        Channels.UnionWith(set.Channels.Where(Selected.Rest.ContainsKey));
        // Older sets stored the channel list only. Use its order for their previous default.
        Property = set.ActiveChannel is { } active && Channels.Contains(active)
            ? active : set.Channels.LastOrDefault(Selected.Rest.ContainsKey) ?? "position.x";
        Selection.Clear();
    }

    public void AddControl(Symbol shape)
    {
        string prefix = shape == Symbol.Cross ? "로케이터" : "컨트롤러";
        var node = Motion.Node($"{prefix} {Data.Guides.Count + 1}");
        var pivot = Pivot(NodeId);
        node.Rest["position.x"] = pivot.X;
        node.Rest["position.y"] = pivot.Y;
        EditScene((d, meta) =>
        {
            d.Nodes.Add(node);
            meta.Guides.Add(node.Id, new(shape, shape == Symbol.Cross ? 18 : 36, shape == Symbol.Cross ? "#FFC366" : "#6ED7FF"));
        });
        Select(node.Id);
        Property = "position.x";
    }

    public void SetLinks(string group, string clip)
    {
        RequireWritable();
        EditScene((_, data) => data.Links[NodeId] = new(group, clip));
    }

    public void ToEdge(bool front)
    {
        RequireWritable();
        string group = Data.Links[NodeId].Group;
        var orders = Document.Nodes.Where(n => n.Id != NodeId && Data.Links[n.Id].Group == group).Select(n => Original(n.Id, "drawOrder")).ToArray();
        if (orders.Length == 0) return;
        float value = front ? orders.Max() + 1 : orders.Min() - 1;
        Edit(d => Motion.Set(d, NodeId, "drawOrder", Time, value, Document.Track(NodeId, "drawOrder") != null));
    }

    public void ChangeGuide(Guide guide)
    {
        RequireWritable();
        EditScene((_, data) => data.Guides[NodeId] = guide);
    }
}
