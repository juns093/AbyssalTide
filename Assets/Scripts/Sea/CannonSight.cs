using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// While a gun is aimed by hand: a faint dotted arc where the ball will fly and a ring where it comes down,
    /// on the water or on whatever it would strike first. Dim while the gun reloads.
    /// </summary>
    public sealed class CannonSight : MonoBehaviour
    {
        const int MaxPoints = 90;
        const float Step = 0.04f;
        const int RingPoints = 32;
        static Material s_plain;
        const float RingRadius = 4.5f;
        static readonly Color Ready = new Color(1f, 0.85f, 0.55f, 1f), Reloading = new Color(0.95f, 0.9f, 0.8f, 0.3f);
        static readonly RaycastHit[] s_hits = new RaycastHit[8];

        LineRenderer _arc, _ring;
        readonly Vector3[] _points = new Vector3[MaxPoints];

        public static CannonSight Create(Transform parent)
        {
            var sight = new GameObject("Cannon Sight").AddComponent<CannonSight>();
            sight.transform.SetParent(parent, false);
            // Thin by the gun, wide far off, so it can be followed all the way out.
            sight._arc = Line(sight.transform, "Arc", 1f, false);
            sight._arc.widthCurve = new AnimationCurve(new Keyframe(0f, 0.18f), new Keyframe(1f, 2.6f));
            sight._ring = Line(sight.transform, "Ring", 1.1f, true);
            sight._ring.positionCount = RingPoints;
            sight.Hide();
            return sight;
        }

        static LineRenderer Line(Transform parent, string name, float width, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = true;
            line.loop = loop;
            line.widthMultiplier = width;
            line.numCornerVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            // Plain colour, no picture: a soft dot stretched along a line would show only its middle.
            if (s_plain == null) s_plain = new Material(Shader.Find("Sprites/Default")) { name = "Cannon sight" };
            line.sharedMaterial = s_plain;
            return line;
        }

        public void Hide() => _arc.enabled = _ring.enabled = false;

        /// <param name="ignore">The own ship, which the ball flies out of.</param>
        public void Show(Vector3 from, Vector3 velocity, Transform ignore, bool ready)
        {
            OceanWaves sea = OceanWaves.Active;
            Vector3 p = from;
            int count = 0;
            _points[count++] = p;
            Vector3 landing = p;
            bool landed = false;
            while (count < MaxPoints)
            {
                Vector3 v0 = velocity;
                velocity += Vector3.down * (9.81f * Step);
                Vector3 next = p + (v0 + velocity) * 0.5f * Step;
                if (Strikes(p, next, ignore, out Vector3 hit))
                {
                    landing = hit;
                    _points[count++] = hit;
                    landed = true;
                    break;
                }
                float water = sea != null ? sea.HeightAt(new Vector2(next.x, next.z)) : 0f;
                if (next.y < water)
                {
                    float share = Mathf.InverseLerp(p.y - water, next.y - water, 0f);
                    landing = Vector3.Lerp(p, next, share);
                    landing.y = water;
                    _points[count++] = landing;
                    landed = true;
                    break;
                }
                p = next;
                _points[count++] = p;
            }

            Color colour = ready ? Ready : Reloading;
            _arc.enabled = true;
            _arc.positionCount = count;
            _arc.SetPositions(_points);
            // Fades in from the gun and out at the far end, so it reads as a guide and not a rope.
            _arc.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(colour, 0f), new GradientColorKey(colour, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(colour.a, 0.06f), new GradientAlphaKey(colour.a, 1f) },
            };

            _ring.enabled = landed;
            if (!landed) return;
            _ring.startColor = _ring.endColor = colour;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2f / RingPoints;
                Vector3 q = landing + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * RingRadius;
                q.y = (sea != null && landing.y <= sea.Level + 1.5f ? sea.HeightAt(new Vector2(q.x, q.z)) : landing.y) + 0.15f;
                _ring.SetPosition(i, q);
            }
        }

        static bool Strikes(Vector3 from, Vector3 to, Transform ignore, out Vector3 point)
        {
            point = to;
            Vector3 step = to - from;
            int count = Physics.RaycastNonAlloc(from, step.normalized, s_hits, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (ignore != null && s_hits[i].collider.transform.IsChildOf(ignore)) continue;
                if (s_hits[i].collider is CharacterController) continue;
                if (s_hits[i].distance >= best) continue;
                best = s_hits[i].distance;
                point = s_hits[i].point;
            }
            return best < float.MaxValue;
        }
    }
}
