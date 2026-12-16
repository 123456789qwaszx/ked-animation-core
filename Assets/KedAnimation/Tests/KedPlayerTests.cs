using System;
using System.Collections.Generic;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using Ked.Animation.Demo;
using Ked.Animation.Unity;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AnimationClip = Ked.Animation.Core.AnimationClip;
using Pose = Ked.Animation.Core.Pose;
using Object = UnityEngine.Object;

namespace Ked.Animation.Unity.Tests
{
    public sealed class KedPlayerTests
    {
        private GameObject host;
        private KedAnimationPlayer player;
        private DemoArt art;
        private string json;

        [SetUp]
        public void SetUp()
        {
            host = new GameObject("KED test canvas", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            player = Mount();
            json = Resources.Load<TextAsset>("KedRuntimeExample").text;
            var shader = Shader.Find("KED/UGUI/Diagonal Wipe");
            Assert.That(shader, Is.Not.Null);
            Assert.That(shader.isSupported, Is.True);
            art = new DemoArt(shader);
            player.Load(json, art.Visuals);
        }

        [TearDown]
        public void TearDown()
        {
            if (player != null) player.Unload();
            if (host != null) Object.Destroy(host);
            art?.Dispose();
        }

        private KedAnimationPlayer Mount()
        {
            var mount = new GameObject("Mount", typeof(RectTransform));
            mount.transform.SetParent(host.transform, false);
            var result = mount.AddComponent<KedAnimationPlayer>();
            result.Automatic = false;
            return result;
        }

        [TestCase("GoldenHour")]
        [TestCase("GoldenHour-Rig")]
        [Explicit("Use the original and rigged exports from the Studio verification project.")]
        public void GoldenHourRestoresTheFaceAndOnlyNotifiesOnPlayback(string name)
        {
            var view = Mount();
            var source = view.gameObject.AddComponent<KedMotionSource>();
            string path = System.IO.Path.Combine(Application.dataPath, name + ".motion.json");
            source.Load(System.IO.File.ReadAllText(path), Shader.Find("KED/UGUI/Diagonal Wipe"), false);
            var events = new List<string>();
            view.MarkerCrossed += hit => events.Add(hit.Marker.Name);
            var sprites = new Dictionary<ChannelId, string>();
            foreach (var pair in view.Frame.Pose)
                if (pair.Key.Property == "sprite") sprites.Add(pair.Key, pair.Value.Token);
            view.Seek(22 / 30d);
            var changed = new List<ChannelId>();
            foreach (var pair in sprites)
                if (view.Frame.Pose[pair.Key].Token != pair.Value) changed.Add(pair.Key);
            Assert.That(changed.Count, Is.EqualTo(1));
            string wink = view.Frame.Pose[changed[0]].Token;
            foreach (int frame in new[] { 38, 21, 37, 22, 38 })
            {
                view.Seek(frame / 30d);
                Assert.That(view.Frame.Pose[changed[0]].Token,
                    Is.EqualTo(frame >= 22 && frame < 38 ? wink : sprites[changed[0]]));
            }
            for (int f = 111; f >= 103; --f)
            {
                view.Seek(f / 30d);
                int wipes = 0;
                foreach (var pair in view.Frame.Pose)
                    if (pair.Key.Property == "shader.wipe")
                    {
                        Assert.That(pair.Value.Number, Is.EqualTo(1).Within(.0001));
                        ++wipes;
                    }
                Assert.That(wipes, Is.EqualTo(1));
            }
            Assert.That(events, Is.Empty);
            view.Restart();
            view.Tick(view.Duration);
            Assert.That(events, Is.EqualTo(new[] { "covered", "release", "end" }));
            view.Unload();
        }

        [TestCase("Popup", 60, 16)]
        [TestCase("Popup-Edit", 84, 16)]
        [TestCase("Surprise", 36, 12)]
        [TestCase("Surprise-Edit", 36, 12)]
        [TestCase("CounterStrike", 96, 30)]
        [TestCase("CounterStrike-Edit", 96, 30)]
        [TestCase("Diagonal", 24, 5)]
        [TestCase("Diagonal-Edit", 24, 5)]
        [TestCase("Damage", 24, 3)]
        [TestCase("Damage-Edit", 36, 3)]
        [Explicit("Use the Studio verification project with Assets/Production.")]
        public void ProductionSceneRestoresTheReferenceFrame(string name, int frames, int reference)
        {
            var view = Mount();
            var source = view.gameObject.AddComponent<KedMotionSource>();
            var path = System.IO.Path.Combine(Application.dataPath, "Production", name + ".motion.json");
            source.Load(System.IO.File.ReadAllText(path), Shader.Find("KED/UGUI/Diagonal Wipe"), false);
            Assert.That(view.Duration, Is.EqualTo(frames / 30d).Within(1e-7));
            int swaps = 0;
            view.MarkerCrossed += hit =>
            {
                if (!hit.Reverse && hit.Marker.Name == "screen.swap") ++swaps;
            };
            view.Play();
            view.Tick(reference / 30d);
            var positions = new Dictionary<string, Vector3>();
            foreach (var pair in view.Frame.Pose)
                if (pair.Key.Property == "position.x") positions[pair.Key.Node] = view.GetNode(pair.Key.Node).position;
            var image = view.GetComponentInChildren<RawImage>();
            var texture = image == null ? null : (Texture2D)image.texture;
            var pixels = texture == null ? null : texture.GetPixels32();
            if (name.StartsWith("Damage", StringComparison.Ordinal))
            {
                Assert.That(texture, Is.Not.Null);
                Assert.That(pixels[90 * 1600 + 99], Is.EqualTo(new Color32(143, 241, 212, 255)));
            }
            if (name.StartsWith("Diagonal", StringComparison.Ordinal))
            {
                view.PauseAt = "screen.swap";
                view.Tick(2);
                Assert.That(view.IsPlaying, Is.False);
                Assert.That(view.Time * 30, Is.EqualTo(name == "Diagonal" ? 12 : 14).Within(1e-6));
                Assert.That(view.Frame.Pose[new ChannelId("screen.cover", "shader.wipe")].Number, Is.EqualTo(1));
                view.Play();
            }
            view.Tick(4);
            view.Seek(0);
            view.Seek(view.Duration * .82);
            view.Seek(reference / 30d);
            Assert.That(swaps, Is.EqualTo(name.StartsWith("Diagonal", StringComparison.Ordinal) ? 1 : 0));
            foreach (var pair in positions)
                Assert.That(Vector3.Distance(pair.Value, view.GetNode(pair.Key).position), Is.LessThan(.001f));
            if (texture != null)
            {
                var again = texture.GetPixels32();
                for (int i = 0; i < again.Length; i++)
                    if (!pixels[i].Equals(again[i])) Assert.Fail("Frame changed after seek at pixel " + i);
            }
            view.Unload();
        }

        [TestCase("Sequence.motion.json")]
        [TestCase("Screen-Wipe24.motion.json")]
        [Explicit("Copy the two Studio 0.7.0 exports to Assets before running in Play Mode.")]
        public void ScreenSwapPausesUnderCoverAndSeeksWithoutRepeatingTheCommand(string file)
        {
            var view = Mount();
            var source = view.gameObject.AddComponent<KedMotionSource>();
            var path = System.IO.Path.Combine(Application.dataPath, file);
            source.Load(System.IO.File.ReadAllText(path), Shader.Find("KED/UGUI/Diagonal Wipe"), false);
            int swaps = 0;
            float Side() => view.Frame.Pose[new ChannelId("screen.stage", "screen.side")].Number;
            view.MarkerCrossed += hit =>
            {
                if (hit.Reverse || hit.Marker.Name != "screen.swap") return;
                ++swaps;
                Assert.That(view.Frame.Pose[new ChannelId("screen.cover", "shader.wipe")].Number, Is.EqualTo(1));
                Assert.That(Side(), Is.EqualTo(1));
            };
            view.PauseAt = "screen.swap";
            view.Play();
            view.Tick(1);
            Assert.That(view.IsPlaying, Is.False);
            Assert.That(view.Time, Is.EqualTo(12d / 30).Within(1e-7));
            view.Play();
            view.Tick(.25);
            Assert.That(swaps, Is.EqualTo(1));
            foreach (int f in new[] { 20, 11, 12 })
            {
                view.Seek(f / 30d);
                Assert.That(Side(), Is.EqualTo(f < 12 ? 0 : 1));
            }
            Assert.That(swaps, Is.EqualTo(1));
            view.Unload();
        }

        [Test, Explicit("Copy Composite.motion.json from Studio 0.6.0 to Assets before running in Play Mode.")]
        public void CompositeExportKeepsTheRimAndRestoresPixelsAfterSeek()
        {
            var composite = Mount();
            var source = composite.gameObject.AddComponent<KedMotionSource>();
            string path = System.IO.Path.Combine(Application.dataPath, "Composite.motion.json");
            source.Load(System.IO.File.ReadAllText(path), play: false);
            var image = composite.GetComponentInChildren<RawImage>();
            Assert.That(image.uvRect, Is.EqualTo(new Rect(0, 1, 1, -1)));
            Assert.That(composite.GetComponentsInChildren<Image>(), Is.Empty);
            var texture = (Texture2D)image.texture;
            Assert.That(texture.width, Is.EqualTo(1600));
            Assert.That(texture.height, Is.EqualTo(900));
            composite.Seek(14d / 30);
            // Raw rows follow the Studio top-left convention. The UV rectangle flips them for UGUI.
            var at14 = texture.GetPixels32();
            Assert.That(at14[275 * 1600 + 182].a, Is.Zero);
            Assert.That(at14[135 * 1600 + 732], Is.EqualTo(new Color32(255, 229, 170, 255)));
            Assert.That(at14[275 * 1600 + 732].a, Is.EqualTo(255));
            Assert.That(at14[625 * 1600 + 868].a, Is.EqualTo(255));
            composite.Seek(48d / 30);
            var at48 = texture.GetPixels32();
            Assert.That(at48[275 * 1600 + 732].a, Is.Zero);
            Assert.That(at48[625 * 1600 + 868].a, Is.EqualTo(255));
            composite.Seek(3);
            Assert.That(Array.Exists(texture.GetPixels32(), c => c.a != 0), Is.False);
            composite.Seek(14d / 30);
            var again = texture.GetPixels32();
            for (int i = 0; i < again.Length; ++i)
                if (!again[i].Equals(at14[i])) Assert.Fail("Different pixel at " + i);
            composite.Unload();
            Assert.That(composite.GetComponentInChildren<RawImage>(), Is.Null);
        }

        [Test, Explicit("Copy the unmodified Studio example to Assets/Counter.motion.json before running in Play Mode.")]
        public void CounterExportHasIndependentPortraitsAndOneImpactPerShot()
        {
            var path = System.IO.Path.Combine(Application.dataPath, "Counter.motion.json");
            var counter = Mount();
            var source = counter.gameObject.AddComponent<KedMotionSource>();
            source.Load(System.IO.File.ReadAllText(path), play: false);
            Assert.That(counter.Duration, Is.EqualTo(3).Within(1e-6));
            int impacts = 0;
            counter.MarkerCrossed += h => { if (h.Marker.Name == "impact") impacts++; };
            counter.Seek(8d / 30);
            var images = Array.FindAll(counter.GetComponentsInChildren<Image>(true), i => i.sprite != null);
            Assert.That(images.Length, Is.EqualTo(2));
            Vector3 Position(Image image) => counter.transform.InverseTransformPoint(image.transform.position);
            var normal = Array.Find(images, i => Position(i).y > 0);
            var boss = Array.Find(images, i => Position(i).y < 0);
            Assert.That(normal, Is.Not.Null);
            Assert.That(boss, Is.Not.Null);
            Assert.That(normal.sprite, Is.Not.SameAs(boss.sprite));
            foreach (var f in new[] { 8, 42, 47, 48, 84, 89, 90, 84, 48, 42, 8, 5, 0 })
            {
                counter.Seek(f / 30d);
                Assert.That(normal.color.a, Is.EqualTo(f < 48 ? 1f : 0f));
                Assert.That(boss.color.a, Is.EqualTo(f < 90 ? 1f : 0f));
                if (f >= 8 && f <= 42)
                    Assert.That(Vector3.Distance(Position(normal), new Vector3(-68, 174, 0)), Is.LessThan(.01f));
                if (f >= 8 && f <= 84)
                    Assert.That(Vector3.Distance(Position(boss), new Vector3(68, -174, 0)), Is.LessThan(.01f));
                foreach (var image in images)
                {
                    var mask = image.GetComponentInParent<RectMask2D>(true);
                    Assert.That(mask.enabled, Is.True);
                    Assert.That(mask.rectTransform.sizeDelta.x, Is.EqualTo(1160).Within(.01));
                }
            }
            Assert.That(impacts, Is.Zero);
            counter.Play();
            counter.Tick(3);
            Assert.That(impacts, Is.EqualTo(2));
            counter.Unload();
        }

        [Test]
        public void SpriteAndCutInFollowSeekWithoutEvents()
        {
            int count = 0;
            player.MarkerCrossed += _ => count++;
            player.Seek(.5);
            var emoji = player.GetNode("mood");
            Assert.That(emoji.parent, Is.EqualTo(player.GetNode("ticket")));
            Assert.That(emoji.GetComponent<Image>().sprite.name, Is.EqualTo("wink"));
            Assert.That(player.GetNode("window").GetComponent<RectMask2D>().enabled, Is.True);
            Assert.That(player.GetNode("star").GetComponent<Image>().color.a, Is.InRange(0f, 1f));
            player.Seek(4);
            Assert.That(player.GetNode("sky").GetComponent<Image>().sprite.name, Is.EqualTo("dawn"));
            player.Seek(0);
            Assert.That(player.GetNode("sky").GetComponent<Image>().sprite.name, Is.EqualTo("night"));
            Assert.That(count, Is.Zero);
        }

        [Test]
        public void IndependentLayerRetainsItsWorldTransformAndUsesExternalMask()
        {
            player.Seek(.5);
            var before = player.GetNode("mood").position;
            var asset = AnimationJson.Deserialize(json);
            var links = new List<VisualLink>();
            foreach (var n in asset.Rig.Nodes)
                links.Add(new VisualLink { node = n.Name, group = "", clip = n.Name == "mood" ? "window" : "" });
            var resources = art.Visuals;
            resources.Layout = links.ToArray();
            player.Load(asset, resources);
            player.Seek(4);
            player.Seek(.5);
            var mood = player.GetNode("mood");
            Assert.That(Vector3.Distance(mood.position, before), Is.LessThan(.001f));
            var mask = mood.GetComponentInParent<RectMask2D>(true);
            Assert.That(mask.enabled, Is.True);
            Assert.That(player.GetNode("ticket").GetComponentInParent<RectMask2D>(true).enabled, Is.False);
            resources.Layout[0].group = resources.Layout[0].node;
            Assert.Throws<ArgumentException>(() => player.Load(asset, resources));
            Assert.That(player.GetNode("mood"), Is.SameAs(mood));
        }

        [Test]
        public void PauseAtCoverIsVisibleToCallbacksAndMaterialIsPerInstance()
        {
            var other = Mount();
            other.Load(json, art.Visuals);
            var material = player.GetNode("wipe").GetComponent<Image>().material;
            Assert.That(material, Is.Not.SameAs(other.GetNode("wipe").GetComponent<Image>().material));
            var signals = new List<string>();
            player.MarkerCrossed += hit =>
            {
                signals.Add(hit.Marker.Name);
                if (hit.Marker.Name == "covered")
                {
                    Assert.That(player.IsPlaying, Is.False);
                    Assert.That(material.GetFloat("_Wipe"), Is.EqualTo(1f).Within(1e-5));
                }
            };
            player.PauseAt = "covered";
            player.Play();
            player.Tick(5);
            Assert.That(player.Time, Is.EqualTo(2.85).Within(1e-6));
            Assert.That(signals, Is.EqualTo(new[] { "covered" }));
            Assert.That(other.GetNode("wipe").GetComponent<Image>().material.GetFloat("_Wipe"), Is.Zero);
            player.Play();
            player.Tick(1);
            Assert.That(signals, Is.EqualTo(new[] { "covered", "release" }));
            other.Unload();
        }

        [Test]
        public void CallbackSeekingReplacesRemainingEvents()
        {
            int count = 0;
            player.MarkerCrossed += _ => { count++; player.Seek(.1); };
            player.Play();
            player.Tick(5);
            Assert.That(count, Is.EqualTo(1));
            Assert.That(player.Time, Is.EqualTo(.1));
        }

        [Test]
        public void FailedReloadKeepsViewAndUnloadPreservesForeignChildren()
        {
            var oldRoot = player.GetNode("ticket");
            var foreign = new GameObject("External");
            foreign.transform.SetParent(player.transform, false);
            Assert.Throws<ArgumentException>(() => player.Load(json, new UnityVisuals()));
            Assert.That(player.GetNode("ticket"), Is.SameAs(oldRoot));
            Assert.That(oldRoot.gameObject.activeInHierarchy, Is.True);
            player.Unload();
            Assert.That(player.IsLoaded, Is.False);
            Assert.That(foreign.activeInHierarchy, Is.True);
        }

        [System.Serializable]
        private sealed class Export
        {
            public string format = "ked-motion/1";
            public string animation;
            public ExportImage[] images;
        }

        [System.Serializable]
        private sealed class ExportImage
        {
            public string id = "test";
            public string png;
        }

        [Test]
        public void StudioImageIsBoundAndFailedReplacementPreservesTheLiveView()
        {
            var source = player.gameObject.AddComponent<KedMotionSource>();
            var texture = new Texture2D(8, 4);
            var image = new ExportImage { png = System.Convert.ToBase64String(texture.EncodeToPNG()) };
            Object.Destroy(texture);
            var rest = new Pose { [new ChannelId("a", "sprite")] = image.id };
            var rig = new Rig(new[] { new RigNode("a") }, rest);
            var clip = new AnimationClip("motion", 1, new Track[0], new[] { new Marker(1, "end") });
            var layer = new TimelineLayer("motion", new[] { new ClipInstance(clip) });
            var asset = AnimationAsset.FromTimeline(rig, new[] { clip }, new AnimationTimeline(new[] { layer }));
            var export = new Export { animation = AnimationJson.Serialize(asset), images = new[] { image } };
            source.Load(JsonUtility.ToJson(export), play: false);
            var node = player.GetNode("a");
            Assert.That(node.GetComponent<Image>().sprite.rect.size, Is.EqualTo(new Vector2(8, 4)));
            Assert.That(player.IsPlaying, Is.False);
            image.id = "missing";
            Assert.Throws<System.ArgumentException>(() => source.Load(JsonUtility.ToJson(export)));
            Assert.That(player.GetNode("a"), Is.SameAs(node));
        }

        [Test]
        public void ParentTransformAndDrawOrderMatchTheFrame()
        {
            var rest = new Pose
            {
                [new ChannelId("parent", "position.x")] = 30,
                [new ChannelId("parent", "pivot.x")] = 4,
                [new ChannelId("parent", "rotation.z")] = 90,
                [new ChannelId("parent", "scale.x")] = -2,
                [new ChannelId("parent", "opacity")] = .5f,
                [new ChannelId("left", "position.x")] = 13,
                [new ChannelId("left", "opacity")] = .6f,
                [new ChannelId("left", "sprite")] = "$solid",
                [new ChannelId("left", "drawOrder")] = 0,
                [new ChannelId("right", "drawOrder")] = 1
            };
            var rig = new Rig(new[] { new RigNode("parent"), new RigNode("left","parent"),
                new RigNode("right","parent") }, rest);
            var clip = new AnimationClip("depth", 1, new[]{ new Track(new ChannelId("left","drawOrder"),
                new FloatCurve(new[] { new CurveKey(0,0), new CurveKey(1,2) })) });
            player.Load(new AnimationAsset(rig, new[] { clip }, new[] { new AnimationLayer(clip) }), new UnityVisuals());
            var left = player.GetNode("left");
            Assert.That(left.GetSiblingIndex(), Is.EqualTo(0));
            player.Seek(1);
            Assert.That(left.GetSiblingIndex(), Is.EqualTo(1));
            Assert.That(left.GetComponent<Image>().color.a, Is.EqualTo(.3f).Within(1e-5));
            var visual = player.transform.InverseTransformPoint(left.position);
            var expected = player.Frame["left"].World.Translation;
            Assert.That(visual.x, Is.EqualTo(expected.X).Within(1e-4));
            Assert.That(visual.y, Is.EqualTo(expected.Y).Within(1e-4));
            player.Seek(.5);
            Assert.That(left.GetSiblingIndex(), Is.EqualTo(0));
        }
    }
}
