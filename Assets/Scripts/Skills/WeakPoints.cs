using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The gunner's sharpened eyes: a small pale ring with a dot in it floats over the weak point of every living enemy
    /// in sight, turned to face the camera, beating slowly. Lives for as long as its object does.
    /// </summary>
    public sealed class WeakPoints : MonoBehaviour
    {
        static readonly Color Tint = new Color(1f, 0.86f, 0.55f, 0.9f);
        static Material s_material;
        static Mesh s_mark;

        Health _owner;
        float _range;
        readonly List<Transform> _marks = new List<Transform>();

        public static GameObject Show(Health owner, float range)
        {
            var go = new GameObject("Weak Points");
            var points = go.AddComponent<WeakPoints>();
            points._owner = owner;
            points._range = range;
            return go;
        }

        void LateUpdate()
        {
            Camera eye = Camera.main;
            int used = 0;
            if (eye != null && _owner != null)
            {
                float beat = 1f + 0.12f * Mathf.Sin(Time.time * 6f);
                foreach (Health health in Health.All)
                {
                    if (health.Team == _owner.Team || health.IsDead) continue;
                    if ((health.transform.position - _owner.transform.position).sqrMagnitude > _range * _range) continue;
                    // Over the heart, a little in front of the body so it is never hidden inside it.
                    float height = health.transform.lossyScale.y;
                    Vector3 at = health.transform.position + Vector3.up * (1.25f * height);
                    at += (eye.transform.position - at).normalized * (0.45f * health.transform.lossyScale.x);
                    Transform mark = Mark(used++);
                    mark.SetPositionAndRotation(at, Quaternion.LookRotation(at - eye.transform.position));
                    mark.localScale = Vector3.one * (0.32f * Mathf.Max(1f, height * 0.8f) * beat);
                }
            }
            for (int i = used; i < _marks.Count; i++) _marks[i].gameObject.SetActive(false);
        }

        Transform Mark(int index)
        {
            if (index < _marks.Count)
            {
                _marks[index].gameObject.SetActive(true);
                return _marks[index];
            }
            if (s_material == null)
            {
                s_material = new Material(Shader.Find("Sprites/Default")) { name = "Weak Point", renderQueue = 3100 };
                s_mark = MakeMark();
            }
            var go = new GameObject("Weak Point");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = s_mark;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = s_material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _marks.Add(go.transform);
            return go.transform;
        }

        /// <summary>A thin ring, four short ticks pointing in, and a dot, in x-y, one unit across.</summary>
        static Mesh MakeMark()
        {
            var v = new List<Vector3>();
            var c = new List<Color>();
            var t = new List<int>();
            const int n = 40;
            float outer = 0.5f, inner = 0.44f;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n, b = (i + 1) * Mathf.PI * 2f / n;
                int s = v.Count;
                v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * inner);
                v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * outer);
                v.Add(new Vector3(Mathf.Cos(b), Mathf.Sin(b)) * inner);
                v.Add(new Vector3(Mathf.Cos(b), Mathf.Sin(b)) * outer);
                t.AddRange(new[] { s, s + 1, s + 2, s + 2, s + 1, s + 3 });
            }
            for (int k = 0; k < 4; k++)
            {
                Vector3 d = Quaternion.Euler(0f, 0f, k * 90f + 45f) * Vector3.right, side = Vector3.Cross(Vector3.forward, d) * 0.025f;
                int s = v.Count;
                v.Add(d * 0.47f - side); v.Add(d * 0.47f + side); v.Add(d * 0.3f - side); v.Add(d * 0.3f + side);
                t.AddRange(new[] { s, s + 2, s + 1, s + 1, s + 2, s + 3 });
            }
            int centre = v.Count;
            v.Add(Vector3.zero);
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16;
                v.Add(new Vector3(Mathf.Cos(a), Mathf.Sin(a)) * 0.08f);
            }
            for (int i = 0; i < 16; i++) t.AddRange(new[] { centre, centre + 1 + (i + 1) % 16, centre + 1 + i });
            for (int i = 0; i < v.Count; i++) c.Add(Tint);
            var mesh = new Mesh { name = "Weak Point" };
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
