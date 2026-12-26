using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A rope that hangs like one: a chain of points pulled down by gravity and held to their spacing, tied to the
    /// points it is given (a hawse, a hand) with a little slack between them so it sags and swings as they move, and
    /// with a loose end that falls and lies on the floor. Drawn as a round tube; the Rope shader lays the strands on it.
    /// </summary>
    public sealed class RopeLine : MonoBehaviour
    {
        const int Smooth = 3; // Rings drawn per point, along a curve through them.
        const int Iterations = 14;

        Material _material;
        float _radius;
        int _sides = 7;
        MeshFilter _filter;
        MeshRenderer _renderer;
        Mesh _mesh;

        Vector3[] _now = new Vector3[0], _was = new Vector3[0];
        float[] _rest = new float[0];
        bool[] _pinned = new bool[0];
        int[] _layout = new int[0];
        bool _fresh = true;

        // A coil laid on the floor that the loose end is gathered into, instead of falling free.
        bool _coiled;
        Vector3 _coilCentre, _coilUp;
        float _coilRadius, _coilTurns;
        int _dropLinks;

        /// <summary>Share of its speed a point keeps from one step to the next: lower calms the rope.</summary>
        public float Keep { get; set; } = 0.985f;

        Vector3[] _verts, _normals;
        Vector2[] _uvs;
        int[] _tris;

        public static RopeLine Create(Transform parent, string name, Material material, float radius)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rope = go.AddComponent<RopeLine>();
            rope._material = material;
            rope._radius = radius;
            return rope;
        }

        void Awake()
        {
            // A copy of a ship already carries them from the rope it was copied from.
            _filter = TryGetComponent(out MeshFilter filter) ? filter : gameObject.AddComponent<MeshFilter>();
            _renderer = TryGetComponent(out MeshRenderer shown) ? shown : gameObject.AddComponent<MeshRenderer>();
            _mesh = new Mesh { name = "Rope" };
            _mesh.MarkDynamic();
            _filter.sharedMesh = _mesh;
        }

        void Start() => _renderer.sharedMaterial = _material;

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }

        public bool Visible
        {
            get => _renderer != null && _renderer.enabled;
            set
            {
                if (_renderer == null) return;
                if (value && !_renderer.enabled) _fresh = true; // Laid out anew, not swung in from where it was.
                _renderer.enabled = value;
            }
        }

        /// <summary>
        /// Moves the rope on by dt. It runs through <paramref name="pins"/> in order, with segments[i] links between pin i
        /// and pin i+1, each run slack[i] times longer than the straight line, so 1 is taut. After the last pin hangs a
        /// free end tailLength long in tailLinks links, which comes to rest on <paramref name="floor"/> (a height).
        /// </summary>
        /// <summary>
        /// Gathers the loose end into a flat coil round <paramref name="centre"/> (on the floor) instead of letting it
        /// fall free: the first dropLinks links hang from the last pin down to the coil, the rest lie in turns round it.
        /// </summary>
        public void Coil(Vector3 centre, float radius, float turns, int dropLinks)
        {
            _coiled = true;
            _coilCentre = centre;
            _coilRadius = radius;
            _coilTurns = Mathf.Max(0.25f, turns);
            _dropLinks = dropLinks;
        }

        public void Uncoil() => _coiled = false;

        public void Step(Vector3[] pins, int[] segments, float[] slack, float tailLength, int tailLinks, float floor, float dt)
        {
            int count = 1;
            foreach (int s in segments) count += s;
            count += tailLinks;
            if (!SameLayout(segments, tailLinks) || _now.Length != count) Lay(count, segments, tailLinks);
            if (_fresh) Place(pins, segments, tailLength, tailLinks);

            // Rest lengths follow the pins: a run's links share its length, with the slack added.
            int at = 0;
            for (int i = 0; i < segments.Length; i++)
            {
                float length = Vector3.Distance(pins[i], pins[i + 1]) * slack[i] / segments[i];
                for (int k = 0; k < segments[i]; k++) _rest[at + k] = length;
                at += segments[i];
            }
            for (int k = 0; k < tailLinks; k++) _rest[at + k] = tailLength / tailLinks;

            dt = Mathf.Clamp(dt, 0.0001f, 1f / 30f);
            Vector3 fall = Physics.gravity * dt * dt;
            // With a coil the loose end is laid, not swung: only the rope up to the last pin moves freely.
            int lastPin = _now.Length - 1 - tailLinks;
            int moving = _coiled ? lastPin + 1 : _now.Length;
            for (int i = 0; i < moving; i++)
            {
                if (_pinned[i]) continue;
                Vector3 p = _now[i];
                _now[i] += (p - _was[i]) * Keep + fall;
                _was[i] = p;
            }
            Pin(pins, segments);
            for (int n = 0; n < Iterations; n++)
            {
                for (int i = 0; i < moving - 1; i++)
                {
                    Vector3 d = _now[i + 1] - _now[i];
                    float length = d.magnitude;
                    if (length < 1e-5f) continue;
                    float error = (length - _rest[i]) / length;
                    bool a = _pinned[i], b = _pinned[i + 1];
                    if (a && b) continue;
                    if (a) _now[i + 1] -= d * error;
                    else if (b) _now[i] += d * error;
                    else
                    {
                        _now[i] += d * (error * 0.5f);
                        _now[i + 1] -= d * (error * 0.5f);
                    }
                }
                // The loose end lies on the floor and drags there rather than sliding about.
                for (int i = 0; i < moving; i++)
                {
                    if (_pinned[i] || _now[i].y >= floor + _radius) continue;
                    _now[i].y = floor + _radius;
                    _was[i] = new Vector3(Mathf.Lerp(_was[i].x, _now[i].x, 0.6f), _now[i].y, Mathf.Lerp(_was[i].z, _now[i].z, 0.6f));
                }
            }
            if (_coiled && tailLinks > 0) LayCoil(lastPin, tailLinks, dt);
            Build();
        }

        /// <summary>
        /// The loose end from the last pin: down in a soft curve to the outside of the coil, then round and round it, each
        /// turn a little inside and on top of the one before, as a rope is flaked down on deck. Eased towards that shape,
        /// so a turn added or taken away slides in rather than jumps.
        /// </summary>
        void LayCoil(int lastPin, int tailLinks, float dt)
        {
            Vector3 hand = _now[lastPin];
            Vector3 fromCentre = Vector3.ProjectOnPlane(hand - _coilCentre, Vector3.up);
            if (fromCentre.sqrMagnitude < 1e-4f) fromCentre = Vector3.forward;
            fromCentre.Normalize();
            float start = Mathf.Atan2(fromCentre.z, fromCentre.x);
            Vector3 entry = _coilCentre + fromCentre * _coilRadius;
            entry.y = Ground(entry, _coilCentre.y) + _radius;
            int drop = Mathf.Clamp(_dropLinks, 1, tailLinks - 1);
            int round = tailLinks - drop;
            float ease = _fresh ? 1f : 1f - Mathf.Exp(-dt * 14f);
            for (int k = 1; k <= tailLinks; k++)
            {
                Vector3 target;
                if (k <= drop)
                {
                    // Hanging from the hand: straight down at first, then curving out to meet the coil.
                    float t = k / (float)drop;
                    Vector3 c1 = hand + Vector3.down * Mathf.Max(0.2f, (hand.y - entry.y) * 0.6f);
                    Vector3 c2 = entry + fromCentre * 0.12f + Vector3.up * 0.08f;
                    float u = 1f - t;
                    target = u * u * u * hand + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * entry;
                }
                else
                {
                    float t = (k - drop) / (float)round;
                    float turn = t * _coilTurns;
                    float a = start + turn * Mathf.PI * 2f;
                    float r = _coilRadius - turn * _radius * 1.5f; // each lap a little inside the last
                    float lift = turn * _radius * 0.9f;            // and riding up onto it
                    target = _coilCentre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    target.y = Ground(target, _coilCentre.y) + _radius + lift;
                }
                int i = lastPin + k;
                _now[i] = Vector3.Lerp(_now[i], target, ease);
                _was[i] = _now[i];
            }
        }

        static readonly RaycastHit[] s_hits = new RaycastHit[8];

        /// <summary>The deck under a point (decks slope and have steps), or the given height if nothing is there.</summary>
        static float Ground(Vector3 at, float fallback)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 0.4f, Vector3.down, s_hits, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (s_hits[i].collider is CharacterController) continue; // Not the one doing the hauling.
                best = Mathf.Max(best, s_hits[i].point.y);
            }
            return float.IsNegativeInfinity(best) ? fallback : best;
        }

        bool SameLayout(int[] segments, int tailLinks)
        {
            if (_layout.Length != segments.Length + 1) return false;
            for (int i = 0; i < segments.Length; i++) if (_layout[i] != segments[i]) return false;
            return _layout[segments.Length] == tailLinks;
        }

        void Lay(int count, int[] segments, int tailLinks)
        {
            _now = new Vector3[count];
            _was = new Vector3[count];
            _rest = new float[count - 1];
            _pinned = new bool[count];
            _layout = new int[segments.Length + 1];
            System.Array.Copy(segments, _layout, segments.Length);
            _layout[segments.Length] = tailLinks;
            int at = 0;
            _pinned[0] = true;
            foreach (int s in segments)
            {
                at += s;
                _pinned[at] = true;
            }
            _fresh = true;
        }

        /// <summary>Straight from pin to pin, the loose end hanging down from the last one.</summary>
        void Place(Vector3[] pins, int[] segments, float tailLength, int tailLinks)
        {
            int at = 0;
            for (int i = 0; i < segments.Length; i++)
            {
                for (int k = 0; k < segments[i]; k++) _now[at + k] = Vector3.Lerp(pins[i], pins[i + 1], k / (float)segments[i]);
                at += segments[i];
            }
            Vector3 last = pins[pins.Length - 1];
            for (int k = 0; k <= tailLinks; k++) _now[at + k] = last + Vector3.down * (tailLength * k / Mathf.Max(1, tailLinks));
            System.Array.Copy(_now, _was, _now.Length);
            _fresh = false;
        }

        void Pin(Vector3[] pins, int[] segments)
        {
            int at = 0;
            _now[0] = _was[0] = pins[0];
            for (int i = 0; i < segments.Length; i++)
            {
                at += segments[i];
                _now[at] = _was[at] = pins[i + 1];
            }
        }

        /// <summary>A tube along a smooth curve through the points, its frame carried along so it does not twist.</summary>
        void Build()
        {
            int points = _now.Length;
            int rings = (points - 1) * Smooth + 1;
            int across = _sides + 1;
            int verts = rings * across;
            if (_verts == null || _verts.Length != verts)
            {
                _verts = new Vector3[verts];
                _normals = new Vector3[verts];
                _uvs = new Vector2[verts];
                _tris = new int[(rings - 1) * _sides * 6];
                int t = 0;
                for (int r = 0; r < rings - 1; r++)
                    for (int s = 0; s < _sides; s++)
                    {
                        int a = r * across + s, b = a + 1, c = a + across, d = c + 1;
                        _tris[t++] = a; _tris[t++] = b; _tris[t++] = c;
                        _tris[t++] = b; _tris[t++] = d; _tris[t++] = c;
                    }
                _mesh.Clear();
            }

            Vector3 normal = Vector3.zero, previous = Curve(0f);
            float along = 0f;
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            for (int r = 0; r < rings; r++)
            {
                float u = r / (float)Smooth;
                Vector3 p = Curve(u);
                Vector3 tangent = Curve(Mathf.Min(u + 0.05f, points - 1)) - Curve(Mathf.Max(u - 0.05f, 0f));
                if (tangent.sqrMagnitude < 1e-8f) tangent = Vector3.down;
                tangent.Normalize();
                if (r == 0)
                {
                    normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                }
                else
                {
                    normal = Vector3.ProjectOnPlane(normal, tangent);
                    if (normal.sqrMagnitude < 1e-8f) normal = Vector3.Cross(tangent, Vector3.right);
                    normal.Normalize();
                    along += Vector3.Distance(previous, p);
                }
                previous = p;
                Vector3 binormal = Vector3.Cross(tangent, normal);
                for (int s = 0; s <= _sides; s++)
                {
                    float a = s / (float)_sides * Mathf.PI * 2f;
                    Vector3 round = normal * Mathf.Cos(a) + binormal * Mathf.Sin(a);
                    int v = r * across + s;
                    _verts[v] = toLocal.MultiplyPoint3x4(p + round * _radius);
                    _normals[v] = toLocal.MultiplyVector(round);
                    _uvs[v] = new Vector2(s / (float)_sides, along);
                }
            }
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.uv = _uvs;
            if (_mesh.triangles.Length != _tris.Length) _mesh.triangles = _tris;
            _mesh.RecalculateBounds();
        }

        /// <summary>Catmull-Rom through the points, u counting points from the first.</summary>
        Vector3 Curve(float u)
        {
            int last = _now.Length - 1;
            int i = Mathf.Clamp(Mathf.FloorToInt(u), 0, last - 1);
            float t = u - i;
            Vector3 p0 = _now[Mathf.Max(i - 1, 0)], p1 = _now[i], p2 = _now[i + 1], p3 = _now[Mathf.Min(i + 2, last)];
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }
    }
}
