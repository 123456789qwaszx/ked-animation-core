using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal enum Pace { Linear, Accelerate, Decelerate, Smooth }

internal static class MotionPath
{
    public const string Progress = "path.progress";
    private static readonly string[] Axes = ["position.x", "position.y"];
    public static bool IsAxis(string property) => property is "position.x" or "position.y";
    public static bool HasPath(this NodeDocument node) => node.Rest.ContainsKey(Progress);

    // Only the two local position channels may be driven. A second time track on
    // either channel would look editable but its output would be overwritten.
    public static void Validate(AnimationDocument d)
    {
        var nodes = d.Nodes.Where(HasPath).Select(n => n.Id).ToHashSet();
        if (d.Rules.Count != nodes.Count * 2 || d.Rules.Any(r =>
            r.Kind != RuleKind.DrivenKey || !nodes.Contains(r.Target.Node) || !IsAxis(r.Target.Property)
            || r.Source != new ChannelRef(r.Target.Node, Progress) ||
            r.Mapping is not { Before: InfinityMode.Hold, After: InfinityMode.Hold, Keys.Count: > 0 } curve ||
            curve.Keys.Any(k => k.Input < 0 || k.Input > 100)) ||
            d.Rules.Select(r => r.Target).Distinct().Count() != d.Rules.Count)
            throw new InvalidDataException("모션 경로의 진행률과 두 위치 곡선을 확인하세요.");
        foreach (string id in nodes)
        {
            if (Axes.Any(p => d.Track(id, p) != null))
                throw new InvalidOperationException("경로와 위치 시간 키를 함께 사용할 수 없습니다.");
            if (d.Track(id, Progress)?.Curve is not { Keys.Count: >= 2 })
                throw new InvalidOperationException("진행률 키를 두 개 이상 유지하거나 경로를 해제하세요.");
        }
    }

    public static void Convert(AnimationDocument d, string id)
    {
        var node = d.Nodes.Single(n => n.Id == id);
        if (node.HasPath()) throw new InvalidOperationException("이미 경로를 사용 중입니다.");
        var times = Axes.SelectMany(p => Motion.Keys(d.Track(id, p))).Select(k => k.Time).Distinct().Order().ToArray();
        if (times.Length < 2) throw new InvalidOperationException("서로 다른 두 시각에 위치 키를 먼저 찍으세요.");
        double first = times[0], last = times[^1];
        foreach (var axis in Axes)
        {
            var track = d.Track(id, axis);
            var curve = track?.Curve ?? new CurveDocument { Keys = [new() { Input = first, Value = node.Rest[axis].Number!.Value }] };
            if (curve.Before != InfinityMode.Hold || curve.After != InfinityMode.Hold)
                throw new InvalidOperationException("위치 곡선의 앞뒤 연장을 유지로 바꾼 후 변환하세요.");
            // Change the domain once, including manual slope units. Weights are dimensionless.
            curve.Transform(curve.Keys.Select(k => k.Id), pivotInput: first, inputScale: 100 / (last - first), inputOffset: -first);
            foreach (var key in curve.Keys) key.Input = Math.Clamp(key.Input, 0, 100);
            if (track != null) d.Clips[0].Tracks.Remove(track);
            d.Rules.Add(new() { Kind = RuleKind.DrivenKey, Source = new(id, Progress), Target = new(id, axis), Mapping = curve });
        }
        node.Rest.Add(Progress, 0);
        d.Clips[0].Tracks.Add(new() { Channel = new(id, Progress), Curve = new() { Keys =
            [new() { Input = first, Value = 0 }, new() { Input = last, Value = 100 }] } });
    }

    public static void SetPace(CurveDocument curve, Pace pace)
    {
        var keys = curve.Keys.OrderBy(k => k.Input).ToArray();
        for (int i = 1; i < keys.Length; ++i)
        {
            var a = keys[i - 1];
            var b = keys[i];
            double slope = ((double)b.Value - a.Value) / (b.Input - a.Input);
            a.Interpolation = pace == Pace.Linear ? Interpolation.Linear : Interpolation.Cubic;
            a.Linked = b.Linked = false;
            a.SetHandle(Handle.Out, pace switch { Pace.Decelerate => 2 * slope, Pace.Linear => slope, _ => 0 }, 1d / 3);
            b.SetHandle(Handle.In, pace switch { Pace.Accelerate => 2 * slope, Pace.Linear => slope, _ => 0 }, 1d / 3);
        }
    }

    public static void SetPoint(AnimationDocument d, string id, string axis, float progress, float value)
    {
        var curve = d.Rules.Single(r => r.Target == new ChannelRef(id, axis)).Mapping!;
        // The runtime driver uses float thresholds. Reuse the original key even at a rounded boundary.
        var input = Math.Clamp(progress, 0, 100);
        var key = curve.Keys.Find(k => (float)k.Input == input);
        if (key == null)
        {
            if (input > curve.Keys.Min(k => k.Input) && input < curve.Keys.Max(k => k.Input))
                key = curve.InsertPreserving(input);
            else
            {
                key = new() { Input = input, Interpolation = Interpolation.Cubic, InMode = TangentMode.Clamped, OutMode = TangentMode.Clamped };
                curve.Keys.Add(key);
                curve.Keys.Sort((a, b) => a.Input.CompareTo(b.Input));
            }
        }
        key.Value = value;
    }

    // Unique editable IDs are required for each duplicate and each placement in a compiled timeline.
    public static void CopyRules(AnimationDocument source, AnimationDocument dest, string from, string to)
    {
        foreach (var rule in source.Rules.Where(r => r.Target.Node == from).ToArray())
        {
            var shape = rule.Mapping!.Keys.Select(KeyEdits.Copy).ToList();
            foreach (var k in shape) k.Id = Guid.NewGuid().ToString("N");
            dest.Rules.Add(new() { Kind = RuleKind.DrivenKey, Source = new(to, Progress),
                Target = new(to, rule.Target.Property), Mapping = new() { Keys = shape } });
        }
    }
}

internal sealed partial class Session
{
    public void EditPath(Pace pace)
    {
        RequireWritable();
        if (Multi) throw new InvalidOperationException("경로를 편집할 대상 한 개를 선택하세요.");
        Edit(d =>
        {
            if (!Selected.HasPath()) MotionPath.Convert(d, NodeId);
            MotionPath.SetPace(d.Track(NodeId, MotionPath.Progress)!.Curve!, pace);
        });
        SelectChannel(MotionPath.Progress, false);
    }

    public float[] PathPoints() => Document.Rules.Where(r => r.Target.Node == NodeId)
        .SelectMany(r => r.Mapping!.Keys).Select(k => (float)k.Input).Distinct().Order().ToArray();

    public void EditPoint(float progress, float? x, float? y)
    {
        RequireWritable();
        if (Multi || !Selected.HasPath() || !(progress >= 0 && progress <= 100))
            throw new InvalidOperationException("경로가 있는 대상 한 개와 0~100% 지점을 선택하세요.");
        Edit(d =>
        {
            if (x.HasValue) MotionPath.SetPoint(d, NodeId, "position.x", progress, x.Value);
            if (y.HasValue) MotionPath.SetPoint(d, NodeId, "position.y", progress, y.Value);
            if (x.HasValue || y.HasValue) return;
            if (progress is 0 or 100) throw new InvalidOperationException("경로의 양 끝점은 유지하세요.");
            foreach (var r in d.Rules.Where(r => r.Target.Node == NodeId))
            {
                var keys = r.Mapping!.Keys;
                keys.RemoveAll(k => (float)k.Input == progress);
                if (keys.Count == 0) throw new InvalidOperationException("축에 지점이 하나 이상 필요합니다.");
            }
        });
    }

    public void BakePath()
    {
        RequireWritable();
        if (Multi || !Selected.HasPath()) throw new InvalidOperationException("경로가 있는 대상 한 개를 선택하세요.");
        var track = Document.Track(NodeId, MotionPath.Progress)!;
        double start = track.Curve!.Keys.Min(k => k.Input), end = track.Curve.Keys.Max(k => k.Input);
        if (track.Curve.Before != InfinityMode.Hold || track.Curve.After != InfinityMode.Hold)
            (start, end) = (0, Duration);
        if ((end - start) * Fps > 10000) throw new InvalidOperationException("베이크는 한 번에 10,000프레임까지 가능합니다.");
        var times = Enumerable.Range((int)Math.Ceiling(start * Fps), Math.Max(0, (int)Math.Floor(end * Fps) - (int)Math.Ceiling(start * Fps) + 1))
            .Select(i => Document.Seconds(i)).Concat(track.Curve.Keys.Select(k => k.Input)).Append(start).Append(end).Distinct().Order().ToArray();
        var frame = player.Asset.Rig.CreateFrame();
        Edit(d =>
        {
            var axes = d.Rules.Where(r => r.Target.Node == NodeId).Select(r => new TrackDocument { Channel = r.Target, Curve = new() }).ToArray();
            foreach (double time in times)
            {
                // The same frame can arrive as an exact key and as a rounded frame quotient.
                if (axes[0].Curve!.Keys.LastOrDefault() is { } last && Motion.Same(last.Input, time)) continue;
                player.Asset.Evaluate(time, frame);
                foreach (var axis in axes)
                    axis.Curve!.Keys.Add(new() { Input = time, Value = frame.Pose[new(NodeId, axis.Channel.Property)].Number });
            }
            d.Rules.RemoveAll(r => r.Target.Node == NodeId);
            d.Nodes.Single(n => n.Id == NodeId).Rest.Remove(MotionPath.Progress);
            d.Clips[0].Tracks.RemoveAll(t => t.Channel == track.Channel);
            d.Clips[0].Tracks.AddRange(axes);
        });
        SelectChannel("position.x", false);
    }
}
