using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;
using SkiaSharp;
using System.Diagnostics;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    // Use the same pointer and full rendered-window path in the short regression and the timed run.
    private static Session LoadScene()
    {
        var bank = new PictureBank();
        var d = Motion.New();
        d.Nodes.Clear();
        for (int i = 0; i < 100; ++i)
        {
            string? sprite = null;
            if (i < 50)
            {
                using var bitmap = new SKBitmap(256, 256);
                using var c = new SKCanvas(bitmap);
                c.Clear(new SKColor((byte)(24 + i * 3), 182, 218));
                using var png = bitmap.Encode(SKEncodedImageFormat.Png, 90);
                sprite = bank.Add(png.ToArray());
            }
            var node = Motion.Node("Layer " + i, sprite, 126, 112);
            if (i is >= 50 and < 55) node.Rest["mask"] = 1;
            d.Nodes.Add(node);
            for (int k = 0; k < 10; k++)
            {
                double at = d.Seconds(10 * k);
                void Set(string key, float value) => Motion.Set(d, node.Id, key, at, value, true);
                Set("position.x", (i % 10 - 4) * 138 + k * 3);
                Set("position.y", (2 - i / 10 % 5) * 137 + k);
                Set("rotation.z", k * 2);
                Set("scale.x", 1 - k * .01f);
                Set("scale.y", 1 - k * .01f);
            }
        }
        var data = StudioData.Import(d);
        for (int i = 0; i < 5; i++) data.Links[d.Nodes[i].Id] = new("", d.Nodes[i + 50].Id);
        data.Guides[d.Nodes[24].Id] = new(Symbol.Circle, 24, "#62FFFF");
        var s = new Session(d, bank, data: data);
        for (int i = 15; i <= 24; ++i) s.Select(d.Nodes[i].Id, i > 15);
        Assert.That(d.Clips.Single().Tracks.Sum(t => t.Curve!.Keys.Count), Is.EqualTo(5000));
        return s;
    }

    [Test]
    public void RenderPointerEditsWithFiveThousandKeys()
    {
        using var editor = new Editor();
        var w = editor.Window;
        w.Height = 900;
        w.Switch(LoadScene(), "5,000 keys");
        var s = w.Session;
        bool timed = Environment.GetEnvironmentVariable("KED_BENCHMARK") == "full";
        var trace = new List<string> { "task,run,index,elapsed_ms" };
        var log = new List<string> { "task,run,samples,p95_ms,max_ms,over_100_ms,missed_updates" };
        var sheet = editor.Find<Timeline>("Timeline");
        var stage = editor.Find<Stage>("Stage");
        var tween = editor.Find<TweenStrip>("Tween");
        foreach (string task in new[] { "scrub", "control", "tween" })
        {
            s.Seek(1.5);
            w.Refresh();
            editor.Draw();
            var pivot = s.Pivot(s.NodeId);
            double scale = Math.Min((stage.Bounds.Width - 36) / 1600, (stage.Bounds.Height - 28) / 900);
            var origin = new Point(stage.Bounds.Width / 2 + pivot.X * scale, stage.Bounds.Height / 2 - pivot.Y * scale);
            Point At(int i) => task switch
            {
                "scrub" => sheet.TranslatePoint(sheet.At((2 + i % 86) / 30d, 8), w)!.Value,
                "control" => stage.TranslatePoint(origin + new Vector(i == 0 ? 0 : 4 + i % 40, 0), w)!.Value,
                _ => tween.TranslatePoint(tween.At(.1 + (i % 40) * .02), w)!.Value
            };
            w.MouseMove(At(0));
            w.MouseDown(At(0), MouseButton.Left);
            editor.Draw();
            Assert.That(s.SelectedIds, Has.Count.EqualTo(10));
            int i = 0;
            void Measure(int run, int seconds)
            {
                var times = new List<double>();
                int missed = 0;
                var stopwatch = Stopwatch.StartNew();
                do
                {
                    var point = At(++i);
                    double previous = task == "scrub" ? s.Time : s.Number("position.x");
                    long render = stage.RenderCount;
                    long start = Stopwatch.GetTimestamp();
                    w.MouseMove(point, RawInputModifiers.LeftMouseButton);
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    // Frame readback is diagnostic work outside the input-to-render interval.
                    using var image = w.GetLastRenderedFrame();
                    Assert.That(image, Is.Not.Null);
                    if (stage.RenderCount == render || (task == "scrub" ? s.Time : s.Number("position.x")) == previous) ++missed;
                } while (timed ? stopwatch.Elapsed.TotalSeconds < seconds : times.Count < 7);
                if (run == 0) return;
                for (int j = 0; j < times.Count; j++)
                    trace.Add(FormattableString.Invariant($"{task},{run},{j},{times[j]:F4}"));
                times.Sort();
                double p95 = times[(int)Math.Ceiling(times.Count * .95) - 1];
                log.Add(FormattableString.Invariant($"{task},{run},{times.Count},{p95:F3},{times[^1]:F3},{times.Count(t => t > 100)},{missed}"));
                TestContext.WriteLine(log[^1]);
                Assert.That(missed, Is.Zero, task);
            }
            if (timed) Measure(0, 5);
            for (int run = 1; run <= (timed ? 3 : 1); run++) Measure(run, 30);
            w.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            w.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            w.MouseUp(At(i), MouseButton.Left);
            Assert.That(s.Dirty || s.Previewing, Is.False);
        }
        if (editor.Output != null && timed)
            File.WriteAllLines(Path.Combine(editor.Output, "timings.csv"), trace);
        if (editor.Output != null)
            File.WriteAllLines(Path.Combine(editor.Output, timed ? "response.csv" : "smoke.csv"), log);
    }
}
