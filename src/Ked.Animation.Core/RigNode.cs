#nullable enable
using System;
using System.Numerics;

namespace Ked.Animation.Core
{
    public sealed class RigNode
    {
        public string Name { get; }
        public string? Parent { get; }

        public RigNode(string name, string? parent = null)
        {
            Name = Check.Name(name, nameof(name));
            Parent = parent == null ? null : Check.Name(parent, nameof(parent));
        }

        internal void Validate(string property, ValueKind kind)
        {
            switch (property)
            {
                case "orientation":
                    if (kind != ValueKind.Rotation) throw new ArgumentException("Expected rotation on " + Name);
                    break;
                case "position.x":
                case "position.y":
                case "position.z":
                case "scale.x":
                case "scale.y":
                case "scale.z":
                case "rotation.x":
                case "rotation.y":
                case "rotation.z":
                case "pivot.x":
                case "pivot.y":
                case "pivot.z":
                case "opacity":
                    if (kind != ValueKind.Number) throw new ArgumentException("Expected number on " + Name + "." + property);
                    break;
            }
        }

        internal NodeTransform Evaluate(Pose pose, in NodeTransform parent)
        {
            float Read(string property, float fallback = 0) =>
                pose.TryGet(new ChannelId(Name, property), out var value) ? value.Number : fallback;
            var position = new Vector3(Read("position.x"), Read("position.y"), Read("position.z"));
            var scale = new Vector3(Read("scale.x", 1), Read("scale.y", 1), Read("scale.z", 1));
            var pivot = new Vector3(Read("pivot.x"), Read("pivot.y"), Read("pivot.z"));
            Matrix4x4 rotation;
            if (pose.TryGet(new ChannelId(Name, "orientation"), out var q))
                rotation = Matrix4x4.CreateFromQuaternion(q.Rotation);
            else
            {
                const float radians = (float)Math.PI / 180;
                rotation = Matrix4x4.CreateRotationX(Read("rotation.x") * radians)
                         * Matrix4x4.CreateRotationY(Read("rotation.y") * radians)
                         * Matrix4x4.CreateRotationZ(Read("rotation.z") * radians);
            }
            // System.Numerics uses row vectors. Keep shear from non-uniform parent scales intact.
            var local = Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateScale(scale) * rotation
                      * Matrix4x4.CreateTranslation(pivot + position);
            float opacity = Math.Clamp(Read("opacity", 1), 0, 1);
            // Do not decompose local: zero scale and mirrored axes must retain their authored rotation.
            var orientation = q.Kind == ValueKind.Rotation ? q.Rotation : Quaternion.CreateFromRotationMatrix(rotation);
            return new NodeTransform(local, local * parent.World, opacity, opacity * parent.WorldOpacity,
                orientation, scale);
        }
    }

    public readonly struct NodeTransform
    {
        public Matrix4x4 Local { get; }
        public Matrix4x4 World { get; }
        public Quaternion LocalRotation { get; }
        public Vector3 LocalScale { get; }
        public float Opacity { get; }
        public float WorldOpacity { get; }
        internal static readonly NodeTransform Identity = new NodeTransform(Matrix4x4.Identity, Matrix4x4.Identity, 1, 1, Quaternion.Identity, Vector3.One);

        internal NodeTransform(Matrix4x4 local, Matrix4x4 world, float opacity, float worldOpacity,
            Quaternion localRotation, Vector3 localScale)
        {
            Local = local;
            LocalRotation = localRotation;
            LocalScale = localScale;
            World = world;
            Opacity = opacity;
            WorldOpacity = worldOpacity;
            // NaNs also fail this comparison.
            if (!(Math.Abs(world.M11) <= float.MaxValue && Math.Abs(world.M12) <= float.MaxValue &&
                  Math.Abs(world.M13) <= float.MaxValue && Math.Abs(world.M21) <= float.MaxValue &&
                  Math.Abs(world.M22) <= float.MaxValue && Math.Abs(world.M23) <= float.MaxValue &&
                  Math.Abs(world.M31) <= float.MaxValue && Math.Abs(world.M32) <= float.MaxValue &&
                  Math.Abs(world.M33) <= float.MaxValue && Math.Abs(world.M41) <= float.MaxValue &&
                  Math.Abs(world.M42) <= float.MaxValue && Math.Abs(world.M43) <= float.MaxValue))
                throw new ArithmeticException("Non-finite world transform.");
        }
    }
}
