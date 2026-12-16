using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed partial class Session : IDisposable
{
    private sealed record Cursor(string[] Nodes, string Channel, string[] Channels, double Time, string[] Keys, bool Arranging, string? ShotId, int? CycleIndex, string? Adjustment, string[] ShotPath);
    private sealed record Snapshot(string Animation, string Studio);
    private sealed record Revision(Snapshot State, Cursor Cursor);
    private readonly List<Revision> past = [], future = [];
    private Snapshot saved, committed;
    public StudioData Data { get; private set; }
    private SceneLayout? previewLayout;
    public SceneLayout Layout { get => previewLayout ?? field; private set; }
    private TimelinePlayer player;
    private TimelinePlayer? preview, dragPlayer;
    private readonly Pose dragPose = new();
    private AnimationDocument? draft;

    public string? Path { get; private set; }
    public bool Dirty => committed != saved;
    public AnimationDocument Document { get; private set; }
    public AnimationDocument Display => draft ?? Document;
    public TimelinePlayer Player => preview ?? player;
    public PictureBank Pictures { get; }
    public string NodeId { get; private set; }
    public string Property { get; set; } = "position.x";
    public bool AutoKey { get; set; }
    public bool LinkMarkers { get; set; }
    public HashSet<string> Locked { get; } = [];
    public HashSet<string> Hidden { get; } = [];
    public HashSet<string> Collapsed { get; } = [];
    public NodeDocument Selected => Document.Nodes.Single(n => n.Id == NodeId);
    public TrackDocument? Track => KeyDocument.Track(NodeId, Property);
    public int Fps => Document.FramesPerSecond;
    public double Time => player.Time;
    public double Duration => player.Duration;
    public double Snap(double time) => Math.Clamp(Math.Round(time * Fps) / Fps, 0, Duration);
    public bool CanUndo => past.Count > 0;
    public bool CanRedo => future.Count > 0;
    public bool Keyed => Motion.Keys(Track).Any(k => Motion.Same(k.Time, Time));
    public EditableKey? Key => Track?.Curve?.Keys.Find(k => Selection.Contains(k.Id));
    public double In { get; private set; }
    public double Out { get; private set; }
    public string? Warning { get; private set; }
    public bool ReadOnly => Locked.Contains(NodeId);
    public bool Previewing => preview != null;

    public Session(AnimationDocument document, PictureBank pictures, string? path = null, StudioData? data = null)
    {
        Motion.Validate(document);
        Document = AnimationDocument.Load(document.Save());
        Data = data ?? StudioData.Import(Document);
        Pictures = pictures;
        Path = path;
        saved = committed = new(Document.Save(), Data.Save());
        NodeId = Document.Nodes[0].Id;
        Arranging = Data.Arrangement != null;
        shotId = Data.Arrangement?.Shots.FirstOrDefault()?.Id;
        (player, Layout) = BuildView(Document, Data, Arranging, 0);
        SelectedIds.Add(NodeId);
        AutoKey = Document.Clips[0].Tracks.Count > 0;
        Out = Duration;
        Warning = WipeCheck.Inspect(Document);
    }

    public void SetRange(double start, double end)
    {
        if (!(0 <= start && start < end && end <= Duration))
            throw new InvalidOperationException("시작과 끝을 장면 길이 안에서 순서대로 지정하세요.");
        In = start;
        Out = end;
    }

    public void RequireWritable()
    {
        RequireSource();
        if (ReadOnly) throw new InvalidOperationException("잠긴 노드입니다. 계층에서 잠금을 해제하세요.");
    }

    public void RequireAllWritable()
    {
        RequireSource();
        if (SelectedIds.Any(Locked.Contains)) throw new InvalidOperationException("선택한 노드 중 잠긴 노드가 있습니다.");
    }

    public void Seek(double time)
    {
        CancelPreview();
        player.Pause();
        player.Seek(time);
    }

    public float Number(string property) => Player.Frame.Pose[new ChannelId(NodeId, property)].Number;
    public float Original(string property) => Original(NodeId, property);
    public float Original(string id, string property) => player.Frame.Pose[new ChannelId(id, property)].Number;
    public string Sprite => Player.Frame.Pose[new ChannelId(NodeId, "sprite")].Token;

    public void Save(string path)
    {
        MotionFile.Write(path, MotionFile.Save(Document, Pictures, Data));
        Path = path;
        saved = committed;
    }

    private Cursor Capture() => new([.. SelectedIds], Property, [.. Channels], Time, [.. Selection], Arranging, shotId, cycleIndex, AdjustmentId, shotPath);

    public void Edit(Action<AnimationDocument> change) => EditScene((d, _) => change(d));

    // The two documents must cross the same undo boundary, even for metadata-only edits.
    public void EditScene(Action<AnimationDocument, StudioData> change)
    {
        RequireSource();
        Commit(change, Capture());
    }

    private void Commit(Action<AnimationDocument, StudioData> change, Cursor after)
    {
        CancelPreview();
        var cursor = Capture();
        var next = AnimationDocument.Load(committed.Animation);
        var meta = StudioData.Parse(committed.Studio);
        change(next, meta);
        meta.Sync(next);
        Motion.Validate(next);
        var (nextPlayer, layout) = BuildView(next, meta, after.Arranging, after.Time, after.ShotPath);
        var snapshot = new Snapshot(next.Save(), meta.Save());
        if (snapshot == committed) return;
        if (past.Count == 100) past.RemoveAt(0);
        past.Add(new(committed, cursor));
        future.Clear();
        Reload(snapshot, after, next, meta, nextPlayer, layout);
    }

    public void Undo(bool redo = false)
    {
        CancelPreview();
        var from = redo ? future : past;
        if (from.Count == 0) return;
        var entry = from[^1];
        var next = AnimationDocument.Load(entry.State.Animation);
        var meta = StudioData.Parse(entry.State.Studio);
        var (nextPlayer, layout) = BuildView(next, meta, entry.Cursor.Arranging, entry.Cursor.Time, entry.Cursor.ShotPath);
        (redo ? past : future).Add(new(committed, Capture()));
        from.RemoveAt(from.Count - 1);
        Reload(entry.State, entry.Cursor, next, meta, nextPlayer, layout);
    }

    private void Reload(Snapshot state, Cursor cursor, AnimationDocument next, StudioData meta, TimelinePlayer nextPlayer, SceneLayout layout)
    {
        bool switchClock = cursor.Arranging != Arranging || !cursor.ShotPath.SequenceEqual(shotPath);
        bool full = Out == Duration || switchClock;
        if (switchClock) In = 0;
        shotPath = cursor.ShotPath;
        Arranging = cursor.Arranging;
        shotId = cursor.ShotId;
        cycleIndex = cursor.CycleIndex;
        AdjustmentId = meta.Adjustments.Any(a => a.Id == cursor.Adjustment) ? cursor.Adjustment : null;
        if (Solo != null && !meta.Links.ContainsKey(Solo)) Solo = null;
        Document = next;
        Data = meta;
        Layout = layout;
        committed = state;
        player = nextPlayer;
        if (full || Out > Duration) Out = Duration;
        if (In >= Out) In = 0;
        SelectedIds.Clear();
        SelectedIds.AddRange(cursor.Nodes.Where(meta.Links.ContainsKey));
        if (SelectedIds.Count == 0) SelectedIds.Add(next.Nodes[0].Id);
        NodeId = SelectedIds[^1];
        Property = Selected.Rest.ContainsKey(cursor.Channel) ? cursor.Channel : "position.x";
        Channels.Clear();
        Channels.UnionWith(cursor.Channels.Where(Selected.Rest.ContainsKey));
        SelectKeys(Keys().Select(k => k.Id).Intersect(cursor.Keys));
        Warning = WipeCheck.Inspect(Document);
    }

    // Transform and tween gestures only change numeric channels at the current time.
    // Reuse the rig and the unselected tracks. A key drag can change neighbouring times and uses Preview.
    public void PreviewPose(Action<AnimationDocument> change)
    {
        CancelPreview();
        RequireAllWritable();
        player.Pause();
        if (Data.Adjustments.Count > 0) { PreviewMix(change); return; }
        var copy = KeyEdits.Draft(Document, SelectedIds);
        change(copy);
        // Editing the current point changes the spatial mapping itself, not a pose override.
        if (copy.Rules.Any(r => Includes(r.Target.Node)))
        {
            var view = new TimelinePlayer(copy.Compile(preview: true));
            view.Seek(Time);
            draft = copy;
            preview = view;
            return;
        }
        if (dragPlayer?.Asset != player.Asset) dragPlayer = new TimelinePlayer(player.Asset);
        dragPose.Clear();
        foreach (var node in copy.Nodes.Where(n => Includes(n.Id)))
            foreach (var (property, value) in node.Rest)
                if (value.Number is { } number) dragPose[new(node.Id, property)] = number;
        foreach (var track in copy.Clips[0].Tracks)
            if (track.Curve is { } curve && Includes(track.Channel.Node))
            {
                // Pose gestures only write keys at the cursor. Untouched tracks already have the correct sample.
                var key = curve.Keys.Find(k => Motion.Same(k.Input, Time));
                dragPose[new(track.Channel.Node, track.Channel.Property)] = key == null
                    ? Original(track.Channel.Node, track.Channel.Property)
                    : key.Input == Time ? key.Value : curve.Build().Evaluate(Time);
            }
        dragPlayer.Seek(Time, dragPose);
        draft = copy;
        preview = dragPlayer;
    }

    // Drafts never enter history. Rebuild from the immutable start of a drag, not the last pointer sample.
    public void Preview(Action<AnimationDocument> change)
    {
        CancelPreview();
        RequireWritable();
        player.Pause();
        if (Data.Adjustments.Count > 0) { PreviewMix(change); return; }
        var copy = KeyEdits.Draft(Document, SelectedIds);
        change(copy);
        var sample = new TimelinePlayer(copy.Compile(preview: true));
        sample.Seek(Time);
        draft = copy;
        preview = sample;
    }

    public void CancelPreview()
    {
        draft = draftKeys = null;
        preview = null;
        previewLayout = null;
    }

    public void Add(NodeDocument node)
    {
        Edit(d => d.Nodes.Add(node));
        Select(node.Id);
        Property = "position.x";
    }

    public void Set(string property, PropertyValue value)
    {
        if ((Multi || Data.Adjustments.Count > 0 || Document.Driver(new(NodeId, property)) != null || Selected.HasPath() && MotionPath.IsAxis(property)) && value.Number is { } number)
        {
            RequireAllWritable();
            EditMotion(d =>
            {
                foreach (string id in SelectedIds)
                    ApplyValues(d, id, new Dictionary<string, float> { { property, number } });
            });
            ActivateProperty(property);
            Selection.Clear();
            return;
        }
        RequireWritable();
        RequireBase();
        if (!AutoKey && Document.Track(NodeId, property) != null) throw Animated();
        Edit(d =>
        {
            if (AutoKey) GuardAdjacentPoses(d, NodeId, property);
            Motion.Set(d, NodeId, property, Time, value, AutoKey);
        });
        ActivateProperty(property);
        Selection.Clear();
    }

    private static InvalidOperationException Animated() =>
        new("키가 있는 속성입니다. ‘포즈 키’를 켜고 수정하세요. 기본 배치는 변경되지 않았습니다.");

    public void Transform(AnimationDocument d, IReadOnlyDictionary<string, float> values) => ApplyValues(d, NodeId, values);

    internal void ApplyValues(AnimationDocument d, string id, IReadOnlyDictionary<string, float> values, bool key = false)
    {
        if (Locked.Contains(id)) throw new InvalidOperationException("잠긴 노드입니다.");
        var n = Document.Nodes.Single(n => n.Id == id);
        bool record = key || AutoKey || AdjustmentId != null;
        foreach (var (property, value) in values)
        {
            if (!n.Rest.ContainsKey(property)) throw new InvalidOperationException(n.Name + "에 해당 속성이 없습니다.");
            if (!key && value == Original(id, property)) continue;
            var channel = new ChannelRef(id, property);
            if (AdjustmentId != null)
            {
                WriteCorrection(d, channel, ToStoredValue(channel, value));
                continue;
            }
            if (n.HasPath() && MotionPath.IsAxis(property))
            {
                if (!record) throw Animated();
                MotionPath.SetPoint(d, id, property, Original(id, MotionPath.Progress), value);
                continue;
            }
            if (Document.Driver(channel) != null) throw new InvalidOperationException("리그 출력입니다. 연결된 입력값을 조절하세요.");
            if (!record && d.Track(id, property) != null) throw Animated();
            if (record) GuardAdjacentPoses(d, id, property);
            Motion.Set(d, id, property, Time, ToStoredValue(channel, value), record);
        }
    }

    // A new axis in an existing vector should not move already authored neighbouring poses.
    private void GuardAdjacentPoses(AnimationDocument draftDocument, string id, string channel)
    {
        if (Motion.IsCustom(channel) || channel.StartsWith("fx.") || Document.Track(id, channel) != null || !channel.Contains('.')) return;
        string family = channel[..(channel.LastIndexOf('.') + 1)];
        var siblings = Document.Clips[0].Tracks.Where(t => t.Channel.Node == id &&
            t.Channel.Property.StartsWith(family, StringComparison.Ordinal)).SelectMany(Motion.Keys).ToArray();
        var before = siblings.Where(k => k.Time < Time).OrderByDescending(k => k.Time).FirstOrDefault();
        var after = siblings.Where(k => k.Time > Time).OrderBy(k => k.Time).FirstOrDefault();
        foreach (var neighbour in new[] { before, after })
            if (neighbour.Id != null && !Motion.Same(neighbour.Time, Time))
                Motion.Set(draftDocument, id, channel, neighbour.Time, Document.Nodes.Single(n => n.Id == id).Rest[channel], true);
    }

    public void Translate(float x, float y) => EditMotion(d => Transform(d, new Dictionary<string, float>
    { ["position.x"] = x, ["position.y"] = y }));

    public void PutSelection() => PutKeys(ActiveChannels.ToArray());
    public void PutKey(string property)
    {
        ActivateProperty(property);
        PutKeys([property]);
    }

    private void PutKeys(string[] properties)
    {
        RequireAllWritable();
        EditMotion(d =>
        {
            foreach (var id in SelectedIds)
                foreach (string property in properties)
                {
                    if (!d.Nodes.Single(n => n.Id == id).Rest.ContainsKey(property))
                        throw new InvalidOperationException("선택한 대상에 없는 속성입니다.");
                    var channel = new ChannelRef(id, property);
                    if (Document.Driver(channel) is { } driver && (AdjustmentId != null || !MotionPath.IsPathRule(driver)))
                        throw new InvalidOperationException("리그 출력에 키를 찍을 수 없습니다. 입력 채널을 선택하세요.");
                    if (MotionPath.IsAxis(property) && d.Nodes.Single(n => n.Id == id).HasPath())
                    {
                        MotionPath.SetPoint(d, id, property, Original(id, MotionPath.Progress), Original(id, property));
                        continue;
                    }
                    var track = d.Track(id, property);
                    if (Motion.Keys(track).Any(k => Motion.Same(k.Time, Time))) continue;
                    if (track?.Curve is { } c && Time > c.Keys.Min(k => k.Input) && Time < c.Keys.Max(k => k.Input))
                        c.InsertPreserving(Time);
                    else if (AdjustmentId != null)
                        WriteCorrection(d, channel, track?.Curve?.Build().Evaluate(Time) ?? Neutral(channel, Time));
                    else
                    {
                        PropertyValue value = property == "sprite" ? new() { Token = player.Frame.Pose[new(id, property)].Token } : new() { Number = track?.Curve?.Build().Evaluate(Time) ?? d.Nodes.Single(n => n.Id == id).Rest[property].Number };
                        Motion.Set(d, id, property, Time, value, true);
                    }
                }
        });
        SelectKeys(Keys().Where(k => properties.Contains(k.Property) && Motion.Same(k.Time, Time)).Select(k => k.Id));
    }

    public void Dispose() => Pictures.Dispose();
}
