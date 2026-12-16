using Ked.Animation.Authoring;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed record Subcomposition(string Id, string Name, Shot[] Shots)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int Duration => Shots.Max(s => s.End);

    public Shot Instance(int at) => Shot.Create(Name, Duration, at) with { CompositionId = Id };
}

internal readonly record struct Projection(Shot Shot, string? Parent);

internal sealed partial class StudioData
{
    public List<Subcomposition> Compositions { get; set; } = [];
    public List<EffectPreset> Presets { get; set; } = [];

    public Subcomposition Composition(string id) => Compositions.Find(c => c.Id == id)
        ?? throw new InvalidDataException("참조하는 하위 합성을 찾을 수 없습니다.");
    public EffectPreset Preset(string id) => Presets.Find(p => p.Id == id)
        ?? throw new InvalidDataException("참조하는 효과 프리셋을 찾을 수 없습니다.");

    public IEnumerable<Shot> AllShots() => (Arrangement?.Shots ?? []).Concat(Compositions.SelectMany(c => c.Shots));

    // A path contains instance IDs, so a shared source can return to the exact occurrence it was opened from.
    public Arrangement Scope(string[] path)
    {
        var result = Arrangement ?? throw new InvalidOperationException("먼저 배치를 만드세요.");
        foreach (var id in path)
        {
            var item = result.Shots.Single(s => s.Id == id);
            result = result with { Shots = Composition(item.CompositionId!).Shots, Screen = null };
        }
        return result;
    }

    public void ChangeScope(string[] path, Func<Arrangement, Arrangement> change)
    {
        if (path.Length == 0) { Arrangement = change(Scope(path)); return; }
        var instance = Scope(path[..^1]).Shots.Single(s => s.Id == path[^1]);
        var i = Compositions.FindIndex(c => c.Id == instance.CompositionId);
        Compositions[i] = Compositions[i] with { Shots = change(Scope(path)).Shots };
    }

    public int CountUses(Func<Shot, bool> match)
    {
        int Count(Shot s) => (match(s) ? 1 : 0) + (s.CompositionId == null ? 0 : Composition(s.CompositionId).Shots.Sum(Count));
        return Arrangement?.Shots.Sum(Count) ?? 0;
    }

    public IEnumerable<(Shot Shot, string Name)> Occurrences()
    {
        IEnumerable<(Shot, string)> Visit(Shot item, string prefix)
        {
            string name = prefix + item.Name;
            if (item.CompositionId == null) yield return (item, name);
            else
                foreach (var child in Composition(item.CompositionId).Shots)
                    foreach (var entry in Visit(child, name + " / ")) yield return entry;
        }
        foreach (var shot in Arrangement?.Shots ?? [])
            foreach (var entry in Visit(shot, "")) yield return entry;
    }

    public void ValidateLibrary(AnimationDocument source, SceneLayout layout)
    {
        if (Compositions == null || Presets == null || Compositions.Count > 0 && Arrangement == null)
            throw new InvalidDataException("합성 또는 프리셋 목록을 확인하세요.");
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>();
        foreach (var preset in Presets)
        {
            if (preset == null || !Guid.TryParseExact(preset.Id, "N", out _) || !ids.Add(preset.Id) ||
                string.IsNullOrWhiteSpace(preset.Name) || !names.Add(preset.Name.Trim()))
                throw new InvalidDataException("프리셋 이름과 ID는 중복될 수 없습니다.");
            preset.Validate();
        }
        names.Clear();
        foreach (var item in Compositions)
        {
            if (item == null || !Guid.TryParseExact(item.Id, "N", out _) || !ids.Add(item.Id) ||
                string.IsNullOrWhiteSpace(item.Name) || !names.Add(item.Name.Trim()))
                throw new InvalidDataException("합성 이름과 ID는 중복될 수 없습니다.");
            (Arrangement! with { Shots = item.Shots, Screen = null }).Validate(source);
        }
        if (Arrangement == null) return;
        foreach (var shot in AllShots())
        {
            if (shot.CompositionId != null && (shot.Picture != null || shot.DetailPicture != null || shot.Effects != null ||
                shot.Cycle != null || shot.Uniform || shot.Sizing != SlotSizing.Stretch))
                throw new InvalidDataException("그림 교체와 반복은 하위 합성 안의 배치에서 지정하세요.");
            if (shot.Bands is { Length: > 8 }) throw new InvalidDataException("한 배치에 구간 효과는 8개까지 지원합니다.");
            foreach (var band in shot.Bands ?? [])
            {
                if (band == null) throw new InvalidDataException("빈 구간 효과입니다.");
                band.Validate(this, shot, source, layout);
            }
        }
        ValidateGraph(Arrangement.Shots);
    }

    // Check unused sources too. Capped expansion prevents a small diamond graph from allocating unbounded rigs.
    public void ValidateGraph(Shot[] root)
    {
        if (Compositions.Count == 0 && root.All(s => s.CompositionId == null)) return;
        var active = new HashSet<string>();
        var sizes = new Dictionary<string, (int Count, int Depth)>();
        (int Count, int Depth) Check(Shot[] shots, int depth)
        {
            if (depth > 12) throw new InvalidDataException("하위 합성은 12단계까지 지원합니다.");
            int count = shots.Length, deepest = 0;
            foreach (var item in shots)
            {
                if (item.CompositionId is not { } id) continue;
                if (!sizes.TryGetValue(id, out var size))
                {
                    var child = Composition(id);
                    if (!active.Add(id)) throw new InvalidDataException($"‘{child.Name}’을 다시 참조하는 순환 합성입니다.");
                    sizes[id] = size = Check(child.Shots, depth + 1);
                    active.Remove(id);
                }
                count = checked(count + size.Count);
                deepest = Math.Max(deepest, 1 + size.Depth);
            }
            if (depth + deepest > 12 || count > 4096)
                throw new InvalidDataException("합성은 12단계, 펼친 배치는 4,096개까지 지원합니다.");
            return (count, deepest);
        }
        Check(root, 0);
        foreach (var item in Compositions)
            if (!sizes.ContainsKey(item.Id)) Check([item.Instance(0)], 0);
    }

    // Intersect windows in integer frames. Cutting a parent must not change a child's original rate or phase.
    public IEnumerable<Projection> Project(Shot instance)
    {
        IEnumerable<Projection> Expand(Shot shot, string? parent)
        {
            yield return new(shot, parent);
            if (shot.CompositionId == null) yield break;
            int offset = shot.Start - shot.TrimIn;
            foreach (var child in Composition(shot.CompositionId).Shots)
            {
                int start = offset + child.Start, end = start + child.Length;
                int left = Math.Max(shot.Start, start), right = Math.Min(shot.End, end);
                if (left >= right) continue;
                var projected = child with
                {
                    Id = shot.Target(child.Id), Start = left, Length = right - left,
                    TrimIn = child.TrimIn + left - start, TrimOut = child.TrimOut + end - right
                };
                foreach (var piece in Expand(projected, shot.Id)) yield return piece;
            }
        }
        return Expand(instance, null);
    }
}
