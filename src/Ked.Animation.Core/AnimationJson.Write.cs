#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Ked.Animation.Core
{
    public static partial class AnimationJson
    {
        public const string Format = "ked-animation/1";
        public const string TimelineFormat = "ked-animation/2";

        public static string Serialize(AnimationAsset asset)
        {
            if (asset == null) throw new ArgumentNullException(nameof(asset));
            var attributes = new List<AttributeData>();
            foreach (var item in asset.Rig.RestPose())
                attributes.Add(new AttributeData { Id = WriteId(item.Key), Value = WriteValue(item.Value) });

            var data = new AssetData
            {
                Format = asset.IsLegacy ? Format : TimelineFormat,
                Nodes = asset.Rig.Nodes.Select(x => new NodeData { Name = x.Name, Parent = x.Parent }).ToArray(),
                Rest = attributes.OrderBy(x => x.Id.Node, StringComparer.Ordinal)
                    .ThenBy(x => x.Id.Property, StringComparer.Ordinal).ToArray(),
                Rules = asset.Rig.Rules.Select(WriteRule).ToArray(),
                Clips = asset.Clips.Select(WriteClip).ToArray(),
                Layers = asset.IsLegacy ? asset.Layers.Select(WriteLayer).ToArray() : null,
                Timeline = asset.IsLegacy ? null : asset.Timeline.Layers.Select(l => new LaneData
                {
                    Name = l.Name,
                    Weight = l.Weight,
                    Mute = l.Mute,
                    Solo = l.Solo,
                    Crossfade = l.Crossfade,
                    Instances = l.Instances.Select(WriteLayer).ToArray()
                }).ToArray()
            };
            using var stream = new MemoryStream();
            using (var writer = JsonReaderWriterFactory.CreateJsonWriter(stream, Encoding.UTF8, false, true, "  "))
                new DataContractJsonSerializer(typeof(AssetData)).WriteObject(writer, data);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static IdData WriteId(ChannelId id) => new IdData { Node = id.Node, Property = id.Property };

        private static ValueData WriteValue(AnimationValue value)
        {
            if (value.Kind == ValueKind.Number) return new ValueData { Number = value.Number };
            if (value.Kind == ValueKind.Token) return new ValueData { Token = value.Token };
            var q = value.Rotation;
            return new ValueData { Rotation = new[] { q.X, q.Y, q.Z, q.W } };
        }

        private static CurveData WriteCurve(FloatCurve curve) => new CurveData
        {
            Before = curve.Before.ToString(),
            After = curve.After.ToString(),
            Keys = curve.Keys.Select(k => new CurveKeyData
            {
                Input = k.Input,
                Value = k.Value,
                Mode = k.Mode.ToString(),
                InSlope = k.InSlope,
                OutSlope = k.OutSlope,
                InWeight = k.InWeight,
                OutWeight = k.OutWeight
            }).ToArray()
        };

        private static RuleData WriteRule(RigRule rule)
        {
            var data = new RuleData { Kind = rule.Kind.ToString(), Target = WriteId(rule.Target) };
            if (rule.Source.HasValue) data.Source = WriteId(rule.Source.Value);
            switch (rule.Kind)
            {
                case RuleKind.DrivenKey:
                    data.Mapping = WriteCurve(rule.Curve!);
                    break;
                case RuleKind.Follow:
                case RuleKind.Sine:
                    data.Factor = rule.Factor;
                    data.Offset = rule.Offset;
                    if (rule.Kind == RuleKind.Sine)
                    {
                        data.FrequencyHz = rule.Frequency;
                        data.PhaseRadians = rule.Phase;
                    }
                    break;
                case RuleKind.Limit:
                    data.Minimum = rule.Minimum;
                    data.Maximum = rule.Maximum;
                    break;
            }
            return data;
        }

        private static ClipData WriteClip(AnimationClip clip) => new ClipData
        {
            Name = clip.Name,
            Duration = clip.Duration,
            Tracks = clip.Tracks.Select(t => new TrackData
            {
                Id = WriteId(t.Id),
                Mode = t.Mode.ToString(),
                Curve = t.Curve == null ? null : WriteCurve(t.Curve),
                Keys = t.Curve != null ? null : t.Keys.Select(k =>
                    new ValueKeyData { Time = k.Time, Value = WriteValue(k.Value) }).ToArray()
            }).ToArray(),
            Markers = clip.Markers.Select(m => new MarkerData
            { Time = m.Time, Name = m.Name, Payload = m.Payload }).ToArray()
        };

        private static LayerData WriteLayer(ClipInstance layer) => new LayerData
        {
            Clip = layer.Clip.Name,
            Start = layer.Start,
            Length = layer.FollowsDuration ? (double?)null : layer.Length,
            SourceIn = layer.SourceIn == 0 ? (double?)null : layer.SourceIn,
            SourceOut = layer.FollowsSourceEnd ? (double?)null : layer.SourceOut,
            Targets = layer.Targets.Count == 0 ? null : layer.Targets.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new TargetData { Source = p.Key, Target = p.Value }).ToArray(),
            Speed = layer.Speed,
            Playback = layer.PlaybackMode.ToString(),
            Weight = layer.Weight,
            FadeIn = layer.FadeIn,
            FadeOut = layer.FadeOut,
            HoldEnd = layer.HoldEnd,
            Mode = layer.Mode?.ToString(),
            WeightCurve = layer.WeightCurve == null ? null : WriteCurve(layer.WeightCurve),
            Mask = layer.Mask?.Select(WriteId).ToArray()
        };
    }
}
