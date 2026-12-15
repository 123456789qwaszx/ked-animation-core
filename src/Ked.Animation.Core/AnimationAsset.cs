using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Validated unit of exchange. A layer refers to a shared clip by name on disk.</summary>
    public sealed class AnimationAsset
    {
        private readonly Dictionary<string, AnimationClip> clips = new Dictionary<string, AnimationClip>(StringComparer.Ordinal);
        public Rig Rig { get; }
        public IReadOnlyList<AnimationClip> Clips { get; }
        public IReadOnlyList<AnimationLayer> Layers { get; }
        public AnimationClip this[string clipName] => clips[clipName];

        public AnimationAsset(Rig rig, IEnumerable<AnimationClip> clips, IEnumerable<AnimationLayer>? layers = null)
        {
            Rig = rig ?? throw new ArgumentNullException(nameof(rig));
            Clips = Array.AsReadOnly(Check.Copy(clips));
            Layers = Array.AsReadOnly(layers == null ? Array.Empty<AnimationLayer>() : Check.Copy(layers));
            foreach (var clip in Clips)
            {
                Rig.Validate(clip);
                if (!this.clips.TryAdd(clip.Name, clip)) throw new ArgumentException("Duplicate clip " + clip.Name);
            }
            foreach (var layer in Layers)
                if (layer == null || !this.clips.TryGetValue(layer.Clip.Name, out var clip) || clip != layer.Clip)
                    throw new ArgumentException("Layer must reference a clip from the same asset.");
        }

        public void Evaluate(double time, RigFrame output, Pose? controls = null) =>
            Rig.Evaluate(Layers, time, output, controls);

        /// <summary>Append crossed markers in host time, retaining layer index and local direction.</summary>
        public void CollectMarkers(double from, double to, List<MarkerHit> appendTo)
        {
            if (appendTo == null) throw new ArgumentNullException(nameof(appendTo));
            Check.Finite(from, nameof(from));
            Check.Finite(to, nameof(to));
            if (from == to) return;
            int start = appendTo.Count;
            try
            {
                for (int i = 0; i < Layers.Count; i++)
                {
                    var layer = Layers[i];
                    MarkerTraversal.Collect(layer.Clip, layer.PlaybackMode, from, to, appendTo, layer, i);
                }
                int count = appendTo.Count - start;
                if (count > 1)
                    appendTo.Sort(start, count, from < to ? MarkerTraversal.Forward : MarkerTraversal.Backward);
            }
            catch
            {
                appendTo.RemoveRange(start, appendTo.Count - start);
                throw;
            }
        }
    }
}
