using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// How much more a ship can take. Shots knock holes in it; every hole lets water in, the water slows it and settles
    /// it deeper, and a ship full of water or out of hull goes down. Holes are patched with planks (hold F); at a dock it
    /// mends by itself. The player's ship comes back to its home berth after sinking.
    /// </summary>
    [RequireComponent(typeof(Ship))]
    public sealed class ShipHull : MonoBehaviour
    {
        const int MostHoles = 5;
        const float SinkTime = 7f;
        static readonly RaycastHit[] s_hits = new RaycastHit[24];

        [Tooltip("0 works it out from the ship's size.")]
        [SerializeField] float maxHull;
        [Tooltip("How much water one hole lets in a second, as a share of what sinks the ship.")]
        [SerializeField] float leakRate = 0.0045f;

        Ship _ship;
        readonly List<HullBreach> _holes = new List<HullBreach>();
        float _sinkingFor = -1f;

        public float Max => maxHull;
        public float Current { get; private set; }
        public float Water { get; private set; }
        /// <summary>Multiplies the ship's speed before the water slows it.</summary>
        public float SpeedBonus { get; set; } = 1f;
        public bool IsSinking => _sinkingFor >= 0f;
        public IReadOnlyList<HullBreach> Holes => _holes;
        public Ship Ship => _ship;
        /// <summary>Raised once the ship is under; pirates are removed then, the player's ship comes home.</summary>
        public event Action Sunk;
        public event Action<float> Damaged;

        void Awake()
        {
            _ship = GetComponent<Ship>();
            if (maxHull <= 0f) maxHull = Mathf.Round(_ship.HalfLength * _ship.HalfBeam * 7f / 10f) * 10f;
            Current = maxHull;
        }

        void OnEnable()
        {
            SaveSystem.Saving += OnSaving;
            SaveSystem.Loaded += OnLoaded;
        }

        void OnDisable()
        {
            SaveSystem.Saving -= OnSaving;
            SaveSystem.Loaded -= OnLoaded;
        }

        void OnSaving(SaveData data)
        {
            if (_ship.IsPirate) return;
            data.SetNumber("hull:" + name, Current);
        }

        void OnLoaded(SaveData data)
        {
            if (_ship.IsPirate) return;
            Mend();
            Current = Mathf.Clamp(data.Number("hull:" + name, maxHull), maxHull * 0.25f, maxHull);
        }

        public void Damage(float amount, Vector3 at, Vector3 normal) => Damage(amount, at, normal, 0.55f);

        public void Damage(float amount, Vector3 at, Vector3 normal, float holeChance)
        {
            SeaFx.HullHit(at, normal);
            if (IsSinking) return;
            Current = Mathf.Max(0f, Current - amount);
            Damaged?.Invoke(amount);
            if (_holes.Count < MostHoles && UnityEngine.Random.value < holeChance) Hole(at);
            if (Current <= 0f) StartSinking();
        }

        /// <summary>A hole low in the ship near where the shot went in: in the hold if it has one, else on deck.</summary>
        void Hole(Vector3 at)
        {
            Vector3 local = transform.InverseTransformPoint(at);
            float x = Mathf.Clamp(local.x * 0.55f, -_ship.HalfBeam * 0.5f, _ship.HalfBeam * 0.5f);
            float z = Mathf.Clamp(local.z, -_ship.HalfLength * 0.55f, _ship.HalfLength * 0.55f);
            if (!FindFloor(x, z, out Vector3 floor) && !FindFloor(0f, z * 0.5f, out floor)) return;
            var go = new GameObject("Hole");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = floor;
            go.transform.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
            var breach = go.AddComponent<HullBreach>();
            breach.Setup(this);
            _holes.Add(breach);
        }

        /// <summary>The lowest floor of this ship one can stand on, above the keel, under a point of its outline.</summary>
        bool FindFloor(float x, float z, out Vector3 floor)
        {
            Vector3 top = transform.TransformPoint(new Vector3(x, 14f, z));
            int count = Physics.RaycastNonAlloc(top, -transform.up, s_hits, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float lowest = float.MaxValue;
            floor = Vector3.zero;
            float keel = transform.InverseTransformPoint(transform.position).y - 3.5f;
            for (int i = 0; i < count; i++)
            {
                if (!s_hits[i].collider.transform.IsChildOf(transform) || Vector3.Dot(s_hits[i].normal, transform.up) < 0.7f) continue;
                Vector3 point = transform.InverseTransformPoint(s_hits[i].point);
                if (point.y < keel || point.y >= lowest) continue;
                lowest = point.y;
                floor = point + Vector3.up * 0.02f;
            }
            return lowest < float.MaxValue;
        }

        public void Patched(HullBreach hole)
        {
            _holes.Remove(hole);
            Current = Mathf.Min(maxHull, Current + maxHull * 0.12f);
            Destroy(hole.gameObject);
        }

        void StartSinking()
        {
            if (IsSinking) return;
            _sinkingFor = 0f;
            _ship.Autopilot = true;
            _ship.Steer(0f, -1f);
        }

        /// <summary>Whole again: no holes, no water.</summary>
        public void Mend()
        {
            foreach (HullBreach hole in _holes)
                if (hole != null) Destroy(hole.gameObject);
            _holes.Clear();
            Current = maxHull;
            Water = 0f;
            _sinkingFor = -1f;
            _ship.Sinking = 0f;
            _ship.SpeedScale = SpeedBonus;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (IsSinking)
            {
                _sinkingFor += dt;
                _ship.SpeedScale = 0f;
                _ship.Sinking = Mathf.Lerp(Water * 0.9f, 14f, Mathf.SmoothStep(0f, 1f, _sinkingFor / SinkTime));
                if (_sinkingFor >= SinkTime) GoneDown();
                return;
            }
            for (int i = _holes.Count - 1; i >= 0; i--)
                if (_holes[i] == null) _holes.RemoveAt(i);
            if (_holes.Count > 0) Water = Mathf.Min(1f, Water + _holes.Count * leakRate * dt);
            else Water = Mathf.Max(0f, Water - 0.03f * dt);
            if (_ship.IsMoored)
            {
                Current = Mathf.Min(maxHull, Current + maxHull * 0.04f * dt);
                Water = Mathf.Max(0f, Water - 0.1f * dt);
            }
            _ship.SpeedScale = SpeedBonus * (1f - 0.6f * Water);
            _ship.Sinking = Water * 0.9f;
            if (Water >= 1f) StartSinking();
        }

        void GoneDown()
        {
            Sunk?.Invoke();
            if (_ship.IsPirate) return;
            // The player's own ship is towed home and mended, as the harbour would.
            PlayerCharacter player = FindAnyObjectByType<PlayerCharacter>();
            bool wasNear = player != null && (player.transform.position - transform.position).sqrMagnitude < 90f * 90f;
            _ship.Autopilot = false;
            Mend();
            _ship.ReturnHome();
            if (wasNear && player != null && !player.Health.IsDead)
                player.Motor.Teleport(_ship.HelmStand.position + transform.forward * 3.5f + Vector3.up * 0.3f, transform.rotation, _ship);
        }
    }
}
