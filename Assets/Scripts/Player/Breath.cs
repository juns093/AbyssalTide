using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// Air held under the sea. It runs out while the head is under water and comes back quickly above it; with none left
    /// the swimmer starts to drown. A thin bar over the skills shows it, only while it is not full.
    /// </summary>
    [RequireComponent(typeof(PlayerCharacter))]
    public sealed class Breath : MonoBehaviour
    {
        const float Air = 30f;
        const float RefillTime = 3f;
        const float HeadHeight = 1.75f;
        // Share of full health lost each second with no air left.
        const float Drowning = 0.08f;

        PlayerCharacter _player;
        float _air = Air;
        float _choke;
        CanvasGroup _group;
        Image _fill;

        /// <summary>0 to 1.</summary>
        public float Share => _air / Air;
        public bool HeadUnder { get; private set; }

        void Awake()
        {
            _player = GetComponent<PlayerCharacter>();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            OceanWaves sea = OceanWaves.Active;
            Vector3 head = transform.position + Vector3.up * HeadHeight;
            HeadUnder = sea != null && _player.Motor != null && _player.Motor.IsSwimming
                && sea.HeightAt(new Vector2(head.x, head.z)) > head.y;

            if (HeadUnder) _air -= dt;
            else _air += dt * Air / RefillTime;
            _air = Mathf.Clamp(_air, 0f, Air);

            if (HeadUnder && _air <= 0f && _player.Health != null && !_player.Health.IsDead)
            {
                _choke += dt;
                if (_choke >= 1f)
                {
                    _choke -= 1f;
                    var info = new DamageInfo { Amount = _player.Health.Max * Drowning, Light = true };
                    DamageSystem.Deal(_player.Health, info);
                }
            }
            else _choke = 0f;

            ShowBar(dt);
        }

        void ShowBar(float dt)
        {
            bool wanted = HeadUnder || _air < Air - 0.01f;
            if (_group == null)
            {
                if (!wanted) return;
                Build();
            }
            _group.alpha = Mathf.MoveTowards(_group.alpha, wanted ? 1f : 0f, dt * 3f);
            _fill.fillAmount = Share;
            _fill.color = Share > 0.25f ? new Color(0.72f, 0.93f, 0.95f, 0.95f) : new Color(0.85f, 0.25f, 0.2f, 0.95f);
        }

        void Build()
        {
            var canvasObject = new GameObject("Breath Bar", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            _group = canvasObject.GetComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.interactable = false;
            _group.blocksRaycasts = false;

            Image back = Bar(canvasObject.transform, "Back", new Vector2(244f, 10f), new Color(0.03f, 0.05f, 0.07f, 0.7f));
            _fill = Bar(back.transform, "Air", new Vector2(240f, 6f), Color.white);
            _fill.type = Image.Type.Filled;
            _fill.fillMethod = Image.FillMethod.Horizontal;
            _fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            // A plain white sprite so the fill has something to cut.
            var white = Texture2D.whiteTexture;
            _fill.sprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height), new Vector2(0.5f, 0.5f));
        }

        static Image Bar(Transform parent, string name, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            // Just over the two rows of skills at the bottom middle.
            rect.anchoredPosition = parent is RectTransform r && r.GetComponent<Image>() != null ? Vector2.zero : new Vector2(0f, 196f);
            if (parent.GetComponent<Image>() != null) { rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f); }
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
    }
}
