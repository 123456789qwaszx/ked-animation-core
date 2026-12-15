using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

// Studio edits whole frames. The exported animation and its two clocks use seconds.
internal sealed record Shot(string Id, string Name, int Start, int Length, float X, float Y, string? Picture = null,
    string? DetailPicture = null, EffectOverride[]? Effects = null)
{
    public const int Entry = 8, Exit = 6, Minimum = Entry + Exit;
    public string Target(string sourceId) => Id + "_" + sourceId;
    public static Shot Create(string name, int length, int start = 0) =>
        new(Guid.NewGuid().ToString("N"), name, start, length, 0, 0);

    public ShotTime Timing(AnimationDocument source) => new(this, source.FramesPerSecond, source.Clips[0].Duration);
}

internal readonly record struct ShotTime(Shot Shot, int Fps, double SourceDuration)
{
    public double Start => (double)Shot.Start / Fps;
    public double Length => (double)Shot.Length / Fps;
    public double Entry => (double)Shot.Entry / Fps;
    public double Exit => (double)Shot.Exit / Fps;
    public double Middle => (double)(Shot.Length - Shot.Minimum) / Fps;
    public double SourceMiddle => SourceDuration - Entry - Exit;

    public double ToSource(double host)
    {
        double elapsed = Math.Clamp(host - Start, 0, Length);
        // At a collapsed hold the incoming exit owns the shared frame.
        if (elapsed >= Length - Exit - 1e-10) return SourceDuration - (Length - elapsed);
        if (elapsed <= Entry) return elapsed;
        return Entry + (elapsed - Entry) * SourceMiddle / Middle;
    }

    public double ToHost(double source)
    {
        source = Math.Clamp(source, 0, SourceDuration);
        if (source <= Entry) return Start + source;
        if (source >= SourceDuration - Exit) return Start + Length - (SourceDuration - source);
        return Start + Entry + (source - Entry) * Middle / SourceMiddle;
    }
}

internal sealed record Arrangement(string ClipId, string Slot, Shot[] Shots, string? DetailSlot = null)
{
    public void Validate(AnimationDocument source)
    {
        if (DetailSlot != null && (DetailSlot == Slot || !source.Nodes.Any(n => n.Id == DetailSlot && n.Rest.ContainsKey("sprite"))))
            throw new InvalidDataException("보조 그림에는 별도 레이어를 선택하세요.");
        if (source.Clips[0].Id != ClipId || !source.Nodes.Any(n => n.Id == Slot && n.Rest.ContainsKey("sprite")))
            throw new InvalidDataException("배치가 참조하는 원본 클립과 그림 슬롯을 유지하세요.");
        if (source.Clips[0].Duration * source.FramesPerSecond <= Shot.Minimum + 1e-8)
            throw new InvalidDataException("공유 원본은 진입 8f와 퇴장 6f 사이에 유지 구간이 필요합니다.");
        if (Shots is not { Length: 2 } || Shots.Any(s => s == null || !Guid.TryParseExact(s.Id, "N", out _) ||
            string.IsNullOrWhiteSpace(s.Name) || !float.IsFinite(s.X) || !float.IsFinite(s.Y) ||
            s.Start < 0 || s.Length < Shot.Minimum || (long)s.Start + s.Length > 3600L * source.FramesPerSecond ||
            s.Picture is "" || s.DetailPicture is "" || s.DetailPicture != null && DetailSlot == null) || Shots[0].Id == Shots[1].Id)
            throw new InvalidDataException("두 배치의 ID와 시작·길이를 확인하세요. 최소 14f, 장면 최대 1시간입니다.");
    }

    public Arrangement Replace(Shot shot)
    {
        if (!Shots.Any(s => s.Id == shot.Id)) throw new InvalidOperationException("배치를 찾을 수 없습니다.");
        return this with { Shots = Shots.Select(s => s.Id == shot.Id ? shot : s).ToArray() };
    }
}

internal sealed record ArrangementPreview(AnimationAsset Asset, VisualLink[] Links, CompositeLayer[] Composition)
{
    public SceneLayout Layout { get; } = new(Asset.Rig.Nodes, Links, Composition);
}

internal static class ArrangementCompiler
{
    // Keep the editable document on the source clock. Preview and export use this same projection.
    public static ArrangementPreview Build(AnimationDocument source, StudioData data, Arrangement arrangement)
    {
        arrangement.Validate(source);
        var clip = source.Clips.Single();
        var result = new AnimationDocument { FramesPerSecond = source.FramesPerSecond };
        var links = new List<VisualLink>();
        var composition = new List<CompositeLayer>();
        if (clip.Tracks.Count > 0)
            result.Clips.Add(new ClipDocument { Id = clip.Id, Name = clip.Name, Duration = clip.Duration, Tracks = clip.Tracks });

        foreach (var shot in arrangement.Shots)
        {
            composition.AddRange(data.CompileMix(shot));
            var root = Motion.Node(shot.Name);
            root.Id = shot.Id;
            root.Rest["position.x"] = shot.X;
            root.Rest["position.y"] = shot.Y;
            root.Rest["opacity"] = 0;
            result.Nodes.Add(root);
            links.Add(new() { node = root.Id });
            foreach (var node in source.Nodes)
            {
                string id = shot.Target(node.Id);
                var target = new NodeDocument
                {
                    Id = id, Name = node.Name, ParentId = node.ParentId == null ? root.Id : shot.Target(node.ParentId),
                    Rest = new(node.Rest)
                };
                if (node.Id == arrangement.Slot && shot.Picture != null) target.Rest["sprite"] = shot.Picture;
                if (node.Id == arrangement.DetailSlot && shot.DetailPicture != null) target.Rest["sprite"] = shot.DetailPicture;
                result.Nodes.Add(target);
                var link = data.Links[node.Id];
                links.Add(new()
                {
                    node = id,
                    group = link.Group == "" ? root.Id : shot.Target(link.Group),
                    clip = link.Clip == "" ? "" : shot.Target(link.Clip)
                });
            }

            var layer = new LayerDocument { Name = shot.Name };
            result.Layers.Add(layer);
            var time = shot.Timing(source);
            if (clip.Tracks.Count > 0) AddSegments(layer, clip, time, arrangement);
            var visibility = VisibilityClip(clip, time);
            result.Clips.Add(visibility);
            layer.Placements.Add(new() { ClipId = visibility.Id, Start = time.Start });
        }
        var asset = result.Compile();
        CompositeLayer.CheckChannels([.. composition], asset.Rig.RestPose());
        return new(asset, [.. links], [.. composition]);
    }

    private static void AddSegments(LayerDocument layer, ClipDocument clip, ShotTime t, Arrangement arrangement)
    {
        var targets = clip.Tracks.Select(track => track.Channel.Node).Distinct().ToDictionary(id => id, t.Shot.Target);
        var mask = t.Shot.Picture == null && t.Shot.DetailPicture == null ? null :
            clip.Tracks.Select(track => track.Channel).Where(c => c.Property != "sprite" ||
                !(c.Node == arrangement.Slot && t.Shot.Picture != null ||
                  c.Node == arrangement.DetailSlot && t.Shot.DetailPicture != null)).ToList();
        void Segment(double offset, double length, double from, double to, double speed = 1)
        {
            layer.Placements.Add(new()
            {
                ClipId = clip.Id, Start = t.Start + offset, Length = length, Speed = speed,
                Targets = targets, Mask = mask, SourceIn = from, SourceOut = to
            });
        }

        // Override tracks share their endpoint values. At zero hold the exit is applied last.
        Segment(0, t.Entry, 0, t.Entry);
        if (t.Middle > 0)
            Segment(t.Entry, t.Middle, t.Entry, t.SourceDuration - t.Exit, t.SourceMiddle / t.Middle);
        Segment(t.Length - t.Exit, t.Exit, t.SourceDuration - t.Exit, t.SourceDuration);
    }

    private static ClipDocument VisibilityClip(ClipDocument source, ShotTime t)
    {
        // Source ranges include both endpoints. Schedule each marker once per shot, outside the split.
        var clip = new ClipDocument { Id = t.Shot.Id + "_visibility", Duration = t.Length };
        foreach (var marker in source.Markers)
            clip.Markers.Add(new()
            {
                Name = marker.Name, Payload = marker.Payload,
                Time = Math.Clamp(t.ToHost(marker.Time) - t.Start, 0, t.Length)
            });
        clip.Tracks.Add(new TrackDocument
        {
            Channel = new(t.Shot.Id, "opacity"),
            Curve = new() { Keys = [
                new() { Input = 0, Value = 1, Interpolation = Interpolation.Step },
                new() { Input = t.Length, Value = 0 }
            ] }
        });
        return clip;
    }
}
