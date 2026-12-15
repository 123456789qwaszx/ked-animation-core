using System.Text.Json.Serialization;
using Ked.Animation.Authoring;
using Ked.Animation.Core;
using Ked.Animation.Presentation;

namespace Ked.Animation.Studio;

internal enum ScreenMode { Cover, Flash, Tint }

internal sealed record ScreenEdit(int Start, int Cut, string Before = "", string After = "",
    ScreenMode Mode = ScreenMode.Cover, bool Linked = true, string Color = "#352B60", float Strength = .65f)
{
    public const int Length = 24, Covered = 8, Release = 16;
    public const string Stage = "screen.stage", Plate = "screen.plate", Cover = "screen.cover", Swap = "screen.swap";

    [JsonIgnore]
    public string? Warning => Mode == ScreenMode.Cover && (Cut < Start + Covered || Cut >= Start + Release)
        ? $"교체 {Cut}f가 가림 범위를 벗어났습니다. {Start + Covered}~{Start + Release - 1}f 안에 두세요." : null;

    public ScreenEdit Move(int start) => this with { Start = start, Cut = Linked ? checked(Cut + (start - Start)) : Cut };

    public void Validate(AnimationDocument d)
    {
        int limit = 3600 * d.FramesPerSecond;
        if (!Enum.IsDefined(Mode) || Start < 0 || Start > limit - Length || Cut < 0 || Cut > limit ||
            Before == null || After == null || Before == Motion.Solid || After == Motion.Solid ||
            Color is not { Length: 7 } || Color[0] != '#' || !Color.Skip(1).All(Uri.IsHexDigit) || !(Strength >= 0 && Strength <= 1))
            throw new InvalidDataException("화면 트랙의 시간, 그림, 색과 강도(0~100%)를 확인하세요.");
        if (d.Clips[0].Markers.Any(m => m.Name == Swap))
            throw new InvalidDataException("screen.swap은 화면 교체 전용 마커입니다.");
    }
}

internal static partial class ArrangementCompiler
{
    // The host can pause on the marker. The persistent side and sprite tracks also
    // reconstruct the covered plate on a silent seek, including after the wipe ends.
    public static ArrangementPreview ScreenOnly(AnimationDocument source, ScreenEdit edit)
    {
        edit.Validate(source);
        if (edit.Warning is { } warning) throw new InvalidDataException(warning);
        if (edit.Mode != ScreenMode.Cover && edit.Before == "")
            throw new InvalidDataException("단일 화면 효과를 따로 내보내려면 A 그림이 필요합니다.");
        var d = new AnimationDocument { FramesPerSecond = source.FramesPerSecond };
        var links = new List<VisualLink>();
        var mix = new List<CompositeLayer>();
        var local = edit with { Start = 0, Cut = edit.Mode == ScreenMode.Cover ? edit.Cut - edit.Start : 12 };
        AddScreen(d, links, mix, local, ScreenEdit.Length);
        return new(d.Compile(), [.. links], [.. mix]);
    }

    private static void AddScreen(AnimationDocument result, List<VisualLink> links,
        List<CompositeLayer> composition, ScreenEdit screen, int sceneEnd)
    {
        bool cover = screen.Mode == ScreenMode.Cover;
        var stage = Motion.Node("화면");
        stage.Id = ScreenEdit.Stage;
        stage.Rest["screen.side"] = 0f;
        var plate = Motion.Node("배경", screen.Before, Motion.Width, Motion.Height);
        plate.Id = ScreenEdit.Plate;
        plate.Rest["drawOrder"] = -1f;
        result.Nodes.AddRange([stage, plate]);
        links.Add(new() { node = stage.Id });
        links.Add(new() { node = plate.Id, group = stage.Id });

        double duration = result.Seconds(Math.Max(screen.Start + ScreenEdit.Length, sceneEnd));
        var clip = new ClipDocument { Id = "screen.edit", Name = "화면", Duration = duration };
        result.Clips.Add(clip);
        result.Layers.Add(new() { Name = "화면", Placements = [new() { ClipId = clip.Id }] });
        void Curve(string node, string key, params (int At, float Value)[] points)
        {
            clip.Tracks.Add(new()
            {
                Channel = new(node, key),
                Curve = new() { Keys = points.Select(p => new EditableKey
                {
                    Input = result.Seconds(screen.Start + p.At), Value = p.Value, Interpolation = Interpolation.Linear
                }).ToList() }
            });
        }
        int rgb = Convert.ToInt32(screen.Color[1..], 16);
        if (!cover)
        {
            string kind = screen.Mode == ScreenMode.Tint ? "tint" : "flash";
            stage.Rest["fx." + kind] = 0f;
            composition.Add(new() { node = stage.Id, effects = [new() { kind = kind, rgb = rgb }] });
            Curve(stage.Id, "fx." + kind, (0, 0), (6, screen.Strength), (ScreenEdit.Length, 0));
            return;
        }

        var veil = Motion.Node("사선 가림", Motion.Solid, Motion.Width, Motion.Height);
        veil.Id = ScreenEdit.Cover;
        veil.Rest["shader.wipe"] = 0f;
        veil.Rest["drawOrder"] = 1f;
        veil.Rest["color.r"] = (rgb >> 16) / 255f;
        veil.Rest["color.g"] = (rgb >> 8 & 255) / 255f;
        veil.Rest["color.b"] = (rgb & 255) / 255f;
        result.Nodes.Add(veil);
        links.Add(new() { node = veil.Id, group = stage.Id });
        Curve(veil.Id, "shader.wipe", (0, 0), (ScreenEdit.Covered, 1), (ScreenEdit.Release, 1), (ScreenEdit.Length, 0));
        // Invalid drafts can be saved and inspected, but never exported.
        double cut = result.Seconds(screen.Cut);
        if (cut > duration) return;
        var side = new TrackDocument { Channel = new(stage.Id, "screen.side"), Curve = new() };
        var picture = new TrackDocument { Channel = new(plate.Id, "sprite") };
        if (cut > 0)
        {
            side.Curve.Keys.Add(new() { Input = 0, Value = 0, Interpolation = Interpolation.Step });
            picture.Keys.Add(new() { Time = 0, Value = screen.Before });
        }
        side.Curve.Keys.Add(new() { Input = cut, Value = 1, Interpolation = Interpolation.Step });
        picture.Keys.Add(new() { Time = cut, Value = screen.After });
        clip.Tracks.AddRange([side, picture]);
        if (screen.Warning == null) clip.Markers.Add(new() { Name = ScreenEdit.Swap, Time = cut, Payload = "B" });
    }
}
