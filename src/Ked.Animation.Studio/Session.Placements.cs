using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed partial class Session
{
    public bool Arranging { get; private set; }
    private string? shotId;
    private int? cycleIndex;
    public Shot CurrentShot => Plan.Shots.Single(s => s.Id == shotId);
    public string ShotPicture => CurrentShot.Picture ?? Player.Frame.Pose[new(CurrentShot.Target(Data.Arrangement!.Slot), "sprite")].Token;
    public double SourceTime => !Arranging ? Time : CurrentShot.CompositionId == null
        ? CurrentShot.Timing(Document).ToSource(Time)
        : (Math.Clamp(Time * Fps, CurrentShot.Start, CurrentShot.End) - CurrentShot.Start + CurrentShot.TrimIn) / Fps;

    public void SelectShot(string id)
    {
        if (!Arranging || !Plan.Shots.Any(s => s.Id == id))
            throw new InvalidOperationException("이 문서에 없는 배치입니다.");
        shotId = id;
    }

    public void CreatePair()
    {
        RequireSource();
        if (Data.Arrangement != null) throw new InvalidOperationException("이미 배치가 있습니다.");
        if (!Selected.Rest.ContainsKey("sprite")) throw new InvalidOperationException("배치마다 교체할 그림을 먼저 선택하세요.");
        int length = (int)Math.Round(Duration * Fps);
        var a = Shot.Create("배치 A", length);
        var b = Shot.Create("배치 B", length, length);
        Commit((d, data) => data.Arrangement = new(d.Clips[0].Id, NodeId, [a, b]),
            Capture() with { Arranging = true, ShotId = a.Id });
    }

    public void UpdateShot(Shot shot)
    {
        if (!Arranging || shot.Id != shotId) throw new InvalidOperationException("현재 배치만 변경할 수 있습니다.");
        Commit((_, data) => data.ChangeScope(shotPath, a => a.Edit(CurrentShot, shot, Ripple)), Capture());
    }

    public void DuplicateShot()
    {
        if (!Arranging) throw new InvalidOperationException("배치 보기에서 복제하세요.");
        var shot = CurrentShot;
        var copy = shot with { Id = Guid.NewGuid().ToString("N"), Name = shot.Name + " 복사본", Start = shot.Start + shot.Length };
        AppendShot(copy);
    }

    public void RemoveShot()
    {
        if (!Arranging || Plan.Shots.Length <= 1) throw new InvalidOperationException("배치를 하나 이상 유지하세요.");
        var next = Plan.Shots.First(s => s.Id != shotId);
        Commit((_, data) => data.ChangeScope(shotPath, a => a.Edit(CurrentShot, null, Ripple)), Capture() with { ShotId = next.Id });
    }

    public void MoveLane(int by)
    {
        if (!Arranging) throw new InvalidOperationException("배치 보기에서 순서를 변경하세요.");
        Commit((_, data) =>
        {
            var lanes = data.Scope(shotPath).Shots;
            int i = Array.FindIndex(lanes, s => s.Id == shotId);
            if (i + by >= 0 && i + by < lanes.Length) (lanes[i], lanes[i + by]) = (lanes[i + by], lanes[i]);
        }, Capture());
    }

    public void SetScreen(ScreenEdit? value)
    {
        if (!Arranging || Nested) throw new InvalidOperationException("최상위 배치에서 화면을 변경하세요.");
        Commit((_, data) => data.Arrangement = data.Arrangement! with { Screen = value }, Capture());
    }

    public void SetPlate(bool after, string hash, string path)
    {
        if (!Arranging || Nested || Data.Arrangement?.Screen is not { } screen) throw new InvalidOperationException("화면 트랙을 추가하세요.");
        string id = "art-" + Guid.NewGuid().ToString("N");
        Commit((_, data) =>
        {
            data.Art.Add(id, Artwork.Original(Pictures, hash, path));
            var updated = after ? screen with { After = id } : screen with { Before = id };
            data.Arrangement = data.Arrangement! with { Screen = updated };
        }, Capture());
    }

    public IEnumerable<(string Name, double Frame)> Markers(Shot shot)
    {
        foreach (var piece in Data.Project(shot))
        {
            if (piece.Shot.CompositionId != null) continue;
            var t = piece.Shot.Timing(Document);
            foreach (var m in Document.Clips[0].Markers)
                if (m.Name != "end" && t.Includes(m.Time)) yield return (m.Name, t.ToHost(m.Time) * Fps);
        }
    }

    // The same phase can occur several times. Keep the chosen occurrence when returning from its curve.
    public void OpenCycle()
    {
        if (!Arranging || CurrentShot.Cycle is not { } channel) throw new InvalidOperationException("반복할 채널을 선택하세요.");
        var t = CurrentShot.Timing(Document);
        if (t.CycleSource(Time) is not { } phase) throw new InvalidOperationException("배치의 유지 구간으로 이동하세요.");
        int index = (int)Math.Floor(((Time - t.Hold) * Fps + 1e-8) / ShotTime.Period);
        SwitchView(false, phase);
        PickCorrection(null);
        cycleIndex = index;
        Select(channel.Node);
        ActivateProperty(channel.Property);
    }

    public void ShowSource()
    {
        if (!Arranging) return;
        if (CurrentShot.CompositionId != null) { EnterComposition(); return; }
        SwitchView(false, SourceTime);
        cycleIndex = null;
    }

    public void ShowArrangement()
    {
        if (Arranging) return;
        if (Data.Arrangement == null) throw new InvalidOperationException("배치를 먼저 만드세요.");
        var t = CurrentShot.Timing(Document);
        double at = t.ToHost(Time);
        if (cycleIndex is { } index && CurrentShot.Cycle is { } cycle && NodeId == cycle.Node &&
            Property == cycle.Property && Time >= t.Entry && Time < t.Entry + Document.Seconds(ShotTime.Period))
        {
            double candidate = t.Hold + Document.Seconds(index * ShotTime.Period) + (Time - t.Entry);
            if (candidate >= t.Start - 1e-10 && candidate < Math.Min(t.Leave, t.End) - 1e-10) at = candidate;
        }
        SwitchView(true, at);
        cycleIndex = null;
    }

    private void SwitchView(bool arrange, double time, string[]? path = null)
    {
        CancelPreview();
        var view = BuildView(Document, Data, arrange, time, path ?? shotPath);
        shotPath = path ?? shotPath;
        player = view.Player;
        Layout = view.Layout;
        Arranging = arrange;
        In = 0;
        Out = Duration;
    }

    private void RequireSource()
    {
        if (Arranging) throw new InvalidOperationException("공통 키를 변경하려면 원본 편집을 여세요.");
    }

    // Build and validate before touching history. Failed edits must preserve the current clock and redo branch.
    private (TimelinePlayer Player, SceneLayout Layout) BuildView(AnimationDocument d, StudioData meta, bool arrange, double time, string[]? path = null)
    {
        var asset = meta.CompileSource(d);
        var layout = meta.Validate(d, asset);
        MotionFile.ValidatePictures(d, Pictures, meta);
        if (meta.Arrangement is { } pair)
        {
            var view = ArrangementCompiler.Build(d, meta, pair, Pictures);
            if (arrange && path is { Length: > 0 }) view = ArrangementCompiler.Build(d, meta, meta.Scope(path), Pictures);
            if (arrange) (asset, layout) = (view.Asset, view.Layout);
        }
        var clock = new TimelinePlayer(asset);
        clock.Seek(time);
        return (clock, layout);
    }
}
