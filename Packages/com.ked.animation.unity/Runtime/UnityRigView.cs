using System;
using System.Collections.Generic;
using Ked.Animation.Core;
using Ked.Animation.Presentation;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Pose = Ked.Animation.Core.Pose;

namespace Ked.Animation.Unity
{
    // The host owns the mount. A replacement is built off-screen so a failed load preserves the live view.
    internal sealed partial class UnityRigView : IDisposable
    {
        private readonly RectTransform root;
        private readonly Dictionary<string, NodeView> index = new Dictionary<string, NodeView>(StringComparer.Ordinal);
        private readonly List<NodeView> nodes = new List<NodeView>();
        private readonly List<List<NodeView>> siblingGroups = new List<List<NodeView>>();
        private readonly List<Material> owned = new List<Material>();
        private readonly Dictionary<string, Sprite> sprites;
        private static readonly Comparison<NodeView> DrawOrder = Compare;
        private readonly SceneLayout layout;
        private readonly Dictionary<string, DisplayBranch> branches = new Dictionary<string, DisplayBranch>();
        private bool disposed;

        public UnityRigView(RectTransform mount, TimelinePlayer clock, UnityVisuals resources)
        {
            sprites = resources.SpriteIndex();
            var materials = new Dictionary<string, MaterialSlot>(StringComparer.Ordinal);
            foreach (var item in resources.Materials)
                if (item == null || string.IsNullOrEmpty(item.Node) || item.Material == null ||
                    !materials.TryAdd(item.Node, item))
                    throw new ArgumentException("Invalid material slot " + item?.Node);

            var asset = clock.Asset;
            var rest = asset.Rig.RestPose();
            ValidateSprites(asset, rest);
            if (resources.Layout != null) layout = new SceneLayout(asset.Rig.Nodes, resources.Layout, resources.Composition);
            if (resources.Composition != null && resources.Composition.Length != 0)
            {
                if (layout == null || materials.Count != 0)
                    throw new ArgumentException("Compositing requires a layout without custom material slots.");
                CompositeLayer.CheckChannels(resources.Composition, rest);
            }
            root = CreateRect("KED Animation", mount);
            root.gameObject.SetActive(false);
            try
            {
                if (layout != null && layout.Composition.Length > 0)
                {
                    composite = new CompositeView(root, layout, asset.Rig.Nodes, sprites);
                    Apply(clock.Frame);
                    return;
                }
                var parents = new Dictionary<RectTransform, List<NodeView>>();
                foreach (var node in asset.Rig.Nodes)
                {
                    var parent = node.Parent == null ? root : index[node.Parent].Rect;
                    if (layout != null)
                    {
                        var branch = new DisplayBranch(root, node, asset.Rig.Nodes);
                        branches.Add(node.Name, branch);
                        parent = branch.Mount;
                    }
                    var rect = CreateRect(node.Name, parent);
                    materials.Remove(node.Name, out var slot);
                    var view = new NodeView(rect, node.Name, nodes.Count, rest, slot, owned, layout == null);
                    nodes.Add(view);
                    index.Add(node.Name, view);
                    if (layout != null) continue;
                    if (!parents.TryGetValue(parent, out var group))
                    {
                        group = new List<NodeView>();
                        parents.Add(parent, group);
                        siblingGroups.Add(group);
                    }
                    group.Add(view);
                }
                if (materials.Count > 0) throw new ArgumentException("A material targets an unknown node.");
                Apply(clock.Frame);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void ValidateSprites(AnimationAsset asset, Pose rest)
        {
            foreach (var pair in rest)
                if (pair.Key.Property == "sprite") RequireSprite(pair.Value);
            foreach (var lane in asset.Timeline.Layers)
                foreach (var instance in lane.Instances)
                    foreach (var track in instance.Clip.Tracks)
                        if (track.Id.Property == "sprite" && instance.Includes(track.Id))
                            foreach (var key in track.Keys) RequireSprite(key.Value);
        }

        private void RequireSprite(AnimationValue value)
        {
            if (value.Kind != ValueKind.Token) throw new ArgumentException("sprite requires a token.");
            string id = value.Token;
            if (id.Length > 0 && id != "$solid" && !sprites.ContainsKey(id))
                throw new ArgumentException("No sprite is registered for " + id);
        }

        private static RectTransform CreateRect(string name, RectTransform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.pivot = rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition3D = Vector3.zero;
            return rect;
        }

        public void Show() => root.gameObject.SetActive(true);
        public RectTransform GetNode(string id) => composite != null ? composite.Nodes[id] : index[id].Rect;

        public void Apply(RigFrame frame)
        {
            if (composite != null)
            {
                composite.Apply(frame);
                return;
            }
            if (layout != null)
            {
                int position = 0;
                foreach (var layer in layout.Evaluate(frame))
                {
                    branches[layer.Id].Apply(frame,layer.Clip,position++);
                    index[layer.Id].Apply(frame,sprites,layer.Alpha);
                }
                return;
            }
            bool reorder = false;
            foreach (var view in nodes) reorder |= view.Apply(frame, sprites);
            if (!reorder) return;
            foreach (var group in siblingGroups)
            {
                if (group.Count < 2) continue;
                group.Sort(DrawOrder);
                for (int i = 0; i < group.Count; i++)
                    if (group[i].Rect.GetSiblingIndex() != i) group[i].Rect.SetSiblingIndex(i);
            }
        }

        private static int Compare(NodeView x, NodeView y)
        {
            int order = x.Order.CompareTo(y.Order);
            return order != 0 ? order : x.Ordinal.CompareTo(y.Ordinal);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            composite?.Dispose();
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Release(root.gameObject);
            }
            foreach (var material in owned) Release(material);
            owned.Clear();
        }

        private static void Release(Object item)
        {
            if (item == null) return;
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        // The clip and draw position belong to a separate branch. Copying local TRS avoids
        // decomposing a sheared or mirrored world matrix when display and rig parents differ.
        private sealed class DisplayBranch
        {
            private readonly RectTransform slot, origin;
            private readonly RectMask2D mask;
            private readonly List<(string id,RectTransform rect)> path = new List<(string,RectTransform)>();
            public RectTransform Mount { get; }

            public DisplayBranch(RectTransform root,RigNode node,IReadOnlyList<RigNode> nodes)
            {
                slot=CreateRect("Layer",root);
                mask=slot.gameObject.AddComponent<RectMask2D>();
                origin=CreateRect("Origin",slot);
                var ids=new Stack<string>();
                var parent=node.Parent;
                for (int i=nodes.Count-1;i>=0 && parent!=null;i--)
                    if(nodes[i].Name==parent)
                    {
                        ids.Push(parent);
                        parent=nodes[i].Parent;
                    }
                var mount=origin;
                foreach(var id in ids)
                {
                    mount=CreateRect(id,mount);
                    path.Add((id,mount));
                }
                Mount=mount;
            }

            public void Apply(RigFrame frame,ClipBounds? bounds,int position)
            {
                if(slot.GetSiblingIndex()!=position)slot.SetSiblingIndex(position);
                mask.enabled=bounds.HasValue;
                if(bounds is ClipBounds b)
                {
                    bool visible=b.Left<b.Right && b.Bottom<b.Top;
                    if(slot.gameObject.activeSelf!=visible)slot.gameObject.SetActive(visible);
                    var offset=new Vector2((b.Left+b.Right)*.5f,(b.Bottom+b.Top)*.5f);
                    slot.sizeDelta=new Vector2(Mathf.Max(0,b.Right-b.Left),Mathf.Max(0,b.Top-b.Bottom));
                    slot.anchoredPosition=offset;
                    origin.anchoredPosition=-offset;
                }
                else if(!slot.gameObject.activeSelf)slot.gameObject.SetActive(true);
                foreach(var item in path) ApplyTransform(item.rect,frame[item.id]);
            }
        }

        private static void ApplyTransform(RectTransform rect,NodeTransform transform)
        {
            var p = transform.Local.Translation;
            var q = transform.LocalRotation;
            var s = transform.LocalScale;
            rect.anchoredPosition3D = new Vector3(p.X,p.Y,p.Z);
            rect.localRotation = new Quaternion(q.X,q.Y,q.Z,q.W);
            rect.localScale = new Vector3(s.X,s.Y,s.Z);
        }

        private sealed class NodeView
        {
            private readonly string name;
            private readonly Image image;
            private readonly RectMask2D mask;
            private readonly Material material;
            private readonly List<(ChannelId channel, int property)> floats = new List<(ChannelId, int)>();
            private string lastSprite;
            public RectTransform Rect { get; }
            public int Ordinal { get; }
            public float Order { get; private set; } = float.NaN;

            public NodeView(RectTransform rect, string name, int ordinal, Pose rest, MaterialSlot slot, List<Material> owned, bool inheritedMask)
            {
                Rect = rect;
                Ordinal = ordinal;
                this.name = name;
                foreach (var property in new[] { "size.x", "size.y", "color.r", "color.g", "color.b",
                    "color.a", "drawOrder", "mask" })
                    if (rest.TryGet(new ChannelId(name, property), out var v) && v.Kind != ValueKind.Number)
                        throw new ArgumentException("Expected a number on " + name + "." + property);

                if (inheritedMask && rest.TryGet(new ChannelId(name, "mask"), out _))
                    mask = rect.gameObject.AddComponent<RectMask2D>();
                if (rest.TryGet(new ChannelId(name, "sprite"), out _))
                {
                    image = rect.gameObject.AddComponent<Image>();
                    image.raycastTarget = false;
                }
                if (slot == null) return;
                if (image == null) throw new ArgumentException("Material needs an image on " + name);
                material = new Material(slot.Material);
                owned.Add(material);
                image.material = material;
                var used = new HashSet<int>();
                foreach (var binding in slot.Floats)
                {
                    if (binding == null || string.IsNullOrWhiteSpace(binding.Property))
                        throw new ArgumentException("Invalid material binding on " + name);
                    var id = new ChannelId(name, binding.Channel);
                    int property = Shader.PropertyToID(binding.Property);
                    if (!rest.TryGet(id, out var initial) || initial.Kind != ValueKind.Number ||
                        !material.HasProperty(property) || !used.Add(property))
                        throw new ArgumentException("Invalid shader binding " + id + " -> " + binding.Property);
                    floats.Add((id, property));
                }
            }

            private float Read(Pose pose, string key, float fallback) =>
                pose.TryGet(new ChannelId(name, key), out var value) ? value.Number : fallback;

            public bool Apply(RigFrame frame, Dictionary<string, Sprite> sprites, float? alpha = null)
            {
                var pose = frame.Pose;
                var transform = frame[name];
                // The pivot offset is already included in the matrix translation. Applying it twice drifts.
                ApplyTransform(Rect,transform);
                if (mask != null) mask.enabled = Read(pose, "mask", 0) >= .5f;
                var size = Vector2.zero;
                if (image != null)
                {
                    string token = pose[new ChannelId(name, "sprite")].Token;
                    if (lastSprite != token)
                    {
                        image.sprite = token.Length == 0 || token == "$solid" ? null : sprites[token];
                        image.enabled = token.Length != 0;
                        lastSprite = token;
                    }
                    if (image.sprite != null) size = image.sprite.rect.size;
                    image.color = new Color(Read(pose, "color.r", 1), Read(pose, "color.g", 1),
                        Read(pose, "color.b", 1), Mathf.Clamp01(Read(pose, "color.a", 1)) * (alpha ?? transform.WorldOpacity));
                    foreach (var binding in floats)
                        material.SetFloat(binding.property, pose[binding.channel].Number);
                }
                Rect.sizeDelta = new Vector2(Mathf.Max(0, Read(pose, "size.x", size.x)),
                    Mathf.Max(0, Read(pose, "size.y", size.y)));
                float order = Read(pose, "drawOrder", 0);
                if (Order == order) return false;
                Order = order;
                return true;
            }
        }
    }
}
