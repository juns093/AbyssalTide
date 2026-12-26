using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Swings chains of hair bones: they trail behind the movement, hang with their weight and spring
    /// back towards the modelled shape. Runs after the body has been posed.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class HairSway : MonoBehaviour
    {
        const float StepTime = 1f / 90f;
        const int MaxSteps = 5;
        const float TeleportDistance = 2.5f;

        [Tooltip("First bone of every strand. Each bone has the next one as its only child.")]
        [SerializeField] Transform[] strands;
        [Tooltip("Pull back to the modelled shape, at the root and at the tip.")]
        [SerializeField] float rootStiffness = 190f, tipStiffness = 56f;
        [Tooltip("How fast a swing dies down.")]
        [SerializeField] float damping = 12f;
        [SerializeField] float weight = 9f;
        [Tooltip("How strongly the airstream of a moving body pushes the hair back, and its limit.")]
        [SerializeField] float airstream = 0.8f, maxAirstream = 4f;
        [Tooltip("Degrees each bone may bend away from the modelled shape, at the root and at the tip.")]
        [SerializeField] float rootBend = 9f, tipBend = 15f;
        [Tooltip("Strength of the breeze that keeps it alive while standing.")]
        [SerializeField] float breeze = 0.7f;

        [Header("Body the hair lies on")]
        [SerializeField] Transform hips;
        [SerializeField] Transform neck;
        [SerializeField] float backRadius = 0.15f, coatRadius = 0.2f, coatLength = 0.45f;

        Strand[] _strands;
        HitStop _hitStop;

        sealed class Strand
        {
            public Transform[] Bones;
            public Quaternion[] Rest;
            public Vector3[] Offset, Position, Velocity;
            public Vector3 Root, Drift;
            public float Seed;
            public bool Placed;
        }

        void Awake()
        {
            _hitStop = GetComponentInParent<HitStop>();
            _strands = new Strand[strands.Length];
            for (int s = 0; s < strands.Length; s++)
            {
                int count = 1;
                for (Transform bone = strands[s]; bone.childCount > 0; bone = bone.GetChild(0)) count++;
                var strand = new Strand
                {
                    Bones = new Transform[count], Rest = new Quaternion[count],
                    Offset = new Vector3[count], Position = new Vector3[count], Velocity = new Vector3[count],
                    Seed = s * 1.7f,
                };
                Transform current = strands[s];
                for (int i = 0; i < count; i++)
                {
                    strand.Bones[i] = current;
                    strand.Rest[i] = current.localRotation;
                    strand.Offset[i] = current.localPosition;
                    if (i + 1 < count) current = current.GetChild(0);
                }
                _strands[s] = strand;
            }
        }

        void OnEnable()
        {
            if (_strands == null) return;
            foreach (Strand strand in _strands) strand.Placed = false;
        }

        void LateUpdate()
        {
            float dt = _hitStop != null ? _hitStop.DeltaTime : Time.deltaTime;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / StepTime), 1, MaxSteps);
            foreach (Strand strand in _strands) Swing(strand, dt, steps);
        }

        void Swing(Strand strand, float dt, int steps)
        {
            Transform[] bones = strand.Bones;
            Vector3 root = bones[0].position;
            Quaternion start = bones[0].parent.rotation * strand.Rest[0];

            if (!strand.Placed || (root - strand.Root).sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                for (int i = 0; i < bones.Length; i++) bones[i].localRotation = strand.Rest[i];
                for (int i = 0; i < bones.Length; i++)
                {
                    strand.Position[i] = bones[i].position;
                    strand.Velocity[i] = Vector3.zero;
                }
                strand.Root = root;
                strand.Drift = Vector3.zero;
                strand.Placed = true;
            }

            if (dt > 0f)
            {
                Vector3 from = strand.Root;
                strand.Drift = Vector3.Lerp(strand.Drift, (root - from) / dt, 1f - Mathf.Exp(-16f * dt));
                for (int step = 1; step <= steps; step++)
                {
                    strand.Position[0] = Vector3.Lerp(from, root, step / (float)steps);
                    Advance(strand, start, dt / steps);
                }
                strand.Root = root;
            }

            // Aim every bone at the next one.
            Quaternion rotation = start;
            for (int i = 0; i + 1 < bones.Length; i++)
            {
                rotation = Aim(strand, rotation, i);
                bones[i].rotation = rotation;
                rotation *= strand.Rest[i + 1];
            }
        }

        static Quaternion Aim(Strand strand, Quaternion rotation, int i) =>
            Quaternion.FromToRotation(rotation * strand.Offset[i + 1], strand.Position[i + 1] - strand.Position[i]) * rotation;

        void Advance(Strand strand, Quaternion rotation, float h)
        {
            int last = strand.Bones.Length - 1;
            float keep = Mathf.Exp(-damping * h);
            Vector3 stream = Vector3.ClampMagnitude(strand.Drift * -airstream, maxAirstream);
            for (int i = 1; i <= last; i++)
            {
                Vector3 parent = strand.Position[i - 1];
                Vector3 shape = parent + rotation * strand.Offset[i];
                float along = (i - 1f) / Mathf.Max(1, last - 1);
                float stiffness = Mathf.Lerp(rootStiffness, tipStiffness, Mathf.Sqrt(along));

                float gust = Time.time * 1.3f + strand.Seed - i * 0.45f;
                Vector3 wind = new Vector3(Mathf.Sin(gust), 0.25f * Mathf.Sin(gust * 1.9f), Mathf.Cos(gust * 0.7f)) * (breeze * (0.4f + along));

                Vector3 old = strand.Position[i];
                Vector3 velocity = strand.Velocity[i] + ((shape - old) * stiffness + Vector3.down * weight + stream + wind) * h;
                // Swings die down against the moving body, not against the world.
                velocity = strand.Drift + (velocity - strand.Drift) * keep;
                Vector3 position = KeepOffBody(old + velocity * h);
                float bend = Mathf.Lerp(rootBend, tipBend, along) * Mathf.Deg2Rad;
                Vector3 direction = Vector3.RotateTowards((shape - parent).normalized, (position - parent).normalized, bend, 0f);
                position = parent + direction * strand.Offset[i].magnitude;

                strand.Velocity[i] = (position - old) / h;
                strand.Position[i] = position;
                rotation = Aim(strand, rotation, i - 1) * strand.Rest[i];
            }
        }

        Vector3 KeepOffBody(Vector3 point)
        {
            Vector3 bottom = hips.position;
            point = PushOut(point, bottom, neck.position, backRadius);
            return PushOut(point, bottom + Vector3.down * coatLength, bottom, coatRadius);
        }

        static Vector3 PushOut(Vector3 point, Vector3 a, Vector3 b, float radius)
        {
            Vector3 axis = b - a;
            Vector3 nearest = a + axis * Mathf.Clamp01(Vector3.Dot(point - a, axis) / axis.sqrMagnitude);
            Vector3 away = point - nearest;
            return away.sqrMagnitude < radius * radius ? nearest + away.normalized * radius : point;
        }
    }
}
