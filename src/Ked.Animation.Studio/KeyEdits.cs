using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal readonly record struct KeyRef(string Node, string Property, string Id, double Time);

internal static class KeyEdits
{
    internal static EditableKey Copy(EditableKey k) => new()
    {
        Id = k.Id,
        Input = k.Input,
        Value = k.Value,
        Interpolation = k.Interpolation,
        Linked = k.Linked,
        InMode = k.InMode,
        OutMode = k.OutMode,
        InWeight = k.InWeight,
        OutWeight = k.OutWeight,
        InSlope = k.InSlope,
        OutSlope = k.OutSlope
    };

    // Only selected nodes, their tracks and timing markers are writable in a pointer gesture.
    public static AnimationDocument Draft(AnimationDocument source, IReadOnlyCollection<string> nodes)
    {
        var clip = source.Clips[0];
        return new AnimationDocument
        {
            FramesPerSecond = source.FramesPerSecond,
            Rules = source.Rules.Select(r => nodes.Contains(r.Target.Node)
                ? new RuleDocument { Id = r.Id, Kind = r.Kind, Source = r.Source, Target = r.Target,
                    Mapping = new() { Keys = r.Mapping!.Keys.Select(Copy).ToList() } } : r).ToList(),
            Layers = source.Layers,
            Nodes = source.Nodes.Select(n => nodes.Contains(n.Id) ? new NodeDocument
            { Id = n.Id, Name = n.Name, ParentId = n.ParentId, Rest = new(n.Rest) } : n).ToList(),
            Clips = [new ClipDocument
            {
                Id = clip.Id, Name = clip.Name, Duration = clip.Duration,
                Markers = clip.Markers.Select(m => new MarkerDocument { Id = m.Id, Time = m.Time, Name = m.Name, Payload = m.Payload }).ToList(),
                Tracks = clip.Tracks.Select(t => nodes.Contains(t.Channel.Node) ? new TrackDocument
                {
                    Id = t.Id, Channel = t.Channel, Mode = t.Mode,
                    Curve = t.Curve is { } c ? new CurveDocument
                        { Before = c.Before, After = c.After, Keys = c.Keys.Select(Copy).ToList() } : null,
                    Keys = t.Keys.Select(k => new PropertyKey { Id = k.Id, Time = k.Time, Value = k.Value }).ToList()
                } : t).ToList()
            }]
        };
    }

    public static void Check(TrackDocument track, double duration)
    {
        var keys = Motion.Keys(track).OrderBy(k => k.Time).ToArray();
        for (int i = 0; i < keys.Length; ++i)
        {
            if (keys[i].Time < 0 || keys[i].Time > duration)
                throw new InvalidOperationException("키가 장면 범위를 벗어납니다.");
            if (i > 0 && Motion.Same(keys[i - 1].Time, keys[i].Time))
                throw new InvalidOperationException("같은 속성의 키가 겹칩니다. 변경을 취소했습니다.");
        }
        track.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
        track.Curve?.Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
    }

    public static void Paste(AnimationDocument d, string node, IEnumerable<TrackDocument> source, double offset)
    {
        foreach (var src in source)
        {
            var prop = src.Channel.Property;
            if (!d.Nodes.Single(n => n.Id == node).Rest.ContainsKey(prop))
                throw new InvalidOperationException("이 노드에 없는 채널입니다. " + prop);
            var target = d.Track(node, prop);
            if (target == null)
            {
                target = new() { Channel = new(node, prop), Curve = src.Curve == null ? null : new() };
                d.Clips[0].Tracks.Add(target);
            }
            foreach (var k in src.Curve?.Keys ?? [])
            {
                var key = Copy(k);
                key.Id = Guid.NewGuid().ToString("N");
                key.Input += offset;
                target.Curve!.Keys.Add(key);
            }
            foreach (var k in src.Keys)
                target.Keys.Add(new() { Time = k.Time + offset, Value = k.Value });
            Check(target, d.Clips[0].Duration);
        }
    }
}

internal sealed partial class Session
{
    private List<TrackDocument> clipboard = [];
    public bool HasClipboard => clipboard.Count > 0;
    public HashSet<string> Selection { get; } = [];
    public IEnumerable<KeyRef> Keys() => Document.Clips[0].Tracks.Where(t => Includes(t.Channel.Node))
        .SelectMany(t => Motion.Keys(t).Select(k => new KeyRef(t.Channel.Node, t.Channel.Property, k.Id, k.Time)));

    public void SelectKeys(IEnumerable<string> ids, bool extend = false)
    {
        var set = ids.ToHashSet();
        if (extend) Selection.SymmetricExceptWith(set);
        else { Selection.Clear(); Selection.UnionWith(set); }
    }

    public void DeleteKeys()
    {
        RequireAllWritable();
        if (Selection.Count == 0) throw new InvalidOperationException("삭제할 키를 먼저 선택하세요.");
        Edit(d =>
        {
            foreach (var k in Keys().Where(k => Selection.Contains(k.Id))) Motion.RemoveKey(d, k.Node, k.Property, k.Time);
        });
    }

    public void EditKeys(Action<EditableKey> change)
    {
        RequireAllWritable();
        Edit(d =>
        {
            foreach (var t in d.Clips[0].Tracks.Where(t => Includes(t.Channel.Node)))
                foreach (var key in t.Curve?.Keys.Where(k => Selection.Contains(k.Id)) ?? []) change(key);
        });
    }

    public void Adjust(AnimationDocument d, double seconds, double factor = 1, double valueDelta = 0)
    {
        RequireAllWritable();
        var selected = Keys().Where(k => Selection.Contains(k.Id)).ToArray();
        if (selected.Length == 0 || !(factor > 0)) throw new InvalidOperationException("편집할 키와 양수 시간 배율이 필요합니다.");
        double pivot = selected.Min(k => k.Time);
        double Move(double t)
        {
            double time = pivot + (t - pivot) * factor + seconds;
            if (Motion.Same(time, Duration)) return Duration;
            if (Motion.Same(time, 0)) return 0;
            return time;
        }
        foreach (var g in selected.GroupBy(k => (k.Node, k.Property)))
        {
            var track = d.Track(g.Key.Node, g.Key.Property)!;
            if (track.Curve is { } curve)
            {
                foreach (var k in curve.Keys.Where(k => Selection.Contains(k.Id)))
                {
                    k.Input = Move(k.Input);
                    if (Property == g.Key.Property) k.Value += (float)valueDelta;
                    k.InSlope /= factor;
                    k.OutSlope /= factor;
                }
            }
            else foreach (var k in track.Keys.Where(k => Selection.Contains(k.Id))) k.Time = Move(k.Time);
            KeyEdits.Check(track, Duration);
        }
        if (LinkMarkers)
            foreach (var m in d.Clips[0].Markers.Where(m => m.Name is "covered" or "release"))
                if (selected.Any(k => k.Property == "shader.wipe" && Motion.Same(k.Time, m.Time))) m.Time = Move(m.Time);
    }

    public void CopyKeys()
    {
        if (Selection.Count == 0) throw new InvalidOperationException("복사할 키를 선택하세요.");
        var copy = KeyEdits.Draft(Document, SelectedIds);
        clipboard = copy.Clips[0].Tracks.Where(t => Includes(t.Channel.Node) && Motion.Keys(t).Any(k => Selection.Contains(k.Id)))
            .OrderBy(t => SelectedIds.IndexOf(t.Channel.Node)).ToList();
        foreach (var track in clipboard)
        {
            track.Curve?.Keys.RemoveAll(k => !Selection.Contains(k.Id));
            track.Keys.RemoveAll(k => !Selection.Contains(k.Id));
        }
    }

    public void PasteKeys()
    {
        RequireAllWritable();
        if (clipboard.Count == 0) throw new InvalidOperationException("먼저 Ctrl+C로 키를 복사하세요.");
        var before = Keys().Select(k => k.Id).ToHashSet();
        double offset = Time - clipboard.SelectMany(Motion.Keys).Min(k => k.Time);
        var groups = clipboard.GroupBy(t => t.Channel.Node).ToArray();
        if (groups.Length != 1 && groups.Length != SelectedIds.Count) throw new InvalidOperationException("원본과 대상의 노드 수가 다릅니다.");
        Edit(d =>
        {
            for (int i = 0; i < SelectedIds.Count; i++)
            {
                var source = groups.Length == 1 ? groups[0] : groups.All(g => Includes(g.Key)) ? groups.Single(g => g.Key == SelectedIds[i]) : groups[i];
                KeyEdits.Paste(d, SelectedIds[i], source, offset);
            }
        });
        SelectKeys(Keys().Select(k => k.Id).Where(id => !before.Contains(id)));
    }
}
