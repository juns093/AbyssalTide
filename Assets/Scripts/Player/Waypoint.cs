using UnityEngine;

namespace AbyssalTide
{
    /// <summary>A place the player marked on the map. A beam of light stands there until they arrive.</summary>
    public sealed class Waypoint : MonoBehaviour
    {
        const float SkyHeight = 80f;

        [SerializeField] Transform player;
        [Tooltip("Stands at the marked place.")]
        [SerializeField] GameObject beamPrefab;
        [Tooltip("Coming this close, measured over the ground, removes the mark.")]
        [SerializeField] float arriveRadius = 4f;
        [Tooltip("Height of marks where there is no ground.")]
        [SerializeField] float seaHeight = -1f;

        GameObject _beam;

        public bool IsSet { get; private set; }
        public Vector3 Position { get; private set; }
        /// <summary>Metres left to go, over the ground.</summary>
        public float Distance => Flat(Position - player.position).magnitude;

        void Awake()
        {
            _beam = Instantiate(beamPrefab, transform);
            _beam.SetActive(false);
        }

        /// <param name="place">World x and z.</param>
        public void Set(Vector2 place)
        {
            var sky = new Vector3(place.x, SkyHeight, place.y);
            float height = Physics.Raycast(sky, Vector3.down, out RaycastHit hit, SkyHeight * 2f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(hit.point.y, seaHeight)
                : seaHeight;
            Position = new Vector3(place.x, height, place.y);
            IsSet = true;
            _beam.transform.position = Position;
            _beam.SetActive(true);
        }

        public void Clear()
        {
            IsSet = false;
            _beam.SetActive(false);
        }

        void Update()
        {
            if (IsSet && Distance < arriveRadius) Clear();
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
    }
}
