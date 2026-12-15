using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    /// <summary>Ordered lanes on one host clock. Muted and non-soloed lanes emit neither values nor events.</summary>
    public sealed class AnimationTimeline
    {
        public IReadOnlyList<TimelineLayer> Layers { get; }
        private readonly bool hasSolo;

        public AnimationTimeline(IEnumerable<TimelineLayer> layers)
        {
            Layers = Array.AsReadOnly(Check.Copy(layers));
            foreach (var layer in Layers)
            {
                if (layer == null) throw new ArgumentException("Null timeline layer.");
                if (layer.Solo && !layer.Mute) hasSolo = true;
            }
        }

        internal bool Enabled(TimelineLayer layer) => !layer.Mute && (!hasSolo || layer.Solo);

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
                    if (!Enabled(layer)) continue;
                    for (int j = 0; j < layer.Instances.Count; j++)
                    {
                        var item = layer.Instances[j];
                        MarkerTraversal.Collect(item.Clip, item.PlaybackMode, from, to, appendTo, item, i, j);
                    }
                }
                MarkerTraversal.Order(appendTo, start, from < to);
            }
            catch
            {
                appendTo.RemoveRange(start, appendTo.Count - start);
                throw;
            }
        }
    }

    public sealed class TimelineLayer
    {
        public string Name { get; }
        public IReadOnlyList<ClipInstance> Instances { get; }
        public double Weight { get; }
        public bool Mute { get; }
        public bool Solo { get; }
        public bool Crossfade { get; }

        // Compiled once so differently ordered source tracks still blend by destination.
        internal int[]?[] Pairs { get; }

        public TimelineLayer(string name, IEnumerable<ClipInstance> instances, double weight = 1,
            bool mute = false, bool solo = false, bool crossfade = false)
        {
            Name = Check.Name(name, nameof(name));
            Check.Unit(weight, nameof(weight));
            Weight = weight;
            Mute = mute;
            Solo = solo;
            Crossfade = crossfade;
            Instances = Array.AsReadOnly(Check.Copy(instances));
            Pairs = new int[Instances.Count][];
            for (int i = 0; i < Instances.Count; i++)
            {
                if (Instances[i] == null) throw new ArgumentException("Null placement in " + name);
                if (!crossfade || i == 0) continue;
                var a = Instances[i - 1];
                var b = Instances[i];
                double overlap = a.Start + a.Length - b.Start;
                if (a.HoldEnd || b.Start < a.Start)
                    throw new ArgumentException("Crossfade lanes require time order and no held outgoing clip.");
                if (Check.Compare(overlap, 0) <= 0) continue;
                if (i > 1 && Check.Compare(Instances[i - 2].Start + Instances[i - 2].Length, b.Start) > 0)
                    throw new ArgumentException("Three-way crossfade in " + name);
                Pairs[i] = Match(a, b, overlap);
            }
        }

        private static int[] Match(ClipInstance a, ClipInstance b, double overlap)
        {
            // An overlap is one transition. Matching explicit fades are consumed exactly once.
            if (Check.Compare(overlap, b.Length) > 0 || a.Weight != 1 || b.Weight != 1 ||
                a.WeightCurve != null || b.WeightCurve != null ||
                (a.FadeOut != 0 && Check.Compare(a.FadeOut, overlap) != 0) ||
                (b.FadeIn != 0 && Check.Compare(b.FadeIn, overlap) != 0) ||
                Check.Compare(a.FadeIn + overlap, a.Length) > 0 || Check.Compare(b.FadeOut + overlap, b.Length) > 0)
                throw new ArgumentException("Use layer weight and match fades to the crossfade overlap.");

            var targets = new Dictionary<ChannelId, int>();
            for (int i = 0; i < b.Tracks.Length; i++) targets.Add(b.Tracks[i].Target, i);
            if (a.Tracks.Length != b.Tracks.Length) throw new ArgumentException("Different crossfade channels.");
            var pairs = new int[a.Tracks.Length];
            for (int i = 0; i < pairs.Length; i++)
            {
                var source = a.Tracks[i];
                if (!targets.TryGetValue(source.Target, out int j) || source.Mode != MixMode.Override ||
                    b.Tracks[j].Mode != MixMode.Override || source.Source.Kind != b.Tracks[j].Source.Kind)
                    throw new ArgumentException("Crossfade needs matching Override channels on " + source.Target);
                pairs[i] = j;
            }
            return pairs;
        }
    }
}
