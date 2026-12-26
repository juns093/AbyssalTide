using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Wind drawn in 3D high overhead with Vefects' free Wind VFX (itch.io): the pack's particle systems, copied in and kept
    /// above and around the camera, turned so they blow the way <see cref="Wind"/> does. Their particles live in world
    /// space, so moving the emitters with the camera only moves where new gusts are born.
    /// </summary>
    public sealed class WindGusts : MonoBehaviour
    {
        [System.Serializable]
        public struct Gust
        {
            [Tooltip("A Vefects wind particle prefab.")]
            public GameObject prefab;
            [Tooltip("Particles a second (0 keeps the prefab's own emission).")]
            public float rate;
            [Tooltip("Times the prefab's opacity.")]
            public float opacity;
            [Tooltip("Times the prefab's particle size.")]
            public float size;
        }

        [SerializeField] Gust[] gusts = new Gust[0];
        [Tooltip("Width and length of the block of sky where gusts are born, in metres.")]
        [SerializeField] float area = 70f;
        [Tooltip("Times the pack's own speed: below 1 the gusts drift by more slowly.")]
        [SerializeField] float pace = 0.6f;
        [Tooltip("Lowest and highest above the camera where they are born, in metres.")]
        [SerializeField] Vector2 height = new Vector2(6.5f, 12f);
        [Tooltip("How far the block sits ahead of the camera, so the gusts cross the view.")]
        [SerializeField] float ahead = 8f;

        Transform[] _emitters;

        void Start()
        {
            _emitters = new Transform[gusts.Length];
            for (int i = 0; i < gusts.Length; i++)
            {
                if (gusts[i].prefab == null) continue;
                GameObject copy = Instantiate(gusts[i].prefab, transform);
                _emitters[i] = copy.transform;
                foreach (ParticleSystem system in copy.GetComponentsInChildren<ParticleSystem>())
                    Fit(system, gusts[i]);
            }
            Follow();
        }

        void Fit(ParticleSystem system, Gust gust)
        {
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = system.main;
            if (gust.opacity > 0f)
            {
                var colour = main.startColor;
                colour.colorMin = Fade(colour.colorMin, gust.opacity);
                colour.colorMax = Fade(colour.colorMax, gust.opacity);
                colour.color = Fade(colour.color, gust.opacity);
                main.startColor = colour;
            }
            main.startSpeedMultiplier *= pace;
            var drift = system.velocityOverLifetime;
            if (drift.enabled)
            {
                drift.xMultiplier *= pace;
                drift.yMultiplier *= pace;
                drift.zMultiplier *= pace;
            }
            if (gust.size > 0f)
            {
                if (main.startSize3D)
                {
                    main.startSizeXMultiplier *= gust.size;
                    main.startSizeYMultiplier *= gust.size;
                    main.startSizeZMultiplier *= gust.size;
                }
                else main.startSizeMultiplier *= gust.size;
            }

            var shape = system.shape;
            if (shape.enabled)
            {
                shape.position = Vector3.zero; // The pack lifts its block 10 m; the height here takes its place.
                if (shape.shapeType == ParticleSystemShapeType.Box) shape.scale = new Vector3(area, height.y - height.x, area);
            }

            if (gust.rate > 0f && main.maxParticles > 1)
            {
                var emission = system.emission;
                emission.SetBursts(new ParticleSystem.Burst[0]);
                emission.rateOverTime = gust.rate;
            }
            system.Play(true);
        }

        static Color Fade(Color c, float times) => new Color(c.r, c.g, c.b, Mathf.Clamp01(c.a * times));

        void LateUpdate() => Follow();

        /// <summary>Over the camera's head and a little ahead, facing downwind.</summary>
        void Follow()
        {
            if (_emitters == null) return;
            Camera view = Camera.main;
            Vector3 centre = view != null ? view.transform.position : transform.position;
            Vector3 looking = view != null ? Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 wind = Wind.Direction;
            // Born upwind of the view so they blow across it.
            Vector3 at = centre + looking * ahead - wind * area * 0.3f;
            at.y = centre.y + (height.x + height.y) * 0.5f;
            Quaternion facing = Quaternion.LookRotation(wind, Vector3.up);
            foreach (Transform emitter in _emitters)
                if (emitter != null) emitter.SetPositionAndRotation(at, facing);
        }
    }
}
