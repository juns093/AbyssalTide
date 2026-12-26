using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// A small round copy of the paper map inside the health orb, turned like a compass so that the way the camera
    /// looks is always at the top. It shows only what has been explored, like the big map, and the four quarters are
    /// written round its edge. In a fight it closes in on the player and marks the enemies nearby as red dots, the
    /// ones that have just struck the player larger; a few seconds after the last blow it opens out again.
    /// </summary>
    public sealed class CompassMap : MonoBehaviour
    {
        static readonly int View = Shader.PropertyToID("_View");
        static readonly int Spin = Shader.PropertyToID("_Spin");
        static readonly int Patch = Shader.PropertyToID("_Patch");
        static readonly int Round = Shader.PropertyToID("_Round");
        static readonly int Zoom = Shader.PropertyToID("_Zoom");
        static readonly int Clock = Shader.PropertyToID("_Clock");
        static readonly int Ground = Shader.PropertyToID("_Ground");
        static readonly int CloudAmount = Shader.PropertyToID("_CloudAmount");
        static readonly int WindNow = Shader.PropertyToID("_WindNow");
        static readonly int WindDrift = Shader.PropertyToID("_WindDrift");
        static readonly int Grid = Shader.PropertyToID("_Grid");
        static readonly int GridArea = Shader.PropertyToID("_GridArea");
        static readonly int Centre = Shader.PropertyToID("_Centre");
        static readonly int Across = Shader.PropertyToID("_Across");

        [SerializeField] MapScreen map;
        [SerializeField] PlayerCharacter player;
        [SerializeField] RawImage paper;
        [Tooltip("The arrow in the middle: the way the player faces against the way the camera looks.")]
        [SerializeField] RectTransform you;
        [Tooltip("N, E, S and W, in that order.")]
        [SerializeField] RectTransform[] quarters = new RectTransform[4];
        [Tooltip("Metres across the circle, on foot and at the helm.")]
        [SerializeField] Vector2 metresAcross = new Vector2(150f, 320f);
        [Tooltip("Where the quarters are written, as a share of the circle's radius.")]
        [SerializeField] float quartersAt = 0.78f;
        [Tooltip("Size of the brush marks, wind and clouds, against the big map's.")]
        [SerializeField] float brushScale = 0.25f;
        [SerializeField] float cloudAmount = 0.3f;
        [Tooltip("Metres across the circle inside a dungeon, where it shows the rooms and halls seen so far.")]
        [SerializeField] float dungeonMetres = 90f;

        [Header("In a fight")]
        [Tooltip("A red dot, copied for every enemy near the player. It is hidden itself.")]
        [SerializeField] Image enemyTemplate;
        [Tooltip("Metres across the circle while fighting.")]
        [SerializeField] float fightMetres = 60f;
        [Tooltip("Seconds after the last blow, given or taken, before the circle opens out again.")]
        [SerializeField] float fightLinger = 5f;
        [Tooltip("Dot size, and the size of one that has just struck the player.")]
        [SerializeField] Vector2 dotSize = new Vector2(11f, 18f);
        [Tooltip("Enemies further than this many circle radii away are not marked; those between it and the edge sit on the edge.")]
        [SerializeField] float dotReach = 2f;

        const float CloudSpeed = 1.35f;
        Material _mini, _dungeon;
        Vector2 _drift;
        float _across;
        float _fightUntil = float.NegativeInfinity, _fight;
        Health _watched;
        readonly Dictionary<Health, float> _struckBy = new Dictionary<Health, float>();
        readonly List<Image> _dots = new List<Image>();

        /// <summary>True from a blow given or taken until a few seconds after the last one.</summary>
        public bool Fighting => Time.time < _fightUntil;

        void Awake()
        {
            if (enemyTemplate != null) enemyTemplate.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (_mini != null) Destroy(_mini);
            if (_dungeon != null) Destroy(_dungeon);
            Watch(null);
        }

        void Watch(Health health)
        {
            if (_watched == health) return;
            if (_watched != null)
            {
                _watched.Damaged -= OnStruck;
                _watched.DealtDamage -= OnStriking;
            }
            _watched = health;
            if (_watched != null)
            {
                _watched.Damaged += OnStruck;
                _watched.DealtDamage += OnStriking;
            }
        }

        void OnStruck(DamageInfo info)
        {
            _fightUntil = Time.time + fightLinger;
            if (info.Attacker != null) _struckBy[info.Attacker] = Time.time + fightLinger;
        }

        void OnStriking(DamageInfo info) => _fightUntil = Time.time + fightLinger;

        void LateUpdate()
        {
            if (_mini == null)
            {
                // The big map makes its paper when it wakes; the copy shares what has been explored with it.
                if (map == null || map.Paper == null) return;
                _mini = new Material(map.Paper) { name = "Compass Map (live)" };
                _mini.SetFloat(Round, 1f);
                _mini.SetFloat(CloudAmount, cloudAmount);
                paper.material = _mini;
                _across = metresAcross.x;
            }

            Watch(player.Health);
            _fight = Mathf.MoveTowards(_fight, Fighting ? 1f : 0f, Time.unscaledDeltaTime * (Fighting ? 4f : 1.5f));

            Camera eye = Camera.main;
            float facing = eye != null ? eye.transform.eulerAngles.y : player.Intent.AimYaw;

            // Inside a dungeon the circle shows its map instead of the sea.
            DungeonMap dungeonMap = DungeonRunner.Instance != null ? DungeonRunner.Instance.Map : null;
            if (dungeonMap != null)
            {
                DrawDungeon(dungeonMap, facing);
                return;
            }
            if (paper.material != _mini) paper.material = _mini;
            bool atHelm = Ship.Active != null && Ship.Active.Helmsman == player;
            float calm = atHelm ? metresAcross.y : metresAcross.x;
            float wanted = Mathf.Lerp(calm, fightMetres, Mathf.SmoothStep(0f, 1f, _fight));
            _across = Mathf.Lerp(_across, wanted, 1f - Mathf.Exp(-(Fighting ? 6f : 2f) * Time.unscaledDeltaTime));

            // The paper's middle, square on the screen however the paper picture is shaped.
            Rect patch = paper.uvRect;
            Vector4 ground = _mini.GetVector(Ground);
            Vector3 at = player.transform.position;
            var middle = new Vector2((at.x - ground.x) / ground.z, (at.z - ground.y) / ground.z);
            float across = _across / ground.z;
            var size = new Vector2(across / patch.width, across / patch.height);
            var centre = patch.center;
            _mini.SetVector(View, new Vector4(middle.x - centre.x * size.x, middle.y - centre.y * size.y, size.x, size.y));
            float turn = facing * Mathf.Deg2Rad;
            _mini.SetVector(Spin, new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), middle.x, middle.y));
            _mini.SetVector(Patch, new Vector4(patch.x, patch.y, patch.width, patch.height));

            float radius = paper.rectTransform.rect.width * 0.5f;
            _mini.SetFloat(Zoom, brushScale * metresAcross.x / _across);
            _mini.SetFloat(Clock, Time.unscaledTime);
            Vector3 blowing = Wind.Direction;
            var windWay = new Vector2(blowing.x, blowing.z);
            _drift += windWay * (CloudSpeed * Wind.Strength * Time.unscaledDeltaTime);
            _mini.SetVector(WindNow, new Vector4(windWay.x, windWay.y, Wind.Strength, 0f));
            _mini.SetVector(WindDrift, new Vector4(_drift.x, _drift.y, 0f, 0f));

            for (int i = 0; i < quarters.Length; i++)
            {
                if (quarters[i] == null) continue;
                float angle = (i * 90f - facing) * Mathf.Deg2Rad;
                quarters[i].anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius * quartersAt;
            }
            if (you != null) you.localRotation = Quaternion.Euler(0f, 0f, -Mathf.DeltaAngle(facing, player.Intent.AimYaw));

            MarkEnemies(at, turn, radius);
        }

        /// <summary>The dungeon's rooms and halls seen so far, turned with the camera, the player in the middle.</summary>
        void DrawDungeon(DungeonMap dungeonMap, float facing)
        {
            if (_dungeon == null)
            {
                Material source = Resources.Load<Material>("UI/DungeonMini");
                _dungeon = source != null ? new Material(source) : new Material(Shader.Find("AbyssalTide/UI/DungeonMini"));
                _dungeon.name = "Dungeon Map (live)";
            }
            if (paper.material != _dungeon) paper.material = _dungeon;
            Rect patch = paper.uvRect;
            Vector3 at = player.transform.position;
            float turn = facing * Mathf.Deg2Rad;
            _across = Mathf.Lerp(_across, dungeonMetres * Mathf.Lerp(1f, 0.7f, Mathf.SmoothStep(0f, 1f, _fight)), 1f - Mathf.Exp(-4f * Time.unscaledDeltaTime));
            _dungeon.SetTexture(Grid, dungeonMap.Texture);
            _dungeon.SetVector(GridArea, dungeonMap.Area);
            _dungeon.SetVector(Centre, new Vector4(at.x, at.z, 0f, 0f));
            _dungeon.SetVector(Spin, new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), 0f, 0f));
            _dungeon.SetFloat(Across, _across);
            _dungeon.SetVector(Patch, new Vector4(patch.x, patch.y, patch.width, patch.height));

            float radius = paper.rectTransform.rect.width * 0.5f;
            for (int i = 0; i < quarters.Length; i++)
            {
                if (quarters[i] == null) continue;
                float angle = (i * 90f - facing) * Mathf.Deg2Rad;
                quarters[i].anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius * quartersAt;
            }
            if (you != null) you.localRotation = Quaternion.Euler(0f, 0f, -Mathf.DeltaAngle(facing, player.Intent.AimYaw));
            MarkEnemies(at, turn, radius);
        }

        /// <summary>Red dots for the enemies round the player, turned with the compass. Only while fighting.</summary>
        void MarkEnemies(Vector3 at, float turn, float radius)
        {
            int count = 0;
            if (enemyTemplate != null && _fight > 0.01f)
            {
                float perMetre = radius / (_across * 0.5f);
                float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
                float edge = radius * 0.86f;
                foreach (Health health in Health.All)
                {
                    if (health.Team != Team.Enemies || health.IsDead) continue;
                    Vector3 away = health.transform.position - at;
                    var spot = new Vector2(away.x * cos - away.z * sin, away.x * sin + away.z * cos) * perMetre;
                    float far = spot.magnitude;
                    if (far > radius * dotReach) continue;
                    bool outside = far > edge;
                    if (outside) spot *= edge / far;

                    if (count == _dots.Count)
                    {
                        Image made = Instantiate(enemyTemplate, enemyTemplate.transform.parent);
                        made.transform.SetSiblingIndex(enemyTemplate.transform.GetSiblingIndex());
                        _dots.Add(made);
                    }
                    Image dot = _dots[count++];
                    dot.gameObject.SetActive(true);
                    dot.rectTransform.anchoredPosition = spot;
                    bool struck = _struckBy.TryGetValue(health, out float until) && Time.time < until;
                    float size = struck ? dotSize.y : dotSize.x;
                    if (outside) size *= 0.75f;
                    dot.rectTransform.sizeDelta = new Vector2(size, size);
                    Color colour = dot.color;
                    colour.a = _fight * (outside ? 0.6f : 1f);
                    dot.color = colour;
                }
            }
            for (int i = count; i < _dots.Count; i++) _dots[i].gameObject.SetActive(false);
        }
    }
}
