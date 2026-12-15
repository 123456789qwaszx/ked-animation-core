using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal sealed partial class Session
{
    public bool Arranging { get; private set; }
    private string? shotId;
    public Shot CurrentShot => Data.Arrangement!.Shots.Single(s => s.Id == shotId);
    public string ShotPicture => Player.Frame.Pose[new(CurrentShot.Target(Data.Arrangement!.Slot), "sprite")].Token;
    public double SourceTime => Arranging ? CurrentShot.Timing(Document).ToSource(Time) : Time;

    public void SelectShot(string id)
    {
        if (!Arranging || !Data.Arrangement!.Shots.Any(s => s.Id == id))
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
        Commit((_, data) => data.Arrangement = data.Arrangement!.Replace(shot), Capture());
    }

    public void ShowSource()
    {
        if (!Arranging) return;
        SwitchView(false, SourceTime);
    }

    public void ShowArrangement()
    {
        if (Arranging) return;
        if (Data.Arrangement == null) throw new InvalidOperationException("배치를 먼저 만드세요.");
        SwitchView(true, CurrentShot.Timing(Document).ToHost(Time));
    }

    private void SwitchView(bool arrange, double time)
    {
        CancelPreview();
        var view = BuildView(Document, Data, arrange, time);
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
    private (TimelinePlayer Player, SceneLayout Layout) BuildView(AnimationDocument d, StudioData meta, bool arrange, double time)
    {
        var asset = d.Compile(preview: true);
        var layout = meta.Validate(d, asset);
        if (meta.Arrangement is { } pair)
        {
            foreach (var shot in pair.Shots)
                if (shot.Picture is { } id && id != Motion.Solid && !Pictures.Ids.Contains(id))
                    throw new InvalidDataException("배치 그림이 없습니다. " + shot.Name);
            var view = ArrangementCompiler.Build(d, meta, pair);
            if (arrange) (asset, layout) = (view.Asset, view.Layout);
        }
        var clock = new TimelinePlayer(asset);
        clock.Seek(time);
        return (clock, layout);
    }
}
