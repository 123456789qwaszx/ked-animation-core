using System;
using Ked.Animation.Authoring;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class CurveEditingTests
{
    [TestCase(Interpolation.Step)]
    [TestCase(Interpolation.Linear)]
    [TestCase(Interpolation.Cubic)]
    public void InsertionPreservesTheWholeCurve(Interpolation mode)
    {
        var curve = new CurveDocument
        {
            Keys = [
            new(){Input=-1,Value=-5,Interpolation=Interpolation.Cubic,OutSlope=-3},
            new(){Input=0,Value=2,Interpolation=mode,OutWeight=.18,InMode=TangentMode.Auto,OutMode=TangentMode.Auto},
            new(){Input=1,Value=4,Interpolation=Interpolation.Cubic,InWeight=.61,InSlope=-4,OutMode=TangentMode.Auto},
            new(){Input=2,Value=1}
        ]
        };
        var old = curve.Build();
        curve.InsertPreserving(.31);
        var split = curve.Build();
        for (int i = -1000; i <= 2000; i++) Near(split.Evaluate(i / 1000d), old.Evaluate(i / 1000d));
        Assert.Throws<ArgumentException>(() => curve.InsertPreserving(.31));
        Assert.That(curve.Keys.Count, Is.EqualTo(5));
    }

    [Test]
    public void ClampedFlattensExtremaAndLinearUsesEachSide()
    {
        var middle = new EditableKey { Input = 1, Value = 4, InMode = TangentMode.Clamped, OutMode = TangentMode.Clamped };
        var curve = new CurveDocument { Keys = [new() { Input = 0, Value = 1 }, middle, new() { Input = 2, Value = 2 }] };
        Near(curve.Build().Keys[1].InSlope, 0);
        middle.InMode = middle.OutMode = TangentMode.Linear;
        Near(curve.Build().Keys[1].InSlope, 3);
        Near(curve.Build().Keys[1].OutSlope, -2);
        curve.Unify(middle.Id, Handle.In);
        Near(curve.Build().Keys[1].OutSlope, 3);
        middle.SetHandle(Handle.Out, 6, .4);
        Near(curve.Build().Keys[1].InSlope, 6);
        middle.Linked = false;
        middle.SetHandle(Handle.In, -1, .1);
        Near(curve.Build().Keys[1].OutSlope, 6);
        Near(curve.Build().Keys[1].InSlope, -1);
    }

    [Test]
    public void TransformScalesManualSlopesAndRejectsCollisionsAtomically()
    {
        var curve = new CurveDocument { Keys = [new() { Id = "a", Input = 0, Value = 1, OutSlope = 8 }, new() { Id = "b", Input = 1, Value = 2 }] };
        Assert.Throws<ArgumentException>(() => curve.Transform(new[] { "a" }, inputOffset: 1));
        Near(curve.Keys[0].Input, 0);
        curve.Transform(new[] { "a", "b" }, inputScale: 4, valueScale: 2, inputOffset: .2);
        Near(curve.Keys[1].Input, 4.2);
        Near(curve.Keys[1].Value, 4);
        Near(curve.Keys[0].OutSlope, 4);
    }
}
