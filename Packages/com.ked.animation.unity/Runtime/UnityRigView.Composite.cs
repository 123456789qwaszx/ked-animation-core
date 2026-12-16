using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace Ked.Animation.Unity
{
    internal sealed partial class UnityRigView
    {
        private readonly CompositeView composite;

        private sealed class CompositeView : IDisposable
        {
            internal readonly Dictionary<string, RectTransform> Nodes = new Dictionary<string, RectTransform>();
            private readonly CompositeCanvas canvas;
            private readonly Texture2D texture;

            public CompositeView(RectTransform root, SceneLayout layout, IReadOnlyList<RigNode> rig,
                Dictionary<string, Sprite> sprites)
            {
                foreach (var node in rig)
                    Nodes.Add(node.Name, CreateRect(node.Name, node.Parent == null ? root : Nodes[node.Parent]));
                var images = new Dictionary<string, PixelPlane>();
                foreach (var pair in sprites) images.Add(pair.Key, Read(pair.Value));
                canvas = new CompositeCanvas(layout, id => images[id]);
                var display = CreateRect("Composite", root);
                display.sizeDelta = new Vector2(canvas.Output.Width, canvas.Output.Height);
                var image = display.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
                image.uvRect = new Rect(0, 1, 1, -1);
                texture = new Texture2D(canvas.Output.Width, canvas.Output.Height, TextureFormat.RGBA32, false);
                texture.wrapMode = TextureWrapMode.Clamp;
                image.texture = texture;
            }

            private static PixelPlane Read(Sprite sprite)
            {
                var tex = sprite.texture;
                if (!tex.isReadable || sprite.packed || sprite.rect.width != tex.width || sprite.rect.height != tex.height)
                    throw new ArgumentException("Composite sprites must use readable, full-size PNG textures.");
                var source = tex.GetPixels32();
                var plane = new PixelPlane(tex.width, tex.height);
                for (int y = 0; y < plane.Height; ++y)
                    for (int x = 0; x < plane.Width; ++x)
                    {
                        Color32 c = source[(plane.Height - 1 - y) * plane.Width + x];
                        uint rgb = 0xff000000u | (uint)(c.r | c.g << 8 | c.b << 16);
                        plane.Pixels[y * plane.Width + x] = (int)PixelPlane.Scale(rgb, c.a);
                    }
                return plane;
            }

            public void Apply(RigFrame frame)
            {
                foreach (var pair in Nodes)
                {
                    ApplyTransform(pair.Value, frame[pair.Key]);
                    float Size(string property) => frame.Pose.TryGet(new ChannelId(pair.Key, property), out var v)
                        ? Mathf.Max(0, v.Number) : 0;
                    pair.Value.sizeDelta = new Vector2(Size("size.x"), Size("size.y"));
                }
                // UGUI's default material expects straight alpha. Unity APIs stay on the main thread.
                canvas.Render(frame, straight: true);
                var pixels = canvas.Output.Pixels;
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try { texture.LoadRawTextureData(pin.AddrOfPinnedObject(), pixels.Length * sizeof(int)); }
                finally { pin.Free(); }
                texture.Apply(false, false);
            }

            public void Dispose() => Release(texture);
        }
    }
}
