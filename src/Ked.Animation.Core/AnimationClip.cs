#nullable enable
using System;
using System.Collections.Generic;

namespace Ked.Animation.Core
{
    public readonly struct Marker
    {
        public string Name { get; }
        public double Time { get; }
        public string Payload { get; }

        public Marker(double time, string name, string payload = "")
        {
            Name = Check.Name(name, nameof(name));
            Time = Check.Finite(time, nameof(time));
            Payload = payload ?? throw new ArgumentNullException(nameof(payload));
        }
    }

    public sealed class AnimationClip
    {
        private readonly Dictionary<ChannelId, Track> byId = new Dictionary<ChannelId, Track>();
        private readonly Track[] tracks;
        public string Name { get; }
        public double Duration { get; }
        public IReadOnlyList<Track> Tracks { get; }
        public IReadOnlyList<Marker> Markers { get; }

        public AnimationClip(string name, double duration, IEnumerable<Track> tracks,
            IEnumerable<Marker>? markers = null)
        {
            Name = Check.Name(name, nameof(name));
            Duration = Check.Finite(duration, nameof(duration));
            if (duration <= 0) throw new ArgumentOutOfRangeException(nameof(duration));
            this.tracks = Check.Copy(tracks);
            Tracks = Array.AsReadOnly(this.tracks);
            for (int i = 0; i < this.tracks.Length; i++)
            {
                var track = this.tracks[i]?.SnapEndpoints(duration);
                if (track == null || track.First < 0 || track.Last > Duration)
                    throw new ArgumentException("Track outside clip " + Name, nameof(tracks));
                this.tracks[i] = track;
                if (!byId.TryAdd(track.Id, track))
                    throw new ArgumentException("Duplicate channel " + track.Id);
            }

            var ordered = markers == null ? Array.Empty<Marker>() : Check.Copy(markers);
            double last = 0;
            for (int i = 0; i < ordered.Length; i++)
            {
                var marker = ordered[i];
                double time = Check.SnapEnd(marker.Time, duration);
                if (time != marker.Time) marker = ordered[i] = new Marker(time, marker.Name, marker.Payload);
                if (marker.Name == null || marker.Time < last || marker.Time > Duration)
                    throw new ArgumentException("Markers must be within the clip and ordered.", nameof(markers));
                last = marker.Time;
            }
            Markers = Array.AsReadOnly(ordered);
            if (ordered.Length == 0 && this.tracks.Length == 0)
                throw new ArgumentException("A clip needs a track or marker.");
        }

        public Track this[ChannelId id] => byId[id];
        public bool HasChannel(ChannelId id) => byId.ContainsKey(id);

        public void Sample(double localTime, Pose output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            Check.Finite(localTime, nameof(localTime));
            output.Clear();
            foreach (var track in tracks) output[track.Id] = track.Evaluate(localTime);
        }
    }

    /// <summary>Caller-owned results. An absent channel and a zero value are different.</summary>
    public sealed class Pose
    {
        private readonly Dictionary<ChannelId, AnimationValue> values = new Dictionary<ChannelId, AnimationValue>();
        public int Count => values.Count;
        public Dictionary<ChannelId, AnimationValue>.Enumerator GetEnumerator() => values.GetEnumerator();

        public AnimationValue this[ChannelId id]
        {
            get => values[id];
            set
            {
                id.Validate();
                values[id] = value;
            }
        }

        public void Clear() => values.Clear();
        public bool TryGet(ChannelId id, out AnimationValue value) => values.TryGetValue(id, out value);

        public void CopyFrom(Pose source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (ReferenceEquals(source, this)) return;
            values.Clear();
            foreach (var pair in source.values) values.Add(pair.Key, pair.Value);
        }

        public Pose Snapshot()
        {
            var copy = new Pose();
            copy.CopyFrom(this);
            return copy;
        }
    }
}
