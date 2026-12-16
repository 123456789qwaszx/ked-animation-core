using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

// Studio edits whole frames. The exported animation and its two clocks use seconds.
internal sealed record Shot(string Id, string Name, int Start, int Length, float X, float Y, string? Picture = null,
    string? DetailPicture = null, EffectOverride[]? Effects = null,
    int TrimIn = 0, int TrimOut = 0, bool Uniform = false, ChannelRef? Cycle = null, SlotSizing Sizing = SlotSizing.Stretch,
    string? CompositionId = null, EffectBand[]? Bands = null)
{
    public const int Entry = 8, Exit = 6, Minimum = Entry + Exit;
    [System.Text.Json.Serialization.JsonIgnore]
    public int End => checked(Start + Length);
    [System.Text.Json.Serialization.JsonIgnore]
    public int FullLength => checked(Length + TrimIn + TrimOut);
    public Shot Trim(bool left, int frames) => left
        ? this with { Start = checked(Start + frames), Length = checked(Length - frames), TrimIn = checked(TrimIn + frames) }
        : this with { Length = checked(Length - frames), TrimOut = checked(TrimOut + frames) };

    public Shot Slip(int frames)
    {
        if (frames < -TrimIn || frames > TrimOut) throw new InvalidOperationException("앞뒤 트림 여유 안에서만 슬립할 수 있습니다.");
        return this with { TrimIn = TrimIn + frames, TrimOut = TrimOut - frames };
    }

    public string Target(string sourceId) => Id + "_" + sourceId;
    public static Shot Create(string name, int length, int start = 0) =>
        new(Guid.NewGuid().ToString("N"), name, start, length, 0, 0);

    public ShotTime Timing(AnimationDocument source) => new(this, source.FramesPerSecond, source.Clips[0].Duration);
}

internal sealed partial record Arrangement(string ClipId, string Slot, Shot[] Shots, string? DetailSlot = null, ScreenEdit? Screen = null)
{
    public void Validate(AnimationDocument source)
    {
        if (DetailSlot != null && (DetailSlot == Slot || !source.Nodes.Any(n => n.Id == DetailSlot && n.Rest.ContainsKey("sprite"))))
            throw new InvalidDataException("보조 그림에는 별도 레이어를 선택하세요.");
        if (source.Clips[0].Id != ClipId || !source.Nodes.Any(n => n.Id == Slot && n.Rest.ContainsKey("sprite")))
            throw new InvalidDataException("배치가 참조하는 원본 클립과 그림 슬롯을 유지하세요.");
        if (source.Clips[0].Duration * source.FramesPerSecond <= Shot.Minimum + 1e-8)
            throw new InvalidDataException("공유 원본은 진입 8f와 퇴장 6f 사이에 유지 구간이 필요합니다.");
        if (Shots is not { Length: > 0 } || Shots.Any(s => s == null || !Guid.TryParseExact(s.Id, "N", out _) ||
            string.IsNullOrWhiteSpace(s.Name) || !float.IsFinite(s.X) || !float.IsFinite(s.Y) ||
            !Enum.IsDefined(s.Sizing) || s.Start < 0 || s.Length <= 0 || s.TrimIn < 0 || s.TrimOut < 0 ||
            (long)s.Start + s.Length > 3600L * source.FramesPerSecond ||
            (long)s.Length + s.TrimIn + s.TrimOut > 3600L * source.FramesPerSecond ||
            s.Picture is "" || s.DetailPicture is "" || s.DetailPicture != null && DetailSlot == null) || Shots.Select(s => s.Id).Distinct().Count() != Shots.Length)
            throw new InvalidDataException("배치의 ID와 시작·길이·트림을 확인하세요. 최소 1f, 장면 최대 1시간입니다.");
        foreach (var shot in Shots)
        {
            if (shot.CompositionId == null && !shot.Uniform && shot.FullLength < Shot.Minimum)
                throw new InvalidDataException("진입과 퇴장에 14f가 필요합니다. 전체 비례를 선택하면 더 짧게 압축할 수 있습니다.");
            if (shot.Cycle is { } c && (source.Track(c.Node, c.Property)?.Curve == null ||
                source.Clips[0].Duration * source.FramesPerSecond < Shot.Minimum + ShotTime.Period - 1e-8))
                throw new InvalidDataException("12f 반복에는 키가 있는 숫자 채널과 26f 이상 원본이 필요합니다.");
        }
        Screen?.Validate(source);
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

internal static partial class ArrangementCompiler
{
    // Keep the editable document on the source clock. Preview and export use this same projection.
    public static ArrangementPreview Build(AnimationDocument source, StudioData data, Arrangement arrangement, PictureBank? pictures = null)
    {
        arrangement.Validate(source);
        data.ValidateGraph(arrangement.Shots);
        var clip = source.Clips.Single();
        var result = new AnimationDocument { FramesPerSecond = source.FramesPerSecond };
        var links = new List<VisualLink>();
        var composition = new List<CompositeLayer>();
        if (clip.Tracks.Count > 0)
            result.Clips.Add(new ClipDocument { Id = clip.Id, Name = clip.Name, Duration = clip.Duration, Tracks = clip.Tracks });

        var corrections = data.Adjustments.Where(a => !a.Mute && a.Weight > 0 && a.Tracks.Count > 0)
            .Select(a => (Layer: a, Clip: a.Clip(clip.Duration))).ToArray();
        result.Clips.AddRange(corrections.Select(c => c.Clip));
        foreach (var piece in arrangement.Shots.SelectMany(data.Project))
        {
            var shot = piece.Shot;
            bool group = shot.CompositionId != null;
            if (!group) composition.AddRange(data.CompileMix(shot));
            var root = Motion.Node(shot.Name);
            root.Id = shot.Id;
            root.ParentId = piece.Parent;
            root.Rest["position.x"] = shot.X;
            root.Rest["position.y"] = shot.Y;
            root.Rest["opacity"] = 0;
            result.Nodes.Add(root);
            var rootDisplay = new VisualLink { node = root.Id, group = piece.Parent ?? (arrangement.Screen == null ? "" : ScreenEdit.Stage) };
            var layer = new LayerDocument { Name = shot.Name };
            result.Layers.Add(layer);
            var time = shot.Timing(source);
            var visibility = VisibilityClip(clip, time);
            result.Clips.Add(visibility);
            ApplyBands(shot, data, result, links, composition, visibility, root, rootDisplay, null);
            links.Add(rootDisplay);
            if (group)
            {
                layer.Placements.Add(new() { ClipId = visibility.Id, Start = time.Start });
                continue;
            }
            foreach (var node in source.Nodes)
            {
                string id = shot.Target(node.Id);
                var target = new NodeDocument
                {
                    Id = id, Name = node.Name, ParentId = node.ParentId == null ? root.Id : shot.Target(node.ParentId),
                    Rest = new(node.Rest)
                };
                if (node.Id == arrangement.Slot && shot.Picture != null)
                    target.Rest["sprite"] = shot.Sizing == SlotSizing.Stretch ? shot.Picture :
                        (pictures ?? throw new InvalidDataException("사진 원본이 필요합니다.")).FramePicture(node, shot, data);
                if (node.Id == arrangement.DetailSlot && shot.DetailPicture != null) target.Rest["sprite"] = shot.DetailPicture;
                result.Nodes.Add(target);
                var link = data.Links[node.Id];
                var display = new VisualLink
                {
                    node = id,
                    group = link.Group == "" ? root.Id : shot.Target(link.Group),
                    clip = link.Clip == "" ? "" : shot.Target(link.Clip)
                };
                ApplyBands(shot, data, result, links, composition, visibility, target, display, node.Id);
                links.Add(display);
            }

            result.Rules.AddRange(source.Rules.Select(r => RigEditing.CopyRule(r, shot.Target)));
            if (clip.Tracks.Count > 0) AddSegments(layer, clip, time, arrangement);
            foreach (var correction in corrections)
                AddSegments(layer, correction.Clip, time, arrangement, correction.Layer);
            layer.Placements.Add(new() { ClipId = visibility.Id, Start = time.Start });
        }
        if (arrangement.Screen is { } screen) AddScreen(result, links, composition, screen, arrangement.Shots.Max(s => s.Start + s.Length));
        var asset = result.Compile();
        CompositeLayer.CheckChannels([.. composition], asset.Rig.RestPose());
        return new(asset, [.. links], [.. composition]);
    }

    private static void AddSegments(LayerDocument layer, ClipDocument clip, ShotTime t, Arrangement arrangement, Correction? correction = null)
    {
        var targets = clip.Tracks.Select(track => track.Channel.Node).Distinct().ToDictionary(id => id, t.Shot.Target);
        var mask = t.Shot.Picture == null && t.Shot.DetailPicture == null ? null :
            clip.Tracks.Select(track => track.Channel).Where(c => c.Property != "sprite" ||
                !(c.Node == arrangement.Slot && t.Shot.Picture != null ||
                  c.Node == arrangement.DetailSlot && t.Shot.DetailPicture != null)).ToList();
        // Intersect after retiming. A trim keeps the speed and the phase of the uncut shot.
        void Segment(double at, double end, double from, double to)
        {
            double left = Math.Max(t.Start, at), right = Math.Min(t.End, end);
            if (right - left <= 1e-10) return;
            double speed = (to - from) / (end - at);
            layer.Placements.Add(new()
            {
                ClipId = clip.Id, Start = left, Length = right - left, Speed = speed,
                Targets = targets, Mask = mask, Mode = correction?.Mode, Weight = correction?.Weight ?? 1,
                // Both clip endpoints are inclusive. A shared frame belongs to the incoming segment only.
                WeightCurve = correction != null && right < t.End - 1e-10 ? new() { Keys = [
                    new() { Input = 0, Value = 1, Interpolation = Interpolation.Step },
                    new() { Input = right - left, Value = 0 }
                ] } : null,
                SourceIn = from + (left - at) * speed, SourceOut = to - (end - right) * speed
            });
        }

        Segment(t.Origin, t.Hold, 0, t.Entry);
        Segment(t.Hold, t.Leave, t.Entry, t.SourceDuration - t.Exit);
        if (correction == null && t.Shot.Cycle is { } cycle && Math.Min(t.End, t.Leave) > Math.Max(t.Start, t.Hold) + 1e-10)
        {
            // The masked pass has no markers. Keep the last loop seam even if a trim hid it.
            double period = (double)ShotTime.Period / t.Fps;
            double seam = t.Hold + Math.Max(0, Math.Floor((t.Start - t.Hold) / period)) * period;
            layer.Placements.Add(new()
            {
                ClipId = clip.Id, Start = seam, Length = Math.Min(t.End, t.Leave) - seam,
                Playback = PlaybackMode.Loop, Targets = targets, Mask = [cycle],
                SourceIn = t.Entry, SourceOut = t.Entry + period
            });
        }
        // At a shared endpoint the exit pose wins, including a collapsed or partial cycle.
        Segment(t.Leave, t.Finish, t.SourceDuration - t.Exit, t.SourceDuration);
    }

    private static ClipDocument VisibilityClip(ClipDocument source, ShotTime t)
    {
        // Source ranges include both endpoints. Schedule each marker once per shot, outside the split.
        var clip = new ClipDocument { Id = t.Shot.Id + "_visibility", Duration = t.Length };
        foreach (var marker in t.Shot.CompositionId == null ? source.Markers : Enumerable.Empty<MarkerDocument>())
        {
            if (!t.Includes(marker.Time)) continue;
            clip.Markers.Add(new()
            {
                Name = marker.Name, Payload = marker.Payload,
                Time = Math.Clamp(t.ToHost(marker.Time) - t.Start, 0, t.Length)
            });
        }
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
