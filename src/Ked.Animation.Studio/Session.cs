using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal sealed class Session : IDisposable
{
    private readonly EditHistory history;
    private string saved;
    public string? Path { get; private set; }
    public bool Dirty { get; private set; }
    public AnimationDocument Document { get; private set; }
    public TimelinePlayer Player { get; private set; }
    public PictureBank Pictures { get; }
    public string NodeId { get; private set; }
    public string Property { get; set; } = "position.x";
    public bool AutoKey { get; set; }
    public NodeDocument Selected => Document.Nodes.Single(n => n.Id == NodeId);
    public TrackDocument? Track => Document.Track(NodeId, Property);
    public int Fps => Document.FramesPerSecond;
    public double Time => Player.Time;
    public double Duration => Player.Duration;
    public double Snap(double time) => Math.Clamp(Math.Round(time * Fps) / Fps, 0, Duration);
    public bool CanUndo => history.CanUndo;
    public bool CanRedo => history.CanRedo;
    public bool Keyed => Motion.Keys(Track).Any(k => Motion.Same(k.Time, Time));
    public EditableKey? Key => Track?.Curve?.Keys.Find(k => Motion.Same(k.Input, Time));

    public Session(AnimationDocument document, PictureBank pictures, string? path = null)
    {
        Motion.Validate(document);
        history = new(document);
        Document = history.Read();
        Pictures = pictures;
        Path = path;
        saved = Document.Save();
        NodeId = Document.Nodes[0].Id;
        Player = new TimelinePlayer(Document.Compile(preview: true));
    }

    public void Select(string id)
    {
        NodeId = id;
        if (!Selected.Rest.ContainsKey(Property)) Property = "position.x";
    }

    public void Seek(double time)
    {
        Player.Pause();
        Player.Seek(time);
    }

    public float Number(string property) => Player.Frame.Pose[new ChannelId(NodeId, property)].Number;
    public string Sprite => Player.Frame.Pose[new ChannelId(NodeId, "sprite")].Token;

    public void Save(string path)
    {
        MotionFile.Write(path, MotionFile.Save(Document, Pictures));
        Path = path;
        saved = Document.Save();
        Dirty = false;
    }

    public void Edit(Action<AnimationDocument> change, double? time = null)
    {
        history.Commit(d =>
        {
            change(d);
            Motion.Validate(d);
            var test = new TimelinePlayer(d.Compile(preview: true));
            test.Seek(time ?? Time);
        });
        Reload(time ?? Time);
    }

    public void Undo(bool redo = false)
    {
        if (redo ? history.Redo() : history.Undo()) Reload(Time);
    }

    private void Reload(double time)
    {
        Document = history.Read();
        Player = new TimelinePlayer(Document.Compile(preview: true));
        Player.Seek(time);
        Select(Document.Nodes.Any(n => n.Id == NodeId) ? NodeId : Document.Nodes[0].Id);
        Dirty = Document.Save() != saved;
    }

    public void Add(NodeDocument node)
    {
        Edit(d => d.Nodes.Add(node));
        Select(node.Id);
        Property = "position.x";
    }

    public void Set(string property, PropertyValue value)
    {
        Edit(d => Motion.Set(d, NodeId, property, Time, value, AutoKey));
        Property = property;
    }

    public void Translate(float x, float y) => Edit(d =>
    {
        if (x != Number("position.x")) Motion.Set(d, NodeId, "position.x", Time, x, AutoKey);
        if (y != Number("position.y")) Motion.Set(d, NodeId, "position.y", Time, y, AutoKey);
    });

    public void ToggleKey(string property)
    {
        Property = property;
        Edit(d =>
        {
            if (Keyed) Motion.RemoveKey(d, NodeId, property, Time);
            else if (Track?.Curve is { } curve && Time > curve.Keys.Min(k => k.Input) && Time < curve.Keys.Max(k => k.Input))
                d.Track(NodeId, property)!.Curve!.InsertPreserving(Time);
            else
            {
                PropertyValue value = property == "sprite" ? new() { Token = Sprite } : new() { Number = Number(property) };
                Motion.Set(d, NodeId, property, Time, value, true);
            }
        });
    }

    public void EditKey(Action<EditableKey> change)
    {
        if (Key is not { } key) throw new InvalidOperationException("곡선 키를 선택하세요.");
        Edit(d => change(d.Track(NodeId, Property)!.Curve!.Keys.Single(k => k.Id == key.Id)));
    }

    public void Dispose() => Pictures.Dispose();
}
