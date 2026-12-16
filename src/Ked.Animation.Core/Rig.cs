#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Immutable hierarchy, declared attributes, rest pose and scalar dependencies.</summary>
    public sealed class Rig
    {
        private readonly Pose rest;
        private readonly Dictionary<ChannelId, RigRule> drivers = new Dictionary<ChannelId, RigRule>();
        private readonly Dictionary<string, int> indices = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly RigNode[] nodes;
        private readonly int[] parents;
        private readonly RigRule[] rules;
        public IReadOnlyList<RigNode> Nodes { get; }
        public IReadOnlyList<RigRule> Rules { get; }

        public Rig(IEnumerable<RigNode> nodes, Pose rest, IEnumerable<RigRule>? rules = null)
        {
            this.rest = rest?.Snapshot() ?? throw new ArgumentNullException(nameof(rest));
            var input = Check.Copy(nodes);
            if (input.Length == 0) throw new ArgumentException("Empty hierarchy.");
            var byName = new Dictionary<string, RigNode>(StringComparer.Ordinal);
            foreach (var node in input)
                if (node == null || !byName.TryAdd(node.Name, node))
                    throw new ArgumentException("Null or duplicate rig node.");

            this.nodes = new RigNode[input.Length];
            parents = new int[input.Length];
            var pending = new Stack<RigNode>();
            var visiting = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in input)
            {
                var node = item;
                while (!indices.ContainsKey(node.Name))
                {
                    if (!visiting.Add(node.Name)) throw new ArgumentException("Parent cycle at " + node.Name);
                    pending.Push(node);
                    if (node.Parent == null) break;
                    if (!byName.TryGetValue(node.Parent, out var parent))
                        throw new ArgumentException("Missing parent " + node.Parent);
                    node = parent;
                }
                while (pending.Count > 0)
                {
                    node = pending.Pop();
                    visiting.Remove(node.Name);
                    int i = indices.Count;
                    indices.Add(node.Name, i);
                    this.nodes[i] = node;
                    parents[i] = node.Parent == null ? -1 : indices[node.Parent];
                }
            }

            foreach (var pair in this.rest)
            {
                var id = pair.Key;
                if (!byName.TryGetValue(id.Node, out var node))
                    throw new ArgumentException("Unknown node on " + id);
                node.Validate(id.Property, pair.Value.Kind);
                if ((id.Property == "rotation.x" || id.Property == "rotation.y" || id.Property == "rotation.z")
                    && this.rest.TryGet(new ChannelId(id.Node, "orientation"), out _))
                    throw new ArgumentException("Choose quaternion or Euler rotation for " + id.Node);
            }

            this.rules = RigRule.Compile(rules ?? Array.Empty<RigRule>(), this.rest);
            foreach (var rule in this.rules)
                if (rule.Kind != RuleKind.Limit) drivers.Add(rule.Target, rule);
            Rules = Array.AsReadOnly(this.rules);
            Nodes = Array.AsReadOnly(this.nodes);
        }

        /// <summary>Return the rule owning a computed channel. A limit alone still permits keying.</summary>
        public RigRule? DriverOf(ChannelId id) => drivers.TryGetValue(id, out var rule) ? rule : null;

        public bool CanKey(ChannelId id) => rest.TryGet(id, out _) && !drivers.ContainsKey(id);

        public Pose RestPose() => rest.Snapshot();
        public RigFrame CreateFrame() => new RigFrame(this);
        internal int IndexOf(string node) => indices[node];

        public void Validate(AnimationClip clip)
        {
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            foreach (var track in clip.Tracks)
                Require(track.Id, track.Kind);
        }

        public void Validate(ClipInstance instance, bool requireKeyable = false)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));
            foreach (var bound in instance.Tracks)
            {
                Require(bound.Target, bound.Source.Kind);
                if (requireKeyable && drivers.TryGetValue(bound.Target, out var driver))
                    throw new ArgumentException($"{instance.Clip.Name} targets {bound.Target} driven by {driver.Kind} {driver.Source}");
            }
        }

        private void Require(ChannelId id, ValueKind kind)
        {
            if (!rest.TryGet(id, out var initial) || initial.Kind != kind)
                throw new ArgumentException("Unknown or incompatible attribute " + id);
        }

        public void Evaluate(AnimationTimeline timeline, double time, RigFrame output, Pose? controls = null)
        {
            RequireFrame(output, controls);
            AnimationMixer.Evaluate(rest, timeline, time, output.Pose);
            Solve(time, output, controls);
        }

        public void Evaluate(IReadOnlyList<ClipInstance> layers, double time, RigFrame output, Pose? controls = null)
        {
            RequireFrame(output, controls);
            AnimationMixer.Evaluate(rest, layers, time, output.Pose);
            Solve(time, output, controls);
        }

        public void Evaluate(AnimationClip clip, double localTime, RigFrame output, Pose? controls = null)
        {
            RequireFrame(output, controls);
            AnimationMixer.Evaluate(rest, clip, localTime, output.Pose);
            Solve(localTime, output, controls);
        }

        private void RequireFrame(RigFrame output, Pose? controls)
        {
            if (output == null || output.Rig != this || ReferenceEquals(output.Pose, controls))
                throw new ArgumentException("Use a separate frame created by this rig.");
        }

        private void Solve(double time, RigFrame output, Pose? controls)
        {
            var pose = output.Pose;
            if (controls != null)
                foreach (var pair in controls)
                {
                    Require(pair.Key, pair.Value.Kind);
                    pose[pair.Key] = pair.Value;
                }
            foreach (var rule in rules) rule.Evaluate(pose, time);
            var transforms = output.Transforms;
            for (int i = 0; i < nodes.Length; i++)
            {
                int parent = parents[i];
                transforms[i] = nodes[i].Evaluate(pose, parent < 0 ? NodeTransform.Identity : transforms[parent]);
            }
        }
    }

    /// <summary>Caller-owned result buffer. Allocate one for each independently evaluated instance.</summary>
    public sealed class RigFrame
    {
        internal Rig Rig { get; }
        internal NodeTransform[] Transforms { get; }
        public Pose Pose { get; } = new Pose();
        public NodeTransform this[string node] => Transforms[Rig.IndexOf(node)];

        internal RigFrame(Rig rig)
        {
            Rig = rig;
            Transforms = new NodeTransform[rig.Nodes.Count];
        }
    }
}
