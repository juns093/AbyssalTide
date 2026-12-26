using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace AbyssalTide.EditorTools
{
    /// <summary>
    /// Measures a ship model from the inside, in the space of a chosen root: deck heights down the centreline and how
    /// far the hull planking is from the middle at a given height. Temporary mesh colliders are put on the model's
    /// meshes for the measuring and removed afterwards; back faces count, so the inside of the planking is found.
    /// </summary>
    public sealed class ShipSurvey : System.IDisposable
    {
        readonly Transform _root;
        readonly List<MeshCollider> _added = new List<MeshCollider>();
        readonly bool _backfaces;
        readonly HashSet<Collider> _mine = new HashSet<Collider>();

        public ShipSurvey(Transform root, IEnumerable<MeshFilter> parts)
        {
            _root = root;
            foreach (MeshFilter part in parts)
            {
                var collider = part.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = part.sharedMesh;
                _added.Add(collider);
                _mine.Add(collider);
            }
            _backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
            Physics.SyncTransforms();
        }

        public void Dispose()
        {
            Physics.queriesHitBackfaces = _backfaces;
            foreach (MeshCollider collider in _added) Object.DestroyImmediate(collider);
        }

        /// <summary>Heights (root space) of every upward-facing surface straight below the point, highest first.</summary>
        public List<float> FloorsAt(float x, float z, float top = 40f)
        {
            var found = new List<float>();
            Vector3 from = _root.TransformPoint(new Vector3(x, top, z));
            foreach (RaycastHit hit in Physics.RaycastAll(from, -_root.up, top * 2f))
            {
                if (!_mine.Contains(hit.collider)) continue;
                if (Vector3.Dot(hit.normal, _root.up) < 0.7f) continue;
                found.Add(_root.InverseTransformPoint(hit.point).y);
            }
            found.Sort((a, b) => b.CompareTo(a));
            return found;
        }

        /// <summary>Distance from the centreline to the first planking outwards, at this height, to port (-1) or starboard (1).</summary>
        public float SideAt(float y, float z, int side, float max = 20f)
        {
            Vector3 from = _root.TransformPoint(new Vector3(0f, y, z));
            Vector3 way = _root.TransformDirection(new Vector3(side, 0f, 0f));
            float best = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(from, way, max))
                if (_mine.Contains(hit.collider) && hit.distance < best) best = hit.distance;
            return best / _root.lossyScale.x;
        }

        /// <summary>The lowest point of the inside of the hull on the centreline.</summary>
        public float KeelAt(float z, float from)
        {
            Vector3 start = _root.TransformPoint(new Vector3(0f, from, z));
            float best = float.PositiveInfinity;
            foreach (RaycastHit hit in Physics.RaycastAll(start, -_root.up, 30f))
                if (_mine.Contains(hit.collider) && hit.distance < best) best = hit.distance;
            return from - best / _root.lossyScale.y;
        }

        public string Table(float zMin, float zMax, float step, float[] heights)
        {
            var text = new StringBuilder();
            text.Append("z | floors | keel | half-widths at y=");
            foreach (float h in heights) text.Append(h.ToString("F1")).Append(' ');
            text.AppendLine();
            for (float z = zMin; z <= zMax + 1e-3f; z += step)
            {
                List<float> floors = FloorsAt(0f, z);
                text.Append(z.ToString("F1")).Append(" | ");
                foreach (float f in floors) text.Append(f.ToString("F2")).Append(',');
                float lowest = floors.Count > 0 ? floors[floors.Count - 1] : 0f;
                text.Append(" | ").Append(KeelAt(z, lowest - 0.1f).ToString("F2")).Append(" | ");
                foreach (float h in heights)
                {
                    float p = SideAt(h, z, -1), s = SideAt(h, z, 1);
                    text.Append(float.IsInfinity(p) ? "-" : p.ToString("F2")).Append('/').Append(float.IsInfinity(s) ? "-" : s.ToString("F2")).Append(' ');
                }
                text.AppendLine();
            }
            return text.ToString();
        }
    }
}
