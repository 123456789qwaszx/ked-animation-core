using Ked.Animation.Authoring;
using Ked.Animation.Core;

namespace Ked.Animation.Studio;

internal enum TweenMode { Between, Push, Relax, Neighbor, Default, Hold }

internal sealed partial class Session
{
    public static bool Continuous(string channel) => channel is not ("drawOrder" or "mask" or "sprite");

    // Values are built once from the committed animation, so successive slider samples cannot accumulate.
    public Action<AnimationDocument> Tween(TweenMode mode, double amount, bool common)
    {
        RequireAllWritable();
        if (!double.IsFinite(amount) || amount < -1 || amount > 2) throw new ArgumentOutOfRangeException(nameof(amount));
        var tracks = KeyDocument.Clips[0].Tracks.Where(t => Includes(t.Channel.Node) && ActiveChannels.Contains(t.Channel.Property)
            && Continuous(t.Channel.Property) && t.Curve != null).ToArray();
        var shared = tracks.SelectMany(Motion.Keys).Select(k => k.Time).ToArray();
        var values = new List<(ChannelRef channel, float value)>();
        foreach (var track in tracks)
        {
            var times = common ? shared : Motion.Keys(track).Select(k => k.Time);
            double a = times.Where(t => t < Time - 1e-8).DefaultIfEmpty(double.NaN).Max();
            double b = times.Where(t => t > Time + 1e-8).DefaultIfEmpty(double.NaN).Min();
            var ch = track.Channel;
            if (mode != TweenMode.Default && (double.IsNaN(a) || mode != TweenMode.Hold && double.IsNaN(b))) continue;
            var curve = player.Asset[AdjustmentId ?? Document.Clips[0].Id][new(ch.Node, ch.Property)].Curve!;
            double current = curve.Evaluate(Time);
            double left = double.IsNaN(a) ? current : curve.Evaluate(a);
            double right = double.IsNaN(b) ? current : curve.Evaluate(b);
            double target = mode switch
            {
                TweenMode.Between => left + (right - left) * amount,
                TweenMode.Hold => left,
                TweenMode.Default => current + ((AdjustmentId != null ? Neutral(ch, Time) : Document.Nodes.Single(n => n.Id == ch.Node).Rest[ch.Property].Number!.Value) - current) * amount,
                TweenMode.Neighbor => current + ((amount < 0 ? left : right) - current) * Math.Abs(amount),
                _ => current + (current - (left + (right - left) * (Time - a) / (b - a))) * amount * (mode == TweenMode.Push ? 1 : -1)
            };
            if (!double.IsFinite(target) || Math.Abs(target) > float.MaxValue) throw new InvalidOperationException("계산 범위를 벗어났습니다.");
            values.Add((ch, (float)target));
        }
        if (values.Count == 0) throw new InvalidOperationException("앞뒤에 키가 있는 숫자 채널을 선택하세요.");
        return d =>
        {
            foreach (var (channel, value) in values)
                Motion.Set(d, channel.Node, channel.Property, Time, value, true);
        };
    }
}
