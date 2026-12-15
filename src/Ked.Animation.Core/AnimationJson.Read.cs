#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace Ked.Animation.Core
{
    public static partial class AnimationJson
    {
        /// <summary>Loads a versioned UTF-8 project document. No runtime types are supplied by the file.</summary>
        public static AnimationAsset Deserialize(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            try
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
                var serializer = new DataContractJsonSerializer(typeof(AssetData));
                var data = Required(serializer.ReadObject(stream) as AssetData);
                if (data.Format != Format && data.Format != TimelineFormat) throw new FormatException("Unsupported animation format " + data.Format);

                var rest = new Pose();
                foreach (var attribute in Items(Required(data.Rest)))
                {
                    var id = ReadId(attribute.Id);
                    if (rest.TryGet(id, out _)) throw new FormatException("Duplicate attribute " + id);
                    rest[id] = ReadValue(attribute.Value);
                }
                var nodes = Items(Required(data.Nodes)).Select(n => new RigNode(n.Name, n.Parent));
                var rig = new Rig(nodes, rest, Items(data.Rules).Select(ReadRule));
                var clips = Items(Required(data.Clips)).Select(ReadClip).ToArray();
                var index = clips.ToDictionary(c => c.Name, StringComparer.Ordinal);
                if (data.Format == TimelineFormat)
                {
                    if (data.Layers != null) throw new FormatException("Version 2 requires timeline only.");
                    var lanes = Items(Required(data.Timeline)).Select(lane => new TimelineLayer(lane.Name,
                        Items(Required(lane.Instances)).Select(item => ReadInstance(item, index)), lane.Weight ?? 1,
                        lane.Mute, lane.Solo, lane.Crossfade));
                    return AnimationAsset.FromTimeline(rig, clips, new AnimationTimeline(lanes));
                }
                if (data.Timeline != null) throw new FormatException("Version 1 does not support timeline.");
                return new AnimationAsset(rig, clips, Items(data.Layers).Select(l => ReadLayer(l, index)));
            }
            catch (Exception e) when (e is ArgumentException || e is SerializationException ||
                e is XmlException || e is ArithmeticException)
            {
                throw new FormatException("Invalid animation asset. " + e.Message, e);
            }
        }

        private static T Required<T>(T? value) where T : class =>
            value ?? throw new FormatException("Missing or null " + typeof(T).Name);

        private static IEnumerable<T> Items<T>(T[]? data) where T : class =>
            (data ?? Array.Empty<T>()).Select(x => Required(x));

        private static T Mode<T>(string? name, T fallback) where T : struct, Enum
        {
            if (name == null) return fallback;
            if (!Enum.TryParse<T>(name, out var result) || !Enum.IsDefined(typeof(T), result) || result.ToString() != name)
                throw new FormatException("Unknown " + typeof(T).Name + " " + name);
            return result;
        }

        private static ChannelId ReadId(IdData? id) => new ChannelId(Required(id).Node, id!.Property);

        private static AnimationValue ReadValue(ValueData data)
        {
            Required(data);
            if (data.Number.HasValue && data.Token == null && data.Rotation == null) return data.Number.Value;
            if (!data.Number.HasValue && data.Token != null && data.Rotation == null) return data.Token;
            var q = data.Rotation;
            if (!data.Number.HasValue && data.Token == null && q != null && q.Length == 4)
                return new Quaternion(q[0], q[1], q[2], q[3]);
            throw new FormatException("Expected one number, token or XYZW rotation.");
        }

        private static FloatCurve ReadCurve(CurveData data) => new FloatCurve(
            Items(Required(data.Keys)).Select(k => new CurveKey(k.Input, k.Value, Mode(k.Mode, Interpolation.Linear),
                k.InSlope ?? 0, k.OutSlope ?? 0, k.InWeight ?? 1d / 3, k.OutWeight ?? 1d / 3)),
            Mode(data.Before, InfinityMode.Hold), Mode(data.After, InfinityMode.Hold));

        private static RigRule ReadRule(RuleData data)
        {
            var target = ReadId(data.Target);
            switch (Required(data.Kind))
            {
                case "DrivenKey":
                    return RigRule.DrivenKey(ReadId(data.Source), target, ReadCurve(Required(data.Mapping)));
                case "Follow":
                    return RigRule.Follow(ReadId(data.Source), target, data.Factor ?? 1, data.Offset ?? 0);
                case "Sine":
                    return RigRule.Sine(target, data.Factor ?? 1,
                        data.FrequencyHz ?? throw new FormatException("Missing frequencyHz."),
                        data.Offset ?? 0, data.PhaseRadians ?? 0);
                case "Limit":
                    return RigRule.Limit(target, data.Minimum ?? throw new FormatException("Missing minimum."),
                        data.Maximum ?? throw new FormatException("Missing maximum."));
                default:
                    throw new FormatException("Unknown rig rule " + data.Kind);
            }
        }

        private static Track ReadTrack(TrackData data)
        {
            var id = ReadId(data.Id);
            var mode = Mode(data.Mode, MixMode.Override);
            if (data.Curve != null && data.Keys == null) return new Track(id, ReadCurve(data.Curve), mode);
            if (data.Curve == null && data.Keys != null)
                return new Track(id, Items(data.Keys).Select(k => new ValueKey(k.Time, ReadValue(k.Value))), mode);
            throw new FormatException("Expected one curve or key list on " + id);
        }

        private static AnimationClip ReadClip(ClipData data) =>
            new AnimationClip(data.Name, data.Duration, Items(Required(data.Tracks)).Select(ReadTrack),
                Items(data.Markers).Select(m => new Marker(m.Time, m.Name, m.Payload ?? "")));

        private static ClipInstance ReadInstance(LayerData data, Dictionary<string, AnimationClip> clips)
        {
            if (!clips.TryGetValue(data.Clip, out var clip)) throw new FormatException("Unknown clip " + data.Clip);
            MixMode? mode = data.Mode == null ? (MixMode?)null : Mode(data.Mode, MixMode.Override);
            return new ClipInstance(clip, data.Start ?? 0, data.Length, data.Speed ?? 1,
                Mode(data.Playback, PlaybackMode.Once), data.Weight ?? 1, data.FadeIn ?? 0, data.FadeOut ?? 0,
                data.HoldEnd ?? false, mode, data.WeightCurve == null ? null : ReadCurve(data.WeightCurve),
                data.Mask == null ? null : Items(data.Mask).Select(ReadId),
                Items(data.Targets).ToDictionary(t => t.Source, t => t.Target, StringComparer.Ordinal),
                data.SourceIn ?? 0, data.SourceOut);
        }

        private static AnimationLayer ReadLayer(LayerData data, Dictionary<string, AnimationClip> clips)
        {
            if (data.Targets != null || data.SourceIn != null || data.SourceOut != null)
                throw new FormatException("Trimming or retargeting requires version 2.");
            if (!clips.TryGetValue(data.Clip, out var clip)) throw new FormatException("Unknown clip " + data.Clip);
            MixMode? mode = data.Mode == null ? (MixMode?)null : Mode(data.Mode, MixMode.Override);
            return new AnimationLayer(clip, data.Start ?? 0, data.Length, data.Speed ?? 1,
                Mode(data.Playback, PlaybackMode.Once), data.Weight ?? 1, data.FadeIn ?? 0, data.FadeOut ?? 0,
                data.HoldEnd ?? false, mode, data.WeightCurve == null ? null : ReadCurve(data.WeightCurve),
                data.Mask == null ? null : Items(data.Mask).Select(ReadId));
        }
    }
}
