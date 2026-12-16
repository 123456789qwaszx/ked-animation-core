#nullable enable
using System.Runtime.Serialization;

namespace Ked.Animation.Core
{
    // Data contracts stay private. Deserialization always goes through the validated runtime constructors.
    public static partial class AnimationJson
    {
        [DataContract]
        private sealed class AssetData
        {
            [DataMember(Name = "format", IsRequired = true)]
            public string Format { get; set; } = null!;
            [DataMember(Name = "nodes", IsRequired = true)]
            public NodeData[] Nodes { get; set; } = null!;
            [DataMember(Name = "rest", IsRequired = true)]
            public AttributeData[] Rest { get; set; } = null!;
            [DataMember(Name = "rules", EmitDefaultValue = false)]
            public RuleData[]? Rules { get; set; }
            [DataMember(Name = "clips", IsRequired = true)]
            public ClipData[] Clips { get; set; } = null!;
            [DataMember(Name = "layers", EmitDefaultValue = false)]
            public LayerData[]? Layers { get; set; }
            [DataMember(Name = "timeline", EmitDefaultValue = false)]
            public LaneData[]? Timeline { get; set; }
        }

        [DataContract]
        private sealed class NodeData
        {
            [DataMember(Name = "name", IsRequired = true)]
            public string Name { get; set; } = null!;
            [DataMember(Name = "parent", EmitDefaultValue = false)]
            public string? Parent { get; set; }
        }

        [DataContract]
        private sealed class IdData
        {
            [DataMember(Name = "node", IsRequired = true)]
            public string Node { get; set; } = null!;
            [DataMember(Name = "property", IsRequired = true)]
            public string Property { get; set; } = null!;
        }

        [DataContract]
        private sealed class AttributeData
        {
            [DataMember(Name = "id", IsRequired = true)]
            public IdData Id { get; set; } = null!;
            [DataMember(Name = "value", IsRequired = true)]
            public ValueData Value { get; set; } = null!;
        }

        [DataContract]
        private sealed class ValueData
        {
            [DataMember(Name = "number", EmitDefaultValue = false)]
            public float? Number { get; set; }
            [DataMember(Name = "token", EmitDefaultValue = false)]
            public string? Token { get; set; }
            [DataMember(Name = "rotation", EmitDefaultValue = false)]
            public float[]? Rotation { get; set; }
        }

        [DataContract]
        private sealed class RuleData
        {
            [DataMember(Name = "kind", IsRequired = true)]
            public string Kind { get; set; } = null!;
            [DataMember(Name = "target", IsRequired = true)]
            public IdData Target { get; set; } = null!;
            [DataMember(Name = "source", EmitDefaultValue = false)]
            public IdData? Source { get; set; }
            [DataMember(Name = "mapping", EmitDefaultValue = false)]
            public CurveData? Mapping { get; set; }
            [DataMember(Name = "factor", EmitDefaultValue = false)]
            public double? Factor { get; set; }
            [DataMember(Name = "offset", EmitDefaultValue = false)]
            public double? Offset { get; set; }
            [DataMember(Name = "frequencyHz", EmitDefaultValue = false)]
            public double? FrequencyHz { get; set; }
            [DataMember(Name = "phaseRadians", EmitDefaultValue = false)]
            public double? PhaseRadians { get; set; }
            [DataMember(Name = "minimum", EmitDefaultValue = false)]
            public double? Minimum { get; set; }
            [DataMember(Name = "maximum", EmitDefaultValue = false)]
            public double? Maximum { get; set; }
        }

        [DataContract]
        private sealed class CurveData
        {
            [DataMember(Name = "before", EmitDefaultValue = false)]
            public string? Before { get; set; }
            [DataMember(Name = "after", EmitDefaultValue = false)]
            public string? After { get; set; }
            [DataMember(Name = "keys", IsRequired = true)]
            public CurveKeyData[] Keys { get; set; } = null!;
        }

        [DataContract]
        private sealed class CurveKeyData
        {
            [DataMember(Name = "input", IsRequired = true)]
            public double Input { get; set; }
            [DataMember(Name = "value", IsRequired = true)]
            public float Value { get; set; }
            [DataMember(Name = "mode", EmitDefaultValue = false)]
            public string? Mode { get; set; }
            [DataMember(Name = "inSlope", EmitDefaultValue = false)]
            public double? InSlope { get; set; }
            [DataMember(Name = "outSlope", EmitDefaultValue = false)]
            public double? OutSlope { get; set; }
            [DataMember(Name = "inWeight", EmitDefaultValue = false)]
            public double? InWeight { get; set; }
            [DataMember(Name = "outWeight", EmitDefaultValue = false)]
            public double? OutWeight { get; set; }
        }

        [DataContract]
        private sealed class ClipData
        {
            [DataMember(Name = "name", IsRequired = true)]
            public string Name { get; set; } = null!;
            [DataMember(Name = "duration", IsRequired = true)]
            public double Duration { get; set; }
            [DataMember(Name = "tracks", IsRequired = true)]
            public TrackData[] Tracks { get; set; } = null!;
            [DataMember(Name = "markers", EmitDefaultValue = false)]
            public MarkerData[]? Markers { get; set; }
        }

        [DataContract]
        private sealed class MarkerData
        {
            [DataMember(Name = "time", IsRequired = true)]
            public double Time { get; set; }
            [DataMember(Name = "name", IsRequired = true)]
            public string Name { get; set; } = null!;
            [DataMember(Name = "payload", EmitDefaultValue = false)]
            public string? Payload { get; set; }
        }

        [DataContract]
        private sealed class TrackData
        {
            [DataMember(Name = "id", IsRequired = true)]
            public IdData Id { get; set; } = null!;
            [DataMember(Name = "mode", EmitDefaultValue = false)]
            public string? Mode { get; set; }
            [DataMember(Name = "curve", EmitDefaultValue = false)]
            public CurveData? Curve { get; set; }
            [DataMember(Name = "keys", EmitDefaultValue = false)]
            public ValueKeyData[]? Keys { get; set; }
        }

        [DataContract]
        private sealed class ValueKeyData
        {
            [DataMember(Name = "time", IsRequired = true)]
            public double Time { get; set; }
            [DataMember(Name = "value", IsRequired = true)]
            public ValueData Value { get; set; } = null!;
        }

        [DataContract]
        private sealed class LaneData
        {
            [DataMember(Name = "name", IsRequired = true)]
            public string Name { get; set; } = null!;
            [DataMember(Name = "instances", IsRequired = true)]
            public LayerData[] Instances { get; set; } = null!;
            [DataMember(Name = "weight", EmitDefaultValue = false)]
            public double? Weight { get; set; }
            [DataMember(Name = "mute")]
            public bool Mute { get; set; }
            [DataMember(Name = "solo")]
            public bool Solo { get; set; }
            [DataMember(Name = "crossfade")]
            public bool Crossfade { get; set; }
        }

        [DataContract]
        private sealed class TargetData
        {
            [DataMember(Name = "source", IsRequired = true)]
            public string Source { get; set; } = null!;
            [DataMember(Name = "target", IsRequired = true)]
            public string Target { get; set; } = null!;
        }

        [DataContract]
        private sealed class LayerData
        {
            [DataMember(Name = "clip", IsRequired = true)]
            public string Clip { get; set; } = null!;
            [DataMember(Name = "start", EmitDefaultValue = false)]
            public double? Start { get; set; }
            [DataMember(Name = "length", EmitDefaultValue = false)]
            public double? Length { get; set; }
            [DataMember(Name = "speed", EmitDefaultValue = false)]
            public double? Speed { get; set; }
            [DataMember(Name = "playback", EmitDefaultValue = false)]
            public string? Playback { get; set; }
            [DataMember(Name = "weight", EmitDefaultValue = false)]
            public double? Weight { get; set; }
            [DataMember(Name = "fadeIn", EmitDefaultValue = false)]
            public double? FadeIn { get; set; }
            [DataMember(Name = "fadeOut", EmitDefaultValue = false)]
            public double? FadeOut { get; set; }
            [DataMember(Name = "holdEnd", EmitDefaultValue = false)]
            public bool? HoldEnd { get; set; }
            [DataMember(Name = "mode", EmitDefaultValue = false)]
            public string? Mode { get; set; }
            [DataMember(Name = "weightCurve", EmitDefaultValue = false)]
            public CurveData? WeightCurve { get; set; }
            [DataMember(Name = "mask", EmitDefaultValue = false)]
            public IdData[]? Mask { get; set; }
            [DataMember(Name = "sourceIn", EmitDefaultValue = false)]
            public double? SourceIn { get; set; }
            [DataMember(Name = "sourceOut", EmitDefaultValue = false)]
            public double? SourceOut { get; set; }
            [DataMember(Name = "targets", EmitDefaultValue = false)]
            public TargetData[]? Targets { get; set; }
        }
    }
}
