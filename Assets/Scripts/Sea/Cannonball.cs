using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A ball out of a cannon: flies with gravity, holes the first ship it meets, hurts whoever is close, splashes in
    /// the sea.
    /// </summary>
    public sealed class Cannonball : MonoBehaviour
    {
        const float Gravity = 9.81f;
        const float Radius = 0.22f;
        const float BlastRadius = 2.6f;
        static readonly RaycastHit[] s_hits = new RaycastHit[16];
        static readonly HashSet<Health> s_struck = new HashSet<Health>();
        static Mesh s_mesh;
        static Material s_material, s_trail;

        Vector3 _velocity;
        Ship _owner;
        Health _attacker;
        Team _team;
        float _damage;
        float _dieAt;

        public static void Launch(Vector3 from, Vector3 velocity, Ship owner, Health attacker, Team team, float damage)
        {
            var go = new GameObject("Cannonball");
            go.transform.position = from;
            go.transform.localScale = Vector3.one * Radius * 2f;
            if (s_mesh == null)
            {
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_mesh = sphere.GetComponent<MeshFilter>().sharedMesh;
                s_material = new Material(sphere.GetComponent<MeshRenderer>().sharedMaterial) { color = new Color(0.12f, 0.12f, 0.13f) };
                Destroy(sphere);
                // A soft see-through streak: the ball's own lit, solid material drew it as a grey ribbon.
                s_trail = Resources.Load<Material>("Fx/SoftParticle");
                if (s_trail == null) s_trail = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            }
            go.AddComponent<MeshFilter>().sharedMesh = s_mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = s_material;
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.startWidth = 0.35f;
            trail.endWidth = 0.05f;
            trail.sharedMaterial = s_trail;
            trail.startColor = new Color(0.8f, 0.8f, 0.78f, 0.45f);
            trail.endColor = new Color(0.8f, 0.8f, 0.78f, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var ball = go.AddComponent<Cannonball>();
            ball._velocity = velocity;
            ball._owner = owner;
            ball._attacker = attacker;
            ball._team = team;
            ball._damage = damage;
            ball._dieAt = Time.time + 9f;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 from = transform.position;
            // An enemy's ball crawls while the gunner's eye potion works.
            if (_team != Team.Players) dt *= BulletTime.ScaleAt(from);
            _velocity += Vector3.down * (Gravity * dt);
            Vector3 step = _velocity * dt;
            int count = Physics.SphereCastNonAlloc(from, Radius, step.normalized, s_hits, step.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            int hit = -1;
            for (int i = 0; i < count; i++)
            {
                Collider other = s_hits[i].collider;
                if (_owner != null && other.transform.IsChildOf(_owner.transform)) continue;
                var health = other.GetComponentInParent<Health>();
                if (health != null && health.Team == _team) continue;
                if (s_hits[i].distance < nearest) { nearest = s_hits[i].distance; hit = i; }
            }
            if (hit >= 0)
            {
                Explode(s_hits[hit].point == Vector3.zero ? from : s_hits[hit].point, s_hits[hit].normal, s_hits[hit].collider);
                return;
            }
            Vector3 to = from + step;
            OceanWaves sea = OceanWaves.Active;
            if (sea != null && to.y < sea.HeightAt(new Vector2(to.x, to.z)))
            {
                SeaFx.Splash(new Vector3(to.x, sea.HeightAt(new Vector2(to.x, to.z)), to.z));
                Hurt(to, BlastRadius * 0.6f, 0.4f);
                Destroy(gameObject);
                return;
            }
            transform.position = to;
            if (Time.time > _dieAt) Destroy(gameObject);
        }

        void Explode(Vector3 at, Vector3 normal, Collider struck)
        {
            Ship ship = struck.GetComponentInParent<Ship>();
            if (ship != null && ship != _owner)
            {
                var hull = ship.GetComponent<ShipHull>();
                if (hull != null) hull.Damage(_damage, at, normal);
                else SeaFx.HullHit(at, normal);
            }
            else SeaFx.HullHit(at, normal);
            Hurt(at, BlastRadius, 1f);
            Destroy(gameObject);
        }

        void Hurt(Vector3 at, float radius, float scale)
        {
            s_struck.Clear();
            foreach (Health target in Health.All)
            {
                if (target.IsDead || target.Team == _team || s_struck.Contains(target)) continue;
                Vector3 off = target.transform.position + Vector3.up - at;
                if (off.sqrMagnitude > radius * radius) continue;
                s_struck.Add(target);
                off.y = 0f;
                DamageSystem.Deal(target, new DamageInfo
                {
                    Attacker = _attacker,
                    Amount = _damage * 0.8f * scale,
                    Knockback = (off.sqrMagnitude > 1e-3f ? off.normalized : Vector3.forward) * 12f,
                    LaunchHeight = 0.8f,
                    Stun = 0.6f,
                    Shake = 0.6f,
                });
            }
        }
    }
}
