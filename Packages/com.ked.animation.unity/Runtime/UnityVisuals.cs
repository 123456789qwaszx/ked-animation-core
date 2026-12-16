using System;
using Ked.Animation.Presentation;
using System.Collections.Generic;
using UnityEngine;

namespace Ked.Animation.Unity
{
    [Serializable]
    public sealed class SpriteSlot
    {
        public string Id;
        public Sprite Sprite;
    }

    [Serializable]
    public sealed class ShaderChannel
    {
        public string Channel = "shader.wipe";
        public string Property = "_Wipe";
    }

    [Serializable]
    public sealed class MaterialSlot
    {
        public string Node;
        public Material Material;
        public ShaderChannel[] Floats = Array.Empty<ShaderChannel>();
    }

    /// <summary>Host-owned sprites and material templates. Each rendered instance owns its material clones.</summary>
    [Serializable]
    public sealed class UnityVisuals
    {
        [NonSerialized] public VisualLink[] Layout;
        [NonSerialized] public CompositeLayer[] Composition;
        public SpriteSlot[] Sprites = Array.Empty<SpriteSlot>();
        public MaterialSlot[] Materials = Array.Empty<MaterialSlot>();

        internal Dictionary<string, Sprite> SpriteIndex()
        {
            var index = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            foreach (var item in Sprites)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Id) || item.Id == "$solid" ||
                    item.Sprite == null || !index.TryAdd(item.Id, item.Sprite))
                    throw new ArgumentException("Missing, reserved or duplicate sprite slot " + item?.Id);
            }
            return index;
        }
    }
}
