using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// The edges of the screen flare dark red when the player is hit, and keep a slow pulse while little health is
    /// left. Sits on the player; makes its own overlay.
    /// </summary>
    [RequireComponent(typeof(Health))]
    public sealed class HurtFlash : MonoBehaviour
    {
        [SerializeField] Color color = new Color(0.55f, 0f, 0.03f);
        [Tooltip("Strongest the flash gets, and how many seconds it takes to fade.")]
        [SerializeField] float strength = 0.8f, fade = 0.6f;
        [Tooltip("Share of health below which the edges keep pulsing.")]
        [SerializeField] float lowHealth = 0.3f;

        Health _health;
        Image _edge;
        float _flash;

        void Awake()
        {
            _health = GetComponent<Health>();
            var canvas = new GameObject("Hurt Flash").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 400; // Over the HUD, under the black of a fade.
            _edge = new GameObject("Edge").AddComponent<Image>();
            _edge.transform.SetParent(canvas.transform, false);
            _edge.rectTransform.anchorMin = Vector2.zero;
            _edge.rectTransform.anchorMax = Vector2.one;
            _edge.rectTransform.offsetMin = _edge.rectTransform.offsetMax = Vector2.zero;
            _edge.raycastTarget = false;
            _edge.sprite = Vignette();
            _edge.enabled = false;
        }

        void OnEnable() => _health.Damaged += OnDamaged;
        void OnDisable() => _health.Damaged -= OnDamaged;

        void OnDamaged(DamageInfo info) => _flash = Mathf.Clamp01(0.55f + info.Amount / Mathf.Max(1f, _health.Max) * 3f);

        void Update()
        {
            _flash = Mathf.MoveTowards(_flash, 0f, Time.unscaledDeltaTime / fade);
            float share = _health.Current / Mathf.Max(1f, _health.Max);
            float pulse = !_health.IsDead && share < lowHealth
                ? (1f - share / lowHealth) * (0.25f + 0.15f * Mathf.Sin(Time.unscaledTime * 4f))
                : 0f;
            float alpha = Mathf.Max(_flash * strength, pulse);
            _edge.enabled = alpha > 0.005f;
            _edge.color = new Color(color.r, color.g, color.b, alpha);
        }

        /// <summary>Clear in the middle, thickening towards the edges and most in the corners.</summary>
        static Sprite Vignette()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(u * u + v * v) / Mathf.Sqrt(2f);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.38f, 0.95f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
        }
    }
}
