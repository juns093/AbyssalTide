using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// The bag, laid out like a mobile action RPG's: one big window, the character standing on the left between their
    /// equipment slots with a few numbers under them, the items on the right in tabs, every slot edged in the colour
    /// of its grade, and the gold at the bottom. A click shows an item's card (what it is, what it does, and buttons
    /// to use or store it); a double or right click uses it straight away, or moves it to the chest; dragging moves
    /// it. With a ship's chest open, the chest takes the character's place on the left.
    /// </summary>
    public sealed class InventoryScreen : MonoBehaviour
    {
        const float Cell = 92f, Gap = 10f, ChestCell = 78f, ChestGap = 8f;
        const int BagColumns = 8, ChestColumns = 6;
        static readonly Vector2 WindowSize = new Vector2(1600f, 900f);
        static readonly string[] TabNames = { "전체", "소모품", "재료", "기타" };
        static readonly ItemKind?[] TabKinds = { null, ItemKind.Consumable, ItemKind.Material, ItemKind.Other };
        static readonly string[] KindNames = { "기타", "소모품", "재료" };
        static readonly string[] GradeNames = { "일반", "고급", "레어", "유니크", "레전더리" };

        public static InventoryScreen Instance { get; private set; }

        PlayerCharacter _player;
        Inventory _inventory;
        StorageChest _chest;
        Canvas _canvas;
        RectTransform _window, _left, _right, _characterPanel, _chestHolder, _card, _dragIcon;
        Text _hint, _gold, _stats, _className;
        Image _cardIcon;
        Text _cardName, _cardKind, _cardText, _cardCount;
        Button _cardUse, _cardMove;
        Text _cardMoveLabel;
        readonly List<Image> _tabs = new List<Image>();
        int _tab;
        Grid _bag, _box, _selectedGrid;
        int _selected = -1;
        Camera _preview;
        RenderTexture _previewTexture;

        public bool IsOpen => _canvas != null && _canvas.enabled;

        sealed class Grid
        {
            public ItemContainer Container;
            public Slot[] Slots;
            /// <summary>Which container slot each shown slot is, or -1 for an empty filler.</summary>
            public int[] Shown;
        }

        sealed class Slot
        {
            public Image Back, Edge, Icon, Mark;
            public Text Count;
        }

        public static Color GradeColor(ItemGrade grade)
        {
            switch (grade)
            {
                case ItemGrade.Uncommon: return new Color(0.42f, 0.68f, 1f);
                case ItemGrade.Rare: return new Color(0.74f, 0.45f, 1f);
                case ItemGrade.Unique: return new Color(1f, 0.42f, 0.74f);
                case ItemGrade.Legendary: return new Color(1f, 0.58f, 0.16f);
                default: return new Color(0.78f, 0.74f, 0.67f);
            }
        }

        public static InventoryScreen Create(PlayerCharacter player)
        {
            Canvas canvas = UiKit.Screen("Inventory", 300);
            var screen = canvas.gameObject.AddComponent<InventoryScreen>();
            screen._canvas = canvas;
            screen._player = player;
            screen._inventory = player.GetComponent<Inventory>();
            screen.Build();
            canvas.enabled = false;
            Instance = screen;
            return screen;
        }

        // ---------------------------------------------------------------- building

        void Build()
        {
            Image shade = UiKit.Box("Shade", _canvas.transform, new Color(0f, 0f, 0f, 0.62f), false);
            UiKit.Fill(shade.rectTransform);

            Image window = UiKit.Frame("Window", _canvas.transform, new Vector2(0.5f, 0.5f), Vector2.zero, WindowSize);
            _window = window.rectTransform;
            Image header = UiKit.Box("Header", _window, new Color(0.13f, 0.1f, 0.08f, 1f), false);
            UiKit.Place(header.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(WindowSize.x - 4f, 64f));
            Image line = UiKit.Box("Line", header.transform, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.6f), false);
            UiKit.Place(line.rectTransform, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(WindowSize.x - 4f, 2f));
            Text title = UiKit.Label("Title", header.transform, "인벤토리", 34, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.Place(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(150f, 0f), new Vector2(260f, 60f));
            UiKit.Button("Close", header.transform, "닫기", new Vector2(-70f, 0f), new Vector2(110f, 48f), Close, new Vector2(1f, 0.5f));

            _left = UiKit.Place(UiKit.Rect("Left", _window), new Vector2(0.5f, 0.5f), new Vector2(-480f, -32f), new Vector2(580f, 800f));
            _right = UiKit.Place(UiKit.Rect("Right", _window), new Vector2(0.5f, 0.5f), new Vector2(305f, -32f), new Vector2(950f, 800f));

            BuildCharacter();
            BuildBag();
            BuildCard();

            _dragIcon = UiKit.Box("Dragged", _canvas.transform, Color.white, false).rectTransform;
            _dragIcon.sizeDelta = new Vector2(Cell, Cell) * 0.8f;
            _dragIcon.GetComponent<Image>().raycastTarget = false;
            _dragIcon.gameObject.SetActive(false);

            _inventory.Bag.Changed += Refresh;
        }

        void BuildCharacter()
        {
            _characterPanel = UiKit.Box("Character", _left, new Color(0.1f, 0.085f, 0.075f, 0.95f)).rectTransform;
            UiKit.Fill(_characterPanel);
            _className = UiKit.Label("Class", _characterPanel, "", 30, UiKit.Ink);
            UiKit.Place(_className.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -36f), new Vector2(500f, 44f));

            // The character as they stand, seen from the front by a small camera of their own.
            _previewTexture = new RenderTexture(512, 720, 24) { name = "Bag Preview" };
            Image stage = UiKit.Box("Stage", _characterPanel, new Color(0.05f, 0.045f, 0.04f, 1f));
            UiKit.Place(stage.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -300f), new Vector2(300f, 420f));
            var portrait = UiKit.Rect("Portrait", stage.transform).gameObject.AddComponent<RawImage>();
            UiKit.Fill(portrait.rectTransform, 3f);
            portrait.texture = _previewTexture;
            portrait.raycastTarget = false;
            var camera = new GameObject("Bag Preview Camera").AddComponent<Camera>();
            camera.transform.SetParent(transform, false);
            camera.targetTexture = _previewTexture;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.06f, 0.05f, 0.045f, 1f);
            camera.fieldOfView = 28f;
            camera.nearClipPlane = 0.2f;
            camera.enabled = false;
            _preview = camera;

            // Equipment slots either side of the figure. There is no gear yet; the weapon slot shows the class.
            string[] leftSlots = { "무기", "보조무기", "반지" }, rightSlots = { "모자", "상의", "신발" };
            for (int i = 0; i < 3; i++)
            {
                Gear(leftSlots[i], new Vector2(-215f, -140f - i * 128f), i == 0);
                Gear(rightSlots[i], new Vector2(215f, -140f - i * 128f), false);
            }

            Image statBack = UiKit.Box("Stats", _characterPanel, new Color(0.06f, 0.05f, 0.045f, 0.9f));
            UiKit.Place(statBack.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 135f), new Vector2(520f, 220f));
            _stats = UiKit.Label("Numbers", statBack.transform, "", 25, UiKit.Ink, TextAnchor.UpperLeft);
            UiKit.Fill(_stats.rectTransform, 22f);
            _stats.lineSpacing = 1.25f;
        }

        Image _weaponIcon;

        void Gear(string label, Vector2 at, bool weapon)
        {
            Image edge = UiKit.Box(label, _characterPanel, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.35f));
            UiKit.Place(edge.rectTransform, new Vector2(0.5f, 1f), at, new Vector2(90f, 90f));
            Image inside = UiKit.Box("Inside", edge.transform, UiKit.Slot);
            UiKit.Fill(inside.rectTransform, 2f);
            Text name = UiKit.Label("Label", edge.transform, label, 18, UiKit.Faded);
            UiKit.Place(name.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, -14f), new Vector2(120f, 22f));
            if (!weapon) return;
            _weaponIcon = UiKit.Box("Icon", edge.transform, Color.white, false);
            UiKit.Fill(_weaponIcon.rectTransform, 12f);
            _weaponIcon.preserveAspect = true;
            _weaponIcon.raycastTarget = false;
        }

        void BuildBag()
        {
            Image back = UiKit.Box("Items", _right, new Color(0.1f, 0.085f, 0.075f, 0.95f));
            UiKit.Fill(back.rectTransform);
            for (int i = 0; i < TabNames.Length; i++)
            {
                int tab = i;
                Button button = UiKit.Button("Tab " + TabNames[i], back.transform, TabNames[i], new Vector2(110f + i * 170f, -42f), new Vector2(160f, 54f),
                    () => ShowTab(tab), new Vector2(0f, 1f));
                _tabs.Add(button.GetComponent<Image>());
            }
            Image rule = UiKit.Box("Rule", back.transform, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.4f), false);
            UiKit.Place(rule.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(910f, 2f));

            _bag = new Grid { Container = _inventory.Bag };
            MakeGrid(_bag, back.rectTransform, BagColumns, Cell, Gap, new Vector2(0f, -100f));

            Image bar = UiKit.Box("Bottom", back.transform, new Color(0.06f, 0.05f, 0.045f, 0.9f));
            UiKit.Place(bar.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 46f), new Vector2(910f, 64f));
            Image coin = UiKit.Box("Coin", bar.transform, Color.white, false);
            UiKit.Place(coin.rectTransform, new Vector2(0f, 0.5f), new Vector2(42f, 0f), new Vector2(40f, 40f));
            if (ItemDatabase.Gold != null) coin.sprite = ItemDatabase.Gold.icon;
            coin.preserveAspect = true;
            _gold = UiKit.Label("Gold", bar.transform, "", 28, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.Place(_gold.rectTransform, new Vector2(0f, 0.5f), new Vector2(170f, 0f), new Vector2(220f, 50f));
            _hint = UiKit.Label("Hint", bar.transform, "", 21, UiKit.Faded);
            UiKit.Place(_hint.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(40f, 0f), new Vector2(460f, 50f));
            UiKit.Button("Sort", bar.transform, "정렬", new Vector2(-75f, 0f), new Vector2(120f, 48f), Sort, new Vector2(1f, 0.5f));
        }

        void MakeGrid(Grid grid, RectTransform parent, int columns, float cell, float gap, Vector2 top)
        {
            int count = grid.Container.Size;
            int rows = Mathf.CeilToInt(count / (float)columns);
            float width = columns * cell + (columns - 1) * gap;
            RectTransform area = UiKit.Place(UiKit.Rect("Slots", parent), new Vector2(0.5f, 1f), top, new Vector2(width, rows * cell + (rows - 1) * gap));
            area.pivot = new Vector2(0.5f, 1f);
            area.anchoredPosition = top;
            grid.Slots = new Slot[count];
            grid.Shown = new int[count];
            for (int i = 0; i < count; i++)
            {
                int column = i % columns, row = i / columns;
                Image edge = UiKit.Box("Slot " + i, area, Color.white);
                edge.rectTransform.anchorMin = edge.rectTransform.anchorMax = new Vector2(0f, 1f);
                edge.rectTransform.pivot = new Vector2(0f, 1f);
                edge.rectTransform.anchoredPosition = new Vector2(column * (cell + gap), -row * (cell + gap));
                edge.rectTransform.sizeDelta = new Vector2(cell, cell);
                Image back = UiKit.Box("Back", edge.transform, UiKit.Slot);
                UiKit.Fill(back.rectTransform, 2.5f);
                back.raycastTarget = false;
                Image icon = UiKit.Box("Icon", edge.transform, Color.white, false);
                UiKit.Fill(icon.rectTransform, cell * 0.13f);
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                Image mark = UiKit.Box("Selected", edge.transform, new Color(1f, 0.9f, 0.6f, 0.18f));
                UiKit.Fill(mark.rectTransform, 2.5f);
                mark.raycastTarget = false;
                Text number = UiKit.Label("Count", edge.transform, "", Mathf.RoundToInt(cell * 0.24f), UiKit.Ink, TextAnchor.LowerRight);
                UiKit.Fill(number.rectTransform, 7f);
                number.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
                grid.Slots[i] = new Slot { Edge = edge, Back = back, Icon = icon, Mark = mark, Count = number };
                var handle = edge.gameObject.AddComponent<SlotHandle>();
                handle.Screen = this;
                handle.Grid = grid;
                handle.Shown = i;
            }
        }

        void BuildCard()
        {
            Image card = UiKit.Frame("Card", _window, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400f, 520f));
            _card = card.rectTransform.parent as RectTransform;
            Image iconBack = UiKit.Box("Icon Back", card.transform, UiKit.Slot);
            UiKit.Place(iconBack.rectTransform, new Vector2(0f, 1f), new Vector2(80f, -80f), new Vector2(112f, 112f));
            _cardIcon = UiKit.Box("Icon", iconBack.transform, Color.white, false);
            UiKit.Fill(_cardIcon.rectTransform, 12f);
            _cardIcon.preserveAspect = true;
            _cardName = UiKit.Label("Name", card.transform, "", 30, UiKit.Ink, TextAnchor.MiddleLeft);
            UiKit.Place(_cardName.rectTransform, new Vector2(0f, 1f), new Vector2(255f, -72f), new Vector2(220f, 44f));
            _cardKind = UiKit.Label("Kind", card.transform, "", 21, UiKit.Faded, TextAnchor.MiddleLeft);
            UiKit.Place(_cardKind.rectTransform, new Vector2(0f, 1f), new Vector2(255f, -112f), new Vector2(220f, 30f));
            Image rule = UiKit.Box("Rule", card.transform, new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.4f), false);
            UiKit.Place(rule.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -152f), new Vector2(350f, 2f));
            _cardText = UiKit.Label("Text", card.transform, "", 23, UiKit.Ink, TextAnchor.UpperLeft);
            UiKit.Place(_cardText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(350f, 180f));
            _cardText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _cardText.lineSpacing = 1.2f;
            _cardCount = UiKit.Label("Count", card.transform, "", 22, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.Place(_cardCount.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(350f, 30f));
            _cardUse = UiKit.Button("Use", card.transform, "사용", new Vector2(-92f, 75f), new Vector2(165f, 56f), UseSelected, new Vector2(0.5f, 0f));
            _cardMove = UiKit.Button("Move", card.transform, "보관", new Vector2(92f, 75f), new Vector2(165f, 56f), MoveSelected, new Vector2(0.5f, 0f));
            _cardMoveLabel = _cardMove.GetComponentInChildren<Text>();
            UiKit.Button("Close Card", card.transform, "닫기", new Vector2(-50f, -28f), new Vector2(80f, 36f), Deselect, new Vector2(1f, 1f)).GetComponentInChildren<Text>().fontSize = 22;
            _card.gameObject.SetActive(false);
        }

        // ---------------------------------------------------------------- the slots

        sealed class SlotHandle : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler,
            IBeginDragHandler, IDragHandler, IEndDragHandler, IDropHandler
        {
            public InventoryScreen Screen;
            public Grid Grid;
            public int Shown;
            static SlotHandle s_dragged;

            int Index => Grid.Shown[Shown];

            public void OnPointerClick(PointerEventData e)
            {
                if (e.dragging || Index < 0) return;
                if (e.button == PointerEventData.InputButton.Right || e.clickCount >= 2) Screen.Quick(Grid, Index);
                else if (e.button == PointerEventData.InputButton.Left) Screen.Select(Grid, Index);
            }

            public void OnPointerEnter(PointerEventData e) => Screen.Hover(Grid, Index);
            public void OnPointerExit(PointerEventData e) => Screen.Hover(null, -1);

            public void OnBeginDrag(PointerEventData e)
            {
                if (Index < 0 || Grid.Container[Index].IsEmpty) return;
                s_dragged = this;
                Screen.StartDrag(Grid.Container[Index].Item.icon, e.position);
            }

            public void OnDrag(PointerEventData e)
            {
                if (s_dragged == this) Screen.MoveDrag(e.position);
            }

            public void OnEndDrag(PointerEventData e)
            {
                s_dragged = null;
                Screen.EndDrag();
            }

            public void OnDrop(PointerEventData e)
            {
                if (s_dragged == null || s_dragged == this || s_dragged.Index < 0) return;
                if (s_dragged.Grid == Grid)
                {
                    // Reordering only makes sense with every slot in view.
                    if (Index >= 0 && (Grid != Screen._bag || Screen._tab == 0)) Grid.Container.Swap(s_dragged.Index, Index);
                }
                else s_dragged.Grid.Container.MoveTo(s_dragged.Index, Grid.Container);
                Screen.Deselect();
                Screen.Refresh();
            }
        }

        void StartDrag(Sprite icon, Vector2 at)
        {
            if (icon == null) return;
            _dragIcon.GetComponent<Image>().sprite = icon;
            _dragIcon.gameObject.SetActive(true);
            _dragIcon.SetAsLastSibling();
            MoveDrag(at);
        }

        void MoveDrag(Vector2 at)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)_canvas.transform, at, null, out Vector2 local);
            _dragIcon.anchoredPosition = local;
        }

        void EndDrag() => _dragIcon.gameObject.SetActive(false);

        // ---------------------------------------------------------------- opening and closing

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open(null);
        }

        public void Open(StorageChest chest)
        {
            _chest = chest;
            if (_chestHolder != null) Destroy(_chestHolder.gameObject);
            _chestHolder = null;
            _box = null;
            if (chest != null)
            {
                _chestHolder = UiKit.Box("Chest", _left, new Color(0.1f, 0.085f, 0.075f, 0.95f)).rectTransform;
                UiKit.Fill(_chestHolder);
                Text title = UiKit.Label("Title", _chestHolder, "창고", 30, UiKit.Gold);
                UiKit.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(300f, 44f));
                _box = new Grid { Container = chest.Contents };
                int rows = Mathf.CeilToInt(chest.Contents.Size / (float)ChestColumns);
                float cell = Mathf.Min(ChestCell, (690f - (rows - 1) * ChestGap) / rows);
                MakeGrid(_box, _chestHolder, ChestColumns, cell, ChestGap, new Vector2(0f, -70f));
                chest.Contents.Changed += Refresh;
            }
            _characterPanel.gameObject.SetActive(chest == null);
            _tab = 0;
            _selected = -1;
            _card.gameObject.SetActive(false);
            _dragIcon.gameObject.SetActive(false);
            _canvas.enabled = true;
            _preview.enabled = chest == null;
            Hover(null, -1);
            Refresh();
        }

        public void Close()
        {
            if (_chest != null) _chest.Contents.Changed -= Refresh;
            _chest = null;
            _canvas.enabled = false;
            _preview.enabled = false;
        }

        void OnDestroy()
        {
            if (_previewTexture != null) _previewTexture.Release();
        }

        void Update()
        {
            if (!IsOpen) return;
            // Walking away from the chest closes it.
            if (_chest != null && (_chest.Point - _player.transform.position).sqrMagnitude > 16f) Close();
            if (_player.Health.IsDead) Close();
            if (IsOpen) ShowStats();
        }

        void LateUpdate()
        {
            if (!IsOpen || !_preview.enabled) return;
            // From the front, a little above the waist, close enough to fill the stage.
            Transform body = _player.transform;
            Vector3 aim = body.position + Vector3.up * 1.0f;
            Vector3 from = aim + body.forward * 4.6f + Vector3.up * 0.25f;
            _preview.transform.SetPositionAndRotation(from, Quaternion.LookRotation(aim - from));
            _preview.farClipPlane = 6.2f; // Little of the world behind the character.
        }

        // ---------------------------------------------------------------- what the slots do

        void Select(Grid grid, int index)
        {
            if (grid.Container[index].IsEmpty) { Deselect(); return; }
            _selectedGrid = grid;
            _selected = index;
            ShowCard();
            Refresh();
        }

        void Deselect()
        {
            _selected = -1;
            _selectedGrid = null;
            _card.gameObject.SetActive(false);
            Refresh();
        }

        /// <summary>Double or right click: into or out of the chest when one is open, otherwise use it.</summary>
        void Quick(Grid grid, int index)
        {
            if (grid.Container[index].IsEmpty) return;
            if (_chest != null) grid.Container.MoveTo(index, grid == _bag ? _box.Container : _bag.Container);
            else if (grid == _bag) _inventory.Use(index, _player);
            Deselect();
        }

        void UseSelected()
        {
            if (_selectedGrid == _bag && _selected >= 0) _inventory.Use(_selected, _player);
            if (_selected >= 0 && _selectedGrid.Container[_selected].IsEmpty) Deselect();
            else { ShowCard(); Refresh(); }
        }

        void MoveSelected()
        {
            if (_chest == null || _selected < 0) return;
            _selectedGrid.Container.MoveTo(_selected, _selectedGrid == _bag ? _box.Container : _bag.Container);
            Deselect();
        }

        void ShowCard()
        {
            ItemStack stack = _selectedGrid.Container[_selected];
            if (stack.IsEmpty) { Deselect(); return; }
            ItemDefinition item = stack.Item;
            _card.gameObject.SetActive(true);
            _card.SetAsLastSibling();
            // Over the other half of the window from the slot it belongs to.
            _card.anchoredPosition = _selectedGrid == _bag ? new Vector2(-480f, -32f) : new Vector2(305f, -32f);
            _cardIcon.sprite = item.icon;
            _cardIcon.enabled = item.icon != null;
            _cardName.text = item.displayName;
            _cardName.color = GradeColor(item.grade);
            _cardKind.text = KindNames[(int)item.kind] + " · " + GradeNames[(int)item.grade];
            _cardText.text = string.IsNullOrEmpty(item.description) ? "" : item.description;
            _cardCount.text = "보유 " + _selectedGrid.Container.Count(item) + "개";
            bool usable = _selectedGrid == _bag && item.use != ItemUse.None;
            _cardUse.gameObject.SetActive(usable);
            _cardMove.gameObject.SetActive(_chest != null);
            _cardMoveLabel.text = _selectedGrid == _bag ? "보관" : "꺼내기";
            var useRect = (RectTransform)_cardUse.transform;
            useRect.anchoredPosition = new Vector2(_chest != null ? -92f : 0f, 75f);
            var moveRect = (RectTransform)_cardMove.transform;
            moveRect.anchoredPosition = new Vector2(usable ? 92f : 0f, 75f);
        }

        void Hover(Grid grid, int index)
        {
            if (grid == null || index < 0 || grid.Container[index].IsEmpty)
            {
                _hint.text = _chest != null ? "우클릭·두 번 클릭: 넣기/꺼내기 · 끌어서 옮기기" : "클릭: 자세히 · 우클릭: 사용 · 끌어서 옮기기";
                return;
            }
            ItemStack stack = grid.Container[index];
            _hint.text = $"<color=#{ColorUtility.ToHtmlStringRGB(GradeColor(stack.Item.grade))}>{stack.Item.displayName}</color>  x{stack.Count}";
            _hint.supportRichText = true;
        }

        void ShowTab(int tab)
        {
            _tab = tab;
            Deselect();
        }

        /// <summary>Same things together, in the order of the tabs, stacks topped up.</summary>
        void Sort()
        {
            ItemContainer bag = _inventory.Bag;
            var stacks = new List<ItemStack>();
            for (int i = 0; i < bag.Size; i++)
                if (!bag[i].IsEmpty) stacks.Add(bag[i]);
            stacks.Sort((a, b) =>
            {
                int byKind = KindOrder(a.Item.kind).CompareTo(KindOrder(b.Item.kind));
                if (byKind != 0) return byKind;
                int byGrade = b.Item.grade.CompareTo(a.Item.grade);
                return byGrade != 0 ? byGrade : string.CompareOrdinal(a.Item.id, b.Item.id);
            });
            bag.Clear();
            foreach (ItemStack stack in stacks) bag.Add(stack.Item, stack.Count);
            Deselect();
        }

        static int KindOrder(ItemKind kind) => kind == ItemKind.Consumable ? 0 : kind == ItemKind.Material ? 1 : 2;

        // ---------------------------------------------------------------- drawing

        void Refresh()
        {
            if (!IsOpen) return;
            for (int i = 0; i < _tabs.Count; i++)
                _tabs[i].color = i == _tab ? new Color(0.42f, 0.3f, 0.14f, 1f) : new Color(0.12f, 0.1f, 0.085f, 0.9f);
            Fill(_bag, TabKinds[_tab]);
            if (_box != null) Fill(_box, null);
            _gold.text = ItemDatabase.Gold != null ? _inventory.Bag.Count(ItemDatabase.Gold).ToString("N0") : "0";
            if (_selected >= 0 && _card.gameObject.activeSelf) ShowCard();
            ShowStats();
        }

        void Fill(Grid grid, ItemKind? only)
        {
            int shown = 0;
            for (int i = 0; i < grid.Container.Size; i++)
            {
                ItemStack stack = grid.Container[i];
                if (only == null) grid.Shown[shown++] = i;
                else if (!stack.IsEmpty && stack.Item.kind == only.Value) grid.Shown[shown++] = i;
            }
            for (int i = shown; i < grid.Shown.Length; i++) grid.Shown[i] = -1;

            for (int s = 0; s < grid.Slots.Length; s++)
            {
                Slot slot = grid.Slots[s];
                int index = grid.Shown[s];
                ItemStack stack = index >= 0 ? grid.Container[index] : default;
                bool has = !stack.IsEmpty;
                Color edge = has ? GradeColor(stack.Item.grade) : new Color(0.3f, 0.25f, 0.2f, 0.6f);
                slot.Edge.color = has ? new Color(edge.r, edge.g, edge.b, 0.9f) : edge;
                slot.Icon.enabled = has && stack.Item.icon != null;
                if (slot.Icon.enabled) slot.Icon.sprite = stack.Item.icon;
                slot.Count.text = has && stack.Count > 1 ? stack.Count.ToString() : "";
                slot.Mark.enabled = has && grid == _selectedGrid && index == _selected;
            }
        }

        void ShowStats()
        {
            ClassDefinition kind = _player.Class;
            _className.text = kind != null ? kind.DisplayName : "";
            if (_weaponIcon != null)
            {
                _weaponIcon.sprite = kind != null ? kind.Emblem : null;
                _weaponIcon.enabled = _weaponIcon.sprite != null;
            }
            Health health = _player.Health;
            int balls = ItemDatabase.Cannonball != null ? _inventory.Bag.Count(ItemDatabase.Cannonball) : 0;
            int planks = ItemDatabase.Plank != null ? _inventory.Bag.Count(ItemDatabase.Plank) : 0;
            _stats.text = $"체력        {Mathf.CeilToInt(health.Current)} / {Mathf.CeilToInt(health.Max)}\n"
                + $"공격력     {(kind != null ? kind.AttackPower : 0f):0}\n"
                + $"포탄        {balls}\n"
                + $"판자        {planks}";
        }
    }
}
