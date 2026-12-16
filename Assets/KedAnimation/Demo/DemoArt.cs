using System;
using System.Collections.Generic;
using Ked.Animation.Unity;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Ked.Animation.Demo
{
    // Generated once per demo. No texture resources or ownership rules leak into the player.
    public sealed class DemoArt : IDisposable
    {
        private readonly List<Object> owned = new List<Object>();
        private readonly List<SpriteSlot> sprites = new List<SpriteSlot>();
        public UnityVisuals Visuals { get; }

        public DemoArt(Shader wipe)
        {
            if (wipe == null) throw new ArgumentNullException(nameof(wipe));
            Add("night", 960, 412, (x, y) => Skyline(x, y, false));
            Add("dawn", 960, 412, (x, y) => Skyline(x, y, true));
            Add("ticket", 548, 300, Ticket);
            Add("rays", 720, 236, Rays);
            Add("star", 384, 384, Star);
            Add("smile", 168, 168, (x, y) => Face(x, y, 0));
            Add("wink", 168, 168, (x, y) => Face(x, y, 1));
            Add("laugh", 168, 168, (x, y) => Face(x, y, 2));
            var material = new Material(wipe);
            owned.Add(material);
            Visuals = new UnityVisuals
            {
                Sprites = sprites.ToArray(),
                Materials = new[] { new MaterialSlot {
                    Node = "wipe", Material = material, Floats = new[] { new ShaderChannel() }
                }}
            };
        }

        private void Add(string id, int w, int h, Func<float, float, Color32> pixel)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = id,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            owned.Add(texture);
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = pixel((x + .5f) / w, (y + .5f) / h);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
            sprite.name = id;
            owned.Add(sprite);
            sprites.Add(new SpriteSlot { Id = id, Sprite = sprite });
        }

        private static Color32 Rgb(uint c) => new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        private static float Square(float f) => f * f;

        private static Color32 Skyline(float u, float v, bool light)
        {
            float ridge = .34f + .086f * Mathf.Sin(12 * u) + .04f * Mathf.Sin(33 * u + .8f);
            if (v < .13f + .047f * Mathf.Cos(24 * u)) return Rgb(light ? 0x237478u : 0x14304au);
            if (v < ridge * .74f) return Rgb(light ? 0x369291u : 0x205778u);
            if (v < ridge) return Rgb(light ? 0x80bcb2u : 0x367499u);
            if (Square((u - .74f) * 2.33f) + Square(v - .61f) < .067f)
                return Rgb(light ? 0xffedbbu : 0xff9672u);
            if (!light)
            {
                float x = u * 28, y = v * 12;
                float n = Mathf.Sin(Mathf.Floor(x) * 7 + Mathf.Floor(y) * 41);
                if (n > .1f && Square(x % 1 - .5f - n * .34f) + Square(y % 1 - .5f + n * .27f) < .0017f)
                    return Rgb(0xffecc8);
            }
            return light ? Color.Lerp(Rgb(0xffcb7d), Rgb(0xf08272), v)
                         : Color.Lerp(Rgb(0x756bb3), Rgb(0x232555), v);
        }

        private static Color32 Ticket(float u, float v)
        {
            float x = u * 548, y = v * 300;
            if (Square(Mathf.Max(0, Mathf.Abs(x - 274) - 248)) +
                Square(Mathf.Max(0, Mathf.Abs(y - 150) - 124)) > 26 * 26) return default;
            if (Square(x - 405) + Square(Mathf.Min(y, 300 - y)) < 17 * 17) return default;
            if (Mathf.Abs(x - 405) < 1.5f && y % 15 < 8) return Rgb(0xc89b73);
            if (x > 436 && x < 512 && y > 45 && y < 180 &&
                (y % 12 < 4 || y % 17 < 2)) return Rgb(0x31284c);
            if (x > 405) return Rgb(0xffb568);
            if (x > 34 && x < 357 && y > 92 && y < 95) return Rgb(0xd9c8b2);
            if (x > 34 && x < 45 && y > 230 && y < 252) return Rgb(0xff684b);
            return Rgb(0xfff1d7);
        }

        private static Color32 Rays(float u, float v)
        {
            if (v < .04f || v > .96f) return Rgb(0xffcd72);
            float lines = (v * 32 + u * 1.8f) % 1;
            if (lines < .11f && (u + v) % .6f > .22f) return Rgb(0xffae67);
            return (u * 8 - v + 1) % 1 < .23f ? Rgb(0xe64656) : Rgb(0xff6551);
        }

        private static Color32 Star(float u, float v)
        {
            float x = u * 2 - 1, y = v * 2 - 1;
            float radius = Mathf.Sqrt(x * x + y * y);
            float angle = Mathf.Atan2(y, x);
            float edge = .43f + .54f * Mathf.Pow(.5f + .5f * Mathf.Cos(angle * 8), 3);
            if (radius > edge) return default;
            if (radius > edge - .055f) return Rgb(0x282451);
            if (radius < .235f) return Rgb(0xff7952);
            return Rgb(0xffefb6);
        }

        private static Color32 Face(float u, float v, int mode)
        {
            float x = u * 2 - 1, y = v * 2 - 1;
            float r = x * x + y * y;
            if (r > .99f) return default;
            if (r > .90f) return Rgb(0x2e284e);
            float eye = Mathf.Abs(x) - .35f;
            bool closed = mode == 2 || (mode == 1 && x > 0);
            if (closed ? Mathf.Abs(eye) < .17f && Mathf.Abs(y - .22f + 4 * eye * eye) < .047f
                       : Square(eye / .083f) + Square((y - .17f) / .16f) < 1) return Rgb(0x2e284e);
            if (Square((Mathf.Abs(x) - .56f) / .17f) + Square((y + .11f) / .085f) < 1) return Rgb(0xff8467);
            if (mode == 2 && y < -.15f && Square(x / .39f) + Square((y + .15f) / .45f) < 1)
                return y < -.42f ? Rgb(0xff7661) : Rgb(0x2e284e);
            if (Mathf.Abs(x) < .34f && Mathf.Abs(y + .39f - 1.25f * x * x) < .052f) return Rgb(0x2e284e);
            return Rgb(0xffce55);
        }

        public void Dispose()
        {
            for (int i = owned.Count - 1; i >= 0; i--)
                if (Application.isPlaying) Object.Destroy(owned[i]);
                else Object.DestroyImmediate(owned[i]);
            owned.Clear();
        }
    }
}
