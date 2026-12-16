namespace Ked.Animation.Studio;

// The untrimmed clock defines the retime. Start and End delimit the visible window on it.
internal readonly record struct ShotTime(Shot Shot, int Fps, double SourceDuration)
{
    public const int Period = 12;
    public double Start => (double)Shot.Start / Fps;
    public double Length => (double)Shot.Length / Fps;
    public double End => Start + Length;
    public double Origin => Start - (double)Shot.TrimIn / Fps;
    public double Finish => End + (double)Shot.TrimOut / Fps;
    public double Entry => (double)Shot.Entry / Fps;
    public double Exit => (double)Shot.Exit / Fps;
    private double Ratio => Shot.Uniform ? (double)Shot.FullLength / Fps / SourceDuration : 1;
    public double Hold => Origin + Entry * Ratio;
    public double Leave => Finish - Exit * Ratio;
    private double SourceMiddle => SourceDuration - Entry - Exit;

    public double ToSource(double host)
    {
        double t = Math.Clamp(host, Start, End);
        if (t >= Leave - 1e-10) return SourceDuration - (Finish - t) / Ratio;
        if (t <= Hold) return (t - Origin) / Ratio;
        return Entry + (t - Hold) * SourceMiddle / (Leave - Hold);
    }

    private double Project(double source)
    {
        if (source <= Entry) return Origin + source * Ratio;
        if (source >= SourceDuration - Exit) return Finish - (SourceDuration - source) * Ratio;
        return Hold + (source - Entry) * (Leave - Hold) / SourceMiddle;
    }

    public double ToHost(double source) => Math.Clamp(Project(source), Start, End);
    public bool Includes(double source)
    {
        // A trim removes the first discarded frame. An uncut clip can still carry its natural end event.
        double at = Project(source);
        return at >= Start - 1e-10 && (Shot.TrimOut == 0 ? at <= End + 1e-10 : at < End - 1e-10);
    }

    public double? CycleSource(double host)
    {
        if (Shot.Cycle == null || host < Start || host >= End || host < Hold - 1e-10 || host >= Leave - 1e-10) return null;
        double phase = (host - Hold) * Fps;
        return Entry + Math.Max(0, phase - Math.Floor((phase + 1e-8) / Period) * Period) / Fps;
    }
}

internal sealed partial class Session
{
    // Stretch the complete source clip, including stepped images and hand-shaped slopes.
    public void ScaleDuration(int frames)
    {
        RequireSource();
        if (frames < 1 || frames > Fps * 3600) throw new InvalidDataException("1프레임에서 1시간 사이로 입력하세요.");
        if (Document.Clips[0].Tracks.Any(t => Locked.Contains(t.Channel.Node)) ||
            Data.Adjustments.Any(a => a.Tracks.Count > 0 && (a.Locked || a.Tracks.Any(t => Locked.Contains(t.Channel.Node)))))
            throw new InvalidOperationException("트랙이 있는 레이어의 잠금을 먼저 해제하세요.");
        double duration = Document.Seconds(frames);
        double scale = duration / Duration;
        Commit((d, meta) =>
        {
            var clip = d.Clips[0];
            foreach (var track in clip.Tracks.Concat(meta.Adjustments.SelectMany(a => a.Tracks)))
            {
                if (track.Curve is { } curve)
                    curve.Transform(curve.Keys.Select(k => k.Id), inputScale: scale);
                foreach (var key in track.Keys) key.Time *= scale;
            }
            foreach (var marker in clip.Markers) marker.Time = marker.Name == "end" ? duration : marker.Time * scale;
            clip.Duration = duration;
        }, Capture() with { Time = Time * scale });
    }
}
