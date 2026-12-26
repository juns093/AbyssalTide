using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Keeps only the islands near enough to be seen switched on: everything past the view distance, trees, houses
    /// and all, is off, so a world of two dozen islands costs about what the few in sight do. Checked a few times a
    /// second, with some slack so an island on the edge does not flicker.
    /// </summary>
    public sealed class IslandStreamer : MonoBehaviour
    {
        [Tooltip("Metres past the camera's far plane an island still stays on.")]
        [SerializeField] float slack = 160f;
        [SerializeField] float every = 0.4f;

        struct Island
        {
            public GameObject Root;
            public Vector3 Centre;
            public float Radius;
        }

        readonly List<Island> _islands = new List<Island>();
        float _next;
        static IslandStreamer s_instance;

        void Awake() => s_instance = this;

        /// <summary>Switches on at once every island near a place, before anyone lands there.</summary>
        public static void Wake(Vector3 place)
        {
            if (s_instance == null) return;
            if (s_instance._islands.Count == 0) s_instance.Start();
            place.y = 0f;
            foreach (Island island in s_instance._islands)
                if (!island.Root.activeSelf && Vector3.Distance(place, island.Centre) - island.Radius < 300f)
                {
                    island.Root.SetActive(true);
                    Physics.SyncTransforms();
                }
            s_instance._next = Time.unscaledTime + 1f;
        }

        void Start()
        {
            if (_islands.Count > 0) return;
            foreach (Transform child in transform)
            {
                // The ground says how big the island is; batched trees and rocks can report the whole batch.
                Transform land = child.Find("Land");
                Collider ground = land != null ? land.GetComponent<Collider>() : null;
                var bounds = ground != null ? ground.bounds : new Bounds(child.position, Vector3.one * 300f);
                _islands.Add(new Island { Root = child.gameObject, Centre = new Vector3(bounds.center.x, 0f, bounds.center.z), Radius = Mathf.Max(bounds.extents.x, bounds.extents.z) });
            }
        }

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + every;
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 eye = view.transform.position;
            // High above in a cave, the islands below are out of sight but the one under the cave keeps its place.
            eye.y = 0f;
            float far = view.farClipPlane;
            foreach (Island island in _islands)
            {
                float distance = Vector3.Distance(eye, island.Centre) - island.Radius;
                bool on = island.Root.activeSelf;
                bool want = distance < far + (on ? slack : slack * 0.5f);
                if (want != on) island.Root.SetActive(want);
            }
        }
    }
}
