using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// The title over the harbour when the game starts, the pause menu on Esc, and the settings both open. While any
    /// of them is up the game takes no input and the pointer is free.
    /// </summary>
    [DefaultExecutionOrder(-150)]
    public sealed class GameFlow : MonoBehaviour
    {
        enum Mode { Title, Playing, Paused }

        [SerializeField] PlayerCharacter player;
        [SerializeField] PlayerInputReader input;
        [SerializeField] Camera view;
        [Tooltip("The game's own screen, hidden behind the title.")]
        [SerializeField] Canvas hud;
        [SerializeField] Font font;
        [SerializeField] Font titleFont;
        [Tooltip("The camera circles this point slowly behind the title.")]
        [SerializeField] Vector3 titleLookAt = new Vector3(0f, 6f, -20f);
        [SerializeField] float titleRadius = 70f, titleHeight = 22f;
        [Tooltip("Show the title at start. Off skips straight into the game, for testing.")]
        [SerializeField] bool showTitle = true;

        static GameFlow s_instance;
        Mode _mode = Mode.Playing;
        Canvas _title, _pause, _settings;
        Button _continue;
        MonoBehaviour[] _cameraDrivers;
        float _orbit;
        bool _settingsFromTitle;

        /// <summary>A menu covers the game: no fighting, sailing or looking about.</summary>
        public static bool MenuOpen => s_instance != null && (s_instance._mode != Mode.Playing || s_instance.SettingsOpen
            || (InventoryScreen.Instance != null && InventoryScreen.Instance.IsOpen) || DevCheats.IsOpen);

        bool SettingsOpen => _settings != null && _settings.enabled;

        void Awake()
        {
            s_instance = this;
            UiKit.Font = font;
            UiKit.TitleFont = titleFont != null ? titleFont : font;
            GameSettings.Apply();
            _cameraDrivers = new MonoBehaviour[] { view.GetComponent<ShoulderCamera>(), view.GetComponent<CameraFeel>(), view.GetComponent<MapView>(), view.GetComponent<HelmView>() };
            InventoryScreen.Create(player);
            BuildTitle();
            BuildPause();
            BuildSettings();
            if (showTitle) ShowTitle();
            else SaveSystem.StartClock(0f);
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
            Time.timeScale = 1f;
        }

        // ---------------------------------------------------------------- title

        void BuildTitle()
        {
            _title = UiKit.Screen("Title", 600, transform);
            Image shade = UiKit.Box("Shade", _title.transform, new Color(0f, 0f, 0f, 0.35f), false);
            UiKit.Fill(shade.rectTransform);
            Text name = UiKit.Label("Name", _title.transform, "Abyssal Tide", 150, UiKit.Ink, TextAnchor.MiddleCenter, UiKit.TitleFont);
            UiKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -250f), new Vector2(1400f, 200f));
            name.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(4f, -4f);

            var size = new Vector2(360f, 64f);
            _continue = UiKit.Button("Continue", _title.transform, "이어하기", new Vector2(0f, -40f), size, Continue);
            UiKit.Button("New", _title.transform, "새로 시작", new Vector2(0f, -120f), size, NewGame);
            UiKit.Button("Settings", _title.transform, "설정", new Vector2(0f, -200f), size, () => OpenSettings(true));
            UiKit.Button("Quit", _title.transform, "끝내기", new Vector2(0f, -280f), size, Quit);
            Text build = UiKit.Label("Build", _title.transform, "프로토타입 베타", 22, UiKit.Faded, TextAnchor.LowerRight);
            UiKit.Place(build.rectTransform, new Vector2(1f, 0f), new Vector2(-190f, 40f), new Vector2(300f, 40f));
        }

        void ShowTitle()
        {
            _mode = Mode.Title;
            _title.enabled = true;
            _continue.interactable = SaveSystem.HasSave;
            if (hud != null) hud.enabled = false;
            SetCameraDrivers(false);
            _orbit = 0f;
            Time.timeScale = 1f;
        }

        void Continue()
        {
            SaveData data = SaveSystem.Read();
            if (data == null) { NewGame(); return; }
            SaveSystem.Apply(data, player);
            input.Face(player.transform.eulerAngles.y, 10f);
            StartPlaying();
        }

        void NewGame()
        {
            if (player.TryGetComponent(out Inventory inventory)) inventory.GiveStartingItems();
            SaveSystem.StartClock(0f);
            StartPlaying();
        }

        void StartPlaying()
        {
            _title.enabled = false;
            _mode = Mode.Playing;
            if (hud != null) hud.enabled = true;
            SetCameraDrivers(true);
        }

        void SetCameraDrivers(bool on)
        {
            foreach (MonoBehaviour driver in _cameraDrivers)
                if (driver != null) driver.enabled = on;
        }

        void LateUpdate()
        {
            if (_mode != Mode.Title) return;
            // A slow turn round the harbour behind the title.
            _orbit += Time.unscaledDeltaTime * 2.2f;
            float a = _orbit * Mathf.Deg2Rad + 2.4f;
            Vector3 at = titleLookAt + new Vector3(Mathf.Sin(a) * titleRadius, titleHeight, Mathf.Cos(a) * titleRadius);
            view.transform.SetPositionAndRotation(at, Quaternion.LookRotation(titleLookAt - at));
            view.fieldOfView = 50f;
        }

        // ---------------------------------------------------------------- pause

        void BuildPause()
        {
            _pause = UiKit.Screen("Pause", 590, transform);
            Image shade = UiKit.Box("Shade", _pause.transform, UiKit.Shade, false);
            UiKit.Fill(shade.rectTransform);
            UiKit.Frame("Panel", _pause.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(460f, 420f));
            var size = new Vector2(360f, 64f);
            UiKit.Button("Resume", _pause.transform, "계속하기", new Vector2(0f, 120f), size, Resume);
            UiKit.Button("Settings", _pause.transform, "설정", new Vector2(0f, 40f), size, () => OpenSettings(false));
            UiKit.Button("Title", _pause.transform, "타이틀로", new Vector2(0f, -40f), size, ToTitle);
            UiKit.Button("Quit", _pause.transform, "끝내기", new Vector2(0f, -120f), size, Quit);
            _pause.enabled = false;
        }

        void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame) OnEscape();
            if (_mode == Mode.Playing && !SettingsOpen && (keyboard.tabKey.wasPressedThisFrame || keyboard.iKey.wasPressedThisFrame))
                ToggleInventory();
        }

        void ToggleInventory()
        {
            InventoryScreen screen = InventoryScreen.Instance;
            if (screen == null || player.Health.IsDead) return;
            if (!screen.IsOpen && input.Busy) return;
            screen.Toggle();
        }

        /// <summary>Esc backs out of whatever is open, one layer at a time; with nothing open it pauses.</summary>
        void OnEscape()
        {
            if (DevCheats.IsOpen) return; // It closes itself on Esc.
            if (SettingsOpen) { CloseSettings(); return; }
            if (_mode == Mode.Title) return;
            if (InventoryScreen.Instance != null && InventoryScreen.Instance.IsOpen) { InventoryScreen.Instance.Close(); return; }
            if (_mode == Mode.Paused) { Resume(); return; }
            if (input.Busy) return; // The map closes itself on Esc.
            _mode = Mode.Paused;
            _pause.enabled = true;
            Time.timeScale = 0f;
        }

        void Resume()
        {
            _pause.enabled = false;
            _mode = Mode.Playing;
            Time.timeScale = 1f;
        }

        void ToTitle()
        {
            _pause.enabled = false;
            Time.timeScale = 1f;
            // Back where the game started; the last sleep is what "continue" brings back.
            UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.buildIndex >= 0 ? gameObject.scene.buildIndex : 0);
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------------------------------------------------------- settings

        static readonly string[] QualityNames = { "낮음", "보통", "높음", "최고" };

        void BuildSettings()
        {
            GameSettings.EnsureLoaded();
            _settings = UiKit.Screen("Settings", 610, transform);
            Image shade = UiKit.Box("Shade", _settings.transform, new Color(0f, 0f, 0f, 0.7f), false);
            UiKit.Fill(shade.rectTransform);
            Image panel = UiKit.Frame("Panel", _settings.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(880f, 760f));
            Text head = UiKit.Label("Head", panel.transform, "설정", 44, UiKit.Gold);
            UiKit.Place(head.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -55f), new Vector2(400f, 60f));

            float y = -130f;
            const float row = 64f;
            UiKit.Slider(panel.transform, "소리 크기", y, 0f, 1f, GameSettings.Volume, v => Mathf.RoundToInt(v * 100f) + "%", v => GameSettings.Volume = v);
            UiKit.Slider(panel.transform, "마우스 감도", y -= row, 0.2f, 3f, GameSettings.Sensitivity, v => v.ToString("0.0"), v => GameSettings.Sensitivity = v);
            UiKit.Toggle(panel.transform, "상하 반전", y -= row, GameSettings.InvertY, v => GameSettings.InvertY = v);
            UiKit.Slider(panel.transform, "시야각", y -= row, 50f, 85f, GameSettings.FieldOfView, v => Mathf.RoundToInt(v) + "°", v => GameSettings.FieldOfView = v);
            UiKit.Slider(panel.transform, "보이는 거리", y -= row, 0.6f, 1.6f, GameSettings.ViewDistance, v => Mathf.RoundToInt(v * 100f) + "%", v => GameSettings.ViewDistance = v);
            string[] levels = QualitySettings.names.Length == 0 ? QualityNames : QualityNamesFor(QualitySettings.names.Length);
            UiKit.Choice(panel.transform, "그래픽 품질", y -= row, levels, Mathf.Clamp(GameSettings.Quality, 0, levels.Length - 1), v => GameSettings.Quality = v);
            UiKit.Toggle(panel.transform, "전체 화면", y -= row, GameSettings.Fullscreen, v => GameSettings.Fullscreen = v);
            UiKit.Toggle(panel.transform, "수직 동기화", y -= row, GameSettings.VSync, v => GameSettings.VSync = v);

            UiKit.Button("Done", panel.transform, "확인", new Vector2(0f, 60f), new Vector2(300f, 60f), CloseSettings, new Vector2(0.5f, 0f));
            _settings.enabled = false;
        }

        static string[] QualityNamesFor(int count)
        {
            var names = new string[count];
            for (int i = 0; i < count; i++) names[i] = count <= QualityNames.Length ? QualityNames[Mathf.RoundToInt(i * (QualityNames.Length - 1f) / Mathf.Max(1, count - 1))] : QualitySettings.names[i];
            return names;
        }

        void OpenSettings(bool fromTitle)
        {
            _settingsFromTitle = fromTitle;
            _settings.enabled = true;
        }

        void CloseSettings()
        {
            _settings.enabled = false;
            GameSettings.Save();
            if (!_settingsFromTitle && _mode == Mode.Paused) _pause.enabled = true;
        }
    }
}
