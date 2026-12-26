using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The sea: keeps its finely cut middle under the camera wherever one sails, and tells floating things how high the
    /// water is. The waves are the same as in Ocean.shader; change both together.
    /// </summary>
    [RequireComponent(typeof(MeshRenderer))]
    [DefaultExecutionOrder(-200)]
    public sealed class OceanWaves : MonoBehaviour
    {
        struct Wave
        {
            public Vector2 Direction;
            public float Number, Height, Speed;

            public Wave(float x, float z, float length, float height, float speed)
            {
                Direction = new Vector2(x, z).normalized;
                Number = 2f * Mathf.PI / length;
                Height = height;
                Speed = speed;
            }
        }

        static readonly Wave[] s_waves =
        {
            new Wave(0.6f, 0.8f, 58f, 0.42f, 6.4f),
            new Wave(0.8f, 0.6f, 31f, 0.34f, 4.6f),
            new Wave(-0.35f, 0.94f, 19f, 0.22f, 3.8f),
            new Wave(0.97f, -0.25f, 11f, 0.13f, 2.9f),
            new Wave(0.3f, 0.95f, 7f, 0.07f, 2.3f),
        };

        [Tooltip("Metres between the finest rows of the sea mesh; it only ever moves by whole steps of this.")]
        [SerializeField] float gridStep = 4f;

        Material _material;

        public static OceanWaves Active { get; private set; }
        /// <summary>Height of the calm sea.</summary>
        public float Level => transform.position.y;

        void Awake()
        {
            Active = this;
            _material = GetComponent<MeshRenderer>().sharedMaterial;
        }

        void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        void LateUpdate()
        {
            Camera view = Camera.main;
            if (view == null) return;
            Vector3 at = view.transform.position;
            transform.position = new Vector3(Mathf.Round(at.x / gridStep) * gridStep, transform.position.y, Mathf.Round(at.z / gridStep) * gridStep);
        }

        /// <summary>How high the swell is at a place, from the harbour's calm to the open sea.</summary>
        public float SwellAt(Vector2 place)
        {
            Vector4 harbour = _material.GetVector("_Harbour");
            float far = Vector2.Distance(place, new Vector2(harbour.x, harbour.y));
            float t = Mathf.InverseLerp(harbour.z, harbour.w, far);
            return Mathf.Lerp(_material.GetFloat("_Swell"), _material.GetFloat("_OpenSwell"), t * t * (3f - 2f * t));
        }

        /// <summary>World height of the water surface above a place.</summary>
        public float HeightAt(Vector2 place)
        {
            // The waves also push the water sideways; step back once to find the water that ends up here.
            float time = Time.timeSinceLevelLoad, swell = SwellAt(place);
            Vector2 shifted = Offset(place, time, swell, out _);
            Offset(place - shifted, time, swell, out float height);
            return Level + height;
        }

        static Vector2 Offset(Vector2 place, float time, float swell, out float height)
        {
            Vector2 side = Vector2.zero;
            height = 0f;
            foreach (Wave wave in s_waves)
            {
                float phase = wave.Number * (Vector2.Dot(wave.Direction, place) - wave.Speed * time);
                float lift = wave.Height * swell;
                height += lift * Mathf.Sin(phase);
                side += wave.Direction * (lift * 0.8f * Mathf.Cos(phase));
            }
            return side;
        }
    }
}
