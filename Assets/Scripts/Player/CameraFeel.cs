using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Shakes and punches this camera when its own character lands or takes a hit. Lives on the
    /// camera, so in multiplayer nobody else's hits move the view.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(50)] // After ShoulderCamera has placed the view.
    public sealed class CameraFeel : MonoBehaviour
    {
        const float HitStopToTrauma = 6f;

        [SerializeField] Health character;
        [Tooltip("Degrees at full strength.")]
        [SerializeField] float maxAngle = 2.2f;
        [SerializeField] float maxOffset = 0.09f;
        [SerializeField] float frequency = 24f;
        [Tooltip("Strength lost per second.")]
        [SerializeField] float recovery = 3.2f;
        [Tooltip("Degrees the view narrows on a full-strength hit.")]
        [SerializeField] float zoomPunch = 5f;
        [Tooltip("Degrees the view is dragged along with a full-strength cut.")]
        [SerializeField] float cutKick = 2.4f;

        Camera _camera;
        float _baseFov, _trauma, _punch;
        Vector2 _kick, _kickTarget;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _baseFov = _camera.fieldOfView;
        }

        void OnEnable()
        {
            character.DealtDamage += OnDealt;
            character.Damaged += OnTaken;
        }

        void OnDisable()
        {
            character.DealtDamage -= OnDealt;
            character.Damaged -= OnTaken;
            _camera.fieldOfView = _baseFov;
        }

        void OnDealt(DamageInfo info)
        {
            float strength = Mathf.Clamp01(Mathf.Max(info.Shake, info.HitStop * HitStopToTrauma));
            _trauma = Mathf.Max(_trauma, strength);
            if (strength > 0.4f) _punch = Mathf.Max(_punch, strength);
            if (info.Cut == Vector3.zero) return;
            Vector3 cut = transform.InverseTransformDirection(info.Cut);
            _kickTarget = new Vector2(cut.x, cut.y) * (cutKick * strength);
        }

        void OnTaken(DamageInfo info) => _trauma = Mathf.Max(_trauma, 0.6f);

        /// <summary>A jolt from something nearby, such as a cannon going off, 0 to 1.</summary>
        public void Shake(float strength) => _trauma = Mathf.Max(_trauma, Mathf.Clamp01(strength));

        void LateUpdate()
        {
            // Squared, so light hits only tick while heavy ones clearly kick.
            float shake = _trauma * _trauma;
            float t = Time.time * frequency;
            transform.position += transform.rotation * (new Vector3(Noise(t, 0f), Noise(t, 10f), 0f) * (maxOffset * shake));
            transform.rotation *= Quaternion.Euler(Noise(t, 20f) * maxAngle * shake, Noise(t, 30f) * maxAngle * shake, Noise(t, 40f) * maxAngle * shake);
            transform.rotation *= Quaternion.Euler(-_kick.y, _kick.x, -_kick.x * 0.6f);
            _baseFov = GameSettings.FieldOfView;
            _camera.fieldOfView = _baseFov - zoomPunch * _punch * _punch;

            // Snaps over with the blade, then drifts back.
            float dt = Time.deltaTime;
            _kick = Vector2.Lerp(_kick, _kickTarget, 1f - Mathf.Exp(-45f * dt));
            _kickTarget = Vector2.Lerp(_kickTarget, Vector2.zero, 1f - Mathf.Exp(-11f * dt));

            _trauma = Mathf.Max(0f, _trauma - recovery * Time.deltaTime);
            _punch = Mathf.MoveTowards(_punch, 0f, recovery * 1.4f * Time.deltaTime);
        }

        static float Noise(float t, float seed) => Mathf.PerlinNoise(t, seed) * 2f - 1f;
    }
}
