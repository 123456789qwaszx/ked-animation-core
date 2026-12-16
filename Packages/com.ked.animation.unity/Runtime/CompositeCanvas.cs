#nullable enable
using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Ked.Animation.Core;
using static Ked.Animation.Presentation.PixelPlane;

namespace Ked.Animation.Presentation
{
    // Resolve the frame and all host images on the caller thread. Each worker owns
    // one row per open group, so a nested effect never needs a full-size intermediate.
    internal sealed class CompositeCanvas
    {
        private readonly struct Area
        {
            public readonly int Left, Top, Right, Bottom;
            public bool Empty => Left >= Right || Top >= Bottom;
            private Area(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
            public Area Include(Area other) => Empty ? other : other.Empty ? this :
                new Area(Math.Min(Left, other.Left), Math.Min(Top, other.Top),
                    Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
            public static Area From(ClipBounds b, int w, int h)
            {
                int Edge(float value, int size) => (int)Math.Ceiling(Math.Clamp(value + size * .5f - .5f, 0, size));
                return new Area(Edge(b.Left, w), Edge(-b.Top, h), Edge(b.Right, w), Edge(-b.Bottom, h));
            }
            public bool Row(int y) => y >= Top && y < Bottom && Left < Right;
        }

        private sealed class Item
        {
            internal readonly SceneLayout.Layer Layer;
            internal readonly bool Isolated;
            internal bool PassThrough;
            internal Area Rect, Bounds;
            internal Matrix3x2 UV;
            internal PixelPlane? Sprite;
            internal int Left, Top;
            internal bool Direct;
            internal uint Alpha, GroupAlpha, Solid, Edge;
            internal float Cut, Wipe;
            internal ColorTransform Color, Before, After;

            public Item(SceneLayout.Layer layer)
            {
                Layer = layer;
                var style = layer.Style;
                Isolated = style != null && (style.isolate || layer.Matte != null ||
                    style.effects.Length != 0 || style.additive && layer.Children.Count > 0);
            }

            public void Prepare(RigFrame frame, Func<string, PixelPlane> source, int w, int h,
                float opacity, bool draw)
            {
                var id = Layer.Id;
                float Read(string key, float fallback = 1) =>
                    frame.Pose.TryGet(new ChannelId(id, key), out var v) ? Math.Clamp(v.Number, 0, 1) : fallback;
                float Size(string key) => frame.Pose.TryGet(new ChannelId(id, key), out var v) ? Math.Max(0, v.Number) : 0;
                float width = Size("size.x"), height = Size("size.y");
                var m = frame[id].World;
                var plane = new Matrix3x2(m.M11, -m.M12, -m.M21, m.M22, m.M41 + w * .5f, h * .5f - m.M42);
                bool valid = Matrix3x2.Invert(plane, out var inverse) && width > 0 && height > 0;
                if (valid)
                    UV = inverse * Matrix3x2.CreateScale(1 / width, 1 / height) * Matrix3x2.CreateTranslation(.5f, .5f);
                bool once = Layer.Style?.isolate == true;
                GroupAlpha = once ? Byte(opacity) : 255;
                Alpha = Byte(Read("color.a") * (once ? 1 : opacity));
                Cut = Read("shader.wipe") * 1.09f - .03f;
                Rect = default;
                Sprite = null;
                Direct = false;
                if (valid && draw && Alpha != 0 && Cut > 0 &&
                    frame.Pose.TryGet(new ChannelId(id, "sprite"), out var sprite) && sprite.Token.Length != 0)
                {
                    var box = ClipBounds.From(m, width, height);
                    if (Layer.Clip is ClipBounds clip) box = box.Intersect(clip);
                    Rect = Area.From(box, w, h);
                    var rgb = new Vector3(Read("color.r"), Read("color.g"), Read("color.b"));
                    Solid = Rgba(rgb.X, rgb.Y, rgb.Z, 1);
                    Color.Reset();
                    if (sprite.Token != "$solid")
                    {
                        Sprite = source(sprite.Token);
                        if (rgb != Vector3.One) Color.Append(false, rgb, 1);
                        // Static artwork and mattes often land exactly on the pixel grid.
                        // Only bypass the sampler when there is no subpixel translation.
                        float left = plane.M31 - width / 2, top = plane.M32 - height / 2;
                        Left = (int)left;
                        Top = (int)top;
                        Direct = plane.M11 == 1 && plane.M22 == 1 && plane.M12 == 0 && plane.M21 == 0 &&
                            width == Sprite.Width && height == Sprite.Height && Left == left && Top == top &&
                            Cut >= 1 && Alpha == 255 && !Color.Active;
                    }
                }

                Before.Reset();
                After.Reset();
                Wipe = 2;
                if (Layer.Style == null) return;
                foreach (var fx in Layer.Style.effects)
                {
                    if (fx.bypass) continue;
                    float amount = Math.Clamp(Read("fx." + fx.kind, 0) * fx.gain, 0, 1);
                    if (amount == 0) continue;
                    var color = new Vector3(fx.rgb >> 16, fx.rgb >> 8 & 255, fx.rgb & 255) / 255;
                    if (fx.kind == "wipe")
                    {
                        Wipe = valid ? 1.09f * (1 - amount) - .03f : -1;
                        Edge = Rgba(color.X, color.Y, color.Z, 1);
                    }
                    else if (Wipe == 2) Before.Append(fx.kind == "flash", color, amount);
                    else After.Append(fx.kind == "flash", color, amount);
                }
                // An inactive effect on a pass-through group must not flatten additive children
                // against transparent black or introduce another round of byte blending.
                PassThrough = Isolated && !Layer.Style.isolate && !Layer.Style.additive && Layer.Matte == null &&
                    Wipe == 2 && !Before.Active && !After.Active && !frame.Pose.TryGet(new ChannelId(id, "sprite"), out _);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public uint Sample(float x, float y)
            {
                if (Direct) return (uint)Sprite!.Pixels[((int)y - Top) * Sprite.Width + (int)x - Left];
                float u = x * UV.M11 + y * UV.M21 + UV.M31;
                float v = x * UV.M12 + y * UV.M22 + UV.M32;
                if (!(u >= 0 && u < 1 && v >= 0 && v < 1)) return 0;
                uint p = Sprite == null ? Solid : Sprite.Sample(u, v);
                if (Cut < 1)
                {
                    float distance = Cut - (.81f * u + .19f * (1 - v));
                    if (distance <= 0) return 0;
                    if (distance < .025f) return Scale(0xff36a3ff, Alpha);
                }
                return Scale(Color.Active ? Color.Apply(p) : p, Alpha);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public uint Effects(uint p, float x, float y)
            {
                if (Before.Active) p = Before.Apply(p);
                if (Wipe != 2)
                {
                    float u = x * UV.M11 + y * UV.M21 + UV.M31;
                    float v = x * UV.M12 + y * UV.M22 + UV.M32;
                    float distance = Wipe - (.81f * Math.Clamp(u, 0, 1) + .19f * (1 - Math.Clamp(v, 0, 1)));
                    if (distance <= 0) return 0;
                    if (distance < .025f) p = Scale(Edge, p >> 24);
                }
                return After.Active ? After.Apply(p) : p;
            }
        }

        private readonly SceneLayout layout;
        private readonly Func<string, PixelPlane> source;
        private readonly Item[] items;
        private readonly int[][][] rows;
        public PixelPlane Output { get; }
        public int ScratchBytes => rows.Length * rows[0].Length * Output.Width * sizeof(int);

        internal CompositeCanvas(SceneLayout layout, Func<string, PixelPlane> source, int width = 1600, int height = 900)
        {
            this.layout = layout;
            this.source = source;
            Output = new PixelPlane(width, height);
            items = new Item[layout.Count];
            int depth = 0;
            void Visit(SceneLayout.Layer layer, int level)
            {
                var item = items[layer.Index] = new Item(layer);
                if (item.Isolated) depth = Math.Max(depth, ++level);
                foreach (var child in layer.Children) Visit(child, level);
            }
            foreach (var root in layout.Roots) Visit(root, 0);
            rows = new int[Math.Min(8, Environment.ProcessorCount)][][];
            for (int i = 0; i < rows.Length; ++i)
            {
                rows[i] = new int[depth][];
                for (int j = 0; j < depth; ++j) rows[i][j] = new int[width];
            }
        }

        public void Render(RigFrame frame, Func<SceneLayout.Layer, bool>? visible = null, bool straight = false)
        {
            layout.Evaluate(frame);
            Area Prepare(SceneLayout.Layer layer, float inherited)
            {
                var item = items[layer.Index];
                float opacity = Math.Clamp(frame[layer.Id].Opacity, 0, 1) * inherited;
                // Matte inputs have their own transform and alpha. Display ancestry must
                // not attenuate the same mask again when it lives under the target.
                item.Prepare(frame, source, Output.Width, Output.Height,
                    layer.MatteOnly ? Math.Clamp(frame[layer.Id].Opacity, 0, 1) : opacity,
                    layer.MatteOnly || visible == null || visible(layer));
                var bounds = item.Rect;
                foreach (var child in layer.Children)
                    bounds = bounds.Include(Prepare(child, layer.Style?.isolate == true ? 1 : opacity));
                item.Bounds = layer.MatteOnly || opacity <= 0 ? default : bounds;
                return item.Bounds;
            }
            foreach (var root in layout.Roots) Prepare(root, 1);
            Parallel.For(0, rows.Length, worker =>
            {
                for (int y = worker; y < Output.Height; y += rows.Length)
                {
                    int start = y * Output.Width;
                    Array.Clear(Output.Pixels, start, Output.Width);
                    foreach (var root in layout.Roots) Draw(items[root.Index], y, Output.Pixels, start, rows[worker], 0);
                    if (straight) Unpremultiply(Output.Pixels, start, start + Output.Width);
                }
            });
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private uint Mask(Item item, float x, float y)
        {
            if (item.Layer.Matte == null) return 255;
            var matte = items[item.Layer.Matte.Index];
            uint alpha = matte.Rect.Row((int)y) && x >= matte.Rect.Left && x < matte.Rect.Right
                ? matte.Sample(x, y) >> 24 : 0;
            return item.Layer.Style!.inverted ? 255 - alpha : alpha;
        }

        // Hit tests use the same matte and wipe as the visible frame.
        public bool Allows(string id, float x, float y)
        {
            x += Output.Width * .5f;
            y += Output.Height * .5f;
            for (SceneLayout.Layer? layer = layout.Get(id); layer != null; layer = layer.Group)
            {
                var item = items[layer.Index];
                if (layer.MatteOnly || layer.Alpha <= 0 || item.GroupAlpha == 0 || Mask(item, x, y) == 0 ||
                    item.Effects(0xffffffff, x, y) == 0) return false;
            }
            return true;
        }

        private void Draw(Item item, int y, int[] dest, int offset, int[][] scratch, int depth)
        {
            var bounds = item.Bounds;
            if (!bounds.Row(y)) return;
            if (item.PassThrough)
            {
                foreach (var child in item.Layer.Children)
                    Draw(items[child.Index], y, dest, offset, scratch, depth);
                return;
            }
            bool plus = item.Layer.Style?.additive == true;
            int[] row = dest;
            int start = offset;
            if (item.Isolated)
            {
                row = scratch[depth++];
                start = 0;
                Array.Clear(row, bounds.Left, bounds.Right - bounds.Left);
            }
            if (item.Rect.Row(y))
            {
                bool add = plus && !item.Isolated;
                if (item.Direct)
                {
                    var sprite = item.Sprite!;
                    int line = (y - item.Top) * sprite.Width - item.Left;
                    for (int x = item.Rect.Left; x < item.Rect.Right; ++x)
                    {
                        uint p = (uint)sprite.Pixels[line + x];
                        if (p == 0) continue;
                        row[start + x] = !add && p >= 0xff000000u ? (int)p : (int)Blend(p, (uint)row[start + x], add);
                    }
                }
                else
                    for (int x = item.Rect.Left; x < item.Rect.Right; ++x)
                    {
                        var p = item.Sample(x + .5f, y + .5f);
                        if (p != 0) row[start + x] = (int)Blend(p, (uint)row[start + x], add);
                    }
            }
            foreach (var child in item.Layer.Children)
                Draw(items[child.Index], y, row, start, scratch, depth);
            if (!item.Isolated) return;
            for (int x = bounds.Left; x < bounds.Right; ++x)
            {
                uint p = (uint)row[x];
                if (p == 0) continue;
                uint mask = Mask(item, x + .5f, y + .5f);
                if (mask == 0) continue;
                p = item.Effects(p, x + .5f, y + .5f);
                p = Scale(p, (item.GroupAlpha * mask + 127) / 255);
                dest[offset + x] = (int)Blend(p, (uint)dest[offset + x], plus);
            }
        }

        private static void Unpremultiply(int[] row, int start, int end)
        {
            for (int i = start; i < end; ++i)
            {
                uint p = (uint)row[i], a = p >> 24;
                if (a == 0 || a == 255) continue;
                uint Channel(uint n) => ((n & 255) * 255 + a / 2) / a;
                row[i] = (int)(Channel(p) | Channel(p >> 8) << 8 | Channel(p >> 16) << 16 | a << 24);
            }
        }
    }
}
