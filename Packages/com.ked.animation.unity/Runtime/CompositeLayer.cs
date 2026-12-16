#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using Ked.Animation.Core;

namespace Ked.Animation.Presentation
{
    // Serializable fields are read by both JsonUtility and the Studio bundle writer.
    [Serializable]
    public sealed class CompositeEffect
    {
        public string kind = "";
        public bool bypass;
        public int rgb = 0xffffff;
        public float gain = 1;
    }

    [Serializable]
    public sealed class CompositeLayer
    {
        public string node = "";
        public bool isolate, additive, inverted;
        public string matte = "";
        public CompositeEffect[] effects = Array.Empty<CompositeEffect>();

        internal static void Bind(SceneLayout layout, CompositeLayer[] layers)
        {
            foreach (var item in layers)
            {
                if (item == null || string.IsNullOrEmpty(item.node) || item.effects == null || item.matte == null)
                    throw new ArgumentException("합성 설정이 비어 있습니다.");
                var target = layout.Get(item.node);
                if (target.Style != null) throw new ArgumentException("중복된 합성 대상 " + item.node);
                target.Style = item;
                var names = new HashSet<string>();
                foreach (var fx in item.effects)
                {
                    if (fx == null || (fx.kind != "flash" && fx.kind != "tint" && fx.kind != "wipe") ||
                        !names.Add(fx.kind) || fx.rgb < 0 || fx.rgb > 0xffffff || !(fx.gain >= 0 && fx.gain <= 4))
                        throw new ArgumentException($"지원하지 않거나 중복된 효과 {item.node} / {fx?.kind}");
                }
                if (item.matte.Length == 0) continue;
                var matte = layout.Get(item.matte);
                if (target == matte || matte.Children.Count > 0)
                    throw new ArgumentException("매트에는 별도 그림 레이어를 지정하세요. " + item.node);
                matte.MatteOnly = true;
                target.Matte = matte;
            }
            foreach (var item in layers)
                if (layout.Get(item.node).MatteOnly)
                    throw new ArgumentException("매트 입력 자체에는 효과를 적용할 수 없습니다. " + item.node);
        }

        internal static void CheckChannels(CompositeLayer[] layers, Pose rest)
        {
            foreach (var item in layers)
            {
                if (item.matte.Length > 0 && (!rest.TryGet(new ChannelId(item.matte, "sprite"), out var sprite) ||
                    sprite.Kind != ValueKind.Token || sprite.Token == "$solid" || sprite.Token.Length == 0))
                    throw new ArgumentException("매트에는 PNG가 필요합니다. " + item.matte);
                foreach (var fx in item.effects)
                    if (!rest.TryGet(new ChannelId(item.node, "fx." + fx.kind), out var amount) || amount.Kind != ValueKind.Number)
                        throw new ArgumentException($"강도 채널이 없습니다. {item.node} / {fx.kind}");
            }
        }
    }

    // Top-left scan order, premultiplied sRGB bytes. R occupies the least significant byte.
    internal sealed class PixelPlane
    {
        internal readonly int Width, Height;
        internal readonly int[] Pixels;
        public PixelPlane(int width, int height)
        {
            Width = width;
            Height = height;
            Pixels = new int[checked(width * height)];
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint Lerp(uint a, uint b, uint t)
        {
            const uint mask = 0x00ff00ff;
            uint redBlue = ((a & mask) * (256 - t) + (b & mask) * t + 0x00800080) >> 8;
            uint greenAlpha = ((a >> 8 & mask) * (256 - t) + (b >> 8 & mask) * t + 0x00800080);
            return (redBlue & mask) | (greenAlpha & 0xff00ff00);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal uint Sample(float u, float v)
        {
            float x = Math.Clamp(u * Width - .5f, 0, Width - 1);
            float y = Math.Clamp(v * Height - .5f, 0, Height - 1);
            int i = (int)y * Width + (int)x;
            uint tx = (uint)((x - (int)x) * 256 + .5f);
            uint ty = (uint)((y - (int)y) * 256 + .5f);
            if ((tx | ty) == 0) return (uint)Pixels[i];
            int j = (int)x == Width - 1 ? i : i + 1;
            int below = (int)y == Height - 1 ? 0 : Width;
            return Lerp(Lerp((uint)Pixels[i], (uint)Pixels[j], tx),
                Lerp((uint)Pixels[i + below], (uint)Pixels[j + below], tx), ty);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Scale(uint value, uint amount)
        {
            if (amount == 255) return value;
            const uint mask = 0x00ff00ff;
            uint a = (value & mask) * amount + 0x00800080;
            uint b = ((value >> 8) & mask) * amount + 0x00800080;
            return ((a + ((a >> 8) & mask)) >> 8 & mask) | ((b + ((b >> 8) & mask)) & 0xff00ff00);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Blend(uint src, uint dst, bool additive)
        {
            if (!additive) return src + Scale(dst, 255 - (src >> 24));
            return Math.Min(255u, (src & 255) + (dst & 255)) |
                Math.Min(0xff00u, (src & 0xff00) + (dst & 0xff00)) |
                Math.Min(0xff0000u, (src & 0xff0000) + (dst & 0xff0000)) |
                Math.Min(255u, (src >> 24) + (dst >> 24)) << 24;
        }

        internal static uint Rgba(float red, float green, float blue, float alpha) =>
            Byte(red) | Byte(green) << 8 | Byte(blue) << 16 | Byte(alpha) << 24;
        internal static uint Byte(float v) => (uint)(Math.Clamp(v, 0, 1) * 255 + .5f);
    }

    internal struct ColorTransform
    {
        private Vector3 scale, offset;
        public bool Active;
        public void Reset()
        {
            scale = Vector3.One;
            offset = Vector3.Zero;
            Active = false;
        }

        public void Append(bool flash, Vector3 color, float amount)
        {
            var factor = flash ? new Vector3(1 - amount) : Vector3.Lerp(Vector3.One, color, amount);
            scale *= factor;
            offset *= factor;
            if (flash) offset += color * amount;
            Active = true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public uint Apply(uint p)
        {
            uint a = p >> 24;
            return a << 24 | (uint)((p & 255) * scale.X + a * offset.X + .5f) |
                (uint)((p >> 8 & 255) * scale.Y + a * offset.Y + .5f) << 8 |
                (uint)((p >> 16 & 255) * scale.Z + a * offset.Z + .5f) << 16;
        }
    }
}
