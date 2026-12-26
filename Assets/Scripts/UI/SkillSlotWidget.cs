using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>One skill on the HUD: icon, key, cooldown and stored uses.</summary>
    public sealed class SkillSlotWidget : MonoBehaviour
    {
        // Cooldowns shorter than this only flicker.
        const float ShortestShown = 0.25f;
        const float FlashTime = 0.35f, FireFade = 4f;

        static readonly Color Resting = new Color(0.94f, 0.92f, 0.88f), Waiting = new Color(0.42f, 0.4f, 0.4f);

        [SerializeField] Image icon, shade, glow;
        [Tooltip("Burns behind the frame while the skill is at its strongest.")]
        [SerializeField] Image fire;
        [SerializeField] Text key, number;
        [Tooltip("Shown in the key cap instead of a letter for the mouse button.")]
        [SerializeField] Image mouse;
        [SerializeField] Image stackTemplate;
        [SerializeField] float stackSpacing = 14f;

        readonly List<Image> _stacks = new List<Image>();
        float _flash, _fire;
        bool _waited;

        void Awake() => stackTemplate.gameObject.SetActive(false);

        public void Show(in SkillSlotView view, Color accent)
        {
            bool waiting = view.CooldownLeft > ShortestShown && view.TimeLeft <= 0f;
            if (_waited && view.CooldownLeft <= 0f) _flash = 1f;
            _waited = waiting || (_waited && view.CooldownLeft > 0f);
            _flash = Mathf.Max(0f, _flash - Time.deltaTime / FlashTime);

            bool onMouse = view.Button == SkillButton.Secondary;
            key.enabled = !onMouse;
            key.text = view.Key;
            if (mouse != null) mouse.enabled = onMouse;
            icon.sprite = view.Icon;
            icon.enabled = view.Icon != null;
            icon.color = waiting ? Waiting : Resting;

            shade.enabled = waiting;
            shade.fillAmount = view.Cooldown > 0f ? view.CooldownLeft / view.Cooldown : 0f;
            float seconds = view.TimeLeft > 0f ? view.TimeLeft : waiting ? view.CooldownLeft : 0f;
            number.enabled = seconds > 0f;
            if (number.enabled) number.text = Mathf.CeilToInt(seconds).ToString();

            float pulse = view.Highlighted ? 0.75f + 0.25f * Mathf.Sin(Time.time * 6f) : 0f;
            Color light = Color.Lerp(accent, Color.white, Mathf.Max(0.12f, _flash));
            light.a = Mathf.Max(pulse, _flash * 0.8f);
            glow.color = light;
            glow.enabled = light.a > 0.01f;

            _fire = Mathf.MoveTowards(_fire, view.Burning ? 1f : 0f, FireFade * Time.deltaTime);
            fire.enabled = _fire > 0f;
            // Red only tells the shader which flames to show, so no two slots burn alike.
            fire.color = new Color(Mathf.Repeat(transform.GetSiblingIndex() * 0.37f, 1f), 1f, 1f, _fire);

            ShowStacks(view.Stacks);
        }

        // More pips than this no longer fit above the slot.
        const int MaxStacks = 4;

        void ShowStacks(int count)
        {
            count = Mathf.Min(count, MaxStacks);
            while (_stacks.Count < count) _stacks.Add(Instantiate(stackTemplate, stackTemplate.transform.parent));
            for (int i = 0; i < _stacks.Count; i++)
            {
                _stacks[i].gameObject.SetActive(i < count);
                _stacks[i].rectTransform.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * stackSpacing, stackTemplate.rectTransform.anchoredPosition.y);
            }
        }
    }
}
