#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    public enum RuleKind { DrivenKey, Follow, Sine, Limit }

    /// <summary>Scalar rules run after mixing and controller overrides, before hierarchy evaluation.</summary>
    public sealed class RigRule
    {
        public RuleKind Kind { get; }
        public ChannelId Target { get; }
        public ChannelId? Source { get; }
        public FloatCurve? Curve { get; }
        public double Factor { get; }
        public double Offset { get; }
        public double Frequency { get; }
        public double Phase { get; }
        public double Minimum { get; }
        public double Maximum { get; }

        private RigRule(RuleKind kind, ChannelId target, ChannelId? source = null, FloatCurve? curve = null,
            double factor = 1, double offset = 0, double frequency = 0, double phase = 0,
            double minimum = 0, double maximum = 0)
        {
            target.Validate();
            source?.Validate();
            Kind = kind;
            Target = target;
            Source = source;
            Curve = curve;
            Factor = Check.Finite(factor, nameof(factor));
            Offset = Check.Finite(offset, nameof(offset));
            Frequency = Check.Finite(frequency, nameof(frequency));
            Phase = Check.Finite(phase, nameof(phase));
            Minimum = Check.Finite(minimum, nameof(minimum));
            Maximum = Check.Finite(maximum, nameof(maximum));
            if (minimum > maximum) throw new ArgumentException("Minimum exceeds maximum.");
        }

        public static RigRule DrivenKey(ChannelId source, ChannelId target, FloatCurve mapping)
        {
            if (mapping == null) throw new ArgumentNullException(nameof(mapping));
            // Driver samples are floats. Use their representable thresholds without changing time curves.
            var keys = Check.Copy(mapping.Keys);
            for (int i = 0; i < keys.Length; i++)
                keys[i] = keys[i].At(Check.Single(keys[i].Input));
            return new RigRule(RuleKind.DrivenKey, target, source, new FloatCurve(keys, mapping.Before, mapping.After));
        }

        public static RigRule Follow(ChannelId source, ChannelId target, double factor = 1, double offset = 0) =>
            new RigRule(RuleKind.Follow, target, source, factor: factor, offset: offset);

        public static RigRule Sine(ChannelId target, double amplitude, double frequencyHz, double offset = 0, double phaseRadians = 0) =>
            new RigRule(RuleKind.Sine, target, factor: amplitude, offset: offset, frequency: frequencyHz, phase: phaseRadians);

        public static RigRule Limit(ChannelId target, double minimum, double maximum) =>
            new RigRule(RuleKind.Limit, target, minimum: minimum, maximum: maximum);

        internal void Evaluate(Pose pose, double time)
        {
            switch (Kind)
            {
                case RuleKind.DrivenKey:
                    pose[Target] = Curve!.Evaluate(pose[Source!.Value].Number);
                    break;
                case RuleKind.Follow:
                    pose[Target] = Check.Single(pose[Source!.Value].Number * Factor + Offset);
                    break;
                case RuleKind.Sine:
                    pose[Target] = Check.Single(Offset + Factor * Math.Sin(2 * Math.PI * Frequency * time + Phase));
                    break;
                case RuleKind.Limit:
                    pose[Target] = Check.Single(Math.Clamp(pose[Target].Number, Minimum, Maximum));
                    break;
            }
        }

        internal static RigRule[] Compile(IEnumerable<RigRule> rules, Pose rest)
        {
            var producers = new Dictionary<ChannelId, RigRule>();
            var limits = new Dictionary<ChannelId, RigRule>();
            foreach (var rule in rules)
            {
                if (rule == null) throw new ArgumentException("Null rig rule.");
                RequireNumber(rule.Target);
                if (rule.Source.HasValue) RequireNumber(rule.Source.Value);
                var table = rule.Kind == RuleKind.Limit ? limits : producers;
                if (!table.TryAdd(rule.Target, rule))
                    throw new ArgumentException("Conflicting rules on " + rule.Target);
            }

            // Schedule a channel's limit before any downstream reader, even when declared later.
            var result = new List<RigRule>();
            var visiting = new HashSet<ChannelId>();
            var chain = new Stack<ChannelId>();
            foreach (var pair in rest)
            {
                var id = pair.Key;
                while (true)
                {
                    if (!visiting.Add(id)) throw new ArgumentException("Driven cycle at " + id);
                    chain.Push(id);
                    if (!producers.TryGetValue(id, out var writer) || !writer.Source.HasValue) break;
                    id = writer.Source.Value;
                }
                while (chain.Count > 0)
                {
                    id = chain.Pop();
                    visiting.Remove(id);
                    if (producers.Remove(id, out var producer)) result.Add(producer);
                    if (limits.Remove(id, out var limit)) result.Add(limit);
                }
            }
            return result.ToArray();

            void RequireNumber(ChannelId id)
            {
                if (!rest.TryGet(id, out var value) || value.Kind != ValueKind.Number)
                    throw new ArgumentException("Expected a numeric rig channel " + id);
            }
        }
    }
}
