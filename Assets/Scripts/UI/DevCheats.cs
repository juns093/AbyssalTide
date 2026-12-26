using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// Test shortcuts for the prototype, on F9 or by typing the code word in the game: straight into any of the five
    /// raids (always with its enemies back), out of a dungeon, a full heal, or every skill ready again. Not meant for
    /// the finished game.
    /// </summary>
    public sealed class DevCheats : MonoBehaviour
    {
        [SerializeField] PlayerCharacter player;

        // Typed in the game, opens the cheats.
        const string CodeWord = "idiotGames";

        Canvas _panel;
        readonly System.Text.StringBuilder _typed = new System.Text.StringBuilder();
        Keyboard _listening;

        public static bool IsOpen { get; private set; }

        void Start() => Build();

        void OnEnable() => Listen(Keyboard.current);

        void OnDisable() => Listen(null);

        void Listen(Keyboard keyboard)
        {
            if (_listening == keyboard) return;
            if (_listening != null) _listening.onTextInput -= OnText;
            _listening = keyboard;
            if (_listening != null) _listening.onTextInput += OnText;
        }

        /// <summary>The last letters typed; when they spell the code word, the cheats open.</summary>
        void OnText(char c)
        {
            if (char.IsControl(c)) return;
            _typed.Append(c);
            if (_typed.Length > CodeWord.Length) _typed.Remove(0, _typed.Length - CodeWord.Length);
            if (!string.Equals(_typed.ToString(), CodeWord, System.StringComparison.OrdinalIgnoreCase)) return;
            _typed.Clear();
            // The letters typed on the way may have opened the bag (I).
            if (InventoryScreen.Instance != null && InventoryScreen.Instance.IsOpen) InventoryScreen.Instance.Close();
            _openNext = true;
        }

        // Opened on the next frame, once the bag has really gone.
        bool _openNext;

        void Build()
        {
            _panel = UiKit.Screen("Cheats", 595, transform);
            Image shade = UiKit.Box("Shade", _panel.transform, UiKit.Shade, false);
            UiKit.Fill(shade.rectTransform);
            float height = 140f + (DungeonCatalog.RaidCount + 4) * 72f;
            Image frame = UiKit.Frame("Panel", _panel.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, height));
            Text head = UiKit.Label("Head", frame.transform, "테스트 치트", 36, UiKit.Gold);
            UiKit.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(480f, 50f));
            var size = new Vector2(440f, 60f);
            float y = height * 0.5f - 130f;
            for (int i = 0; i < DungeonCatalog.RaidCount; i++)
            {
                DungeonInfo raid = DungeonCatalog.Get(DungeonCatalog.CaveCount + i);
                int index = raid.Index;
                UiKit.Button("Raid " + i, frame.transform, $"레이드: {raid.Name} (Lv {raid.Level})", new Vector2(0f, y), size, () => GoRaid(index));
                y -= 72f;
            }
            UiKit.Button("Leave", frame.transform, "던전에서 나가기", new Vector2(0f, y), size, Leave);
            y -= 72f;
            UiKit.Button("Heal", frame.transform, "체력 채우기 · 포탄 40", new Vector2(0f, y), size, Heal);
            y -= 72f;
            UiKit.Button("Cooldowns", frame.transform, "스킬 쿨 초기화", new Vector2(0f, y), size, ResetCooldowns);
            y -= 72f;
            UiKit.Button("Close", frame.transform, "닫기", new Vector2(0f, y), size, Close);
            _panel.enabled = false;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            Listen(keyboard);
            if (keyboard == null || _panel == null) return;
            if (_openNext)
            {
                _openNext = false;
                if (!IsOpen) Open();
                return;
            }
            if (keyboard.f9Key.wasPressedThisFrame) { if (IsOpen) Close(); else Open(); }
            else if (IsOpen && keyboard.escapeKey.wasPressedThisFrame) Close();
        }

        void Open()
        {
            if (GameFlow.MenuOpen || player.Health.IsDead) return;
            IsOpen = _panel.enabled = true;
        }

        void Close() => IsOpen = _panel.enabled = false;

        void OnDestroy() => IsOpen = false;

        void GoRaid(int index)
        {
            Close();
            DungeonRunner runner = DungeonRunner.Instance;
            DungeonEntrance entrance = FindEntrance(index);
            if (runner == null || entrance == null || runner.IsTravelling) return;
            DungeonRunner.ForgetCleared(index);
            if (runner.IsInside) runner.Switch(entrance, player);
            else runner.Enter(entrance, player);
        }

        void Leave()
        {
            Close();
            if (DungeonRunner.Instance != null) DungeonRunner.Instance.Exit(player);
        }

        void Heal()
        {
            Close();
            player.Health.Heal(player.Health.Max);
            if (player.TryGetComponent(out Inventory bag) && ItemDatabase.Cannonball != null)
            {
                int have = bag.Bag.Count(ItemDatabase.Cannonball);
                if (have < 40) bag.Bag.Add(ItemDatabase.Cannonball, 40 - have);
            }
        }

        void ResetCooldowns()
        {
            Close();
            player.Skills?.ResetCooldowns();
        }

        /// <summary>Its island may be switched off far away, so the switched-off ones are searched too.</summary>
        static DungeonEntrance FindEntrance(int index)
        {
            foreach (DungeonEntrance entrance in FindObjectsByType<DungeonEntrance>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (entrance.Info.Index == index) return entrance;
            return null;
        }
    }
}
