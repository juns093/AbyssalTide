using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// One square sail hanging from its yard. It drops down as it is set and rolls up under the yard as it is furled,
    /// bellies out with the wind and flaps a little when the wind spills out of it.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class ShipSail : Sail
    {
        const int Columns = 10, Rows = 9;
        // How far below the yard a furled sail hangs, in metres.
        const float Bundle = 0.16f;

        [Tooltip("Width along the yard at the top.")]
        [SerializeField] float headWidth = 7.6f;
        [Tooltip("Width at the bottom edge.")]
        [SerializeField] float footWidth = 8.3f;
        [Tooltip("How far it hangs when fully set.")]
        [SerializeField] float drop = 5f;
        [Tooltip("How far it bellies out forwards in a full wind.")]
        [SerializeField] float belly = 0.9f;
        [Tooltip("A little different for every sail, so they do not flap together.")]
        [SerializeField] float seed;

        readonly Vector3[] _points = new Vector3[Columns * Rows];
        Mesh _mesh;

        void Awake()
        {
            _mesh = new Mesh { name = name + " (cloth)" };
            _mesh.MarkDynamic();
            var uv = new Vector2[_points.Length];
            var triangles = new int[(Columns - 1) * (Rows - 1) * 6];
            int t = 0;
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Columns; c++)
            {
                uv[r * Columns + c] = new Vector2(c / (Columns - 1f), 1f - r / (Rows - 1f));
                if (r == Rows - 1 || c == Columns - 1) continue;
                int i = r * Columns + c;
                triangles[t++] = i; triangles[t++] = i + 1; triangles[t++] = i + Columns;
                triangles[t++] = i + 1; triangles[t++] = i + Columns + 1; triangles[t++] = i + Columns;
            }
            Shape(0f);
            _mesh.vertices = _points;
            _mesh.uv = uv;
            _mesh.triangles = triangles;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        void OnDestroy() => Destroy(_mesh);

        void LateUpdate()
        {
            Shape(Time.time);
            _mesh.vertices = _points;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
        }

        /// <summary>Local x runs along the yard, y up, z forwards (the way the wind pushes).</summary>
        void Shape(float time)
        {
            float set = Mathf.Clamp01(Level), length = Mathf.Max(0.05f, set) * (drop - Bundle);
            float slack = 1f - Mathf.Clamp01(Fill);
            for (int r = 0; r < Rows; r++)
            {
                float down = r / (Rows - 1f);
                float width = Mathf.Lerp(headWidth, footWidth, down * set);
                // Furled cloth gathers into a fat roll in front of the yard.
                float roll = (1f - set) * (0.2f + 0.1f * Mathf.Sin(down * Mathf.PI * 3f + seed));
                for (int c = 0; c < Columns; c++)
                {
                    float across = c / (Columns - 1f) - 0.5f;
                    float bow = 1f - 4f * across * across;
                    float bulge = belly * set * Mathf.Clamp01(Fill) * bow * Mathf.Sin(Mathf.PI * (0.15f + 0.8f * down));
                    float flap = slack * set * 0.16f * down * Mathf.Sin(time * 6.5f + seed + across * 5f + down * 3.5f);
                    _points[r * Columns + c] = new Vector3(across * width, -Bundle - down * length, bulge + flap + roll);
                }
            }
        }
    }
}
