using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A row of cannons along each side. A broadside fires every gun on one side, one after another, and that side
    /// then reloads. The player's ship spends cannonballs from the bag; pirates have their own powder room.
    /// </summary>
    [RequireComponent(typeof(Ship))]
    public sealed class ShipCannons : MonoBehaviour
    {
        static readonly RaycastHit[] s_hits = new RaycastHit[24];
        static readonly Collider[] s_overlaps = new Collider[16];

        [SerializeField] GameObject cannonModel;
        [Tooltip("Turn of the model so its barrel points out; the model's own front may not be its muzzle.")]
        [SerializeField] Vector3 modelRotation = new Vector3(-90f, 0f, 0f);
        [SerializeField] float modelScale = 1f;
        [Tooltip("0 works it out from the ship's length.")]
        [SerializeField] int perSide;
        [SerializeField] float reload = 6f;
        [SerializeField] float muzzleSpeed = 62f;
        [SerializeField] float damage = 45f;

        public sealed class Gun
        {
            public Transform Body;
            public Vector3 Rest;
            public float Kick;
            public int Side;
            public float ReadyAt;
            /// <summary>Degrees the gun is turned from straight out over its side, and raised, while someone aims it.</summary>
            public float Yaw, Elevation;
        }

        /// <summary>The most a gun on its carriage turns to either side.</summary>
        public const float MaxTraverse = 40f;
        public const float MaxElevation = 28f;

        /// <summary>Turns and raises one gun by hand. Firing it then goes where it points.</summary>
        public void Aim(Gun gun, float yaw, float elevation)
        {
            gun.Yaw = Mathf.Clamp(yaw, -MaxTraverse, MaxTraverse);
            gun.Elevation = Mathf.Clamp(elevation, 0f, MaxElevation);
            gun.Body.localRotation = Quaternion.Euler(-gun.Elevation * 0.5f, gun.Side * 90f + gun.Yaw, 0f);
        }

        /// <summary>Back to rest, straight out and level.</summary>
        public void Unaim(Gun gun) => Aim(gun, 0f, 0f);

        /// <summary>Where one gun's ball leaves and how it flies at first, as it is aimed now.</summary>
        public bool Muzzle(Gun gun, out Vector3 from, out Vector3 velocity)
        {
            from = velocity = Vector3.zero;
            if (_ship == null || gun == null) return false;
            Vector3 outward = Vector3.ProjectOnPlane(gun.Body.forward, Vector3.up).normalized;
            from = gun.Body.position + outward * 1.1f + Vector3.up * 0.55f;
            velocity = Quaternion.AngleAxis(-gun.Elevation, Vector3.Cross(Vector3.up, outward)) * outward * muzzleSpeed + _ship.Velocity;
            return true;
        }

        Ship _ship;
        readonly List<Gun> _port = new List<Gun>(), _starboard = new List<Gun>();
        float _portReady, _starboardReady;
        readonly List<(float at, Gun gun, int side, Health attacker, Team team)> _queue = new List<(float, Gun, int, Health, Team)>();

        public float Reload => reload;

        /// <summary>Slower or faster guns than the ship was built with, such as a pirate crew's.</summary>
        public void SetFire(float reloadTime, float shotDamage)
        {
            reload = reloadTime;
            damage = shotDamage;
        }
        public float MuzzleSpeed => muzzleSpeed;
        public int PerSide => _port.Count;

        void Start()
        {
            _ship = GetComponent<Ship>();
            int count = perSide > 0 ? perSide : Mathf.Clamp(Mathf.RoundToInt(_ship.HalfLength / 4.5f), 2, 4);
            Physics.SyncTransforms();

            // Every spot along both rails where a gun fits on the open deck.
            var spots = new List<(float z, Vector3 port, Vector3 starboard)>();
            var heights = new List<float>();
            for (float z = -0.55f * _ship.HalfLength; z <= 0.45f * _ship.HalfLength; z += 0.5f)
            {
                if (!Spot(-1, z, out Vector3 port) || !Spot(1, z, out Vector3 starboard)) continue;
                spots.Add((z, port, starboard));
                heights.Add(port.y);
                heights.Add(starboard.y);
            }
            if (spots.Count == 0) return;
            // The main deck: guns stand on it, not on a cabin roof or down a step.
            heights.Sort();
            float deck = heights[heights.Count / 2];
            spots.RemoveAll(s => Mathf.Abs(s.port.y - deck) > 0.4f || Mathf.Abs(s.starboard.y - deck) > 0.4f);

            // Spread evenly, the same places on both sides, at least a gun's length apart.
            var used = new List<float>();
            for (int i = 0; i < count; i++)
            {
                float want = Mathf.Lerp(-0.4f, 0.3f, count == 1 ? 0.5f : i / (count - 1f)) * _ship.HalfLength;
                int best = -1;
                for (int k = 0; k < spots.Count; k++)
                {
                    bool clear = true;
                    foreach (float z in used) clear &= Mathf.Abs(spots[k].z - z) > 2.2f;
                    if (clear && (best < 0 || Mathf.Abs(spots[k].z - want) < Mathf.Abs(spots[best].z - want))) best = k;
                }
                if (best < 0) break;
                used.Add(spots[best].z);
                _port.Add(Build(-1, spots[best].port));
                _starboard.Add(Build(1, spots[best].starboard));
            }
        }

        /// <summary>Just inside the rail on one side: the open deck there, with room for a gun. In the ship's own space.</summary>
        bool Spot(int side, float z, out Vector3 local)
        {
            local = Vector3.zero;
            float helm = _ship.HelmStand != null ? transform.InverseTransformPoint(_ship.HelmStand.position).y : 99f;
            for (float inset = 0.8f; inset <= 1.6f; inset += 0.2f)
            {
                float x = side * (_ship.HalfBeam - inset);
                Vector3 top = transform.TransformPoint(new Vector3(x, 14f, z));
                int count = Physics.RaycastNonAlloc(top, -transform.up, s_hits, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float best = float.MinValue;
                for (int i = 0; i < count; i++)
                {
                    if (!s_hits[i].collider.transform.IsChildOf(transform) || Vector3.Dot(s_hits[i].normal, transform.up) < 0.8f) continue;
                    float y = transform.InverseTransformPoint(s_hits[i].point).y;
                    if (y > helm + 0.3f || y <= best) continue;
                    best = y;
                }
                if (best == float.MinValue) continue;
                Vector3 centre = transform.TransformPoint(new Vector3(x, best + 0.75f, z));
                int touching = Physics.OverlapBoxNonAlloc(centre, new Vector3(0.45f, 0.6f, 0.75f), s_overlaps, transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = false;
                for (int i = 0; i < touching; i++)
                    blocked |= s_overlaps[i].transform.IsChildOf(transform) && (_ship.Gangway == null || !s_overlaps[i].transform.IsChildOf(_ship.Gangway.transform));
                if (blocked) continue;
                local = new Vector3(x, best, z);
                return true;
            }
            return false;
        }

        Gun Build(int side, Vector3 local)
        {
            var body = new GameObject(side < 0 ? "Cannon Port" : "Cannon Starboard").transform;
            body.SetParent(transform, false);
            body.localPosition = local;
            body.localRotation = Quaternion.Euler(0f, side * 90f, 0f);
            if (cannonModel != null)
            {
                GameObject model = Instantiate(cannonModel, body);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.Euler(modelRotation);
                model.transform.localScale = Vector3.one * modelScale;
                foreach (Collider part in model.GetComponentsInChildren<Collider>()) Destroy(part);
                PaintFollow.Apply(model.transform);
            }
            var gun = new Gun { Body = body, Rest = local, Side = side };
            // On the player's own ships each gun can also be fired by hand, standing behind it.
            if (!_ship.IsPirate) body.gameObject.AddComponent<CannonStation>().Set(this, gun);
            return gun;
        }

        public float ReadyIn(int side) => Mathf.Max(0f, (side < 0 ? _portReady : _starboardReady) - Time.time);

        /// <summary>
        /// Fires the side's guns, raised by <paramref name="elevation"/> degrees. A bag, when given, pays a ball a gun
        /// and guns without one stay quiet. False while that side reloads or nothing could be fired.
        /// </summary>
        public bool Broadside(int side, float elevation, Health attacker, Team team, Inventory bag = null)
        {
            if (ReadyIn(side) > 0f) return false;
            List<Gun> guns = side < 0 ? _port : _starboard;
            int shots = guns.Count;
            if (bag != null)
            {
                ItemDefinition ball = ItemDatabase.Cannonball;
                shots = ball == null ? 0 : Mathf.Min(shots, bag.Bag.Count(ball));
                if (shots > 0) bag.Bag.Remove(ball, shots);
            }
            if (shots <= 0) return false;
            if (side < 0) _portReady = Time.time + reload; else _starboardReady = Time.time + reload;
            for (int i = 0; i < shots; i++) _queue.Add((Time.time + i * 0.16f + Random.Range(0f, 0.06f), guns[i], side, attacker, team));
            _elevation = elevation;
            return true;
        }

        float _elevation;
        bool _steady;

        /// <summary>
        /// One gun fired by hand: raised as far as the view looks up, paid with a ball from the bag. False while it
        /// reloads or there is no ball.
        /// </summary>
        public bool FireOne(Gun gun, float elevation, Health attacker, Inventory bag)
        {
            if (Time.time < gun.ReadyAt) return false;
            ItemDefinition ball = ItemDatabase.Cannonball;
            if (bag != null && (ball == null || bag.Bag.Count(ball) < 1)) return false;
            if (bag != null) bag.Bag.Remove(ball, 1);
            gun.ReadyAt = Time.time + reload * 0.5f;
            _elevation = elevation;
            // Aimed by hand, it goes where the sight showed.
            _steady = true;
            Fire(gun, attacker, attacker != null ? attacker.Team : Team.Players);
            _steady = false;
            return true;
        }

        /// <summary>Where a ball leaves a side's middle gun and how it flies at first, for aiming and for aim marks.</summary>
        public bool Muzzle(int side, float elevation, out Vector3 from, out Vector3 velocity)
        {
            List<Gun> guns = side < 0 ? _port : _starboard;
            from = velocity = Vector3.zero;
            if (_ship == null || guns.Count == 0) return false;
            Transform body = guns[guns.Count / 2].Body;
            Vector3 outward = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
            from = body.position + outward * 1.1f + Vector3.up * 0.55f;
            velocity = Quaternion.AngleAxis(-elevation, Vector3.Cross(Vector3.up, outward)) * outward * muzzleSpeed + _ship.Velocity;
            return true;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                if (Time.time < _queue[i].at) continue;
                var shot = _queue[i];
                _queue.RemoveAt(i);
                Fire(shot.gun, shot.attacker, shot.team);
            }
            foreach (List<Gun> side in new[] { _port, _starboard })
                foreach (Gun gun in side)
                {
                    if (gun.Kick <= 0f) continue;
                    gun.Kick = Mathf.Max(0f, gun.Kick - dt * 1.2f);
                    gun.Body.localPosition = gun.Rest - gun.Body.localRotation * Vector3.forward * (Mathf.SmoothStep(0f, 1f, gun.Kick) * 0.5f);
                }
        }

        void Fire(Gun gun, Health attacker, Team team)
        {
            Vector3 outward = Vector3.ProjectOnPlane(gun.Body.forward, Vector3.up).normalized;
            Vector3 muzzle = gun.Body.position + outward * 1.1f + Vector3.up * 0.55f;
            float spread = _steady ? 0f : Random.Range(-1.2f, 1.2f);
            float rise = _steady ? _elevation : _elevation + Random.Range(-0.6f, 0.6f);
            Vector3 aim = Quaternion.AngleAxis(spread, Vector3.up) * Quaternion.AngleAxis(-rise, Vector3.Cross(Vector3.up, outward)) * outward;
            Cannonball.Launch(muzzle, aim * muzzleSpeed + _ship.Velocity, _ship, attacker, team, damage);
            SeaFx.CannonFire(muzzle, outward);
            gun.Kick = 1f;
            CameraShake(muzzle);
        }

        static void CameraShake(Vector3 at)
        {
            Camera view = Camera.main;
            if (view == null) return;
            var feel = view.GetComponent<CameraFeel>();
            float near = 1f - Mathf.Clamp01(Vector3.Distance(view.transform.position, at) / 40f);
            if (feel != null && near > 0f) feel.Shake(0.35f * near);
        }
    }
}
