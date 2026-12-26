using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// The Amberwake ships are built from real planks and spars but come with one flat material. This writes each
    /// piece's own shade (R), the dark upper band and the long wales of a hull (G) and the way the piece runs (B) into
    /// the vertex colour, for StylizedSurface's "Each Plank Its Own Colour" with "Pattern Follows Model" on.
    /// Meshes are z-up with the keel along y, as the FBX brings them.
    /// </summary>
    public static class ShipPlankBaker
    {
        const float BandFrom = 0.6f, BandFull = 0.74f, WaleShade = 0.85f, BandShade = 0.8f;

        [MenuItem("AbyssalTide/Bake Ship Planks (selected hull)")]
        static void BakeHull() => BakeSelected(true);

        [MenuItem("AbyssalTide/Bake Ship Planks (selected spars)")]
        static void BakeSpars() => BakeSelected(false);

        static void BakeSelected(bool hull)
        {
            var filter = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<MeshFilter>() : null;
            if (filter == null) { Debug.LogWarning("Select a ship's Hull or Rigging object first."); return; }
            string path = "Assets/Environment/Meshes/" + filter.transform.parent.name + "_" + filter.name + "_Planks.asset";
            Undo.RecordObject(filter, "Bake ship planks");
            filter.sharedMesh = Bake(filter.sharedMesh, path, hull);
        }

        public static Mesh Bake(Mesh source, string path, bool hull)
        {
            Vector3[] v = source.vertices;
            int[] root = ShipPieces.Pieces(v, source.triangles);

            var bounds = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                if (bounds.TryGetValue(root[i], out Bounds b)) { b.Encapsulate(v[i]); bounds[root[i]] = b; }
                else bounds[root[i]] = new Bounds(v[i], Vector3.zero);
            }

            // Keel and gunwale height along the length, so the band follows the sheer instead of a level line.
            const float Bin = 0.5f;
            float start = source.bounds.min.y;
            int bins = Mathf.CeilToInt(source.bounds.size.y / Bin) + 1;
            var low = new float[bins];
            var high = new float[bins];
            for (int k = 0; k < bins; k++) { low[k] = float.MaxValue; high[k] = float.MinValue; }
            foreach (Vector3 p in v)
            {
                int k = Mathf.Clamp((int)((p.y - start) / Bin), 0, bins - 1);
                low[k] = Mathf.Min(low[k], p.z);
                high[k] = Mathf.Max(high[k], p.z);
            }

            var shade = new Dictionary<int, Color32>();
            foreach (var piece in bounds)
            {
                Bounds b = piece.Value;
                int k = Mathf.Clamp((int)((b.center.y - start) / Bin), 0, bins - 1);
                float up = Mathf.InverseLerp(low[k], high[k], b.center.z);
                bool wale = b.size.y > source.bounds.size.y * 0.55f;
                float dark = !hull ? 0f : wale ? WaleShade : Mathf.SmoothStep(0f, BandShade, Mathf.InverseLerp(BandFrom, BandFull, up));
                float own = Hash(piece.Key);
                // Longest side, named as the shader sees the model (x, up, along the keel).
                byte runs = b.size.x >= b.size.y && b.size.x >= b.size.z ? (byte)0 : b.size.z >= b.size.y ? (byte)128 : (byte)255;
                shade[piece.Key] = new Color32((byte)(own * 255f), (byte)(dark * 255f), runs, 255);
            }

            var colours = new Color32[v.Length];
            for (int i = 0; i < v.Length; i++) colours[i] = shade[root[i]];

            Mesh baked = Object.Instantiate(source);
            baked.name = System.IO.Path.GetFileNameWithoutExtension(path);
            baked.colors32 = colours;
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { MeshOverwrite.Into(old, baked); Object.DestroyImmediate(baked); baked = old; }
            else AssetDatabase.CreateAsset(baked, path);
            AssetDatabase.SaveAssets();
            Debug.Log($"Baked {bounds.Count} planks into {path}");
            return baked;
        }

        static float Hash(int n)
        {
            unchecked { uint h = (uint)n * 747796405u + 2891336453u; h = ((h >> 16) ^ h) * 0x45d9f3bu; h = (h >> 16) ^ h; return (h & 0xffff) / 65535f; }
        }
    }
}
