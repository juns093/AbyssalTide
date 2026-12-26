using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// One orb of a boss's barrage: a small dark red ball with a thin tail that flies straight on until it hits the
    /// player, a wall or the end of its reach. Slow enough to see coming and slip between.
    /// </summary>
    public sealed class BossShot : MonoBehaviour
    {
        const float Radius = 0.32f, Reach = 46f;
        static readonly Color Core = new Color(0.92f, 0.24f, 0.16f);
        static readonly Color Tail = new Color(0.55f, 0.05f, 0.04f, 0.7f);
        static readonly RaycastHit[] s_hits = new RaycastHit[8];
        static Material s_orb, s_tail;
        static Mesh s_sphere;

        Health _owner;
        Vector3 _velocity;
        float _damage, _travelled;

        public static void Fire(Health owner, Vector3 from, Vector3 velocity, float damage, float size = 1f)
        {
            var go = new GameObject("Boss Shot");
            go.transform.position = from;
            var shot = go.AddComponent<BossShot>();
            shot._owner = owner;
            shot._velocity = velocity;
            shot._damage = damage;
            shot.Dress(size);
        }

        void Dress(float size)
        {
            if (s_sphere == null)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_sphere = temp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(temp);
                s_orb = new Material(Shader.Find("Sprites/Default")) { name = "Boss Shot", color = Core };
                s_tail = Resources.Load<Material>("Fx/SoftParticle");
            }
            var orb = new GameObject("Orb");
            orb.transform.SetParent(transform, false);
            orb.transform.localScale = Vector3.one * (Radius * 1.6f * size);
            orb.AddComponent<MeshFilter>().sharedMesh = s_sphere;
            var renderer = orb.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = s_orb;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var trail = gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = s_tail;
            trail.time = 0.22f;
            trail.widthMultiplier = Radius * 1.3f * size;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.startColor = Tail;
            trail.endColor = new Color(Tail.r, Tail.g, Tail.b, 0f);
            trail.minVertexDistance = 0.2f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        void Update()
        {
            float dt = Time.deltaTime * BulletTime.ScaleAt(transform.position);
            Vector3 step = _velocity * dt;
            float distance = step.magnitude;
            if (distance > 0f)
            {
                int count = Physics.SphereCastNonAlloc(transform.position, Radius, step / distance, s_hits, distance, ~0, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue;
                Collider blocker = null;
                for (int i = 0; i < count; i++)
                {
                    Health health = s_hits[i].collider.GetComponentInParent<Health>();
                    if (health != null)
                    {
                        // Passes through its own side; a dodge lets it fly on.
                        if (health.Team == Team.Enemies || health.IsDead) continue;
                        if (DamageSystem.Deal(health, new DamageInfo
                            {
                                Attacker = _owner, Amount = _damage, Stun = 0.12f, HitStop = 0.03f, Knockback = _velocity.normalized * 3f,
                            }))
                        {
                            Pop();
                            return;
                        }
                        continue;
                    }
                    if (s_hits[i].distance < nearest)
                    {
                        nearest = s_hits[i].distance;
                        blocker = s_hits[i].collider;
                    }
                }
                if (blocker != null)
                {
                    transform.position += step / distance * nearest;
                    Pop();
                    return;
                }
            }
            transform.position += step;
            _travelled += distance;
            if (_travelled > Reach) Destroy(gameObject);
        }

        /// <summary>Goes out with a little flick rather than a burst.</summary>
        void Pop()
        {
            enabled = false;
            Transform orb = transform.GetChild(0);
            if (orb != null) orb.gameObject.SetActive(false);
            Destroy(gameObject, 0.25f);
        }
    }
}
