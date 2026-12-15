using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Ked.Animation.Authoring;
using NUnit.Framework;
using static Ked.Animation.Core.Tests.Fixtures;

namespace Ked.Animation.Core.Tests;

[TestFixture]
public class AuthoringTests
{
    private static string Sample => File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "samples", "effects.project.json"));
    private static AnimationDocument Open() => AnimationDocument.Load(Sample);
    private static readonly ChannelId Popup = new("popup", "scale.x");
    private static readonly ChannelId Cut = new("cut", "scale.x");

    [Test]
    public void ProjectAndExecutableRoundTripsMatchIndependentOfSeekOrder()
    {
        var doc = Open();
        var preview = doc.Compile(preview: true);
        var reopened = AnimationDocument.Load(doc.Save());
        var runtime = AnimationJson.Deserialize(AnimationJson.Serialize(reopened.Compile()));
        var a = preview.Rig.CreateFrame();
        var b = runtime.Rig.CreateFrame();
        var random = new Random(72);
        foreach (double t in new[] { .12, .6, .8, 1.4, 1.6, 2.0, 0, .24 }.Concat(Enumerable.Range(0, 500).Select(_ => random.NextDouble() * 3)))
        {
            preview.Evaluate(t, a);
            runtime.Evaluate(t, b);
            foreach (var item in a.Pose) Assert.That(b.Pose[item.Key], Is.EqualTo(item.Value));
            Assert.That(b["emoji"].World, Is.EqualTo(a["emoji"].World));
        }
        runtime.Evaluate(.12, b);
        Near(b.Pose[Popup].Number, 1.08);
        Near(b.Pose[Cut].Number, 1.88);
        Near(b.Pose[new("cut", "scale.y")].Number, 1.88);
        runtime.Evaluate(.8, b);
        Assert.That(b.Pose[new("emoji", "sprite")].Token, Is.EqualTo("웃음"));
        var events = new List<MarkerHit>();
        runtime.CollectMarkers(0, 2, events);
        Assert.That(events.Select(h => h.Marker.Name), Is.EqualTo(new[] { "covered", "release" }));
        foreach (var hit in events)
        {
            runtime.Evaluate(hit.Time, b);
            Near(b.Pose[new("overlay", "shader.wipe")].Number, 1);
        }
    }

    [Test]
    public void NamesAutoLengthAndTangentIntentSurviveReload()
    {
        var doc = Open();
        doc.Nodes[0].Name = "renamed";
        doc.Clips[0].Name = "shared";
        var changed = AnimationDocument.Load(doc.Save());
        changed.Clips[0].Duration = .48;
        var compiled = changed.Compile();
        var pair = compiled.Timeline.Layers[0].Instances;
        Near(pair[0].Length, .48);
        Near(pair[1].Length, .24);
        Assert.That(pair[0].Clip, Is.SameAs(pair[1].Clip));
        var key = changed.Clips[0].Tracks[0].Curve!.Keys[1];
        Assert.That(key.Id, Is.EqualTo("s1"));
        Assert.That(key.Linked, Is.True);
        Assert.That(key.InMode, Is.EqualTo(TangentMode.Clamped));
        Near(changed.Seconds(12), .5);
        var legacy = File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "samples", "effects.json"));
        var saved = AnimationJson.Deserialize(AnimationJson.Serialize(AnimationJson.Deserialize(legacy)));
        Assert.That(saved.Layers[0].FollowsDuration, Is.True);
    }

    [Test]
    public void SharedEditThenIndependentCopyAndUndo()
    {
        var history = new EditHistory(Open());
        history.Commit(d => d.Clips[0].Tracks[0].Curve!.Keys[1].Value = 1.5f);
        var shared = history.Read().Compile();
        var first = shared.Rig.CreateFrame();
        shared.Evaluate(.12, first);
        Near(first.Pose[Popup].Number, 1.5);
        shared.Evaluate(.18, first);
        Near(first.Pose[Cut].Number, 3);
        history.Commit(d => d.MakeIndependent("b").Tracks[0].Curve!.Keys[1].Value = 2);
        var fork = history.Read();
        var copy = fork.Compile();
        var second = copy.Rig.CreateFrame();
        copy.Evaluate(.18, second);
        Near(second.Pose[Cut].Number, 4);
        Near(copy["PopIn"][Scale].Evaluate(.12).Number, 1.5);
        Assert.That(fork.Clips.Last().Tracks[0].Curve!.Keys[1].Id, Is.Not.EqualTo("s1"));
        Assert.That(history.Undo(), Is.True);
        Assert.That(history.Read().Clips.Count, Is.EqualTo(3));
        Assert.Throws<ArgumentException>(() => history.Commit(d => d.Clips[0].Duration = .01));
        Assert.That(history.Redo(), Is.True);
        Assert.That(history.Read().Clips.Count, Is.EqualTo(4));
        history.Undo();
        history.Commit(d => d.Layers[0].Locked = true);
        Assert.That(history.CanRedo, Is.False);
        Assert.Throws<InvalidOperationException>(() => history.Commit(d => d.MakeIndependent("b")));
    }

    [Test]
    public void PreviewMuteDoesNotSuppressExport()
    {
        var doc = Open();
        doc.Layers[2].Mute = true;
        var hits = new List<MarkerHit>();
        doc.Compile(preview: true).CollectMarkers(0, 2, hits);
        Assert.That(hits, Is.Empty);
        doc.Compile().CollectMarkers(0, 2, hits);
        Assert.That(hits.Count, Is.EqualTo(2));
    }

    [Test]
    public void QuaternionAndFacialControllerCanShareTheSameProject()
    {
        var doc = Open();
        var face = new NodeDocument { Id = "face", ParentId = "cut" };
        face.Rest["orientation"] = Quaternion.Identity;
        face.Rest["smile"] = .5f;
        face.Rest["cheek"] = 0;
        doc.Nodes.Add(face);
        doc.Rules.Add(new RuleDocument
        {
            Kind = RuleKind.DrivenKey,
            Source = new("face", "smile"),
            Target = new("face", "cheek"),
            Mapping = new CurveDocument { Keys = [new() { Input = 0, Value = 0 }, new() { Input = 1, Value = 100 }] }
        });
        doc.Clips[1].Tracks.Add(new TrackDocument
        {
            Channel = new("face", "orientation"),
            Keys = [new() { Time = 0, Value = Quaternion.Identity }, new() { Time = .4, Value = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 1) }]
        });
        var asset = AnimationJson.Deserialize(AnimationJson.Serialize(AnimationDocument.Load(doc.Save()).Compile()));
        var frame = asset.Rig.CreateFrame();
        asset.Evaluate(.2, frame);
        Near(frame.Pose[new("face", "cheek")].Number, 50);
        Near(Quaternion.Dot(frame.Pose[new("face", "orientation")].Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .5f)), 1);
    }

    [TestCase("\"id\": \"s0\"", "\"id\": \"s1\"")]
    [TestCase("\"id\": \"s0\",", "")]
    [TestCase("\"clipId\": \"Wipe\"", "\"clipId\": \"absent\"")]
    [TestCase("ked-animation-project/1", "ked-animation-project/2")]
    [TestCase("\"framesPerSecond\": 24", "\"unknown\": 1")]
    public void BadProjectsDoNotSilentlyLoseInformation(string search, string replacement)
    {
        string altered = Sample.Replace(search, replacement);
        Assert.That(altered, Is.Not.EqualTo(Sample));
        Assert.Throws<FormatException>(() => AnimationDocument.Load(altered));
    }

    [Test]
    public void EmptyCanvasIsAnUndoPointAndLayerLockGuardsTransactions()
    {
        var history = new EditHistory(new AnimationDocument());
        history.Commit(d => d.Nodes.Add(new NodeDocument { Id = "root" }));
        Assert.That(history.Undo(), Is.True);
        Assert.That(history.Read().Nodes, Is.Empty);
        var project = Open();
        project.Layers[0].Locked = true;
        var saved = new EditHistory(project);
        Assert.Throws<InvalidOperationException>(() => saved.Commit(d => d.Layers[0].Placements[0].Start = 2));
        Assert.That(saved.CanUndo, Is.False);
        saved.Commit(d => d.Layers[0].Locked = false);
        saved.Commit(d => d.Layers[0].Placements[0].Start = 2);
        Near(saved.Read().Layers[0].Placements[0].Start, 2);
    }

    [Test]
    public void BufferedProjectPlaybackAllocatesNoManagedMemoryAfterWarmup()
    {
        var scene = Open().Compile();
        var frame = scene.Rig.CreateFrame();
        var hits = new List<MarkerHit>(8);
        void Evaluate(int n)
        {
            for (int i = 0; i < n; i++)
            {
                double time = (i % 72) / 24d;
                scene.Evaluate(time, frame);
                hits.Clear();
                scene.CollectMarkers(time, time + 1d / 24, hits);
            }
        }
        Evaluate(1000);
        long start = GC.GetAllocatedBytesForCurrentThread();
        Evaluate(10000);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.That(allocated, Is.Zero);
    }
}
