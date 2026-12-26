using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Plays one piece of an effect: waits, grows between two scales while feeding 0-1 progress
    /// to its shader, then hides. The root piece also removes the whole effect.
    /// </summary>
    public sealed class TimedEffect : MonoBehaviour
    {
        static readonly int Progress = Shader.PropertyToID("_Progress");
        static readonly int Seed = Shader.PropertyToID("_Seed");

        [SerializeField, Min(0f)] float delay;
        [SerializeField, Min(0.01f)] float duration = 0.3f;
        [SerializeField] Vector3 startScale = Vector3.one;
        [SerializeField] Vector3 endScale = Vector3.one;
        [Tooltip("Pick a random direction each time, so repeated effects never look stamped.")]
        [SerializeField] bool randomRotation;
        [SerializeField] bool destroyWhenDone;

        /// <summary>Runs on real time, for effects in a cutscene while the world is all but stopped.</summary>
        [System.NonSerialized] public bool Unscaled;

        Renderer _renderer;
        MaterialPropertyBlock _block;
        float _time;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
            if (randomRotation) transform.localRotation = Random.rotation;
            if (_renderer == null) return;
            _block = new MaterialPropertyBlock();
            _block.SetFloat(Seed, Random.Range(0f, 20f));
            _renderer.enabled = false;
        }

        void Update()
        {
            _time += Unscaled ? Mathf.Min(Time.unscaledDeltaTime, 0.05f) : Time.deltaTime;
            float t = (_time - delay) / duration;
            if (t < 0f) return;

            if (t >= 1f)
            {
                if (destroyWhenDone) Destroy(gameObject);
                else if (_renderer != null) _renderer.enabled = false;
                return;
            }

            if (_renderer == null) return;
            float eased = 1f - (1f - t) * (1f - t) * (1f - t);
            transform.localScale = Vector3.LerpUnclamped(startScale, endScale, eased);
            _block.SetFloat(Progress, t);
            _renderer.SetPropertyBlock(_block);
            _renderer.enabled = true;
        }

        /// <summary>Makes a whole effect, particles included, run on real time.</summary>
        public static void RunUnscaled(GameObject effect)
        {
            foreach (TimedEffect piece in effect.GetComponentsInChildren<TimedEffect>(true)) piece.Unscaled = true;
            foreach (ParticleSystem particles in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particles.main;
                main.useUnscaledTime = true;
            }
        }
    }
}
