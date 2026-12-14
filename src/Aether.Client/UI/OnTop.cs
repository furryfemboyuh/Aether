using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Aether.Client.UI
{
    /// <summary>
    /// Makes world-space UI draw over the world, so walls, the floor and your own hands never hide it.
    /// Every graphic gets a copy of its material whose depth test always passes and which renders in the overlay queue.
    /// </summary>
    internal static class OnTop
    {
        private const int OverlayQueue = 4000;
        private static readonly int ZTestMode = Shader.PropertyToID("unity_GUIZTestMode");
        private static readonly Dictionary<Material, Material> Copies = new Dictionary<Material, Material>();
        private static readonly HashSet<Material> Made = new HashSet<Material>();
        private static readonly List<Graphic> Graphics = new List<Graphic>();

        /// <summary>Applies to every graphic under <paramref name="root"/>. Safe to call again after a rebuild.</summary>
        public static void Apply(GameObject root)
        {
            root.GetComponentsInChildren(true, Graphics);
            foreach (var g in Graphics)
            {
                if (g == null) continue;
                switch (g)
                {
                    case TMP_SubMeshUI sub:
                        if (sub.sharedMaterial != null) sub.sharedMaterial = For(sub.sharedMaterial);
                        break;
                    case TMP_Text text:
                        if (text.fontSharedMaterial != null) text.fontSharedMaterial = For(text.fontSharedMaterial);
                        break;
                    default:
                        var material = g.material;
                        if (material != null) g.material = For(material);
                        break;
                }
            }
            Graphics.Clear();
        }

        private static Material For(Material source)
        {
            if (Made.Contains(source)) return source;
            if (Copies.TryGetValue(source, out var copy) && copy != null) return copy;

            copy = new Material(source) { name = source.name + " (Aether on top)", hideFlags = HideFlags.HideAndDontSave };
            copy.SetInt(ZTestMode, (int)CompareFunction.Always);
            copy.renderQueue = OverlayQueue;
            Copies[source] = copy;
            Made.Add(copy);
            return copy;
        }
    }
}
