using System;
using Ked.Animation.Presentation;
using System.Collections.Generic;
using Ked.Animation.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ked.Animation.Unity
{
    /// <summary>Optional owner of the PNGs embedded by Motion Studio. Use a dedicated player.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(KedAnimationPlayer))]
    public sealed class KedMotionSource : MonoBehaviour
    {
        [SerializeField] private TextAsset motion = null;
        [SerializeField] private Shader wipeShader = null;
        [SerializeField] private bool playOnLoad = true;

        [Serializable]
        private sealed class Picture
        {
            public string id = "";
            public string png = "";
        }

        [Serializable]
        private sealed class Bundle
        {
            public string format = "";
            public string animation = "";
            public Picture[] images = null;
            public VisualLink[] layout = null;
            public CompositeLayer[] composition = null;
        }

        private KedAnimationPlayer player;
        private List<Object> owned;
        private RigFrame frame;

        private void Start()
        {
            if (motion != null && owned == null) Load(motion.text, wipeShader, playOnLoad);
        }

        public void Load(string json, Shader shader = null, bool play = true)
        {
            var file = JsonUtility.FromJson<Bundle>(json);
            bool composite = file?.format == "ked-motion/3";
            if (file == null || file.images == null ||
                (file.format != "ked-motion/1" && file.format != "ked-motion/2" && !composite) ||
                (file.format != "ked-motion/1" && file.layout == null) ||
                composite != (file.composition != null && file.composition.Length != 0))
                throw new FormatException("Expected a Motion Studio export (ked-motion/1, /2 or /3).");

            var asset = AnimationJson.Deserialize(file.animation);
            var next = new List<Object>();
            try
            {
                var sprites = new List<SpriteSlot>();
                foreach (var item in file.images)
                {
                    byte[] png = Convert.FromBase64String(item.png);
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    next.Add(texture);
                    if (!texture.LoadImage(png, !composite)) throw new FormatException("Invalid image " + item.id);
                    texture.wrapMode = TextureWrapMode.Clamp;
                    var rect = new Rect(0, 0, texture.width, texture.height);
                    var sprite = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                    next.Add(sprite);
                    sprites.Add(new SpriteSlot { Id = item.id, Sprite = sprite });
                }

                var materials = new List<MaterialSlot>();
                Material wipe = null;
                foreach (var pair in asset.Rig.RestPose())
                {
                    if (composite || pair.Key.Property != "shader.wipe") continue;
                    if (shader == null) throw new ArgumentException("Assign KedWipe to Wipe Shader.");
                    if (wipe == null)
                    {
                        wipe = new Material(shader);
                        next.Add(wipe);
                    }
                    materials.Add(new MaterialSlot
                    {
                        Node = pair.Key.Node,
                        Material = wipe,
                        Floats = new[] { new ShaderChannel() }
                    });
                }
                player = GetComponent<KedAnimationPlayer>();
                player.Load(asset, new UnityVisuals
                {
                    Layout = file.format == "ked-motion/1" ? null : file.layout,
                    Composition = composite ? file.composition : null,
                    Sprites = sprites.ToArray(), Materials = materials.ToArray()
                }, play);
            }
            catch
            {
                Release(next);
                throw;
            }

            Release(owned);
            owned = next;
            frame = player.Frame;
        }

        private void OnDestroy()
        {
            // A different host may have replaced our animation since the last Load.
            if (player != null && player.IsLoaded && ReferenceEquals(player.Frame, frame)) player.Unload();
            Release(owned);
        }

        private static void Release(List<Object> objects)
        {
            if (objects == null) return;
            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Object.Destroy(objects[i]);
                else Object.DestroyImmediate(objects[i]);
            }
        }
    }
}
