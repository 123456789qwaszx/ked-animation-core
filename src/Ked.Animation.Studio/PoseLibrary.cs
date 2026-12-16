using Ked.Animation.Authoring;

namespace Ked.Animation.Studio;

internal sealed record PoseValue(string Node, string Property, float Value);
internal sealed record SavedPose(string Name, PoseValue[] Values);
internal sealed record PickerRegion(int Cell, string Label, string[] Nodes);
internal enum PoseScope { Selection, Channels, EntirePose }

internal sealed partial class StudioData
{
    // Regions store selection only. Poses hold local channel values independent of any board layout.
    public List<PickerRegion> Picker { get; set; } = [];
    public List<SavedPose> Poses { get; set; } = [];

    private void SyncPoses(AnimationDocument d, HashSet<string> ids)
    {
        if (Picker.Count == 0 && Poses.Count == 0) return;
        var nodes = d.Nodes.ToDictionary(n => n.Id);
        Picker = Picker.Select(r => r with { Nodes = r.Nodes.Where(ids.Contains).ToArray() })
            .Where(r => r.Nodes.Length > 0).ToList();
        Poses = Poses.Select(p => p with { Values = p.Values.Where(v =>
            nodes.TryGetValue(v.Node, out var n) && n.Rest.ContainsKey(v.Property)).ToArray() })
            .Where(p => p.Values.Length > 0).ToList();
    }

    private void ValidatePoses(AnimationDocument d)
    {
        if (Picker == null || Poses == null) throw new InvalidDataException("피커와 포즈 목록을 확인하세요.");
        if (Picker.Count == 0 && Poses.Count == 0) return;
        var nodes = d.Nodes.ToDictionary(n => n.Id);
        var cells = new HashSet<int>();
        foreach (var r in Picker)
            if (r == null || r.Cell is < 0 or >= 36 || !cells.Add(r.Cell) ||
                string.IsNullOrWhiteSpace(r.Label) || r.Nodes is not { Length: > 0 } ||
                r.Nodes.Any(id => id == null || !nodes.ContainsKey(id)) || r.Nodes.Distinct().Count() != r.Nodes.Length)
                throw new InvalidDataException("피커 영역과 대상 ID를 확인하세요.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pose in Poses)
            if (pose == null || string.IsNullOrWhiteSpace(pose.Name) || !names.Add(pose.Name) ||
                pose.Values is not { Length: > 0 } ||
                pose.Values.Any(v => v == null || v.Node == null || v.Property == null ||
                    !nodes.TryGetValue(v.Node, out var n) || !n.Rest.ContainsKey(v.Property) ||
                    !Session.PoseChannel(v.Property) || !float.IsFinite(v.Value)) ||
                pose.Values.DistinctBy(v => (v.Node, v.Property)).Count() != pose.Values.Length)
                throw new InvalidDataException("포즈 이름이 중복되거나 채널 값이 올바르지 않습니다.");
    }
}

internal sealed partial class Session
{
    internal static readonly string[] Planar = ["position.x", "position.y", "rotation.z", "scale.x", "scale.y"];
    internal static bool PoseChannel(string property) => Continuous(property) && property != MotionPath.Progress;

    public void BindRegion(int cell, string label)
    {
        var region = new PickerRegion(cell, string.IsNullOrWhiteSpace(label) ? Selected.Name : label.Trim(), [.. SelectedIds]);
        EditScene((_, data) =>
        {
            data.Picker.RemoveAll(r => r.Cell == cell);
            data.Picker.Add(region);
        });
    }

    public void PickRegion(int cell, bool extend)
    {
        RequireSource();
        var region = Data.Picker.Single(r => r.Cell == cell);
        var next = !extend ? region.Nodes : region.Nodes.All(Includes)
            ? SelectedIds.Except(region.Nodes).ToArray()
            : SelectedIds.Union(region.Nodes).ToArray();
        if (next.Length == 0) return;
        var channels = ActiveChannels.ToArray();
        Recall(new(region.Label, next, channels, Property));
    }

    public void StorePose(string name, bool channelsOnly, bool replace = false)
    {
        RequireSource();
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("포즈 이름을 입력하세요.");
        var values = new List<PoseValue>();
        foreach (var node in Document.Nodes.Where(n => Includes(n.Id)))
        {
            foreach (string property in channelsOnly ? ActiveChannels : Planar)
            {
                if (!node.Rest.ContainsKey(property) || !PoseChannel(property) || node.HasPath() && MotionPath.IsAxis(property)) continue;
                values.Add(new(node.Id, property, Original(node.Id, property)));
            }
        }
        if (values.Count == 0) throw new InvalidOperationException("경로와 진행률을 제외한 연속 숫자 채널을 선택하세요.");
        var pose = new SavedPose(name, [.. values]);
        EditScene((_, data) =>
        {
            int index = data.Poses.FindIndex(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (index < 0) data.Poses.Add(pose);
            else if (replace) data.Poses[index] = pose;
            else throw new InvalidOperationException("같은 이름이 있습니다. 갱신을 선택하거나 이름을 바꾸세요.");
        });
    }

    public int ApplyPose(string name, PoseScope scope, double weight)
    {
        RequireSource();
        if (!(weight > 0 && weight <= 1)) throw new InvalidOperationException("강도는 0% 초과 100% 이하로 입력하세요.");
        var pose = Data.Poses.Single(p => p.Name == name);
        var nodes = Document.Nodes.ToDictionary(n => n.Id);
        // Intersect by identity. Never remap a saved arm to a different selected arm by selection order.
        var values = pose.Values.Where(v => (scope == PoseScope.EntirePose || Includes(v.Node)) &&
            (scope != PoseScope.Channels || ActiveChannels.Contains(v.Property)) &&
            !(nodes[v.Node].HasPath() && MotionPath.IsAxis(v.Property))).ToArray();
        if (values.Length == 0) throw new InvalidOperationException("일치하는 채널이 없습니다. 경로의 X·Y는 보존됩니다.");
        if (values.Any(v => Locked.Contains(v.Node))) throw new InvalidOperationException("포즈에 잠긴 대상이 있습니다. 적용 범위를 확인하세요.");
        Edit(d =>
        {
            foreach (var group in values.GroupBy(v => v.Node))
            {
                var channels = group.ToDictionary(v => v.Property, v =>
                    (float)((1 - weight) * Original(v.Node, v.Property) + weight * v.Value));
                ApplyValues(d, group.Key, channels, key: true);
            }
        });
        Selection.Clear();
        return values.Length;
    }
}
