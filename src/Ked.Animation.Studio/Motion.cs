using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

// Studio's timeline is a single source clip on the host clock. Keep this invariant explicit
// so a retimed placement can never be edited using host time as source time.
internal static class Motion
{
    public const int Width = 1600, Height = 900;
    public const string Solid = "$solid";
    public static readonly Dictionary<string, string> Labels = new()
    {
        [MotionPath.Progress] = "진행률",
        ["position.x"] = "위치 X",
        ["position.y"] = "위치 Y",
        ["rotation.z"] = "회전 Z",
        ["scale.x"] = "배율 X",
        ["scale.y"] = "배율 Y",
        ["opacity"] = "불투명도",
        ["pivot.x"] = "피벗 X",
        ["pivot.y"] = "피벗 Y",
        ["size.x"] = "너비",
        ["size.y"] = "높이",
        ["drawOrder"] = "표시 순서",
        ["mask"] = "마스크 사용",
        ["shader.wipe"] = "와이프",
        ["fx.tint"] = "틴트",
        ["fx.flash"] = "플래시",
        ["fx.wipe"] = "와이프 강도",
        ["color.r"] = "빨강",
        ["color.g"] = "초록",
        ["color.b"] = "파랑",
        ["color.a"] = "알파",
        ["position.z"] = "위치 Z",
        ["rotation.x"] = "회전 X",
        ["rotation.y"] = "회전 Y",
        ["scale.z"] = "배율 Z",
        ["pivot.z"] = "피벗 Z",
        ["sprite"] = "이미지"
    };

    public static bool IsCustom(string key) => key.StartsWith("user.", StringComparison.Ordinal) &&
        key.Length is > 5 and <= 37 && key[5..].Trim() == key[5..] &&
        key[5..].All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-');
    public static string Label(string key) => IsCustom(key) ? key[5..] : Labels[key];

    public static NodeDocument Node(string name, string? sprite = null, float width = 480, float height = 270)
    {
        var n = new NodeDocument { Name = name };
        foreach (var property in Labels.Keys)
        {
            if (property is "sprite" or "shader.wipe" or MotionPath.Progress || property.StartsWith("fx.") || sprite == null && property.StartsWith("color.")) continue;
            n.Rest[property] = property.StartsWith("scale.") || property.StartsWith("color.") || property == "opacity" ? 1f : 0f;
        }
        n.Rest["size.x"] = width;
        n.Rest["size.y"] = height;
        if (sprite != null) n.Rest["sprite"] = sprite;
        return n;
    }

    public static AnimationDocument New()
    {
        var clip = new ClipDocument { Name = "Motion", Duration = 3 };
        clip.Markers.Add(new MarkerDocument { Name = "end", Time = clip.Duration });
        return new AnimationDocument
        {
            FramesPerSecond = 30,
            Nodes = [Node("팝업", Solid)],
            Clips = [clip],
            Layers = [new() { Name = "Motion", Placements = [new() { ClipId = clip.Id }] }]
        };
    }

    public static void Validate(AnimationDocument d)
    {
        if (d.Nodes.Count == 0 || d.Clips.Count != 1 || d.Layers.Count != 1 ||
            d.Layers[0] is not { Placements: [var p], Weight: 1, Mute: false, Locked: false } ||
            p.ClipId != d.Clips[0].Id || p.Start != 0 || p.Length != null || p.Speed != 1 ||
            p.FadeIn != 0 || p.FadeOut != 0 || p.Weight != 1 || p.WeightCurve != null ||
            p.Targets.Count != 0 || p.Mask != null || p.Mode != null || p.SourceIn != 0 || p.SourceOut != null ||
            p.Playback != PlaybackMode.Once ||
            d.Clips[0].Tracks.Any(t => t.Mode != MixMode.Override) ||
            d.Clips[0].Markers.Count(m => m.Name == "end") != 1 ||
            !d.Clips[0].Markers.Any(m => m.Name == "end" && m.Time == d.Clips[0].Duration) ||
            d.FramesPerSecond is < 1 or > 240 || d.Clips[0].Duration > 3600)
            throw new InvalidDataException("지원하는 Studio 타임라인 형식이 아닙니다. 길이는 최대 1시간, FPS는 1~240입니다.");
        MotionPath.Validate(d);
        RigEditing.ValidateRules(d);
        // The view walks the hierarchy recursively. Check nesting before any window is built.
        var parents = d.Nodes.ToDictionary(n => n.Id, n => n.ParentId);
        foreach (var node in d.Nodes)
        {
            int depth = 0;
            for (string? id = node.ParentId; id != null; id = parents[id])
                if (++depth > 128) throw new ArgumentException("부모 순환 또는 128단계보다 깊은 계층입니다.");
            if (string.IsNullOrWhiteSpace(node.Name) || node.Rest.ContainsKey("shader.wipe") && !node.Rest.ContainsKey("sprite"))
                throw new InvalidDataException("노드 이름 또는 와이프 대상을 확인하세요.");
            foreach (var (key, value) in node.Rest)
                if (!Labels.ContainsKey(key) && !IsCustom(key) || (key == "sprite" ? value.Token == null : value.Number == null))
                    throw new InvalidDataException("지원하지 않는 채널입니다. " + key);
            if (Node("", node.Rest.ContainsKey("sprite") ? Solid : null).Rest.Keys.Except(node.Rest.Keys).Any())
                throw new InvalidDataException("필수 속성이 없습니다. " + node.Name);
        }
    }

    public static void SetLength(AnimationDocument d, double duration)
    {
        var clip = d.Clips.Single();
        if (clip.Tracks.Any(t => t.Curve?.Keys.Any(k => k.Input > duration) ?? t.Keys.Any(k => k.Time > duration))
            || clip.Markers.Any(m => m.Name != "end" && m.Time > duration))
            throw new InvalidOperationException("끝 프레임 뒤에 키 또는 마커가 남습니다.");
        clip.Markers.Single(m => m.Name == "end").Time = clip.Duration = duration;
    }

    public static TrackDocument? Track(this AnimationDocument d, string node, string property) =>
        d.Clips[0].Tracks.Find(t => t.Channel == new ChannelRef(node, property));

    public static bool Same(double a, double b) => Math.Abs(a - b) < 1e-8;

    public static void Set(AnimationDocument d, string node, string property, double time, PropertyValue value, bool key)
    {
        var rest = d.Nodes.Single(n => n.Id == node).Rest;
        var track = d.Track(node, property);
        if (track == null && !key) { rest[property] = value; return; }
        if (track == null)
        {
            track = new TrackDocument { Channel = new(node, property), Curve = property == "sprite" ? null : new() };
            d.Clips[0].Tracks.Add(track);
            // First key after the start must not turn the whole lead-in into the final pose.
            if (!Same(time, 0)) Set(d, node, property, 0, rest[property], true);
        }
        if (track.Curve is { } curve)
        {
            var existing = curve.Keys.Find(k => Same(k.Input, time));
            if (existing != null) existing.Value = value.Number!.Value;
            else curve.Keys.Add(new EditableKey
            {
                Input = time,
                Value = value.Number!.Value,
                Interpolation = property == "mask" ? Interpolation.Step : Interpolation.Cubic,
                InMode = TangentMode.Clamped,
                OutMode = TangentMode.Clamped
            });
            curve.Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
        }
        else
        {
            var existing = track.Keys.Find(k => Same(k.Time, time));
            if (existing != null) existing.Value = value;
            else track.Keys.Add(new PropertyKey { Time = time, Value = value });
            track.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
        }
    }

    public static IEnumerable<(double Time, string Id)> Keys(TrackDocument? t) =>
        t?.Curve?.Keys.Select(k => (k.Input, k.Id)) ?? t?.Keys.Select(k => (k.Time, k.Id)) ?? [];

    public static void RemoveKey(AnimationDocument d, string node, string property, double time)
    {
        var track = d.Track(node, property);
        if (track == null) return;
        track.Curve?.Keys.RemoveAll(k => Same(k.Input, time));
        track.Keys.RemoveAll(k => Same(k.Time, time));
        if (!Keys(track).Any()) d.Clips[0].Tracks.Remove(track);
    }

    public static void MoveKey(TrackDocument track, string id, double to, float? value = null)
    {
        if (Keys(track).Any(k => k.Id != id && Same(k.Time, to)))
            throw new InvalidOperationException("이 프레임에 키가 이미 있습니다.");
        if (track.Curve is { } curve)
        {
            var key = curve.Keys.Single(k => k.Id == id);
            key.Input = to;
            if (value.HasValue) key.Value = value.Value;
            curve.Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
        }
        else
        {
            track.Keys.Single(k => k.Id == id).Time = to;
            track.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
        }
    }

    public static void RemoveNode(AnimationDocument d, string id)
    {
        if (d.Nodes.Count == 1) throw new InvalidOperationException("노드를 하나 이상 유지하세요.");
        if (d.Nodes.Any(n => n.ParentId == id)) throw new InvalidOperationException("자식 노드의 부모를 먼저 바꾸세요.");
        if (d.Rules.Any(r => r.Source?.Node == id && r.Target.Node != id))
            throw new InvalidOperationException("다른 노드의 리그 입력입니다. 연결을 먼저 해제하세요.");
        d.Rules.RemoveAll(r => r.Target.Node == id);
        d.Nodes.RemoveAll(n => n.Id == id);
        d.Clips[0].Tracks.RemoveAll(t => t.Channel.Node == id);
    }
}
