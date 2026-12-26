using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The painted shaders lay their brushwork in world space, so pieces of a building read as one wall. On a ship that
    /// sails and rides the swell that brushwork would slide over everything like moving shadows; this swaps its
    /// materials for copies whose brushwork is fixed to each piece.
    /// </summary>
    public static class PaintFollow
    {
        static readonly int s_follow = Shader.PropertyToID("_Follow");
        static readonly Dictionary<Material, Material> s_copies = new Dictionary<Material, Material>();
        static readonly List<Material> s_list = new List<Material>();

        public static void Apply(Transform root)
        {
            foreach (Renderer part in root.GetComponentsInChildren<Renderer>(true))
            {
                part.GetSharedMaterials(s_list);
                bool changed = false;
                for (int i = 0; i < s_list.Count; i++)
                {
                    Material copy = Follower(s_list[i]);
                    if (copy == s_list[i]) continue;
                    s_list[i] = copy;
                    changed = true;
                }
                if (changed) part.SetSharedMaterials(s_list);
            }
        }

        static Material Follower(Material source)
        {
            if (source == null || !source.HasProperty(s_follow) || source.GetFloat(s_follow) > 0.5f) return source;
            if (s_copies.ContainsValue(source)) return source;
            if (!s_copies.TryGetValue(source, out Material copy))
            {
                copy = new Material(source) { name = source.name + " (Ship)" };
                copy.SetFloat(s_follow, 1f);
                s_copies.Add(source, copy);
            }
            return copy;
        }
    }
}
