using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// Going into a cave and coming out. The inside is built when one goes in, high above the cave's island where
    /// nothing else is, and taken down again on the way out; only one is ever standing. Inside, the sun goes out and
    /// the air turns dark and close. A cave whose skeletons are all down stays cleared.
    /// </summary>
    public sealed class DungeonRunner : MonoBehaviour
    {
        const float Above = 1500f;
        const float FadeTime = 0.55f;

        [SerializeField] GameObject skeleton;
        [SerializeField] GameObject boss;
        [SerializeField] Material floorMaterial;
        [SerializeField] Material rockMaterial;
        [Tooltip("Rocks to strew along the walls; copied from the village.")]
        [SerializeField] Transform[] rocks;
        [Tooltip("A lantern on a wall bracket, for the walls of rooms and tunnels.")]
        [SerializeField] GameObject lantern;
        [Tooltip("Crates, barrels and such to leave against the walls.")]
        [SerializeField] GameObject[] clutter;
        [Tooltip("The red brick prison pieces; when set, dungeons are built from them instead of rough rock.")]
        [SerializeField] PrisonKit prison;
        [SerializeField] Light sun;
        [SerializeField] Color ambient = new Color(0.3f, 0.29f, 0.34f);
        [SerializeField] Color fog = new Color(0.1f, 0.09f, 0.1f);
        [SerializeField] float fogDensity = 0.011f;

        static readonly HashSet<int> s_cleared = new HashSet<int>();

        DungeonBuilder.Result _built;
        DungeonEntrance _entrance;
        DungeonInfo _info;
        readonly List<Health> _foes = new List<Health>();
        Image _black;
        bool _travelling;

        // The world outside, kept while inside.
        float _sunIntensity, _fogDensity;
        Color _fogColor, _ambientLight;
        UnityEngine.Rendering.AmbientMode _ambientMode;
        readonly List<Behaviour> _quieted = new List<Behaviour>();
        Camera _eye;
        CameraClearFlags _eyeClear;
        Color _eyeBackground;

        public static DungeonRunner Instance { get; private set; }
        public bool IsInside => _built != null;
        public bool IsTravelling => _travelling;
        public DungeonInfo Current => _info;
        /// <summary>The map of the dungeon one is in, as far as it has been seen. Null outside.</summary>
        public DungeonMap Map { get; private set; }
        public static bool IsCleared(int index) => s_cleared.Contains(index);
        /// <summary>Test cheat: the dungeon's enemies come back next time.</summary>
        public static void ForgetCleared(int index) => s_cleared.Remove(index);

        void Awake()
        {
            Instance = this;
            var canvas = new GameObject("Dungeon Fade").AddComponent<Canvas>();
            canvas.transform.SetParent(transform, false);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 510;
            _black = new GameObject("Black").AddComponent<Image>();
            _black.transform.SetParent(canvas.transform, false);
            _black.rectTransform.anchorMin = Vector2.zero;
            _black.rectTransform.anchorMax = Vector2.one;
            _black.rectTransform.offsetMin = _black.rectTransform.offsetMax = Vector2.zero;
            _black.color = Color.clear;
            _black.raycastTarget = false;
        }

        void OnEnable()
        {
            SaveSystem.Saving += OnSaving;
            SaveSystem.Loaded += OnLoaded;
        }

        void OnDisable()
        {
            SaveSystem.Saving -= OnSaving;
            SaveSystem.Loaded -= OnLoaded;
        }

        void OnSaving(SaveData data)
        {
            foreach (int index in s_cleared) data.SetNumber("dungeon:" + index, 1f);
            // Nobody wakes up inside a cave: a save made there puts one outside its mouth.
            if (IsInside && _entrance != null)
            {
                data.player.ship = "";
                data.player.position = _entrance.Outside;
            }
        }

        void OnLoaded(SaveData data)
        {
            s_cleared.Clear();
            for (int i = 0; i < DungeonCatalog.Count; i++)
                if (data.Number("dungeon:" + i, 0f) > 0.5f) s_cleared.Add(i);
        }

        public void Enter(DungeonEntrance entrance, PlayerCharacter player)
        {
            if (_travelling || IsInside) return;
            StartCoroutine(Going(entrance, player));
        }

        public void Exit(PlayerCharacter player)
        {
            if (_travelling || !IsInside) return;
            StartCoroutine(Leaving(player));
        }

        /// <summary>Test cheat: from inside one dungeon straight into another.</summary>
        public void Switch(DungeonEntrance entrance, PlayerCharacter player)
        {
            if (_travelling) return;
            StartCoroutine(Switching(entrance, player));
        }

        IEnumerator Switching(DungeonEntrance entrance, PlayerCharacter player)
        {
            _travelling = true;
            yield return Fade(1f);
            TearDown();
            _travelling = false;
            yield return Going(entrance, player);
        }

        IEnumerator Fade(float to)
        {
            float from = _black.color.a;
            for (float t = 0f; t < FadeTime; t += Time.unscaledDeltaTime)
            {
                _black.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, to, t / FadeTime));
                yield return null;
            }
            _black.color = new Color(0f, 0f, 0f, to);
        }

        IEnumerator Going(DungeonEntrance entrance, PlayerCharacter player)
        {
            _travelling = true;
            yield return Fade(1f);
            _entrance = entrance;
            _info = entrance.Info;
            Vector3 origin = entrance.transform.position + Vector3.up * Above;
            _built = prison != null && prison.IsSet
                ? PrisonBuilder.Build(_info, origin, prison)
                : DungeonBuilder.Build(_info, origin, new DungeonBuilder.Kit
                {
                    Floor = floorMaterial, Rock = rockMaterial, Rocks = rocks, Lantern = lantern, Clutter = clutter,
                });
            var exit = new GameObject("Way Out").AddComponent<DungeonExit>();
            exit.transform.SetParent(_built.Root.transform, false);
            exit.transform.position = _built.Exit;
            _foes.Clear();
            if (_built.Cells != null) Map = new DungeonMap(_built);
            if (!IsCleared(_info.Index)) Populate();
            Physics.SyncTransforms();
            player.Motor.Teleport(_built.Start, _built.Facing, null);
            Darken(true);
            yield return new WaitForSecondsRealtime(0.25f);
            yield return Fade(0f);
            _travelling = false;
        }

        IEnumerator Leaving(PlayerCharacter player)
        {
            _travelling = true;
            yield return Fade(1f);
            TearDown();
            if (_entrance != null)
                player.Motor.Teleport(_entrance.Outside, Quaternion.LookRotation(_entrance.transform.forward), null);
            yield return new WaitForSecondsRealtime(0.2f);
            yield return Fade(0f);
            _travelling = false;
        }

        void Populate()
        {
            float hp = 1f + 0.4f * (_info.Level - 1), hit = 1f + 0.25f * (_info.Level - 1);
            foreach (var (at, isBoss) in _built.Enemies)
            {
                GameObject prefab = isBoss ? boss : skeleton;
                if (prefab == null) continue;
                GameObject foe = Instantiate(prefab, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), _built.Root.transform);
                if (isBoss) foe.transform.localScale = Vector3.one * 1.8f;
                var health = foe.GetComponent<Health>();
                // A master is tough on its own; only the later great dungeons make it a little more so. (On top of
                // the doubling every enemy gets, a master gets a quarter more again.)
                float bossHp = 1.25f * 0.85f * (1f + 0.15f * (_info.Index - DungeonCatalog.CaveCount));
                health.SetMax(health.Max * (isBoss ? bossHp : hp));
                var melee = foe.GetComponent<MeleeEnemy>();
                if (melee != null) melee.Strengthen(isBoss ? 1.5f + 0.1f * (_info.Level - 3) : hit, isBoss);
                _foes.Add(health);
            }
        }

        void TearDown()
        {
            Darken(false);
            if (_built != null && _built.Root != null) Destroy(_built.Root);
            _built = null;
            Map?.Dispose();
            Map = null;
            _foes.Clear();
        }

        /// <summary>The sun out, the air dark and close; or the world as it was.</summary>
        void Darken(bool inside)
        {
            if (inside)
            {
                _sunIntensity = sun != null ? sun.intensity : 0f;
                _fogColor = RenderSettings.fogColor;
                _fogDensity = RenderSettings.fogDensity;
                _ambientMode = RenderSettings.ambientMode;
                _ambientLight = RenderSettings.ambientLight;
                if (sun != null) sun.intensity = 0f;
                RenderSettings.fogColor = fog;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = ambient;
                _quieted.Clear();
                foreach (WindGusts gusts in FindObjectsByType<WindGusts>(FindObjectsSortMode.None))
                    if (gusts.enabled) { gusts.enabled = false; _quieted.Add(gusts); }
                // No sky down here: any chink between the pieces shows the dark of the place, not a pale sky.
                _eye = Camera.main;
                if (_eye != null)
                {
                    _eyeClear = _eye.clearFlags;
                    _eyeBackground = _eye.backgroundColor;
                    _eye.clearFlags = CameraClearFlags.SolidColor;
                    _eye.backgroundColor = fog;
                }
                return;
            }
            if (sun != null) sun.intensity = _sunIntensity;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientLight = _ambientLight;
            foreach (Behaviour quiet in _quieted)
                if (quiet != null) quiet.enabled = true;
            _quieted.Clear();
            if (_eye != null)
            {
                _eye.clearFlags = _eyeClear;
                _eye.backgroundColor = _eyeBackground;
                _eye = null;
            }
        }

        void Update()
        {
            if (!IsInside || _travelling) return;
            PlayerCharacter player = PlayerCharacter.Local;
            // Fell and woke up somewhere else: the cave is gone with them.
            if (player != null && (player.transform.position - _built.Root.transform.position).sqrMagnitude > 600f * 600f)
            {
                TearDown();
                return;
            }
            if (player != null) Map?.Reveal(player.transform.position);
            if (_foes.Count == 0 || IsCleared(_info.Index)) return;
            foreach (Health foe in _foes)
                if (foe != null && !foe.IsDead) return;
            s_cleared.Add(_info.Index);
            SeaFx.Sound("Cleared", player != null ? player.transform.position : transform.position, 0.8f, 50f);
        }
    }

    /// <summary>The way back out of a cave, by where one came in.</summary>
    public sealed class DungeonExit : Interactable
    {
        void Awake() => reach = 2.6f;
        public override PromptKind Prompt => PromptKind.Cave;
        public override bool CanUse(PlayerCharacter player) => DungeonRunner.Instance != null && !DungeonRunner.Instance.IsTravelling;
        public override void Use(PlayerCharacter player) => DungeonRunner.Instance.Exit(player);
    }
}
