#nullable enable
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
}
