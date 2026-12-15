using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal sealed partial class Session : IDisposable
{
    private sealed record Cursor(string Node, string Channel, double Time, string[] Keys);

    private readonly EditHistory history;
    private readonly List<Cursor> past = [], future = [];
    private string saved;
    private string committed;
    private TimelinePlayer player;
    private TimelinePlayer? preview;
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
    public TrackDocument? Track => Document.Track(NodeId, Property);
    public int Fps => Document.FramesPerSecond;
    public double Time => player.Time;
    public double Duration => player.Duration;
    public double Snap(double time) => Math.Clamp(Math.Round(time * Fps) / Fps, 0, Duration);
    public bool CanUndo => history.CanUndo;
    public bool CanRedo => history.CanRedo;
    public bool Keyed => Motion.Keys(Track).Any(k => Motion.Same(k.Time, Time));
    public EditableKey? Key => Track?.Curve?.Keys.Find(k => Selection.Contains(k.Id));
    public double In { get; private set; }
    public double Out { get; private set; }
    public string? Warning { get; private set; }
    public bool ReadOnly => Locked.Contains(NodeId);
    public bool Previewing => preview != null;

    public Session(AnimationDocument document, PictureBank pictures, string? path = null)
    {
        Motion.Validate(document);
        history = new(document);
        Document = history.Read();
        Pictures = pictures;
        Path = path;
        saved = committed = Document.Save();
        NodeId = Document.Nodes[0].Id;
        player = new TimelinePlayer(Document.Compile(preview: true));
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
        if (ReadOnly) throw new InvalidOperationException("잠긴 노드입니다. 계층에서 잠금을 해제하세요.");
    }

    public void Select(string id)
    {
        if (NodeId != id) Selection.Clear();
        NodeId = id;
        if (!Selected.Rest.ContainsKey(Property)) Property = "position.x";
    }

    public void Seek(double time)
    {
        CancelPreview();
        player.Pause();
        player.Seek(time);
    }

    public float Number(string property) => Player.Frame.Pose[new ChannelId(NodeId, property)].Number;
    public float Original(string property) => player.Frame.Pose[new ChannelId(NodeId, property)].Number;
    public string Sprite => Player.Frame.Pose[new ChannelId(NodeId, "sprite")].Token;

    public void Save(string path)
    {
        MotionFile.Write(path, MotionFile.Save(Document, Pictures));
        Path = path;
        saved = committed;
    }

    private Cursor Capture() => new(NodeId, Property, Time, [.. Selection]);

    public void Edit(Action<AnimationDocument> change)
    {
        CancelPreview();
        var before = Capture();
        history.Commit(d =>
        {
            change(d);
            Motion.Validate(d);
            var test = new TimelinePlayer(d.Compile(preview: true));
            test.Seek(Time);
        });
        var next = history.Read();
        if (next.Save() == committed) return;
        if (past.Count == 100) past.RemoveAt(0);
        past.Add(before);
        future.Clear();
        Reload(next, before);
    }

    public void Undo(bool redo = false)
    {
        CancelPreview();
        if (redo ? !history.Redo() : !history.Undo()) return;
        var from = redo ? future : past;
        (redo ? past : future).Add(Capture());
        var cursor = from[^1];
        from.RemoveAt(from.Count - 1);
        Reload(history.Read(), cursor);
    }

    private void Reload(AnimationDocument next, Cursor cursor)
    {
        bool full = Out == Duration;
        Document = next;
        committed = Document.Save();
        player = new TimelinePlayer(Document.Compile(preview: true));
        if (full || Out > Duration) Out = Duration;
        if (In >= Out) In = 0;
        player.Seek(cursor.Time);
        Property = cursor.Channel;
        Select(Document.Nodes.Any(n => n.Id == cursor.Node) ? cursor.Node : Document.Nodes[0].Id);
        Selection.Clear();
        Selection.UnionWith(Keys().Select(k => k.Id).Intersect(cursor.Keys));
        Warning = WipeCheck.Inspect(Document);
    }

    // Drafts never enter history. Rebuild from the immutable start of a drag, not the last pointer sample.
    public void Preview(Action<AnimationDocument> change)
    {
        CancelPreview();
        RequireWritable();
        player.Pause();
        var copy = KeyEdits.Draft(Document, NodeId);
        change(copy);
        var sample = new TimelinePlayer(copy.Compile(preview: true));
        sample.Seek(Time);
        draft = copy;
        preview = sample;
    }

    public void CancelPreview()
    {
        draft = null;
        preview = null;
    }

    public void Add(NodeDocument node)
    {
        Edit(d => d.Nodes.Add(node));
        Select(node.Id);
        Property = "position.x";
    }

    public void Set(string property, PropertyValue value)
    {
        RequireWritable();
        if (!AutoKey && Document.Track(NodeId, property) != null) throw Animated();
        Edit(d =>
        {
            if (AutoKey) GuardAdjacentPoses(d, property);
            Motion.Set(d, NodeId, property, Time, value, AutoKey);
        });
        Property = property;
        Selection.Clear();
    }

    private static InvalidOperationException Animated() =>
        new("키가 있는 속성입니다. ‘포즈 키’를 켜고 수정하세요. 기본 배치는 변경되지 않았습니다.");

    public void Transform(AnimationDocument d, IReadOnlyDictionary<string, float> values)
    {
        RequireWritable();
        var changes = values.Where(pair => pair.Value != Original(pair.Key)).ToArray();
        if (!AutoKey && changes.Any(pair => d.Track(NodeId, pair.Key) != null)) throw Animated();
        foreach (var (key, number) in changes)
        {
            if (AutoKey) GuardAdjacentPoses(d, key);
            Motion.Set(d, NodeId, key, Time, number, AutoKey);
        }
    }

    // A new axis in an existing vector should not move already authored neighbouring poses.
    private void GuardAdjacentPoses(AnimationDocument draftDocument, string channel)
    {
        if (Document.Track(NodeId, channel) != null || !channel.Contains('.')) return;
        string family = channel[..(channel.LastIndexOf('.') + 1)];
        var siblings = Keys().Where(k => k.Property.StartsWith(family, StringComparison.Ordinal)).ToArray();
        var before = siblings.Where(k => k.Time < Time).OrderByDescending(k => k.Time).FirstOrDefault();
        var after = siblings.Where(k => k.Time > Time).OrderBy(k => k.Time).FirstOrDefault();
        foreach (var neighbour in new[] { before, after })
            if (neighbour.Property != null && !Motion.Same(neighbour.Time, Time))
                Motion.Set(draftDocument, NodeId, channel, neighbour.Time, Selected.Rest[channel], true);
    }

    public void Translate(float x, float y) => Edit(d => Transform(d, new Dictionary<string, float>
    { ["position.x"] = x, ["position.y"] = y }));

    public void PutKey(string property)
    {
        RequireWritable();
        Property = property;
        if (!Keyed)
        {
            Edit(d =>
            {
                if (Track?.Curve is { } curve && Time > curve.Keys.Min(k => k.Input) && Time < curve.Keys.Max(k => k.Input))
                    d.Track(NodeId, property)!.Curve!.InsertPreserving(Time);
                else
                {
                    PropertyValue value = property == "sprite" ? new() { Token = Sprite } : new() { Number = Number(property) };
                    Motion.Set(d, NodeId, property, Time, value, true);
                }
            });
        }
        Selection.Clear();
        Selection.Add(Motion.Keys(Track).Single(k => Motion.Same(k.Time, Time)).Id);
    }

    public void Dispose() => Pictures.Dispose();
}
