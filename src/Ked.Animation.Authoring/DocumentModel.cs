using System.Numerics;
using Ked.Animation.Core;

namespace Ked.Animation.Authoring;

/// <summary>Display names may change. References and selection use the stored ID.</summary>
public abstract class DocumentItem
{
    [System.Text.Json.Serialization.JsonRequired]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
}

public sealed class NodeDocument : DocumentItem
{
    public string Name { get; set; } = "";
    public string? ParentId { get; set; }
    public Dictionary<string, PropertyValue> Rest { get; set; } = new();
}

public sealed class PropertyValue
{
    public float? Number { get; set; }
    public string? Token { get; set; }
    public float[]? Rotation { get; set; }

    public static implicit operator PropertyValue(float x) => new() { Number = x };
    public static implicit operator PropertyValue(string text) => new() { Token = text };
    public static implicit operator PropertyValue(Quaternion q) => new() { Rotation = [q.X, q.Y, q.Z, q.W] };

    internal AnimationValue Build()
    {
        if (Number is float x && Token == null && Rotation == null) return x;
        if (Number == null && Token != null && Rotation == null) return Token;
        if (Number == null && Token == null && Rotation is [var x1, var y, var z, var w])
            return new Quaternion(x1, y, z, w);
        throw new ArgumentException("A value requires one number, token or XYZW rotation.");
    }
}

public sealed record ChannelRef(string Node, string Property)
{
    internal ChannelId Build() => new(Node, Property);
}

public sealed class RuleDocument : DocumentItem
{
    public RuleKind Kind { get; set; }
    public required ChannelRef Target { get; set; }
    public ChannelRef? Source { get; set; }
    public CurveDocument? Mapping { get; set; }
    public double Factor { get; set; } = 1;
    public double Offset { get; set; }
    public double FrequencyHz { get; set; }
    public double Phase { get; set; }
    public double Minimum { get; set; }
    public double Maximum { get; set; }

    internal RigRule Build()
    {
        ChannelId Input() => Source?.Build() ?? throw new ArgumentException($"Missing source on rule {Id}");
        return Kind switch
        {
            RuleKind.Follow => RigRule.Follow(Input(), Target.Build(), Factor, Offset),
            RuleKind.DrivenKey => RigRule.DrivenKey(Input(), Target.Build(),
                Mapping?.Build() ?? throw new ArgumentException($"Missing curve on rule {Id}")),
            RuleKind.Limit => RigRule.Limit(Target.Build(), Minimum, Maximum),
            RuleKind.Sine => RigRule.Sine(Target.Build(), Factor, FrequencyHz, Offset, Phase),
            _ => throw new ArgumentException($"Unknown rule type on {Id}")
        };
    }
}

public sealed class PropertyKey : DocumentItem
{
    public double Time { get; set; }
    public required PropertyValue Value { get; set; }
}

public sealed class TrackDocument : DocumentItem
{
    public required ChannelRef Channel { get; set; }
    public MixMode Mode { get; set; }
    public CurveDocument? Curve { get; set; }
    public List<PropertyKey> Keys { get; set; } = [];

    internal Track Build()
    {
        if (Curve != null && Keys.Count == 0) return new Track(Channel.Build(), Curve.Build(), Mode);
        if (Curve == null && Keys.Count > 0)
            return new Track(Channel.Build(), Keys.OrderBy(k => k.Time).Select(k => new ValueKey(k.Time, k.Value.Build())), Mode);
        throw new ArgumentException($"Track {Id} needs either a curve or discrete/rotation keys.");
    }
}

public sealed class MarkerDocument : DocumentItem
{
    public double Time { get; set; }
    public required string Name { get; set; }
    public string Payload { get; set; } = "";
}

public sealed class ClipDocument : DocumentItem
{
    public string Name { get; set; } = "";
    public double Duration { get; set; } = 1;
    public List<TrackDocument> Tracks { get; set; } = [];
    public List<MarkerDocument> Markers { get; set; } = [];

    internal IEnumerable<DocumentItem> Items()
    {
        yield return this;
        foreach (var track in Tracks)
        {
            yield return track;
            foreach (var key in track.Keys) yield return key;
            if (track.Curve != null)
                foreach (var key in track.Curve.Keys) yield return key;
        }
        foreach (var marker in Markers) yield return marker;
    }

    internal AnimationClip Build() => new(Id, Duration, Tracks.Select(t => t.Build()),
        Markers.OrderBy(m => m.Time).Select(m => new Marker(m.Time, m.Name, m.Payload)));
}

public sealed class PlacementDocument : DocumentItem
{
    public required string ClipId { get; set; }
    public Dictionary<string, string> Targets { get; set; } = new();
    public double Start { get; set; }
    public double? Length { get; set; }
    public double SourceIn { get; set; }
    public double? SourceOut { get; set; }
    public double Speed { get; set; } = 1;
    public PlaybackMode Playback { get; set; }
    public double Weight { get; set; } = 1;
    public double FadeIn { get; set; }
    public double FadeOut { get; set; }
    public bool HoldEnd { get; set; }
    public MixMode? Mode { get; set; }
    public List<ChannelRef>? Mask { get; set; }
    public CurveDocument? WeightCurve { get; set; }

    internal ClipInstance Build(Dictionary<string, AnimationClip> clips)
    {
        if (!clips.TryGetValue(ClipId, out var clip))
            throw new ArgumentException($"Missing clip {ClipId} on placement {Id}");
        return new ClipInstance(clip, Start, Length, Speed, Playback, Weight, FadeIn, FadeOut,
            HoldEnd, Mode, WeightCurve?.Build(), Mask?.Select(c => c.Build()), Targets, SourceIn, SourceOut);
    }
}

public sealed class LayerDocument : DocumentItem
{
    public string Name { get; set; } = "Layer";
    public double Weight { get; set; } = 1;
    public bool Crossfade { get; set; }
    public bool Locked { get; set; }
    public bool Mute { get; set; }
    public bool Solo { get; set; }
    public List<PlacementDocument> Placements { get; set; } = [];
}
