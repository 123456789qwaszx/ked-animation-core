using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal static partial class Demo
{
    public const string AccentTitle = "별빛 반동";

    public static Session Accent()
    {
        var (d, bank, data) = JumpScene();
        d.Clips[0].Name = AccentTitle;
        var fox = d.Nodes[0];
        var left = d.Nodes[1];
        var right = d.Nodes[2];
        var accent = new ChannelRef(fox.Id, "user.강조");
        fox.Rest[accent.Property] = 0;
        foreach (var (frame, value) in new[] { (0, 0f), (18, 1f), (36, 0f) })
            Motion.Set(d, fox.Id, accent.Property, d.Seconds(frame), value, true);
        data.SetMix(d, fox.Id, new() { Stack = [new("flash", "#FFE4B4")] });
        d.Rules.Add(new()
        {
            Kind = RuleKind.DrivenKey, Source = accent, Target = new(fox.Id, "fx.flash"),
            Mapping = new() { Keys = [new() { Input = 0, Value = 0 }, new() { Input = .8, Value = 0 }, new() { Input = 1, Value = .35f }] }
        });
        var scale = new ChannelRef(left.Id, "scale.x");
        d.Rules.Add(new()
        {
            Kind = RuleKind.DrivenKey, Source = accent, Target = scale,
            Mapping = new() { Keys = [new() { Input = 0, Value = .6f }, new() { Input = .5, Value = .95f }, new() { Input = 1, Value = 2 }] }
        });
        d.Rules.Add(new() { Kind = RuleKind.Limit, Target = scale, Minimum = .5, Maximum = 1.8 });
        foreach (var target in new[] { new ChannelRef(left.Id, "scale.y"), new(right.Id, "scale.x"), new(right.Id, "scale.y") })
            d.Rules.Add(new() { Kind = RuleKind.Follow, Source = scale, Target = target });

        Correction Layer(string name, MixMode mode, double weight, float value)
        {
            var layer = new Correction(Guid.NewGuid().ToString("N"), name, mode, weight);
            var view = new AnimationDocument { Nodes = d.Nodes, Clips = [layer.Clip(d.Clips[0].Duration)] };
            foreach (var f in new[] { 0, 9, 18, 30, 36 })
            {
                float neutral = mode == MixMode.Add ? 0 : d.Track(fox.Id, "rotation.z")!.Curve!.Build().Evaluate(d.Seconds(f));
                Motion.Set(view, fox.Id, "rotation.z", d.Seconds(f), f == 18 ? value : neutral, true);
            }
            return layer;
        }
        data.Adjustments = [Layer("기울기", MixMode.Add, .75, 48), Layer("반동", MixMode.Override, .5, -16)];
        var s = new Session(d, bank, data: data) { Property = "rotation.z" };
        s.PickCorrection(data.Adjustments[0].Id);
        s.Seek(d.Seconds(18));
        return s;
    }
}
