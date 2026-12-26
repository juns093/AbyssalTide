using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// The player's way into a ship's hold and out again: at the hatch, or at the foot of the stairs, the screen goes
    /// dark for a moment and one stands on the other side. The ship sails on meanwhile.
    /// </summary>
    public sealed class HoldPassage : MonoBehaviour
    {
        [SerializeField] PlayerCharacter player;
        [SerializeField] PlayerInputReader input;
        [Tooltip("Seconds to go dark, to stay dark, and to get light again.")]
        [SerializeField] float darken = 0.35f, dark = 0.25f, lighten = 0.55f;

        Image _curtain;
        ShipHold _hold;
        float _time;
        bool _entering, _through;

        /// <summary>The hold the player is in, or null.</summary>
        public ShipHold Inside { get; private set; }
        /// <summary>On the way through. The player does nothing else until the screen begins to get light.</summary>
        public bool IsPassing => _hold != null && _time < darken + dark;
        /// <summary>Nothing can be seen, so the view may jump.</summary>
        public bool IsDark => _hold != null && _time >= darken && _time < darken + dark;

        void Awake()
        {
            var canvas = new GameObject("Curtain").AddComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500; // Over everything else on the screen.
            _curtain = new GameObject("Black").AddComponent<Image>();
            _curtain.transform.SetParent(canvas.transform, false);
            _curtain.rectTransform.anchorMin = Vector2.zero;
            _curtain.rectTransform.anchorMax = Vector2.one;
            _curtain.rectTransform.offsetMin = _curtain.rectTransform.offsetMax = Vector2.zero;
            _curtain.raycastTarget = false;
            _curtain.enabled = false;
        }

        /// <summary>The hold whose hatch, or whose stairs from below, are in reach; null when there is none.</summary>
        public ShipHold InReach
        {
            get
            {
                if (_hold != null || player.Health.IsDead) return null;
                Vector3 feet = player.transform.position;
                if (Inside != null) return Inside.CanLeave(feet) ? Inside : null;
                foreach (ShipHold hold in ShipHold.All)
                    if (hold.CanEnter(feet)) return hold;
                return null;
            }
        }

        public void Use(ShipHold hold)
        {
            if (_hold != null || hold == null) return;
            _hold = hold;
            _entering = Inside == null;
            _through = false;
            _time = 0f;
            player.StopActing();
        }

        void Update()
        {
            // Carried off some other way, such as coming back to life on land.
            if (Inside != null && _hold == null && !Inside.Contains(player.transform.position)) Inside = null;
            if (_hold == null) return;

            _time += Time.deltaTime;
            if (!_through && _time >= darken)
            {
                _through = true;
                _time = darken; // However long this frame was, the dark lasts its time.
                if (!player.Health.IsDead) GoThrough();
            }
            float shade = _time < darken ? _time / darken : 1f - (_time - darken - dark) / lighten;
            shade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(shade));
            _curtain.enabled = shade > 0f;
            _curtain.color = new Color(0f, 0f, 0f, shade);
            if (_time >= darken + dark + lighten) _hold = null;
        }

        void GoThrough()
        {
            Transform place = _entering ? _hold.Below : _hold.Above;
            float yaw = place.eulerAngles.y;
            player.Motor.Teleport(place.position, Quaternion.Euler(0f, yaw, 0f), _hold.GetComponentInParent<Ship>());
            input.Face(yaw, _entering ? 8f : 12f);
            Inside = _entering ? _hold : null;
        }
    }
}
