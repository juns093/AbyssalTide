using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// A key cap and a small picture near the wheel, the anchor or the hatch: no words, the picture says what F does.
    /// How the ship lies (anchor, sails, speed) is left for the player to see on the ship itself, and the keys at the
    /// wheel are in the F1 help.
    /// </summary>
    public sealed class HelmHud : MonoBehaviour
    {
        const float FadeTime = 0.15f;

        [SerializeField] PlayerCharacter player;
        [SerializeField] MapScreen map;
        [SerializeField] HoldPassage passage;
        [Tooltip("The key cap and its picture, shown below the middle when something is in reach.")]
        [SerializeField] CanvasGroup prompt;
        [SerializeField] Image picture;
        [SerializeField] Sprite wheel, anchor, door;
        [SerializeField] Sprite chest, bed, repair, cave, climb, loot, cannon;

        AnchorWork _anchor;
        float _shown;
        // A mark over every hole in the own ship, held to the edge of the screen when the hole is out of view.
        readonly List<Image> _holeMarks = new List<Image>();
        RectTransform _holeLayer;

        void Awake()
        {
            _anchor = player.GetComponent<AnchorWork>();
            prompt.alpha = 0f;
            Canvas canvas = prompt.GetComponentInParent<Canvas>().rootCanvas;
            _holeLayer = new GameObject("Hole Marks", typeof(RectTransform)).GetComponent<RectTransform>();
            _holeLayer.SetParent(canvas.transform, false);
            _holeLayer.anchorMin = Vector2.zero;
            _holeLayer.anchorMax = Vector2.one;
            _holeLayer.offsetMin = _holeLayer.offsetMax = Vector2.zero;
            _holeLayer.SetAsFirstSibling();
        }

        /// <summary>Holes are often below deck: each one shows as the repair picture where it is, pulsing red.</summary>
        void ShowHoles(Ship ship, bool hide)
        {
            ShipHull hull = ship != null && !hide ? ship.GetComponent<ShipHull>() : null;
            Camera view = Camera.main;
            int shown = 0;
            if (hull != null && view != null && !hull.IsSinking)
            {
                Vector2 size = _holeLayer.rect.size;
                float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
                foreach (HullBreach hole in hull.Holes)
                {
                    if (hole == null) continue;
                    // Close by, the F prompt says it all.
                    if ((hole.Point - player.transform.position).sqrMagnitude < 2.6f * 2.6f) continue;
                    if (shown == _holeMarks.Count) _holeMarks.Add(NewHoleMark());
                    Image mark = _holeMarks[shown++];
                    Vector3 screen = view.WorldToViewportPoint(hole.transform.position + Vector3.up * 0.6f);
                    bool behind = screen.z < 0f;
                    Vector2 at = new Vector2(screen.x, screen.y);
                    if (behind) at = Vector2.one - at;
                    // Off the screen it waits at the nearest edge.
                    bool outside = behind || at.x < 0.04f || at.x > 0.96f || at.y < 0.08f || at.y > 0.92f;
                    if (outside)
                    {
                        Vector2 from = at - new Vector2(0.5f, 0.5f);
                        if (behind && from.sqrMagnitude < 0.0001f) from = Vector2.down;
                        float scale = Mathf.Min(0.46f / Mathf.Max(0.0001f, Mathf.Abs(from.x)), 0.42f / Mathf.Max(0.0001f, Mathf.Abs(from.y)));
                        at = new Vector2(0.5f, 0.5f) + from * Mathf.Min(1f, scale);
                    }
                    mark.rectTransform.anchoredPosition = new Vector2((at.x - 0.5f) * size.x, (at.y - 0.5f) * size.y);
                    mark.rectTransform.localScale = Vector3.one * (outside ? 0.8f : 1f) * (0.9f + 0.12f * pulse);
                    mark.color = new Color(0.45f + 0.25f * pulse, 0.03f, 0.03f, 0.8f);
                    mark.transform.GetChild(0).GetComponent<Image>().color = new Color(1f, 0.82f + 0.18f * pulse, 0.75f + 0.25f * pulse, outside ? 0.8f : 1f);
                    mark.gameObject.SetActive(true);
                }
            }
            for (int i = shown; i < _holeMarks.Count; i++) _holeMarks[i].gameObject.SetActive(false);
        }

        /// <summary>A dark round backing with the repair picture on it; the picture is its only child.</summary>
        Image NewHoleMark()
        {
            var ring = new GameObject("Hole", typeof(RectTransform)).AddComponent<Image>();
            ring.rectTransform.SetParent(_holeLayer, false);
            ring.rectTransform.anchorMin = ring.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            ring.rectTransform.sizeDelta = new Vector2(84f, 84f);
            ring.sprite = UiKit.Round;
            ring.type = Image.Type.Sliced;
            ring.color = new Color(0.3f, 0.02f, 0.02f, 0.7f);
            ring.raycastTarget = false;
            var icon = new GameObject("Picture", typeof(RectTransform)).AddComponent<Image>();
            icon.rectTransform.SetParent(ring.rectTransform, false);
            icon.rectTransform.anchorMin = Vector2.zero;
            icon.rectTransform.anchorMax = Vector2.one;
            icon.rectTransform.offsetMin = new Vector2(12f, 12f);
            icon.rectTransform.offsetMax = new Vector2(-12f, -12f);
            icon.sprite = repair;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            return ring;
        }

        Sprite SpriteFor(PromptKind kind)
        {
            switch (kind)
            {
                case PromptKind.Wheel: return wheel;
                case PromptKind.Anchor: return anchor;
                case PromptKind.Door: return door;
                case PromptKind.Chest: return chest;
                case PromptKind.Bed: return bed;
                case PromptKind.Repair: return repair;
                case PromptKind.Cave: return cave;
                case PromptKind.Climb: return climb;
                case PromptKind.Loot: return loot;
                case PromptKind.Cannon: return cannon;
                default: return null;
            }
        }

        void LateUpdate()
        {
            Ship ship = Ship.Active;
            bool atHelm = ship != null && ship.Helmsman == player;
            Vector3 feet = player.transform.position;
            Sprite what = null;
            bool working = _anchor != null && _anchor.IsWorking;
            if (!atHelm && !working && CannonStation.InUse == null && !map.IsUp && !player.Health.IsDead && !passage.IsPassing && !GameFlow.MenuOpen)
            {
                Interactable near = Interactable.Nearest(player);
                if (passage.InReach != null) what = door;
                else if (near != null) what = SpriteFor(near.Prompt);
                else if (passage.Inside != null || ship == null) what = null;
                else if (ship.CanReachAnchor(feet)) what = anchor;
                else if (ship.CanReachHelm(feet)) what = wheel;
            }
            ShowHoles(ship, map.IsUp || GameFlow.MenuOpen || player.Health.IsDead);
            if (what != null) picture.sprite = what;
            _shown = Mathf.MoveTowards(_shown, what != null ? 1f : 0f, Time.unscaledDeltaTime / FadeTime);
            prompt.alpha = _shown;
        }
    }
}
