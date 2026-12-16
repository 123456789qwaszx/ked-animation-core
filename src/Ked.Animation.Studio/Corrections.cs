using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal sealed record Correction(string Id, string Name, MixMode Mode, double Weight = 1, bool Mute = false, bool Locked = false)
{
    public List<TrackDocument> Tracks { get; init; } = [];
    public ClipDocument Clip(double duration) => new() { Id = Id, Name = Name, Duration = duration, Tracks = Tracks };
    public TrackDocument? Track(ChannelRef c) => Tracks.Find(t => t.Channel == c);
}

internal sealed partial class StudioData
{
    // Bottom to top. Only authored channels enter a clip, so an absent override never hides a lower curve.
    public List<Correction> Adjustments { get; set; } = [];

    public AnimationAsset CompileSource(AnimationDocument d, bool export = false)
    {
        if (Adjustments == null) throw new InvalidDataException("보정 레이어 목록이 없습니다.");
        if (Adjustments.Count == 0) return d.Compile(preview: true);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string> { d.Clips[0].Id };
        var view = new AnimationDocument
        {
            FramesPerSecond = d.FramesPerSecond, Nodes = d.Nodes, Rules = d.Rules,
            Clips = [.. d.Clips], Layers = [.. d.Layers]
        };
        foreach (var layer in Adjustments)
        {
            if (layer == null || !Guid.TryParseExact(layer.Id, "N", out _) || !ids.Add(layer.Id) ||
                string.IsNullOrWhiteSpace(layer.Name) || !names.Add(layer.Name.Trim()) ||
                layer.Mode is not (MixMode.Add or MixMode.Override) || !(layer.Weight >= 0 && layer.Weight <= 1) ||
                layer.Tracks == null) throw new InvalidDataException("보정 레이어의 이름, 방식, 강도(0~100%)를 확인하세요.");
            foreach (var track in layer.Tracks)
            {
                if (track?.Channel == null || track.Curve?.Keys is not { Count: > 0 } || track.Keys is not { Count: 0 } ||
                    track.Mode != MixMode.Override || !RigEditing.Numeric(track.Channel.Property) ||
                    d.Driver(track.Channel) != null)
                    throw new InvalidDataException("연결된 출력이나 이산 속성에는 보정 키를 넣을 수 없습니다.");
                if (track.Curve.Keys.Any(k => k == null || !(k.Input >= 0 && k.Input <= d.Clips[0].Duration)))
                    throw new InvalidOperationException("장면 범위 밖에 보정 키가 있습니다.");
            }
            if (layer.Tracks.Count == 0) continue;
            view.Clips.Add(layer.Clip(d.Clips[0].Duration));
            view.Layers.Add(new()
            {
                Name = layer.Name, Weight = layer.Weight, Mute = layer.Mute,
                Placements = [new() { ClipId = layer.Id, Mode = layer.Mode }]
            });
        }
        var preview = view.Compile(preview: true);
        if (!export || !Adjustments.Any(a => a.Mute)) return preview;
        // Check muted data above, then leave disabled key data out of the runtime file.
        var muted = Adjustments.Where(a => a.Mute).Select(a => a.Id).ToHashSet();
        view.Layers.RemoveAll(l => l.Mute);
        view.Clips.RemoveAll(c => muted.Contains(c.Id));
        return view.Compile();
    }
}

internal sealed partial class Session
{
    public string? AdjustmentId { get; private set; }
    public Correction? ActiveCorrection => Data.Adjustments.Find(a => a.Id == AdjustmentId);
    private AnimationDocument? draftKeys;
    public AnimationDocument KeyDocument => KeyView(Document, Data);
    public AnimationDocument VisibleKeys => draftKeys ?? draft ?? KeyDocument;
    public AnimationAsset ReferenceAsset => Previewing && Data.Adjustments.Count == 0 ? Display.Compile(preview: true) : Player.Asset;

    // The key editor sees a single writable list. The viewport always sees the complete mix.
    private AnimationDocument KeyView(AnimationDocument d, StudioData data)
    {
        if (AdjustmentId == null) return d;
        var layer = data.Adjustments.Single(a => a.Id == AdjustmentId);
        return new() { Nodes = d.Nodes, FramesPerSecond = d.FramesPerSecond, Clips = [layer.Clip(d.Clips[0].Duration)] };
    }

    public void PickCorrection(string? id)
    {
        RequireSource();
        if (id != null && !Data.Adjustments.Any(a => a.Id == id)) throw new InvalidOperationException("없는 보정 레이어입니다.");
        CancelPreview();
        AdjustmentId = id;
        Selection.Clear();
    }

    public void AddCorrection(string name, MixMode mode)
    {
        RequireSource();
        var layer = new Correction(Guid.NewGuid().ToString("N"), name.Trim(), mode);
        Commit((_, data) => data.Adjustments.Add(layer), Capture() with { Adjustment = layer.Id, Keys = [] });
    }

    public void ConfigureCorrection(string id, double? weight = null, bool? mute = null, bool? locked = null, string? name = null)
    {
        EditScene((_, data) =>
        {
            int i = data.Adjustments.FindIndex(a => a.Id == id);
            var item = data.Adjustments[i];
            if (item.Locked && (weight != null || name != null)) throw new InvalidOperationException("보정 잠금을 먼저 해제하세요.");
            data.Adjustments[i] = item with
            {
                Name = name?.Trim() ?? item.Name, Weight = weight ?? item.Weight,
                Mute = mute ?? item.Mute, Locked = locked ?? item.Locked
            };
        });
    }

    public void MoveCorrection(int direction)
    {
        if (ActiveCorrection is not { Locked: false } layer) throw new InvalidOperationException("잠기지 않은 보정 레이어를 선택하세요.");
        EditScene((_, data) =>
        {
            var layers = data.Adjustments;
            int i = layers.FindIndex(a => a.Id == layer.Id);
            int j = Math.Clamp(i + direction, 0, layers.Count - 1);
            (layers[i], layers[j]) = (layers[j], layers[i]);
        });
    }

    public void RemoveCorrection()
    {
        RequireSource();
        if (ActiveCorrection is not { Locked: false } layer) throw new InvalidOperationException("잠기지 않은 보정 레이어를 선택하세요.");
        Commit((_, data) => data.Adjustments.RemoveAll(a => a.Id == layer.Id), Capture() with { Adjustment = null, Keys = [] });
    }

    private void RequireLayerWritable()
    {
        if (ActiveCorrection is { } layer && (layer.Locked || layer.Mute || layer.Weight == 0))
            throw new InvalidOperationException("보정 잠금과 음소거를 해제하고 강도를 0%보다 높이세요.");
    }

    public void EditMotion(Action<AnimationDocument> change)
    {
        RequireLayerWritable();
        EditScene((d, meta) => change(KeyView(d, meta)));
    }

    private void PreviewMix(Action<AnimationDocument> change)
    {
        RequireLayerWritable();
        if (ActiveCorrection == null)
        {
            var copy = KeyEdits.Draft(Document, SelectedIds);
            change(copy);
            var sample = new TimelinePlayer(Data.CompileSource(copy));
            sample.Seek(Time);
            draft = copy;
            preview = sample;
            return;
        }

        var keys = KeyEdits.Draft(KeyDocument, SelectedIds);
        change(keys);
        var view = new TimelinePlayer(PreviewCorrection(keys.Clips[0]));
        view.Seek(Time);
        draftKeys = keys;
        preview = view;
    }

    // Only the active clip can change here. Keep the compiled source, rig and surrounding layers,
    // including their exact mixing order when the first key makes an empty layer visible.
    private AnimationAsset PreviewCorrection(ClipDocument edited)
    {
        var source = player.Asset;
        var clips = new List<AnimationClip> { source[Document.Clips[0].Id] };
        var lanes = new List<TimelineLayer> { source.Timeline.Layers[0] };
        int existing = 0;
        foreach (var layer in Data.Adjustments)
        {
            if (layer.Tracks.Count > 0) existing++;
            if (layer.Id != edited.Id)
            {
                if (layer.Tracks.Count == 0) continue;
                clips.Add(source[layer.Id]);
                lanes.Add(source.Timeline.Layers[existing]);
                continue;
            }
            if (edited.Tracks.Count == 0) continue;
            Track Build(TrackDocument t)
            {
                var channel = new ChannelId(t.Channel.Node, t.Channel.Property);
                return Includes(t.Channel.Node) ? new Track(channel, t.Curve!.Build()) : source[edited.Id][channel];
            }
            var clip = new AnimationClip(edited.Id, edited.Duration, edited.Tracks.Select(Build));
            clips.Add(clip);
            lanes.Add(new TimelineLayer(layer.Name, [new ClipInstance(clip, mode: layer.Mode)], layer.Weight, layer.Mute));
        }
        return AnimationAsset.FromTimeline(source.Rig, clips, new AnimationTimeline(lanes));
    }

    private float LowerValue(ChannelRef c, double time)
    {
        var channel = new ChannelId(c.Node, c.Property);
        var source = player.Asset[Document.Clips[0].Id];
        float current = source.HasChannel(channel) ? source[channel].Evaluate(time).Number
            : Document.Nodes.Single(n => n.Id == c.Node).Rest[c.Property].Number!.Value;
        foreach (var layer in Data.Adjustments)
        {
            if (layer.Id == AdjustmentId) break;
            if (layer.Mute || layer.Weight == 0 || layer.Tracks.Count == 0) continue;
            var clip = player.Asset[layer.Id];
            if (!clip.HasChannel(channel)) continue;
            double goal = clip[channel].Evaluate(time).Number;
            if (layer.Mode == MixMode.Add) goal += current;
            current = (float)((1 - layer.Weight) * current + layer.Weight * goal);
        }
        return current;
    }

    private float Neutral(ChannelRef c, double time) => ActiveCorrection?.Mode == MixMode.Add ? 0 : LowerValue(c, time);

    // Numeric fields and manipulators express the desired final pose. Undo higher layers in reverse order.
    private float ToStoredValue(ChannelRef c, double value)
    {
        var channel = new ChannelId(c.Node, c.Property);
        for (int i = Data.Adjustments.Count - 1; i >= 0; i--)
        {
            var layer = Data.Adjustments[i];
            if (layer.Id == AdjustmentId)
            {
                double lower = LowerValue(c, Time);
                return (float)((value - lower) / layer.Weight + (layer.Mode == MixMode.Add ? 0 : lower));
            }
            if (layer.Mute || layer.Weight == 0 || layer.Tracks.Count == 0) continue;
            var clip = player.Asset[layer.Id];
            if (!clip.HasChannel(channel)) continue;
            value -= clip[channel].Evaluate(Time).Number * layer.Weight;
            if (layer.Mode != MixMode.Override) continue;
            if (layer.Weight == 1) throw new InvalidOperationException($"‘{layer.Name}’이 이 채널을 100% 덮고 있습니다. 위 레이어를 끄거나 선택하세요.");
            value /= 1 - layer.Weight;
        }
        return (float)value;
    }

    private void WriteCorrection(AnimationDocument view, ChannelRef c, float raw)
    {
        if (AdjustmentId != view.Clips[0].Id || !RigEditing.Numeric(c.Property) || Document.Driver(c) != null)
            throw new InvalidOperationException("연결 입력 또는 직접 편집 가능한 숫자 채널을 선택하세요.");
        if (view.Track(c.Node, c.Property) == null)
        {
            view.Clips[0].Tracks.Add(new() { Channel = c, Curve = new() });
            foreach (double edge in new[] { 0d, Duration })
                if (!Motion.Same(Time, edge)) Motion.Set(view, c.Node, c.Property, edge, Neutral(c, edge), true);
        }
        Motion.Set(view, c.Node, c.Property, Time, raw, true);
    }

    public void SetRaw(float value)
    {
        RequireWritable();
        if (Multi || AdjustmentId == null) throw new InvalidOperationException("보정 레이어와 대상 하나를 선택하세요.");
        EditMotion(d => WriteCorrection(d, Channel, value));
    }
}
