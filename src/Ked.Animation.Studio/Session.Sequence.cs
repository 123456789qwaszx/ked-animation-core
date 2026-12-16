using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal sealed partial record Arrangement
{
    public Arrangement Edit(Shot previous, Shot? replacement, bool ripple)
    {
        int delta = ripple ? checked((replacement?.Length ?? 0) - previous.Length) : 0;
        if (delta != 0 && replacement != null) replacement = replacement with { Start = previous.Start };
        var result = replacement == null
            ? this with { Shots = Shots.Where(s => s.Id != previous.Id).ToArray() }
            : Replace(replacement);
        if (delta == 0) return result;

        // Compare to the old out point once. An overlapping shot belongs to the current edit, not its tail.
        return result with
        {
            Shots = result.Shots.Select(s => s.Id != previous.Id && s.Start >= previous.End
                ? s with { Start = checked(s.Start + delta) } : s).ToArray(),
            Screen = Screen != null && Screen.Start >= previous.End ? Screen.Move(checked(Screen.Start + delta)) : Screen
        };
    }
}

internal sealed partial class Session
{
    private string[] shotPath = [];
    public bool Ripple { get; set; }
    public bool Nested => shotPath.Length > 0;
    public Arrangement Plan => Data.Scope(shotPath);
    private Shot ParentShot => Data.Scope(shotPath[..^1]).Shots.Single(s => s.Id == shotPath[^1]);
    public Subcomposition ScopeSource => Data.Composition(ParentShot.CompositionId!);
    public int CompositionUses(string id) => Data.CountUses(s => s.CompositionId == id);
    public int PresetUses(string id) => Data.CountUses(s => s.Bands?.Any(b => b.PresetId == id) == true);

    public void PreviewPlan(Arrangement plan)
    {
        CancelPreview();
        var view = ArrangementCompiler.Build(Document, Data, plan, Pictures);
        var sample = new TimelinePlayer(view.Asset);
        sample.Seek(Time);
        previewLayout = view.Layout;
        preview = sample;
    }

    public void EnterComposition()
    {
        if (!Arranging || CurrentShot.CompositionId is not { } id) throw new InvalidOperationException("하위 합성을 선택하세요.");
        double time = SourceTime;
        var children = Data.Composition(id).Shots;
        var next = children.FirstOrDefault(s => s.Start <= time * Fps && time * Fps < s.End) ?? children[0];
        SwitchView(true, time, [.. shotPath, CurrentShot.Id]);
        shotId = next.Id;
    }

    public void LeaveComposition()
    {
        if (!Arranging || !Nested) throw new InvalidOperationException("상위 합성이 없습니다.");
        var parent = ParentShot;
        double at = Math.Clamp(Time * Fps - parent.TrimIn + parent.Start, parent.Start, parent.End) / Fps;
        SwitchView(true, at, shotPath[..^1]);
        shotId = parent.Id;
    }

    public void Nest(int last, string name)
    {
        if (!Arranging) throw new InvalidOperationException("배치 보기에서 묶으세요.");
        int first = Array.IndexOf(Plan.Shots, CurrentShot);
        if (last < first || last >= Plan.Shots.Length) throw new InvalidOperationException("끝 트랙을 선택하세요.");
        var selected = Plan.Shots[first..(last + 1)];
        int start = selected.Min(s => s.Start);
        var group = new Subcomposition(Guid.NewGuid().ToString("N"), name.Trim(),
            selected.Select(s => s with { Start = s.Start - start }).ToArray());
        var shot = group.Instance(start);
        Commit((_, data) =>
        {
            data.Compositions.Add(group);
            data.ChangeScope(shotPath, a => a with { Shots = [.. a.Shots[..first], shot, .. a.Shots[(last + 1)..]] });
        }, Capture() with { ShotId = shot.Id });
    }

    public void InsertComposition(string? id)
    {
        int at = (int)Math.Round(Time * Fps);
        AppendShot(id == null ? Shot.Create(Document.Clips[0].Name, (int)Math.Round(Document.Clips[0].Duration * Fps), at)
            : Data.Composition(id).Instance(at));
    }

    private void AppendShot(Shot shot)
    {
        if (!Arranging) throw new InvalidOperationException("배치 보기에서 추가하세요.");
        Commit((_, data) => data.ChangeScope(shotPath, a => a with { Shots = [.. a.Shots, shot] }),
            Capture() with { ShotId = shot.Id, Time = Document.Seconds(shot.Start) });
    }

    public static string UniqueName(string basis, IEnumerable<string> names)
    {
        var used = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = basis;
        for (int i = 2; used.Contains(name); ++i) name = $"{basis} {i}";
        return name;
    }

    public void DetachComposition()
    {
        if (!Arranging || CurrentShot.CompositionId is not { } id) throw new InvalidOperationException("하위 합성을 선택하세요.");
        Commit((_, data) =>
        {
            // Preserve sharing inside the copy. The base motion, images and effect presets retain their own identities.
            var copies = new Dictionary<string, Subcomposition>();
            Subcomposition Copy(string key)
            {
                if (copies.TryGetValue(key, out var existing)) return existing;
                var original = data.Composition(key);
                var children = original.Shots.Select(s => s with
                {
                    Id = Guid.NewGuid().ToString("N"),
                    CompositionId = s.CompositionId == null ? null : Copy(s.CompositionId).Id
                }).ToArray();
                var copy = new Subcomposition(Guid.NewGuid().ToString("N"),
                    UniqueName(original.Name + " 복사본", data.Compositions.Select(c => c.Name)), children);
                data.Compositions.Add(copy);
                return copies[key] = copy;
            }
            var fork = Copy(id);
            data.ChangeScope(shotPath, a => a.Replace(CurrentShot with { CompositionId = fork.Id }));
        }, Capture());
    }

    public void RemoveComposition(string id)
    {
        if (Data.AllShots().Any(s => s.CompositionId == id)) throw new InvalidOperationException("사용 중인 합성은 삭제할 수 없습니다.");
        Commit((_, data) => data.Compositions.Remove(data.Composition(id)), Capture());
    }

    public void CapturePreset()
    {
        RequireSource();
        if (Mix.Stack.Length == 0) throw new InvalidOperationException("저장할 효과가 없습니다.");
        var steps = Mix.Stack.Select(f => new EffectStep(f.Kind, f.Color, Math.Clamp(Original("fx." + f.Kind), 0, 1), f.Bypass)).ToArray();
        var name = UniqueName($"{Selected.Name} · {Math.Round(Time * Fps)}f", Data.Presets.Select(p => p.Name));
        Commit((_, data) => data.Presets.Add(new(Guid.NewGuid().ToString("N"), name, steps)), Capture());
    }

    public void RenameComposition(string id, string name) => Commit((_, data) =>
    {
        int i = data.Compositions.FindIndex(item => item.Id == id);
        data.Compositions[i] = data.Composition(id) with { Name = name.Trim() };
    }, Capture());

    public void ApplyPreset(string? id, EffectStep[]? steps = null)
    {
        if (!Arranging) throw new InvalidOperationException("배치 보기에서 효과를 추가하세요.");
        var shot = CurrentShot;
        Commit((_, data) =>
        {
            var preset = id == null ? new EffectPreset(Guid.NewGuid().ToString("N"),
                UniqueName("새 효과", data.Presets.Select(p => p.Name)), steps ?? [new("tint", "#66E6FF", .6f)]) : data.Preset(id);
            if (id == null) data.Presets.Add(preset);
            int fade = Math.Min(4, shot.Length / 3);
            var band = new EffectBand(preset.Id, shot.TrimIn, shot.Length, fade, fade);
            data.ChangeScope(shotPath, a => a.Replace(shot with { Bands = [.. shot.Bands ?? [], band] }));
        }, Capture());
    }

    public void EditBand(int index, EffectBand? value)
    {
        var list = CurrentShot.Bands!.ToList();
        if (value == null) list.RemoveAt(index);
        else list[index] = value;
        UpdateShot(CurrentShot with { Bands = list.Count == 0 ? null : [.. list] });
    }

    public void EditPreset(EffectPreset next) => Commit((_, data) =>
    {
        int i = data.Presets.IndexOf(data.Preset(next.Id));
        data.Presets[i] = next;
    }, Capture());

    public void ForkPreset(int index)
    {
        var shot = CurrentShot;
        Commit((_, data) =>
        {
            var bands = shot.Bands!.ToArray();
            var original = data.Preset(bands[index].PresetId);
            var copy = original with { Id = Guid.NewGuid().ToString("N"),
                Name = UniqueName(original.Name + " 복사본", data.Presets.Select(p => p.Name)), Steps = [.. original.Steps] };
            data.Presets.Add(copy);
            bands[index] = bands[index] with { PresetId = copy.Id };
            data.ChangeScope(shotPath, a => a.Replace(shot with { Bands = bands }));
        }, Capture());
    }

    public void RemovePreset(string id)
    {
        if (Data.AllShots().Any(s => s.Bands?.Any(b => b.PresetId == id) == true))
            throw new InvalidOperationException("사용 중인 프리셋은 삭제할 수 없습니다.");
        Commit((_, data) => data.Presets.Remove(data.Preset(id)), Capture());
    }
}
