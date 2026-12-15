using Ked.Animation.Authoring;

namespace Ked.Animation.Studio;

internal static class WipeCheck
{
    // Only the Studio diagonal wipe has this convention. It is not a test of final screen coverage.
    public static string? Inspect(AnimationDocument d)
    {
        var clip = d.Clips[0];
        var events = clip.Markers.Where(m => m.Name is "covered" or "release").OrderBy(m => m.Time).ToArray();
        if (events.Length == 0) return null;
        var wipes = d.Nodes.Where(n => n.Rest.ContainsKey("shader.wipe")).ToArray();
        if (wipes.Length != 1) return "가림 마커와 연결할 와이프를 하나로 정할 수 없습니다. 전환 시각을 확인하세요.";
        var wipe = wipes[0];
        var curve = d.Track(wipe.Id, "shader.wipe")?.Curve?.Build();
        double Value(double t) => curve?.Evaluate(t) ?? wipe.Rest["shader.wipe"].Number!.Value;
        for (int i = 0; i < events.Length; i += 2)
        {
            var start = events[i].Time;
            if (i + 1 >= events.Length || events[i].Name != "covered" || events[i + 1].Name != "release"
                || events[i + 1].Time <= start) return "covered 다음에 release 마커를 지정하세요.";
            var end = events[i + 1].Time;
            var samples = new SortedSet<double> { start, end };
            if (curve != null)
            {
                foreach (var k in curve.Keys)
                    if (k.Input > start && k.Input < end) samples.Add(k.Input);
            }
            var times = samples.ToArray();
            for (int j = 0; j < times.Length; j++)
            {
                var time = times[j];
                if (Value(time) < .99999) return $"가림 부족   {time * d.FramesPerSecond:0.##} f   ·   와이프 {Value(time):0.####}   ·   covered와 release를 확인하세요.";
                if (j == 0) continue;
                var left = times[j - 1];
                for (int k = 1; k < 16; k++)
                {
                    double u = left + (time - left) * k / 16;
                    if (Value(u) < .99999) return $"가림 구간 안에서 와이프가 열립니다.   {u * d.FramesPerSecond:0.##} f";
                }
            }
        }
        return null;
    }
}
