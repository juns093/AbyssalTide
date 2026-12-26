using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>A bar whose last loss lingers for a moment before it drains away.</summary>
    public sealed class HudBar : MonoBehaviour
    {
        const float TrailSpeed = 0.9f;

        [SerializeField] Image fill;
        [Tooltip("May be empty.")]
        [SerializeField] Image trail;

        float _trail;

        public void Show(float ratio, Color color)
        {
            ratio = Mathf.Clamp01(ratio);
            fill.color = color;
            SetWidth(fill, ratio);
            if (trail == null) return;
            _trail = Mathf.Max(ratio, _trail - TrailSpeed * Time.deltaTime);
            SetWidth(trail, _trail);
        }

        public void ResetTrail(float ratio) => _trail = ratio;

        static void SetWidth(Image image, float ratio)
        {
            image.enabled = ratio > 0.01f;
            image.rectTransform.anchorMax = new Vector2(ratio, 1f);
        }
    }
}
