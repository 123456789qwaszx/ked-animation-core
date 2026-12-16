namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public const string RelayTitle = "연쇄 반격";

    public static Session Relay()
    {
        using var basis = Composite(sequence: true);
        var (d, bank, data) = MotionFile.Read(MotionFile.Save(basis.Document, basis.Pictures, basis.Data));
        var pair = data!.Arrangement!;
        var preset = new EffectPreset(Guid.NewGuid().ToString("N"), "새벽 잔광",
            [new("tint", "#86B8FF", .64f), new("flash", "#FF91CF", .26f)]);
        var group = new Subcomposition(Guid.NewGuid().ToString("N"), "이중 반격",
        [
            pair.Shots[0] with { Start = 0, Length = 48, X = -106, Y = 142 },
            pair.Shots[1] with { Start = 6, Length = 48, X = 106, Y = -142 }
        ]);
        data.Compositions.Add(group);
        data.Presets.Add(preset);
        var first = group.Instance(0) with { Name = "선제 공격", TrimIn = 4, TrimOut = 4, Length = 46 };
        var second = group.Instance(52) with { Name = "반격", Y = -20 };
        data.Arrangement = pair with
        {
            Shots = [
                first with { Bands = [new(preset.Id, 12, 24, 4, 10, .65f)] },
                second with { Bands = [new(preset.Id, 14, 26, 4, 14, 1.25f)] }
            ],
            Screen = new(46, 58, pair.Screen!.After, pair.Screen.Before)
        };
        var session = new Session(d, bank, data: data);
        session.Seek(d.Seconds(18));
        return session;
    }
}
