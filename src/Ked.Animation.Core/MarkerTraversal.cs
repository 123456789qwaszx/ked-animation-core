#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    internal static class MarkerTraversal
    {
        public static readonly IComparer<MarkerHit> Forward = Comparer<MarkerHit>.Create((a, b) => Compare(a, b, 1));
        public static readonly IComparer<MarkerHit> Backward = Comparer<MarkerHit>.Create((a, b) => Compare(a, b, -1));

        private static readonly IComparer<MarkerHit> BySequence =
            Comparer<MarkerHit>.Create((a, b) => a.Sequence.CompareTo(b.Sequence));

        internal static void Order(List<MarkerHit> hits, int start, bool forward)
        {
            int count = hits.Count - start;
            if (count < 2) return;
            // Approximate comparisons are not transitive. Sort exactly, then group by a fixed anchor.
            hits.Sort(start, count, forward ? Forward : Backward);
            while (start < hits.Count)
            {
                int end = start + 1;
                while (end < hits.Count && Check.Compare(hits[start].Time, hits[end].Time) == 0) end++;
                if (end - start > 1)
                {
                    // A consumer advancing from hit to hit must never step back inside a simultaneous group.
                    double canonical = hits[forward ? start : end - 1].Time;
                    hits.Sort(start, end - start, BySequence);
                    for (int i = start; i < end; i++)
                    {
                        var hit = hits[i];
                        if (hit.Time != canonical)
                            hits[i] = new MarkerHit(hit.Marker, canonical, hit.Reverse, hit.LayerIndex, hit.InstanceIndex, hit.Sequence);
                    }
                }
                start = end;
            }
        }

        private static int Compare(MarkerHit a, MarkerHit b, int direction)
        {
            int order = a.Time.CompareTo(b.Time);
            return order == 0 ? a.Sequence.CompareTo(b.Sequence) : direction * order;
        }

        // Use the same half-open interval for single-clip playback and placed timeline clips.
        public static void Collect(AnimationClip clip, PlaybackMode mode, double from, double to,
            List<MarkerHit> output, ClipInstance? layer = null, int layerIndex = -1, int instanceIndex = -1)
        {
            if (clip.Markers.Count == 0) return;
            bool backwards = to < from;
            double start = layer?.Start ?? 0;
            double speed = layer?.Speed ?? 1;
            double rate = Math.Abs(speed);
            double min = Math.Min(from, to), max = Math.Max(from, to);
            if (layer != null)
            {
                min = Math.Max(start, min);
                max = Math.Min(start + layer.Length, max);
                if (Check.Compare(min, max) > 0) return;
            }

            double origin = layer?.SourceIn ?? 0;
            double limit = layer?.SourceOut ?? clip.Duration;
            double d = limit - origin;
            double lower = mode == PlaybackMode.Once ? 0 : Math.Floor((min - start) * rate / d) - 1;
            double upper = mode == PlaybackMode.Once ? 0 : Math.Floor((max - start) * rate / d) + 1;
            if (layer != null) lower = Math.Max(0, lower);
            if (upper < lower) return;
            // Refuse unbounded event materialization before changing either the clock or the caller's list.
            if (lower < -9e14 || upper > 9e14 || upper - lower > 1000000 / clip.Markers.Count + 3)
                throw new ArgumentOutOfRangeException(nameof(to), "Advance in smaller steps or use Seek.");

            long first = (long)(backwards ? upper : lower);
            long last = (long)(backwards ? lower : upper);
            for (long leg = first; ; leg += backwards ? -1 : 1)
            {
                bool reflected = (mode == PlaybackMode.PingPong && leg % 2 != 0) != (speed < 0);
                bool reverse = backwards != reflected;
                for (int n = 0; n < clip.Markers.Count; n++)
                {
                    var marker = clip.Markers[reverse ? clip.Markers.Count - 1 - n : n];
                    if (Check.Compare(marker.Time, origin) < 0 || Check.Compare(marker.Time, limit) > 0) continue;
                    double relative = Check.SnapEnd(marker.Time - origin, d);
                    double offset = reflected ? d - relative : relative;
                    // A ping-pong endpoint belongs to the arriving leg. Placed clips have no leg before zero.
                    if (mode == PlaybackMode.PingPong && offset == (backwards ? d : 0)
                        && (layer == null || leg != 0 || backwards)) continue;
                    double distance = offset == d ? (leg + 1) * d : leg * d + offset;
                    if (layer != null && Check.Compare(distance, layer.Length * rate) > 0) continue;
                    double hit = start + distance / rate;
                    int a = Check.Compare(hit, from), b = Check.Compare(hit, to);
                    if (backwards ? a < 0 && b >= 0 : a > 0 && b <= 0)
                        output.Add(new MarkerHit(marker, hit, reverse, layerIndex, instanceIndex, output.Count));
                }
                if (leg == last) break;
            }
        }
    }
}
