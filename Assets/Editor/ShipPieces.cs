using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// Lifts separate pieces (a wheel, an anchor) out of one of a ship's merged meshes, so they can move on their own
    /// or be dropped. A piece goes when its middle lies in one of the boxes, given in the mesh's own space.
    /// </summary>
    public static class ShipPieces
    {
        /// <summary>
        /// Writes the mesh without the chosen pieces to keptPath and, if partPath is given, the pieces alone to
        /// partPath, moved so that pivot is their origin. Returns the kept mesh; part is null without a partPath.
        /// </summary>
        public static Mesh Split(Mesh source, Bounds[] boxes, Vector3 pivot, string keptPath, string partPath, out Mesh part)
        {
            Vector3[] v = source.vertices;
            int[] triangles = source.triangles;
            int[] root = Pieces(v, triangles);

            var middle = new Dictionary<int, Bounds>();
            for (int i = 0; i < v.Length; i++)
            {
                if (middle.TryGetValue(root[i], out Bounds b)) { b.Encapsulate(v[i]); middle[root[i]] = b; }
                else middle[root[i]] = new Bounds(v[i], Vector3.zero);
            }
            var lifted = new HashSet<int>();
            foreach (var piece in middle)
                foreach (Bounds box in boxes)
                    if (box.Contains(piece.Value.center)) { lifted.Add(piece.Key); break; }

            var keep = new List<int>();
            var take = new List<int>();
            for (int t = 0; t < triangles.Length; t += 3)
                (lifted.Contains(root[triangles[t]]) ? take : keep).AddRange(new[] { triangles[t], triangles[t + 1], triangles[t + 2] });

            Mesh kept = Object.Instantiate(source);
            kept.name = source.name;
            kept.subMeshCount = 1;
            kept.SetTriangles(keep, 0);
            kept = Save(kept, keptPath);

            part = null;
            if (partPath != null)
            {
                Mesh lone = Object.Instantiate(source);
                lone.name = System.IO.Path.GetFileNameWithoutExtension(partPath);
                var moved = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) moved[i] = v[i] - pivot;
                lone.subMeshCount = 1;
                lone.vertices = moved;
                lone.SetTriangles(take, 0);
                lone.RecalculateBounds();
                part = Save(lone, partPath);
            }
            Debug.Log($"{source.name}: lifted {lifted.Count} pieces ({take.Count / 3} triangles).");
            return kept;
        }

        static Mesh Save(Mesh mesh, string path)
        {
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old != null) { MeshOverwrite.Into(old, mesh); Object.DestroyImmediate(mesh); mesh = old; }
            else AssetDatabase.CreateAsset(mesh, path);
            AssetDatabase.SaveAssets();
            return mesh;
        }

        /// <summary>Which separate piece each vertex belongs to; split vertices at the same spot count as one piece.</summary>
        public static int[] Pieces(Vector3[] v, int[] triangles)
        {
            var parent = new int[v.Length];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Join(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[b] = a; }

            for (int i = 0; i < triangles.Length; i += 3) { Join(triangles[i], triangles[i + 1]); Join(triangles[i], triangles[i + 2]); }
            var seen = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = Vector3Int.RoundToInt(v[i] * 1000f);
                if (seen.TryGetValue(key, out int other)) Join(i, other); else seen[key] = i;
            }
            var root = new int[v.Length];
            for (int i = 0; i < v.Length; i++) root[i] = Find(i);
            return root;
        }
    }
}
