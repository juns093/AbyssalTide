using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>The local player's HUD: health and adrenaline in the lower left, skills in the lower middle.</summary>
    public sealed class CombatHud : MonoBehaviour
    {
        [SerializeField] PlayerCharacter player;
        [SerializeField] VitalsOrb vitals;

        [Header("Skills")]
        [Tooltip("Two rows of slots, laid out like the keys. The template sits in the upper left one.")]
        [SerializeField] RectTransform slotGrid;
        [SerializeField] SkillSlotWidget slotTemplate;
        [Tooltip("From one slot to the next.")]
        [SerializeField] float slotPitch = 66f;

        [Header("Temporary state, above the skills")]
        [SerializeField] GameObject state;
        [SerializeField] Text stateName, stateTime;
        [SerializeField] HudBar stateBar;

        readonly List<SkillSlotWidget> _slots = new List<SkillSlotWidget>();
        readonly List<SkillSlotView> _views = new List<SkillSlotView>();
        SkillRunner _shown;

        void Awake() => slotTemplate.gameObject.SetActive(false);

        void LateUpdate()
        {
            if (player.Class == null) return;
            vitals.Show(player);

            _views.Clear();
            if (player.Skills != null) _views.AddRange(player.Skills.Slots);
            if (_shown != player.Skills || _slots.Count != _views.Count) Rebuild();
            for (int i = 0; i < _slots.Count; i++) _slots[i].Show(_views[i], player.Class.Accent);
            ShowState(player.Skills?.State);
        }

        void Rebuild()
        {
            _shown = player.Skills;
            foreach (SkillSlotWidget slot in _slots) Destroy(slot.gameObject);
            _slots.Clear();

            foreach (SkillSlotView view in _views)
            {
                SkillSlotWidget slot = Instantiate(slotTemplate, slotGrid);
                Vector2 cell = CellOf(view.Button);
                ((RectTransform)slot.transform).anchoredPosition += new Vector2(cell.x, -cell.y) * slotPitch;
                slot.gameObject.SetActive(true);
                _slots.Add(slot);
            }
        }

        /// <summary>Column and row, as the keys lie on the keyboard. The mouse button fills the gap above V.</summary>
        static Vector2 CellOf(SkillButton button)
        {
            switch (button)
            {
                case SkillButton.Q: return new Vector2(0f, 0f);
                case SkillButton.E: return new Vector2(1f, 0f);
                case SkillButton.R: return new Vector2(2f, 0f);
                case SkillButton.Secondary: return new Vector2(3f, 0f);
                case SkillButton.Z: return new Vector2(0f, 1f);
                case SkillButton.X: return new Vector2(1f, 1f);
                case SkillButton.C: return new Vector2(2f, 1f);
                // The second awakening stands apart, to the right of both rows.
                case SkillButton.T: return new Vector2(4.15f, 0.5f);
                default: return new Vector2(3f, 1f);
            }
        }

        void ShowState(TimedStateView? shown)
        {
            state.SetActive(shown.HasValue);
            if (!(shown is TimedStateView view)) return;
            bool ending = view.TimeLeft < 3f && Mathf.Repeat(view.TimeLeft, 0.5f) < 0.2f;
            stateName.text = view.Name;
            stateTime.text = view.TimeLeft.ToString("0.0");
            stateBar.Show(view.TimeLeft / view.Duration, ending ? Color.white : Color.Lerp(player.Class.Accent, Color.white, 0.1f));
        }
    }
}
