using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A sail kept as the model made it, its pivot on the yard it hangs from: furling gathers it up under the yard,
    /// setting lets it drop. Slack, it breathes a little; full, it stands still.
    /// </summary>
    public sealed class FoldingSail : Sail
    {
        [Tooltip("The way the sail hangs down from its yard, in this object's own space.")]
        [SerializeField] Vector3 hangs = Vector3.down;
        [Tooltip("How much is left showing when it is furled.")]
        [SerializeField] float furled = 0.07f;
        [SerializeField] float seed;

        Vector3 _rest;
        float _shown;

        public void Setup(Vector3 hangsDown, float seedValue)
        {
            hangs = hangsDown;
            seed = seedValue;
        }

        void Awake()
        {
            _rest = transform.localScale;
            _shown = Level;
        }

        void LateUpdate()
        {
            _shown = Mathf.MoveTowards(_shown, Mathf.Clamp01(Level), Time.deltaTime * 2f);
            float set = Mathf.SmoothStep(0f, 1f, _shown);
            float slack = (1f - Mathf.Clamp01(Fill)) * set;
            float drop = Mathf.Lerp(furled, 1f, set) * (1f - 0.04f * slack * (0.5f + 0.5f * Mathf.Sin(Time.time * 2.3f + seed)));
            Vector3 axis = new Vector3(Mathf.Abs(hangs.x), Mathf.Abs(hangs.y), Mathf.Abs(hangs.z)).normalized;
            Vector3 scale = Vector3.one + axis * (drop - 1f);
            transform.localScale = Vector3.Scale(_rest, scale);
        }
    }
}
