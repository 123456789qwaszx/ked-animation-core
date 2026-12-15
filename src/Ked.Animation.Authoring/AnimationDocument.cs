using System.Text.Json;
using System.Text.Json.Serialization;
using Ked.Animation.Core;

namespace Ked.Animation.Authoring;

public sealed class AnimationDocument
{
    public const string CurrentFormat = "ked-animation-project/1";
    [JsonRequired] public string Format { get; set; } = CurrentFormat;
    public int FramesPerSecond { get; set; } = 24;
    public List<NodeDocument> Nodes { get; set; } = [];
    public List<RuleDocument> Rules { get; set; } = [];
    public List<ClipDocument> Clips { get; set; } = [];
    public List<LayerDocument> Layers { get; set; } = [];

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public double Seconds(double frame)
    {
        if (FramesPerSecond <= 0 || !double.IsFinite(frame)) throw new ArgumentOutOfRangeException(nameof(frame));
        return frame / FramesPerSecond;
    }

    private IEnumerable<DocumentItem> Items()
    {
        foreach (var node in Nodes) yield return node;
        foreach (var rule in Rules)
        {
            yield return rule;
            if (rule.Mapping != null)
                foreach (var key in rule.Mapping.Keys) yield return key;
        }
        foreach (var clip in Clips)
        {
            if (clip == null) throw new ArgumentException("Null clip.");
            foreach (var item in clip.Items()) yield return item;
        }
        foreach (var layer in Layers)
        {
            yield return layer;
            foreach (var placement in layer.Placements)
            {
                yield return placement;
                if (placement.WeightCurve != null)
                    foreach (var key in placement.WeightCurve.Keys) yield return key;
            }
        }
    }

    /// <summary>Build one immutable preview or export. Editor solo/mute flags are excluded from exports.</summary>
    public AnimationAsset Compile(bool preview = false)
    {
        if (Format != CurrentFormat) throw new FormatException($"Unsupported project {Format}");
        if (FramesPerSecond <= 0) throw new ArgumentException("FPS must be positive.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in Items())
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id))
                throw new ArgumentException($"Missing or duplicate item ID {item?.Id}");
            if (item is PlacementDocument p && p.Mask?.Any(c => c == null) == true)
                throw new ArgumentException($"Null mask channel on {item.Id}");
        }
        var rest = new Pose();
        foreach (var node in Nodes)
            foreach (var pair in node.Rest)
                rest[new ChannelId(node.Id, pair.Key)] = pair.Value?.Build()
                    ?? throw new ArgumentException($"Missing rest value on {node.Id}.{pair.Key}");
        var rig = new Rig(Nodes.Select(n => new RigNode(n.Id, n.ParentId)), rest, Rules.Select(r => r.Build()));
        var clips = Clips.Select(c => c.Build()).ToDictionary(c => c.Name, StringComparer.Ordinal);
        var layers = Layers.Select(l => new TimelineLayer(l.Name, l.Placements.Select(p => p.Build(clips)),
            l.Weight, preview && l.Mute, preview && l.Solo, l.Crossfade));
        return AnimationAsset.FromTimeline(rig, clips.Values, new AnimationTimeline(layers));
    }

    private void ValidateForEditing()
    {
        // An empty canvas is a valid first undo point. It has no executable rig yet.
        if (Format == CurrentFormat && FramesPerSecond > 0 && Nodes.Count == 0 && Rules.Count == 0
            && Clips.Count == 0 && Layers.All(l => l != null && l.Placements.Count == 0))
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var layer in Layers)
            {
                if (string.IsNullOrWhiteSpace(layer.Id) || !ids.Add(layer.Id))
                    throw new ArgumentException("Missing or duplicate layer ID.");
                _ = new TimelineLayer(layer.Name, [], layer.Weight, layer.Mute, layer.Solo, layer.Crossfade);
            }
            return;
        }
        Compile();
    }

    public string Save()
    {
        ValidateForEditing();
        return JsonSerializer.Serialize(this, Json);
    }

    public static AnimationDocument Load(string json)
    {
        try
        {
            var project = JsonSerializer.Deserialize<AnimationDocument>(json, Json)
                ?? throw new FormatException("Empty project.");
            project.ValidateForEditing();
            return project;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or ArithmeticException)
        {
            throw new FormatException("Invalid animation project. " + e.Message, e);
        }
    }

    /// <summary>Only the selected placement switches to an independent clip. Even key IDs are regenerated.</summary>
    public ClipDocument MakeIndependent(string placementId)
    {
        var layer = Layers.Single(l => l.Placements.Any(p => p.Id == placementId));
        if (layer.Locked) throw new InvalidOperationException($"Layer {layer.Name} is locked.");
        var placement = layer.Placements.Single(p => p.Id == placementId);
        var source = Clips.Single(c => c.Id == placement.ClipId);
        var copy = JsonSerializer.Deserialize<ClipDocument>(JsonSerializer.Serialize(source, Json), Json)!;
        foreach (var item in copy.Items()) item.Id = Guid.NewGuid().ToString("N");
        copy.Name += " (copy)";
        Clips.Add(copy);
        placement.ClipId = copy.Id;
        return copy;
    }
}
