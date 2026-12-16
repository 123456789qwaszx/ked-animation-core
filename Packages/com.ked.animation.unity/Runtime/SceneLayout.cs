#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Ked.Animation.Core;

namespace Ked.Animation.Presentation
{
    [Serializable]
    public sealed class VisualLink
    {
        // JsonUtility uses fields. Empty strings represent the stage.
        public string node = "";
        public string group = "";
        public string clip = "";
    }

    internal readonly struct ClipBounds
    {
        public readonly float Left, Bottom, Right, Top;
        public ClipBounds(float left, float bottom, float right, float top)
        {
            Left = left; Bottom = bottom; Right = right; Top = top;
        }

        public ClipBounds Intersect(ClipBounds b) => new ClipBounds(Math.Max(Left,b.Left),Math.Max(Bottom,b.Bottom),
            Math.Min(Right,b.Right),Math.Min(Top,b.Top));

        public static ClipBounds From(Matrix4x4 world,float width,float height)
        {
            float x = (Math.Abs(world.M11)*width+Math.Abs(world.M21)*height)*.5f;
            float y = (Math.Abs(world.M12)*width+Math.Abs(world.M22)*height)*.5f;
            return new ClipBounds(world.M41-x,world.M42-y,world.M41+x,world.M42+y);
        }
    }

    // This file is linked into Studio and compiled in the Unity adapter. No engine references.
    internal sealed class SceneLayout
    {
        internal sealed class Layer
        {
            internal readonly string Id;
            internal readonly int Index;
            internal readonly List<Layer> Children = new List<Layer>();
            internal Layer? Group, Source, Matte;
            internal CompositeLayer? Style;
            internal bool MatteOnly;
            internal float Order, Alpha;
            internal ClipBounds? Mask, Clip;
            internal Layer(string id,int index) { Id=id; Index=index; }
        }

        private readonly Dictionary<string,Layer> layers = new Dictionary<string,Layer>(StringComparer.Ordinal);
        private readonly List<Layer> roots = new List<Layer>();
        private readonly List<Layer> result = new List<Layer>();
        private static readonly Comparison<Layer> Compare = (a,b) =>
            a.Order==b.Order ? a.Index.CompareTo(b.Index) : a.Order.CompareTo(b.Order);

        internal int Count => layers.Count;
        internal IReadOnlyList<Layer> Roots => roots;
        internal Layer Get(string id) => layers.TryGetValue(id, out var layer) ? layer :
            throw new ArgumentException("합성 대상을 찾을 수 없습니다. " + id);
        internal CompositeLayer[] Composition { get; }

        public SceneLayout(IReadOnlyList<RigNode> nodes,VisualLink[] links,CompositeLayer[]? composition = null)
        {
            if(links.Length!=nodes.Count)throw new ArgumentException("표시 관계 개수가 맞지 않습니다.");
            foreach(var link in links)
                if(link==null || string.IsNullOrEmpty(link.node) || !layers.TryAdd(link.node,new Layer(link.node,layers.Count)))
                    throw new ArgumentException("표시 관계가 중복되거나 비어 있습니다.");
            Layer? Find(string id) => string.IsNullOrEmpty(id) ? null : layers.TryGetValue(id,out var layer) ? layer
                : throw new ArgumentException("연결 대상이 없습니다. "+id);
            foreach(var node in nodes)
                if(!layers.ContainsKey(node.Name))throw new ArgumentException("표시 대상이 없습니다. "+node.Name);
            foreach(var link in links)
            {
                var layer=layers[link.node];
                layer.Group=Find(link.group);
                layer.Source=Find(link.clip);
                (layer.Group?.Children ?? roots).Add(layer);
            }
            foreach(var layer in layers.Values)
            {
                Check(layer,true);
                Check(layer,false);
            }
            Composition = composition ?? Array.Empty<CompositeLayer>();
            CompositeLayer.Bind(this, Composition);
        }

        private static void Check(Layer start,bool group)
        {
            int depth=0;
            for(Layer? p=start;p!=null;p=group ? p.Group : p.Source)
                if(++depth>129)throw new ArgumentException((group ? "표시 그룹" : "클리핑")+"에 순환 또는 128단계 초과 연결이 있습니다.");
        }

        public IReadOnlyList<Layer> Evaluate(RigFrame frame)
        {
            foreach(var layer in layers.Values)
            {
                float Read(string key) => frame.Pose.TryGet(new ChannelId(layer.Id,key),out var value) ? value.Number : 0;
                layer.Order=Read("drawOrder");
                layer.Mask=Read("mask")>=.5f ? ClipBounds.From(frame[layer.Id].World,
                    Math.Max(0,Read("size.x")),Math.Max(0,Read("size.y"))) : (ClipBounds?)null;
            }
            result.Clear();
            Append(roots,frame,1);
            return result;
        }

        private void Append(List<Layer> siblings,RigFrame frame,float opacity)
        {
            if(siblings.Count>1)siblings.Sort(Compare);
            foreach(var layer in siblings)
            {
                layer.Alpha=frame[layer.Id].Opacity*opacity;
                layer.Clip=null;
                for(var source=layer.Source;source!=null;source=source.Source)
                    if(source.Mask is ClipBounds mask)layer.Clip=layer.Clip?.Intersect(mask) ?? mask;
                result.Add(layer);
                Append(layer.Children,frame,layer.Alpha);
            }
        }
    }
}
