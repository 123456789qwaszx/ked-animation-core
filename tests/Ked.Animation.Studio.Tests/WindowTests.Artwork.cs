using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using NUnit.Framework;

namespace Ked.Animation.Studio.Tests;

public sealed partial class WindowTests
{
    [Test]
    public void ClickingOneKeyAfterSelectingThePoseNarrowsTheNextRetime()
    {
        using var editor = new Editor();
        var s = editor.Session;
        var strip = editor.Find<Timeline>("Timeline");
        Point At(string row) => strip.TranslatePoint(strip.At(.8, strip.RowY(row)), editor.Window)!.Value;
        editor.Drag(At(""), At(""));
        Assert.That(s.Selection.Count, Is.EqualTo(4));
        editor.Drag(At("position.y"), At("position.y"));
        Assert.That(s.Selection.Count, Is.EqualTo(1));
        editor.Click("+1 f");
        editor.Click("+1 f");
        Assert.That(s.Keys().Single(k => Motion.Same(k.Time, 26d / 30)).Property, Is.EqualTo("position.y"));
        Assert.That(s.Keys().Count(k => Motion.Same(k.Time, .8)), Is.EqualTo(3));
    }
}
