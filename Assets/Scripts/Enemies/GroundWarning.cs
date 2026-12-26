using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A warning painted on the floor before an enemy's blow lands: a thin dark red outline of where it will strike,
    /// and a fill that grows inside it until the moment it does. A circle fills from its middle out; a strip fills
    /// from the enemy's end to the far one. It can ride along on whoever made it, so it turns with them.
    /// </summary>
    public sealed class GroundWarning : MonoBehaviour
    {
        const float Lift = 0.05f, Line = 0.07f;
        static readonly Color Edge = new Color(0.62f, 0.08f, 0.06f, 0.75f);
        static readonly Color Fill = new Color(0.48f, 0.04f, 0.03f, 0.36f);
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static Material s_material;
        static readonly Dictionary<int, Mesh> s_meshes = new Dictionary<int, Mesh>();

        Transform _fill;
        float _age, _duration;
        bool _slows;
        bool _strip;

        public float Progress => _duration <= 0f ? 1f : Mathf.Clamp01(_age / _duration);

        /// <summary>For what falls on the player: slows with everything else while the gunner's eye potion works.</summary>
        public GroundWarning SlowedByBulletTime()
        {
            _slows = true;
            return this;
        }

        static Material Material
        {
            get
            {
                if (s_material != null) return s_material;
                s_material = new Material(Shader.Find("Sprites/Default")) { name = "Ground Warning", renderQueue = 3010 };
                return s_material;
            }
        }

        /// <summary>A round warning on the floor at this point.</summary>
        public static GroundWarning Circle(Vector3 centre, float radius, float duration, Transform follow = null)
        {
            GroundWarning warning = Make("Warning Circle", duration);
            warning.transform.position = centre + Vector3.up * Lift;
            warning.transform.localScale = new Vector3(radius, 1f, radius);
            warning.Part("Edge", Ring(), Edge, Vector3.zero, Vector3.one);
            warning._fill = warning.Part("Fill", Disc(), Fill, Vector3.zero, Vector3.zero);
            warning.Attach(follow);
            return warning;
        }

        /// <summary>A straight warning from a point along a way: how long and how wide the blow reaches.</summary>
        public static GroundWarning Strip(Vector3 from, Vector3 way, float length, float width, float duration, Transform follow = null)
        {
            GroundWarning warning = Make("Warning Strip", duration);
            way.y = 0f;
            if (way.sqrMagnitude < 1e-4f) way = Vector3.forward;
            warning.transform.SetPositionAndRotation(from + Vector3.up * Lift, Quaternion.LookRotation(way));
            warning._strip = true;
            // The outline is drawn at its true size so its lines keep one thickness however long the strip is.
            warning.Part("Edge", Frame(width, length), Edge, Vector3.zero, Vector3.one);
            warning._fill = warning.Part("Fill", Quad(), Fill, Vector3.zero, new Vector3(width, 1f, 0f));
            warning._fill.localScale = new Vector3(width, 1f, 0f);
            warning._fillLength = length;
            warning.Attach(follow);
            return warning;
        }

        float _fillLength;

        static GroundWarning Make(string name, float duration)
        {
            var go = new GameObject(name);
            var warning = go.AddComponent<GroundWarning>();
            warning._age = 0f;
            warning._duration = duration;
            return warning;
        }

        /// <summary>Rides on whoever made it, keeping its size in metres however big they are drawn.</summary>
        void Attach(Transform follow)
        {
            if (follow == null) return;
            Vector3 size = transform.localScale;
            transform.SetParent(follow, true);
            Vector3 parent = follow.lossyScale;
            transform.localScale = new Vector3(size.x / parent.x, size.y / parent.y, size.z / parent.z);
        }

        Transform Part(string name, Mesh mesh, Color color, Vector3 at, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            renderer.SetPropertyBlock(block);
            return go.transform;
        }

        /// <summary>Takes it away early, when the blow is called off.</summary>
        public void Cancel()
        {
            if (this != null) Destroy(gameObject);
        }

        void LateUpdate()
        {
            _age += Time.deltaTime * (_slows ? BulletTime.ScaleAt(transform.position) : 1f);
            float t = Progress;
            // Fills fast at first and slows towards the end, so the last moment before the hit is easy to read.
            float grown = 1f - (1f - t) * (1f - t);
            if (_strip) _fill.localScale = new Vector3(_fill.localScale.x, 1f, grown * _fillLength);
            else _fill.localScale = new Vector3(grown, 1f, grown);
            // Lies flat however the one it rides on leans.
            if (transform.parent != null)
            {
                Vector3 forward = transform.parent.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(forward);
            }
            if (t >= 1f) Destroy(gameObject, 0.06f);
        }

        // Meshes, made once. All lie flat in x-z.
        static Mesh Ring()
        {
            if (s_meshes.TryGetValue(1, out Mesh made)) return made;
            const int n = 48;
            var mesh = new Mesh { name = "Warning Ring" };
            var v = new Vector3[n * 2];
            var tri = new int[n * 6];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v[i * 2] = d * (1f - Line * 0.8f);
                v[i * 2 + 1] = d;
                int j = (i + 1) % n;
                tri[i * 6] = i * 2; tri[i * 6 + 1] = j * 2; tri[i * 6 + 2] = i * 2 + 1;
                tri[i * 6 + 3] = i * 2 + 1; tri[i * 6 + 4] = j * 2; tri[i * 6 + 5] = j * 2 + 1;
            }
            mesh.vertices = v;
            mesh.triangles = tri;
            mesh.RecalculateBounds();
            return s_meshes[1] = mesh;
        }

        static Mesh Disc()
        {
            if (s_meshes.TryGetValue(2, out Mesh made)) return made;
            const int n = 48;
            var mesh = new Mesh { name = "Warning Disc" };
            var v = new Vector3[n + 1];
            var tri = new int[n * 3];
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                v[i + 1] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                tri[i * 3] = 0; tri[i * 3 + 1] = (i + 1) % n + 1; tri[i * 3 + 2] = i + 1;
            }
            mesh.vertices = v;
            mesh.triangles = tri;
            mesh.RecalculateBounds();
            return s_meshes[2] = mesh;
        }

        /// <summary>One by one, from z 0 to 1, centred on x.</summary>
        static Mesh Quad()
        {
            if (s_meshes.TryGetValue(3, out Mesh made)) return made;
            var mesh = new Mesh { name = "Warning Quad" };
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 0f, 1f), new Vector3(0.5f, 0f, 1f) };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            return s_meshes[3] = mesh;
        }

        static Mesh Frame(float width, float length)
        {
            var mesh = new Mesh { name = "Warning Frame" };
            float w = width * 0.5f, l = length, t = Mathf.Min(0.12f, width * 0.1f);
            var v = new List<Vector3>();
            var tri = new List<int>();
            void Bar(float x0, float z0, float x1, float z1)
            {
                int b = v.Count;
                v.Add(new Vector3(x0, 0f, z0)); v.Add(new Vector3(x1, 0f, z0)); v.Add(new Vector3(x0, 0f, z1)); v.Add(new Vector3(x1, 0f, z1));
                tri.AddRange(new[] { b, b + 2, b + 1, b + 1, b + 2, b + 3 });
            }
            Bar(-w, 0f, -w + t, l);
            Bar(w - t, 0f, w, l);
            Bar(-w, l - t, w, l);
            Bar(-w, 0f, w, t);
            mesh.SetVertices(v);
            mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        void OnDestroy()
        {
            // Frames are made to measure; the shared shapes stay.
            foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>())
                if (filter.sharedMesh != null && filter.sharedMesh.name == "Warning Frame") Destroy(filter.sharedMesh);
        }
    }
}
