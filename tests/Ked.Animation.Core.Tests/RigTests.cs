using System;
using System.Numerics;
using System.Threading.Tasks;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class RigTests
{
    private static readonly ChannelId Driver = new("face", "smile");
    private static readonly ChannelId Cheek = new("face", "blendShape.cheek");
    private static readonly ChannelId Mouth = new("face", "blendShape.mouth");
    private static readonly RigNode[] Face = { new("face") };
    private static readonly AnimationLayer[] Empty = Array.Empty<AnimationLayer>();

    [Test]
    public void PivotRotationAndChildTranslationAreInParentSpace()
    {
        var rest = new Pose
        {
            [Angle] = 90,
            [Scale] = 2,
            [new("root", "pivot.x")] = 1,
            [new("root", "position.z")] = 7,
            [new("root", "opacity")] = .5f,
            [new("image", "position.x")] = 3,
            [new("image", "opacity")] = .6f,
            [new("image", "drawOrder")] = 9
        };
        var rig = new Rig(new RigNode[] { new("image", "root"), new("root") }, rest);
        var frame = rig.CreateFrame();
        rest[Angle] = 0;
        rig.RestPose()[Angle] = 360;
        rig.Evaluate(Empty, 0, frame);
        var p = frame["image"].World.Translation;
        Near(p.X, 1);
        Near(p.Y, 4);
        Near(p.Z, 7);
        Near(frame["image"].WorldOpacity, .3);
        Near(frame.Pose[new("image", "drawOrder")].Number, 9);
    }

    [Test]
    public void SphericalRotationMovesAChildOnTheZAxis()
    {
        var rig = new Rig(new RigNode[] { new("root"), new("child", "root") },
            new Pose { [Orientation] = Quaternion.Identity, [new("child", "position.z")] = 2 });
        var clip = new AnimationClip("turn", 1, new[]
        {
            new Track(Orientation, new ValueKey[] { new(0, Quaternion.Identity),
                new(1, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2)) })
        });
        var frame = rig.CreateFrame();
        rig.Evaluate(clip, .5, frame);
        Near(frame["child"].World.Translation.X, Math.Sqrt(2));
        Near(frame["child"].World.Translation.Z, Math.Sqrt(2));
    }

    [Test]
    public void DrivenKeysUseClampedControllerAndRespectDependencies()
    {
        var rest = new Pose { [Cheek] = 0, [Mouth] = 0, [Driver] = 0 };
        var curve = new FloatCurve(new CurveKey[] { new(-1, -50), new(0, 0), new(1, 100) });
        var rig = new Rig(Face, rest, new[] { RigRule.Follow(Mouth, Cheek, .5, 2),
            RigRule.DrivenKey(Driver, Mouth, curve), RigRule.Limit(Mouth, 0, 80) });
        var frame = rig.CreateFrame();
        rig.Evaluate(Empty, 0, frame, new Pose { [Driver] = 1 });
        Near(frame.Pose[Cheek].Number, 42);
        rig.Evaluate(Empty, 0, frame, new Pose { [Driver] = -.5f });
        Near(frame.Pose[Cheek].Number, 2);
        rig.Evaluate(Empty, 0, frame);
        Near(frame.Pose[Driver].Number, 0);
        Assert.Throws<ArgumentException>(() => rig.Evaluate(Empty, 0, frame, frame.Pose));
        Assert.Throws<ArgumentException>(() => rig.Evaluate(Empty, 0, frame, new Pose { [Driver] = "bad" }));
    }

    [Test]
    public void ProceduralAnimationIsAnAbsoluteFunctionOfTime()
    {
        var rig = new Rig(Face, new Pose { [Mouth] = 0 }, new[] { RigRule.Sine(Mouth, 25, 1, 50) });
        var frame = rig.CreateFrame();
        rig.Evaluate(Empty, .75, frame);
        Near(frame.Pose[Mouth].Number, 25);
        rig.Evaluate(Empty, .25, frame);
        Near(frame.Pose[Mouth].Number, 75);
        rig.Evaluate(Empty, .75, frame);
        Near(frame.Pose[Mouth].Number, 25);
    }

    [Test]
    public void BadHierarchiesAndDependenciesFailBeforeEvaluation()
    {
        var rest = new Pose { [Driver] = 0, [Cheek] = 0 };
        Assert.Throws<ArgumentException>(() => new Rig(new RigNode[] { new("a", "b"), new("b", "a") }, new Pose()));
        Assert.Throws<ArgumentException>(() => new Rig(new RigNode[] { new("a", "x") }, new Pose()));
        Assert.Throws<ArgumentException>(() => new Rig(Face, rest, new[] { RigRule.Follow(Driver, Cheek), RigRule.Follow(Cheek, Driver) }));
        Assert.Throws<ArgumentException>(() => new Rig(Face, rest, new[] { RigRule.Follow(Driver, Cheek), RigRule.Sine(Cheek, 1, 2) }));
        Assert.Throws<ArgumentException>(() => new Rig(Face, rest, new[] { RigRule.Limit(Mouth, 0, 1) }));
        Assert.Throws<ArgumentException>(() => new Rig(new[] { new RigNode("root") }, new Pose { [Orientation] = Quaternion.Identity, [Angle] = 90 }));
        Assert.Throws<ArgumentException>(() => new Rig(Face, new Pose { [new("face", "opacity")] = "bad" }));
        Assert.Throws<ArgumentException>(() => new AnimationAsset(new Rig(Face, rest), new[] { PopIn() }));
    }

    private static AnimationAsset MakeAsset()
    {
        var rig = new Rig(new[] { new RigNode("root") }, new Pose { [Scale] = 1, [Angle] = 0 });
        var clip = PopIn();
        return new AnimationAsset(rig, new[] { clip }, new[] { new AnimationLayer(clip) });
    }

    [Test]
    public void ImmutableClipAndRigSupportConcurrentPreviews()
    {
        var asset = MakeAsset();
        Parallel.For(0, 512, i =>
        {
            var frame = asset.Rig.CreateFrame();
            asset.Evaluate(i % 2 == 0 ? .12 : 0, frame);
            Near(frame.Pose[Scale].Number, i % 2 == 0 ? 1.08 : .8);
        });
    }

    [Test]
    public void BufferedEvaluationDoesNotAllocateAfterWarmup()
    {
        var asset = MakeAsset();
        var frame = asset.Rig.CreateFrame();
        for (int i = 0; i < 1000; i++) asset.Evaluate(.12, frame);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) asset.Evaluate((i % 240) / 1000d, frame);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.That(allocated, Is.Zero);
    }
}
