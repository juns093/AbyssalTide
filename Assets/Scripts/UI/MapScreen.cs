using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// A paper map that lies rolled up in the middle of the screen and unrolls to the left and right. North is up,
    /// an arrow shows where the player is and looks, and a click marks a place to go to. Dragging slides the drawing
    /// under the paper and the mouse wheel zooms in and out. Only the ground the player has been near is drawn; the
    /// rest is mist, and clouds drift over it. Past the harbour drawing the map is open sea with the other islands
    /// drawn on it; zoomed far out, the names of the villages one knows are written over them.
    /// </summary>
    [DefaultExecutionOrder(50)] // After the player has set itself up, and before MapView.
    public sealed class MapScreen : MonoBehaviour
    {
        const float OpenTime = 0.85f, CloseTime = 0.4f;
        // Parts of the way: the view has reached the eyes, the roll shows up, it starts to unroll.
        const float ViewArrives = 0.55f, RollAppears = 0.3f, UnrollStarts = 0.42f;
        // Pixels the mouse moves with the button down before a click becomes a drag.
        const float DragStarts = 6f;
        // Pixels at the top and bottom of the paper that are torn away.
        const float TornEdge = 22f;

        [SerializeField] PlayerCharacter player;
        [SerializeField] Waypoint waypoint;
        [Tooltip("Everything that is shown and hidden.")]
        [SerializeField] CanvasGroup screen;
        [Tooltip("The rest of the HUD that steps back while the map is open.")]
        [SerializeField] CanvasGroup behind;

        [Header("Scroll")]
        [Tooltip("The part of the paper that is unrolled. Everything on the map is placed from its middle.")]
        [SerializeField] RectTransform window;
        [FormerlySerializedAs("topRoll")] [SerializeField] RectTransform leftRoll;
        [FormerlySerializedAs("bottomRoll")] [SerializeField] RectTransform rightRoll;
        [Tooltip("Width of the window while the paper is still rolled up.")]
        [FormerlySerializedAs("rolledHeight")] [SerializeField] float rolledWidth = 70f;
        [Tooltip("The paper, drawn with AbyssalTide/UI/MapPaper.")]
        [SerializeField] RawImage paper;
        [SerializeField] RectTransform self;
        [SerializeField] Image enemyTemplate;
        [SerializeField] RectTransform pin;
        [Tooltip("Dashes from the player to the pin.")]
        [SerializeField] RectTransform route;
        [Tooltip("Distance to the place under the mouse.")]
        [SerializeField] Text reading;

        [Header("Ground")]
        [Tooltip("World x and z of the drawing's lower left corner.")]
        [SerializeField] Vector2 drawingCorner = new Vector2(-130f, -115f);
        [Tooltip("Metres the (square) drawing is across.")]
        [SerializeField] float drawingSize = 260f;
        [Tooltip("Scale the map opens at.")]
        [SerializeField] float pixelsPerMetre = 9f;
        [Tooltip("Most zoomed out and most zoomed in, in pixels per metre.")]
        [SerializeField] Vector2 zoomRange = new Vector2(1.2f, 16f);
        [Tooltip("How much one notch of the mouse wheel zooms.")]
        [SerializeField] float zoomStep = 1.18f;

        [Header("Islands")]
        [Tooltip("Drawings of the islands out at sea, one per layer (made by AbyssalTide/Build World Map).")]
        [SerializeField] Texture2DArray islandDrawings;
        [Tooltip("World x and z of each drawing's lower left corner, and metres across it.")]
        [SerializeField] Vector4[] islandRects = new Vector4[0];
        [Tooltip("Names written on the map when it is zoomed far out, at the places they belong to.")]
        [SerializeField] NamedPlace[] places = new NamedPlace[0];
        [SerializeField] Font placeFont;
        [Tooltip("Pixels per metre below which the names are written: zoomed in, the drawings carry their own.")]
        [SerializeField] float namesBelow = 2.2f;

        [Header("Explored")]
        [Tooltip("World x and z of the explored mask's lower left corner. The map can be dragged anywhere inside it.")]
        [SerializeField] Vector2 exploredCorner = new Vector2(-1024f, -1024f);
        [Tooltip("Metres the (square) explored mask is across.")]
        [SerializeField] float exploredSize = 2048f;
        [Tooltip("Cells across the explored mask.")]
        [SerializeField] int fogCells = 1024;
        [Tooltip("Metres around the player that become known.")]
        [SerializeField] float sightRadius = 26f;
        [Tooltip("Metres around the player that become known while steering the ship: the sea is open and seen far.")]
        [SerializeField] float sightAtSea = 50f;
        [Tooltip("Metres over which the known fades into mist.")]
        [SerializeField] float sightFade = 9f;
        [Tooltip("Places that become known all at once as soon as the player sets foot in them.")]
        [SerializeField] Area[] areas =
        {
            new Area { name = "항구 마을", min = new Vector2(-30f, 0f), max = new Vector2(46f, 56f) },
            new Area { name = "숲", min = new Vector2(-50f, 54f), max = new Vector2(50f, 90f) },
            new Area { name = "동굴", min = new Vector2(-45f, -10f), max = new Vector2(-18f, 24f) },
            new Area { name = "훈련장", min = new Vector2(-22f, -12f), max = new Vector2(22f, 12f) },
            new Area { name = "선착장", min = new Vector2(-37f, -64f), max = new Vector2(32f, -20f) },
        };

        [System.Serializable]
        public struct NamedPlace
        {
            public string name;
            [Tooltip("World x, z.")]
            public Vector2 position;
        }

        const int MostIslands = 32;
        readonly List<Text> _names = new List<Text>();

        [System.Serializable]
        public struct Area
        {
            public string name;
            [Tooltip("World x, z of the lower left and upper right corners.")]
            public Vector2 min, max;
            [Tooltip("Known as the circle inside the square, as for an island, rather than the whole square.")]
            public bool round;
        }

        readonly List<Image> _enemies = new List<Image>();
        Vector2 _half, _view, _pressedAt, _lastPointer;
        float _open, _zoom;
        bool _pressed, _dragging, _fogChanged;
        float _nextFogUpload;
        Material _paper;
        Texture2D _fog;
        byte[] _seen;
        bool[] _areaKnown;
        Vector2 _windDrift;
        /// <summary>How fast the clouds on the paper are blown, in map units a second at full wind.</summary>
        const float CloudSpeed = 1.35f;
        Vector2 _lastSeenAt = new Vector2(float.MaxValue, float.MaxValue);

        public bool IsOpen { get; private set; }

        [Tooltip("How to use the map, in the corner. It fades soon after the map opens, and stops coming after a few times.")]
        [SerializeField] CanvasGroup hint;
        const float HintStays = 4f, HintFade = 1f;
        const int HintTimes = 3;
        int _openings;
        float _openedAt;

        /// <summary>The live paper, with what has been explored; the compass draws its own small copy of it.</summary>
        public Material Paper => _paper;
        /// <summary>Not put away yet, so the view is not back at the shoulder.</summary>
        public bool IsUp => IsOpen || _open > 0f;
        /// <summary>How far the view has moved from the shoulder to the eyes, 0 to 1.</summary>
        public float ViewShare => Mathf.Clamp01(_open / ViewArrives);

        void Awake()
        {
            enemyTemplate.gameObject.SetActive(false);
            _half = paper.rectTransform.sizeDelta * 0.5f;

            _seen = new byte[fogCells * fogCells];
            _fog = new Texture2D(fogCells, fogCells, TextureFormat.R8, false, true)
            {
                name = "Map Explored", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            _fog.SetPixelData(_seen, 0);
            _fog.Apply(false);
            _paper = new Material(paper.material) { name = "Map Paper (live)" };
            _paper.SetTexture("_FogTex", _fog);
            _paper.SetVector("_Ground", new Vector4(drawingCorner.x, drawingCorner.y, drawingSize, 0f));
            _paper.SetVector("_FogArea", new Vector4(exploredCorner.x, exploredCorner.y, exploredSize, 0f));
            _zoom = pixelsPerMetre;
            paper.material = _paper;
            Islands();
            Open(0f);
        }

        void Islands()
        {
            var rects = new Vector4[MostIslands];
            int count = islandDrawings != null ? Mathf.Min(MostIslands, Mathf.Min(islandRects.Length, islandDrawings.depth)) : 0;
            for (int i = 0; i < count; i++) rects[i] = islandRects[i];
            if (count > 0) _paper.SetTexture("_Islands", islandDrawings);
            _paper.SetVectorArray("_IslandRect", rects);
            _paper.SetFloat("_IslandCount", count);

            Transform under = pin.parent;
            foreach (NamedPlace place in places)
            {
                var label = new GameObject(place.name, typeof(RectTransform)).AddComponent<Text>();
                label.transform.SetParent(under, false);
                label.transform.SetSiblingIndex(pin.GetSiblingIndex());
                label.font = placeFont;
                label.fontSize = 40;
                label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow;
                label.raycastTarget = false;
                label.color = new Color(0.49f, 0.09f, 0.09f, 1f);
                label.text = place.name;
                var edge = label.gameObject.AddComponent<Outline>();
                edge.effectColor = new Color(0.77f, 0.63f, 0.45f, 0.85f);
                edge.effectDistance = new Vector2(2f, -2f);
                label.rectTransform.sizeDelta = new Vector2(300f, 50f);
                _names.Add(label);
            }
        }

        void OnDestroy()
        {
            Destroy(_paper);
            Destroy(_fog);
        }

        void OnEnable() => player.Health.Damaged += OnDamaged;
        void OnDisable() => player.Health.Damaged -= OnDamaged;

        public void Toggle()
        {
            IsOpen = !IsOpen && !player.Health.IsDead;
            // Each time it comes out, the map is held with the player in the middle.
            if (IsOpen && _open <= 0f) _view = Clamp(Flat(player.transform.position));
            if (IsOpen)
            {
                _openings++;
                _openedAt = Time.unscaledTime;
            }
        }

        public void Close() => IsOpen = false;

        void OnDamaged(DamageInfo info) => Close();

        void Update() => See(Flat(player.transform.position));

        void LateUpdate()
        {
            if (player.Health.IsDead) Close();
            float target = IsOpen ? 1f : 0f;
            if (_open != target) Open(Mathf.MoveTowards(_open, target, Time.unscaledDeltaTime / (IsOpen ? OpenTime : CloseTime)));
            // The mask is large, so it goes to the paper every frame only while the map is out; the compass in the
            // health orb shows it too, so with the map away it still goes now and then.
            if (_fogChanged && (_open > 0f || Time.unscaledTime >= _nextFogUpload))
            {
                _fog.SetPixelData(_seen, 0);
                _fog.Apply(false);
                _fogChanged = false;
                _nextFogUpload = Time.unscaledTime + 0.5f;
            }
            if (_open <= 0f)
            {
                _pressed = _dragging = false;
                return;
            }

            if (IsOpen) ReadMouse();
            else _pressed = _dragging = false;
            if (hint != null)
                hint.alpha = _openings > HintTimes ? 0f : 1f - Mathf.Clamp01((Time.unscaledTime - _openedAt - HintStays) / HintFade);
            Draw();
        }

        void Open(float open)
        {
            _open = open;
            screen.gameObject.SetActive(open > RollAppears);
            screen.alpha = Mathf.InverseLerp(RollAppears, UnrollStarts, open);
            behind.alpha = 1f - ViewShare;

            float unrolled = 1f - Mathf.Pow(1f - Mathf.InverseLerp(UnrollStarts, 1f, open), 3f);
            float width = Mathf.Lerp(rolledWidth, _half.x * 2f, unrolled);
            window.sizeDelta = new Vector2(width, _half.y * 2f);
            leftRoll.anchoredPosition = window.anchoredPosition - new Vector2(width * 0.5f, 0f);
            rightRoll.anchoredPosition = window.anchoredPosition + new Vector2(width * 0.5f, 0f);
        }

        void ReadMouse()
        {
            Mouse mouse = Mouse.current;
            reading.enabled = false;
            if (mouse == null) return;
            if (mouse.rightButton.wasPressedThisFrame) waypoint.Clear();

            // An overlay canvas has no camera of its own.
            RectTransformUtility.ScreenPointToLocalPointInRectangle(window, mouse.position.ReadValue(), null, out Vector2 point);
            bool onPaper = Mathf.Abs(point.x) <= window.sizeDelta.x * 0.5f && Mathf.Abs(point.y) <= _half.y;

            // The wheel zooms about the place under the mouse, so that place stays put.
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0f && onPaper)
            {
                Vector2 held = Place(point);
                _zoom = Mathf.Clamp(_zoom * Mathf.Pow(zoomStep, Mathf.Sign(wheel)), zoomRange.x, zoomRange.y);
                _view = Clamp(held - point / _zoom);
            }

            if (mouse.leftButton.wasPressedThisFrame && onPaper)
            {
                _pressed = true;
                _dragging = false;
                _pressedAt = _lastPointer = point;
            }
            if (_pressed)
            {
                if (!_dragging && (point - _pressedAt).sqrMagnitude > DragStarts * DragStarts) _dragging = true;
                if (_dragging) _view = Clamp(_view - (point - _lastPointer) / _zoom);
                _lastPointer = point;
                if (mouse.leftButton.wasReleasedThisFrame || !mouse.leftButton.isPressed)
                {
                    // A click that did not drag marks the place.
                    if (!_dragging && onPaper) waypoint.Set(Place(point));
                    _pressed = _dragging = false;
                }
            }
            if (!onPaper || _dragging) return;

            Vector3 from = player.transform.position;
            reading.enabled = true;
            reading.text = Mathf.RoundToInt(Vector2.Distance(Place(point), new Vector2(from.x, from.z))) + "m";
            reading.rectTransform.anchoredPosition = point + new Vector2(-50f, 6f);
        }

        void Draw()
        {
            Vector2 across = _half * 2f / _zoom / drawingSize;
            Vector2 middle = (_view - drawingCorner) / drawingSize;
            _paper.SetVector("_View", new Vector4(middle.x - across.x * 0.5f, middle.y - across.y * 0.5f, across.x, across.y));
            _paper.SetFloat("_Clock", Time.unscaledTime);
            // The clouds are carried by the wind as it is now, so they turn when it turns; the paper draws the wind too.
            Vector3 blowing = Wind.Direction;
            float strength = Wind.Strength;
            var windWay = new Vector2(blowing.x, blowing.z);
            _windDrift += windWay * (CloudSpeed * strength * Time.unscaledDeltaTime);
            _paper.SetVector("_WindNow", new Vector4(windWay.x, windWay.y, strength, 0f));
            _paper.SetVector("_WindDrift", new Vector4(_windDrift.x, _windDrift.y, 0f, 0f));
            _paper.SetFloat("_Zoom", Mathf.Max(0.015f, Mathf.Min(1f, _zoom / pixelsPerMetre)));

            // Zoomed far out the drawn names are too small to read, so the names of known places are written instead.
            float written = Mathf.InverseLerp(namesBelow, namesBelow * 0.7f, _zoom);
            for (int i = 0; i < _names.Count; i++)
            {
                Vector2 at = OnWindow(new Vector3(places[i].position.x, 0f, places[i].position.y));
                bool show = written > 0f && Known(places[i].position) && Mathf.Abs(at.x) < window.sizeDelta.x * 0.5f - 40f && Mathf.Abs(at.y) < _half.y - TornEdge - 20f;
                _names[i].enabled = show;
                if (!show) continue;
                _names[i].rectTransform.anchoredPosition = at;
                _names[i].color = new Color(0.49f, 0.09f, 0.09f, written);
            }

            Vector2 here = Hold(OnWindow(player.transform.position));
            self.anchoredPosition = here;
            self.localRotation = Quaternion.Euler(0f, 0f, -player.Intent.AimYaw);

            pin.gameObject.SetActive(waypoint.IsSet);
            route.gameObject.SetActive(waypoint.IsSet);
            if (waypoint.IsSet)
            {
                Vector2 goal = OnWindow(waypoint.Position), way = goal - here;
                pin.anchoredPosition = goal;
                route.anchoredPosition = here;
                route.sizeDelta = new Vector2(way.magnitude, route.sizeDelta.y);
                route.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg);
            }

            // Enemies are only drawn where the player has been, and not out on the torn edge of the paper.
            int count = 0;
            foreach (Health health in Health.All)
            {
                if (health.Team != Team.Enemies || health.IsDead || !Known(Flat(health.transform.position))) continue;
                if (Mathf.Abs(OnWindow(health.transform.position).y) > _half.y - TornEdge) continue;
                if (count == _enemies.Count)
                {
                    _enemies.Add(Instantiate(enemyTemplate, enemyTemplate.transform.parent));
                    _enemies[count].transform.SetSiblingIndex(enemyTemplate.transform.GetSiblingIndex());
                }
                Image marker = _enemies[count++];
                marker.gameObject.SetActive(true);
                marker.rectTransform.anchoredPosition = OnWindow(health.transform.position);
            }
            for (; count < _enemies.Count; count++) _enemies[count].gameObject.SetActive(false);
        }

        /// <summary>Marks the ground around a place as known, for good, and the whole of any area it lies in.</summary>
        void See(Vector2 place)
        {
            if ((place - _lastSeenAt).sqrMagnitude < 1f) return;
            _lastSeenAt = place;

            float sight = Ship.Active != null && Ship.Active.Helmsman == player ? sightAtSea : sightRadius;
            bool changed = Reveal(place - Vector2.one * sight, place + Vector2.one * sight, true);
            _areaKnown ??= new bool[areas.Length];
            for (int a = 0; a < areas.Length; a++)
            {
                if (_areaKnown[a] || place.x < areas[a].min.x || place.y < areas[a].min.y || place.x > areas[a].max.x || place.y > areas[a].max.y) continue;
                _areaKnown[a] = true;
                changed |= Reveal(areas[a].min, areas[a].max, areas[a].round);
            }
            _fogChanged |= changed;
        }

        /// <summary>Makes a circle (inside the given square) or a whole rectangle known, fading out over the fade distance.</summary>
        bool Reveal(Vector2 min, Vector2 max, bool round)
        {
            float cell = exploredSize / fogCells;
            Vector2 low = (min - exploredCorner) / cell - Vector2.one * (sightFade / cell);
            Vector2 high = (max - exploredCorner) / cell + Vector2.one * (sightFade / cell);
            int x0 = Mathf.Max(0, Mathf.FloorToInt(low.x)), x1 = Mathf.Min(fogCells - 1, Mathf.CeilToInt(high.x));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(low.y)), y1 = Mathf.Min(fogCells - 1, Mathf.CeilToInt(high.y));
            Vector2 middle = (min + max) * 0.5f, half = (max - min) * 0.5f;
            bool changed = false;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Vector2 spot = exploredCorner + new Vector2(x + 0.5f, y + 0.5f) * cell - middle;
                // Metres outside the circle or the rectangle.
                float outside = round
                    ? spot.magnitude - half.x
                    : Vector2.Max(new Vector2(Mathf.Abs(spot.x), Mathf.Abs(spot.y)) - half, Vector2.zero).magnitude;
                float known = 1f - Mathf.Clamp01(outside / sightFade);
                byte value = (byte)Mathf.RoundToInt(known * known * (3f - 2f * known) * 255f);
                int i = y * fogCells + x;
                if (value <= _seen[i]) continue;
                _seen[i] = value;
                changed = true;
            }
            return changed;
        }

        bool Known(Vector2 place)
        {
            Vector2 at = (place - exploredCorner) / exploredSize * fogCells;
            int x = Mathf.FloorToInt(at.x), y = Mathf.FloorToInt(at.y);
            return x >= 0 && y >= 0 && x < fogCells && y < fogCells && _seen[y * fogCells + x] > 128;
        }

        /// <summary>Keeps the middle of the view over the part of the world the map knows about.</summary>
        Vector2 Clamp(Vector2 view) => Vector2.Max(exploredCorner, Vector2.Min(exploredCorner + Vector2.one * exploredSize, view));

        Vector2 Place(Vector2 point) => _view + point / _zoom;
        Vector2 OnWindow(Vector3 world) => (Flat(world) - _view) * _zoom;
        static Vector2 Flat(Vector3 world) => new Vector2(world.x, world.z);
        /// <summary>Someone off the map is shown at its edge.</summary>
        Vector2 Hold(Vector2 point) => Vector2.Max(-_half * 0.94f, Vector2.Min(_half * 0.94f, point));
    }
}
