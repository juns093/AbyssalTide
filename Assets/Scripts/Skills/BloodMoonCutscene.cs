using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// The short film of the swordsman's second awakening, played while the world all but stands still.
    /// A red line splits the dark and a white flash opens it; the swordsman rushes from foe to foe eight times the way
    /// the E skill does, wild flowers opening along every rush; then back to the start, the sword goes into its sheath
    /// and the camera comes in close on the hand at the hilt (never the face) as it is drawn; and one great thick cut,
    /// with wild flowers opening one after another along its path, bursts over everything around.
    /// Runs on unscaled time, held while a menu is open; nothing in the world is touched except through the callbacks.
    /// </summary>
    public sealed class BloodMoonCutscene : MonoBehaviour
    {
        // The timeline, in seconds.
        const float FlashAt = 0.3f, DashAt = 0.38f, CutEvery = 0.27f, DashTime = 0.13f;
        const float GripAt = 2.8f, DrawHold = 1f, DrawPull = 0.6f;
        // The sword leaves the sheath (the hand reaches the hilt in 0.15 s, then rests), and the great cut follows.
        const float DrawnAt = GripAt + 0.15f + DrawHold, CutAt = DrawnAt + 0.45f;
        // The burst waits for the slow cut to let go, so the two do not fight for the eye.
        const float BurstAt = CutAt + CutSlowHold + 0.05f, BackAt = CutAt + 1.15f, EndAt = CutAt + 2f;
        const float SlowMotion = 0.03f;
        /// <summary>The world slows hard as the great cut lands, holds, then comes back up to speed.</summary>
        const float CutSlowHold = 0.42f, CutSlowRelease = 0.45f, CutSlowScale = 0.15f;
        // Deep, near pure red: black red in the shadow, blood red in the light.
        static readonly Color Red = new Color(0.5f, 0f, 0.015f);
        static readonly Color Blood = new Color(0.9f, 0.02f, 0.03f);

        static Sprite s_radial, s_crescent, s_stroke;

        PlayerCharacter _owner;
        BloodMoonSettings _settings;
        Action _dash, _cut, _burst, _done;
        Action<Vector3, Vector3> _strike;
        float _t;

        Canvas _canvas;
        Camera _camera;
        // The play camera and its look, for the great cut seen the usual way.
        ShoulderCamera _shoulder;
        PlayerInputReader _view;
        float _viewPitch = 10f, _playFieldOfView = 60f;
        Image _black, _tint, _flash, _radial, _top, _bottom;
        readonly List<(RectTransform Line, float At, float Angle)> _slashes = new List<(RectTransform, float, float)>();
        readonly List<Canvas> _hidden = new List<Canvas>();
        AudioSource _audio;

        GameObject _wave;
        Material _waveMaterial;
        // The picture bending and darkening with the great cut.
        Renderer _warp, _dark;
        Material _warpMaterial, _darkMaterial;
        Light _glint;
        Transform _leftHand;
        Vector3 _feet, _forward, _right, _middle;
        Quaternion _facing;
        Ship _aboard;
        HitStop _hitStop;
        Animator _animator;
        AnimatorUpdateMode _animatorMode;

        // The rushes: where each cut is made, the body's place, and the shake of the camera.
        readonly List<Vector3> _nodes = new List<Vector3>();
        readonly List<Health> _struck = new List<Health>();
        int _dashesStarted, _cutsDone;
        bool _drawn, _homeDash;
        Vector3 _body;
        float _shake;
        Image _bigCut;

        public static bool Playing { get; private set; }

        /// <param name="dash">The swordsman rushes now: play the E skill's motion.</param>
        /// <param name="strike">A rush from the first point to the second has cut: hurt whoever is on it.</param>
        /// <param name="cut">The swordsman should make the great cut now.</param>
        /// <param name="burst">The great cut bursts: deal the damage.</param>
        /// <param name="done">The game is back.</param>
        public static void Run(PlayerCharacter owner, BloodMoonSettings settings, Action dash, Action<Vector3, Vector3> strike,
            Action cut, Action burst, Action done)
        {
            var scene = new GameObject("Blood Moon").AddComponent<BloodMoonCutscene>();
            scene._owner = owner;
            scene._settings = settings;
            scene._dash = dash;
            scene._strike = strike;
            scene._cut = cut;
            scene._burst = burst;
            scene._done = done;
        }

        void Start()
        {
            Playing = true;
            _feet = _owner.transform.position;
            _forward = Vector3.ProjectOnPlane(_owner.transform.forward, Vector3.up).normalized;
            if (_forward.sqrMagnitude < 0.5f) _forward = Vector3.forward;
            _right = Vector3.Cross(Vector3.up, _forward);
            _facing = _owner.transform.rotation;
            _body = _feet;
            if (Physics.Raycast(_feet + Vector3.up * 0.5f, Vector3.down, out RaycastHit under, 3f, ~0, QueryTriggerInteraction.Ignore))
                _aboard = under.collider.GetComponentInParent<Ship>();
            if (_owner.Visual != null)
            {
                _owner.Visual.Hold(HeldWeapon.Main);
                _owner.Visual.NoteFight(instant: true);
            }
            PlanCuts();

            // The swordsman moves on real time while the world is all but stopped.
            _hitStop = _owner.GetComponentInChildren<HitStop>();
            if (_hitStop != null) _hitStop.Unscaled = true;
            _animator = _owner.GetComponentInChildren<Animator>();
            if (_animator != null)
            {
                _animatorMode = _animator.updateMode;
                _animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                try { _leftHand = HumanoidBones.Find(_animator, "LeftHand"); }
                catch (MissingReferenceException) { _leftHand = null; }
            }

            _audio = gameObject.AddComponent<AudioSource>();
            _audio.spatialBlend = 0f;
            _audio.ignoreListenerPause = true;

            BuildCamera();
            BuildScreen();
            BuildWorld();
            BuildWarp();
            StartCoroutine(Play());
        }

        Vector3 GripHand => _leftHand != null ? _leftHand.position : _feet + Vector3.up * 1.1f - _right * 0.3f;

        // ---------------------------------------------------------------- building

        void BuildCamera()
        {
            Camera main = Camera.main;
            if (main != null)
            {
                _shoulder = main.GetComponentInParent<ShoulderCamera>();
                _playFieldOfView = main.fieldOfView;
            }
            _view = _owner.GetComponent<PlayerInputReader>();
            if (_view == null) _view = FindFirstObjectByType<PlayerInputReader>();
            if (_shoulder == null) _shoulder = FindFirstObjectByType<ShoulderCamera>();
            // The usual look, kept a little above level so the cut sweeps across the middle of the view.
            if (_view != null) _viewPitch = Mathf.Clamp(_view.Pitch, 4f, 16f);
            _camera = new GameObject("Blood Moon Camera").AddComponent<Camera>();
            _camera.transform.SetParent(transform, false);
            if (main != null)
            {
                _camera.CopyFrom(main);
                _camera.depth = main.depth + 5f;
                var from = main.GetComponent<UniversalAdditionalCameraData>();
                var to = _camera.GetUniversalAdditionalCameraData();
                to.renderPostProcessing = true;
                if (from != null)
                {
                    to.antialiasing = from.antialiasing;
                    to.volumeLayerMask = from.volumeLayerMask;
                }
            }
            _camera.nearClipPlane = 0.05f;
            _camera.farClipPlane = 1500f;
            _camera.enabled = false;
        }

        void BuildScreen()
        {
            // Every other overlay steps aside, the HUD included.
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.isRootCanvas && canvas.enabled && canvas.renderMode == RenderMode.ScreenSpaceOverlay && canvas.sortingOrder < 590)
                {
                    canvas.enabled = false;
                    _hidden.Add(canvas);
                }

            _canvas = UiKit.Screen("Blood Moon Screen", 590, transform);
            Transform root = _canvas.transform;

            _tint = Full("Tint", root, Red, 0f);
            _black = Full("Black", root, Color.black, 0f);

            // The red line that splits the dark at the start, one quick brush stroke at each rush, and one as the
            // sword leaves the sheath.
            var times = new List<float> { 0.1f };
            var angles = new List<float> { -8f };
            for (int i = 0; i < _nodes.Count; i++)
            {
                times.Add(ArriveAt(i));
                angles.Add(UnityEngine.Random.Range(-60f, 60f));
            }
            times.Add(DrawnAt);
            angles.Add(14f);
            for (int i = 0; i < times.Count; i++)
            {
                bool thin = i == 0 || i == times.Count - 1;
                Image line = UiKit.Box("Slash", root, thin ? new Color(0.85f, 0.02f, 0.04f, 1f) : new Color(0.7f, 0.02f, 0.04f, 1f), false);
                line.raycastTarget = false;
                line.sprite = Stroke;
                line.type = Image.Type.Filled;
                line.fillMethod = Image.FillMethod.Horizontal;
                UiKit.Place(line.rectTransform, new Vector2(0.5f, 0.5f), thin ? Vector2.zero : new Vector2(UnityEngine.Random.Range(-200f, 200f), UnityEngine.Random.Range(-120f, 120f)), new Vector2(2400f, thin ? 26f : UnityEngine.Random.Range(30f, 46f)));
                line.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angles[i]);
                line.enabled = false;
                _slashes.Add((line.rectTransform, times[i], angles[i]));
            }

            // The great cut: one thick curved stroke of black red with a blood red heart, across the whole screen.
            _bigCut = UiKit.Box("Great Cut", root, Color.white, false);
            _bigCut.type = Image.Type.Filled;
            _bigCut.fillMethod = Image.FillMethod.Horizontal;
            _bigCut.sprite = Crescent;
            _bigCut.raycastTarget = false;
            UiKit.Place(_bigCut.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -30f), new Vector2(2700f, 1150f));
            _bigCut.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -20f);
            _bigCut.enabled = false;
            _radial = Full("Radial", root, new Color(0.85f, 0.0f, 0.03f, 0f), 0f);
            _radial.sprite = Radial;
            _radial.rectTransform.anchorMin = _radial.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _radial.rectTransform.sizeDelta = new Vector2(2400f, 2400f);
            _flash = Full("Flash", root, new Color(1f, 0.92f, 0.9f), 0f);

            _top = Full("Top", root, Color.black, 1f);
            _bottom = Full("Bottom", root, Color.black, 1f);
            foreach (Image bar in new[] { _top, _bottom })
            {
                RectTransform rect = bar.rectTransform;
                bool top = bar == _top;
                rect.anchorMin = new Vector2(0f, top ? 1f : 0f);
                rect.anchorMax = new Vector2(1f, top ? 1f : 0f);
                rect.pivot = new Vector2(0.5f, top ? 1f : 0f);
                rect.sizeDelta = new Vector2(0f, 0f);
                rect.anchoredPosition = Vector2.zero;
            }
        }

        static Image Full(string name, Transform parent, Color colour, float alpha)
        {
            Image image = UiKit.Box(name, parent, new Color(colour.r, colour.g, colour.b, alpha), false);
            UiKit.Fill(image.rectTransform);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Streaks shooting out from the middle, clear at the centre.</summary>
        static Sprite Radial
        {
            get
            {
                if (s_radial != null) return s_radial;
                const int size = 512;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float streak = Mathf.PerlinNoise(Mathf.Cos(a) * 9f + 20f, Mathf.Sin(a) * 9f + 20f);
                    streak = Mathf.Pow(Mathf.Clamp01((streak - 0.35f) * 2.2f), 2.2f);
                    float alpha = streak * Mathf.SmoothStep(0.08f, 0.45f, r) * (1f - Mathf.SmoothStep(0.85f, 1f, r));
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
                texture.SetPixels32(pixels);
                texture.Apply();
                s_radial = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
                return s_radial;
            }
        }

        /// <summary>
        /// One dry-brush stroke of ink: drawn along u, with a ragged edge, bristle streaks running its length, gaps where
        /// the brush ran dry towards the tail, and the curve and thickness given.
        /// </summary>
        static Texture2D Brush(int w, int h, float bow, float thickness, float seed, Color wet, Color dry)
        {
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                // Pressed hard near the start, lifting off at the tail.
                float press = Mathf.Pow(Mathf.Sin(Mathf.Pow(u, 0.7f) * Mathf.PI), 0.9f);
                float centre = 0.5f - bow * 0.5f + bow * Mathf.Sin(u * Mathf.PI);
                float edge = (Mathf.PerlinNoise(u * 38f + seed, seed * 3f) - 0.5f) * 0.35f + (Mathf.PerlinNoise(u * 140f + seed, 7f) - 0.5f) * 0.12f;
                float half = thickness * 0.5f * press * (1f + edge);
                float across = (v - centre) / Mathf.Max(0.0001f, half);
                if (Mathf.Abs(across) > 1f) { pixels[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                // Bristle streaks along the stroke, more of them dry towards the tail.
                float bristle = Mathf.PerlinNoise(across * 9f + seed, u * 3f + seed);
                float dryness = Mathf.SmoothStep(0.35f, 1f, u);
                float ink = Mathf.Clamp01((bristle - dryness * 0.55f) * 3f);
                float a = ink * Mathf.Clamp01((1f - Mathf.Abs(across)) * 5f);
                Color c = Color.Lerp(wet, dry, Mathf.Abs(across) * 0.8f + dryness * 0.2f);
                pixels[y * w + x] = new Color(c.r, c.g, c.b, a);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }

        /// <summary>The great cut: one wide, thick curved stroke, blood red at the heart and black red at the edges.</summary>
        static Sprite Crescent
        {
            get
            {
                if (s_crescent != null) return s_crescent;
                Texture2D texture = Brush(1024, 320, 0.3f, 0.6f, 11.3f, new Color(0.62f, 0f, 0.02f), new Color(0.07f, 0f, 0.004f));
                s_crescent = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                return s_crescent;
            }
        }

        /// <summary>A straight quick stroke for each rush, tinted by the image.</summary>
        static Sprite Stroke
        {
            get
            {
                if (s_stroke != null) return s_stroke;
                Texture2D texture = Brush(1024, 64, 0.04f, 0.8f, 4.7f, Color.white, new Color(0.55f, 0.55f, 0.55f));
                s_stroke = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
                return s_stroke;
            }
        }

        void BuildWorld()
        {
            // A red light at the hilt that flares as the sword comes out.
            _glint = new GameObject("Glint").AddComponent<Light>();
            _glint.transform.SetParent(transform, false);
            _glint.type = LightType.Point;
            _glint.color = new Color(1f, 0.08f, 0.06f);
            _glint.range = 1.8f;
            _glint.intensity = 0f;
            _glint.shadows = LightShadows.None;

            GameObject wave = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            wave.name = "Wave";
            Destroy(wave.GetComponent<Collider>());
            wave.transform.SetParent(transform, true);
            var renderer = wave.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _waveMaterial = _settings.Glow != null ? new Material(_settings.Glow) : null;
            if (_waveMaterial != null)
            {
                renderer.sharedMaterial = _waveMaterial;
                _waveMaterial.SetColor("_RimColor", new Color(6f, 0.2f, 0.15f));
                _waveMaterial.SetColor("_FillColor", new Color(0.3f, 0.005f, 0.015f));
            }
            _wave = wave;
            _wave.SetActive(false);
        }

        // ---------------------------------------------------------------- the rushes

        float DashStart(int i) => DashAt + i * CutEvery;
        float ArriveAt(int i) => DashStart(i) + DashTime;

        /// <summary>
        /// The places to cut. With foes about, every rush goes for one of them, the nearest not yet cut, and on through
        /// and out the other side, round them all again when each has had one; the last rush always goes through the
        /// boss when there is one. With nobody about the rushes cross a star round the swordsman.
        /// </summary>
        void PlanCuts()
        {
            int count = Mathf.Clamp(_settings.Cuts, 1, 12);
            var foes = new List<Health>();
            foreach (Collider collider in Physics.OverlapSphere(_feet, _settings.Radius * 1.25f, ~0, QueryTriggerInteraction.Ignore))
            {
                Health health = collider.GetComponentInParent<Health>();
                if (health == null || health == _owner.Health || health.IsDead || health.Team == _owner.Health.Team || foes.Contains(health)) continue;
                foes.Add(health);
            }
            _middle = _feet;
            if (foes.Count > 0) ChaseFoes(foes, count);
            else CrossStar(count);
            _middle /= count + 1;
        }

        static bool IsBoss(Health foe)
        {
            var enemy = foe.GetComponent<MeleeEnemy>();
            return enemy != null && enemy.IsBoss;
        }

        void ChaseFoes(List<Health> foes, int count)
        {
            Health boss = null;
            foreach (Health foe in foes)
                if (IsBoss(foe) && (boss == null || foe.Max > boss.Max)) boss = foe;
            var waiting = new List<Health>();
            Vector3 from = _feet;
            for (int i = 0; i < count; i++)
            {
                Health target;
                if (i == count - 1 && boss != null) target = boss;
                else
                {
                    if (waiting.Count == 0) waiting.AddRange(foes);
                    // The boss waits for the last rush when there is anyone else to cut first.
                    if (boss != null && waiting.Count > 1) waiting.Remove(boss);
                    target = waiting[0];
                    foreach (Health foe in waiting)
                        if ((foe.transform.position - from).sqrMagnitude < (target.transform.position - from).sqrMagnitude) target = foe;
                    waiting.Remove(target);
                }
                // Through the foe and out the other side, the way the rush goes; a big one takes a longer stride.
                Vector3 to = target.transform.position - from;
                to.y = 0f;
                Vector3 through = to.sqrMagnitude > 0.25f ? to.normalized : _forward;
                float beyond = 1.6f * Mathf.Max(1f, target.transform.lossyScale.x);
                Vector3 at = Reachable(from, target.transform.position + through * beyond);
                _nodes.Add(at);
                _struck.Add(target);
                _middle += at;
                from = at;
            }
        }

        void CrossStar(int count)
        {
            var spots = new List<Vector3>();
            const float radius = 6.5f;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count + 0.3f;
                spots.Add(_feet + (_forward * Mathf.Cos(angle) + _right * Mathf.Sin(angle)) * radius);
            }
            // Round the circle by angle, then every third: the rushes cross over the middle.
            int step = count % 3 != 0 ? 3 : count % 2 != 0 ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                Vector3 at = Reachable(i == 0 ? _feet : _nodes[i - 1], spots[(i * step) % count]);
                _nodes.Add(at);
                _struck.Add(null);
                _middle += at;
            }
        }

        /// <summary>As far towards a place as the rush can go without going through a wall, standing on the ground there.</summary>
        Vector3 Reachable(Vector3 from, Vector3 at)
        {
            Vector3 chest = Vector3.up * 1f;
            Vector3 path = at - from;
            path.y = 0f;
            if (path.sqrMagnitude > 0.01f && Physics.SphereCast(from + chest, 0.4f, path.normalized, out RaycastHit wall, path.magnitude, ~0, QueryTriggerInteraction.Ignore) &&
                wall.collider.GetComponentInParent<Health>() == null)
                at = from + path.normalized * Mathf.Max(0.5f, wall.distance - 0.3f);
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 7f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<Health>() == null)
                at.y = hit.point.y;
            else at.y = _feet.y;
            return at;
        }

        float Angle(Vector3 at)
        {
            Vector3 to = at - _feet;
            return Mathf.Atan2(Vector3.Dot(to, _right), Vector3.Dot(to, _forward));
        }

        /// <summary>Rush from cut to cut along the ground, the E skill's way, and back to the start at the end.</summary>
        void Dance()
        {
            if (_t < DashAt || _t >= GripAt) return;
            int count = _nodes.Count;
            while (_dashesStarted < count && _t >= DashStart(_dashesStarted))
            {
                _dashesStarted++;
                _dash?.Invoke();
            }
            float home = DashStart(count);
            if (!_homeDash && _t >= home)
            {
                _homeDash = true;
                _dash?.Invoke();
            }

            if (_t >= home)
            {
                float k = Mathf.Clamp01((_t - home) / DashTime);
                Vector3 last = _nodes[count - 1];
                Place(Vector3.Lerp(last, _feet, 1f - (1f - k) * (1f - k)), k < 1f ? _feet - last : _forward);
            }
            else
            {
                int i = Mathf.Min(count - 1, Mathf.FloorToInt((_t - DashAt) / CutEvery));
                float k = Mathf.Clamp01((_t - DashStart(i)) / DashTime);
                Vector3 from = i == 0 ? _feet : _nodes[i - 1], to = _nodes[i];
                // Quick off the mark, sliding to a stop.
                Place(Vector3.Lerp(from, to, 1f - (1f - k) * (1f - k)), to - from);
            }
            while (_cutsDone < count && _t >= ArriveAt(_cutsDone)) Cut(_cutsDone++);
        }

        void Place(Vector3 body, Vector3 heading)
        {
            heading.y = 0f;
            Quaternion facing = heading.sqrMagnitude > 0.01f ? Quaternion.LookRotation(heading) : _facing;
            _body = body;
            _owner.Motor.Teleport(body, facing);
        }

        /// <summary>One rush has cut: the slash, the streak behind, a spark on whoever is there, and wild flowers along the way.</summary>
        void Cut(int i)
        {
            Vector3 at = _nodes[i], from = i == 0 ? _feet : _nodes[i - 1];
            Vector3 path = at - from;
            path.y = 0f;
            if (path.sqrMagnitude < 0.01f) path = _forward;
            Quaternion along = Quaternion.LookRotation(path.normalized);
            Effect(_settings.Flower, at, Spin(), 3.3f * FlowerLook);
            // More flowers along the line of the rush.
            Effect(_settings.Flower, Vector3.Lerp(from, at, 0.35f), Spin(), 2.3f * FlowerLook);
            Effect(_settings.Flower, Vector3.Lerp(from, at, 0.7f), Spin(), 2.7f * FlowerLook);
            Effect(_settings.Slash, at + Vector3.up * 1.1f, along * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(-70f, 70f)), 3.5f);
            if (_settings.Streak != null)
            {
                GameObject streak = Effect(_settings.Streak, (from + at) * 0.5f + Vector3.up * 1f, Quaternion.LookRotation(at - from + Vector3.up * 0.001f), 1f);
                if (streak != null) streak.transform.localScale = new Vector3(1.4f, 1.4f, (at - from).magnitude + 2f);
            }
            Health foe = _struck[i];
            if (foe != null) Effect(_settings.Spark, foe.transform.position + Vector3.up * 1f, along, 1.4f);
            _strike?.Invoke(from, at);
            _shake = 1.15f;
            Sound(_settings.Cut, 0.45f, UnityEngine.Random.Range(1.15f, 1.45f));
        }

        /// <summary>The wild flowers a little smaller than they were, so the slashes stand out.</summary>
        const float FlowerLook = 0.8f;

        static Quaternion Spin() => Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);

        /// <param name="slowed">Plays in game time, so it slows with the world instead of running on through it.</param>
        static GameObject Effect(GameObject prefab, Vector3 at, Quaternion rotation, float size, bool slowed = false)
        {
            if (prefab == null) return null;
            GameObject effect = Instantiate(prefab, at, rotation);
            effect.transform.localScale = Vector3.one * size;
            if (!slowed) TimedEffect.RunUnscaled(effect);
            return effect;
        }

        // ---------------------------------------------------------------- the great cut

        /// <summary>Thick black red slashes sweeping round in front: only the cut, no flowers along it.</summary>
        void GreatCut()
        {
            Vector3 chest = _feet + Vector3.up * 1.2f + _forward * 1.5f;
            Quaternion facing = Quaternion.LookRotation(_forward);
            // Several slashes one over another make the cut thick; kept in front, clear of the camera behind.
            // Big and in game time: the world slows as it lands, so the cut hangs in the air a moment before it goes.
            Effect(_settings.Slash, chest + _forward * 0.8f, facing * Quaternion.Euler(0f, 0f, -18f), 8.5f, slowed: true);
            Effect(_settings.Slash, chest + _forward * 0.8f + Vector3.up * 0.3f, facing * Quaternion.Euler(0f, 0f, -11f), 10f, slowed: true);
            Effect(_settings.Slash, chest + _forward * 0.8f - Vector3.up * 0.3f, facing * Quaternion.Euler(0f, 0f, -25f), 7.2f, slowed: true);
            Effect(_settings.Slash, chest + _forward * 1.5f, facing * Quaternion.Euler(0f, 0f, -16f), 12f, slowed: true);
            if (_settings.Streak != null)
            {
                GameObject streak = Effect(_settings.Streak, chest + _forward * 4f, Quaternion.LookRotation(_right), 1f, slowed: true);
                if (streak != null) streak.transform.localScale = new Vector3(3.4f, 3.4f, 20f);
            }
        }

        // ---------------------------------------------------------------- playing

        IEnumerator Play()
        {
            bool grip = false, cut = false, burst = false, back = false;
            Sound(_settings.Rise, 0.9f, 0.85f);
            while (_t < EndAt)
            {
                bool held = GameFlow.MenuOpen;
                if (!held)
                {
                    _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                    Time.timeScale = _t < CutAt ? SlowMotion : CutSlow();
                }
                if (_hitStop != null) _hitStop.Unscaled = !held;

                Dance();
                if (!grip && _t >= GripAt)
                {
                    grip = true;
                    Place(_feet, _forward);
                    // Into the sheath, the hand on the hilt, then out.
                    if (_owner.Visual != null) _owner.Visual.DrawSlowly(DrawHold, DrawPull);
                }
                if (!_drawn && _t >= DrawnAt)
                {
                    _drawn = true;
                    _shake = 1f;
                    Sound(_settings.Cut, 0.6f, 1.6f);
                }
                if (!cut && _t >= CutAt)
                {
                    cut = true;
                    _owner.Motor.Teleport(_feet, _facing, _aboard);
                    Sound(_settings.Cut, 1f, 0.7f);
                    _cut?.Invoke();
                    // The play view comes back facing the cut, so it carries on from it without a jump.
                    if (_view != null) _view.Face(_facing.eulerAngles.y, _viewPitch);
                    GreatCut();
                    _shake = 0f;
                }
                if (!burst && _t >= BurstAt)
                {
                    burst = true;
                    Burst();
                }
                if (!back && _t >= BackAt)
                {
                    back = true;
                    _camera.enabled = false;
                }

                Shoot();
                Draw();
                DrawWarp();
                yield return null;
            }
            Finish();
        }

        float CutSlow()
        {
            float since = _t - CutAt;
            if (since < CutSlowHold) return CutSlowScale;
            return Mathf.Lerp(CutSlowScale, 1f, Mathf.SmoothStep(0f, 1f, (since - CutSlowHold) / CutSlowRelease));
        }

        void Burst()
        {
            Sound(_settings.Boom, 1f, 0.7f);
            Sound(_settings.Boom, 0.8f, 0.5f);
            // No smoke and nothing over the screen: after the cut only the cut is seen.
            _burst?.Invoke();
        }

        /// <summary>Where the camera is for each part.</summary>
        void Shoot()
        {
            if (_t >= BackAt) return;
            _camera.enabled = _t >= FlashAt;
            if (!_camera.enabled) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _shake = Mathf.MoveTowards(_shake, 0f, dt * 3.2f);
            // A low tremble while the hand waits on the hilt, growing until the sword comes out.
            if (_t >= GripAt && _t < DrawnAt) _shake = Mathf.Max(_shake, Mathf.InverseLerp(GripAt, DrawnAt, _t) * 0.45f);
            Vector3 jolt = UnityEngine.Random.insideUnitSphere * (_shake * _shake * 0.5f);
            float tremble = _shake * _shake * 2.2f;

            if (_t < GripAt)
            {
                // High and wide, slowly circling the middle of the rushes, following the body: every flower in sight.
                float k = Mathf.InverseLerp(FlashAt, GripAt, _t);
                Vector3 round = Quaternion.Euler(0f, Mathf.Lerp(-30f, 35f, k), 0f) * -_forward;
                Vector3 look = Vector3.Lerp(_middle, _body, 0.45f) + Vector3.up * 0.8f;
                Vector3 from = look + round * Mathf.Lerp(9.5f, 8f, k) + Vector3.up * Mathf.Lerp(5f, 4f, k);
                Aim(Clear(look, from) + jolt, look, 55f);
                Tremble(tremble);
            }
            else if (_t < CutAt)
            {
                // Close on the hand at the hilt, from behind the shoulder so the face stays out: it rests, then pulls.
                float k = Mathf.InverseLerp(GripAt, CutAt, _t);
                Vector3 hand = GripHand;
                Vector3 side = -_right * 0.6f - _forward * 0.8f + Vector3.up * 0.3f;
                Vector3 from = hand + side.normalized * Mathf.Lerp(1.6f, 1.15f, Mathf.SmoothStep(0f, 1f, k));
                Aim(Clear(hand, from) + jolt * 0.15f, hand + _forward * 0.2f, 44f);
                _camera.transform.rotation *= Quaternion.Euler(0f, 0f, Mathf.Lerp(-4f, 6f, k));
                Tremble(tremble * 0.7f);
            }
            else if (_shoulder != null)
            {
                // The usual play view over the shoulder, as if the player cut it themself, swaying with the cut.
                Pose view = _shoulder.ViewFor(_facing.eulerAngles.y, _viewPitch);
                CutSway(dt, out Vector3 sway, out Quaternion turn);
                _camera.transform.SetPositionAndRotation(view.position + sway, view.rotation * turn);
                _camera.fieldOfView = _playFieldOfView;
            }
            else
            {
                // High behind: the great cut and the flowers opening all along it.
                float k = Mathf.InverseLerp(CutAt, BackAt, _t);
                Vector3 look = _feet + _forward * 3.5f + Vector3.up * 0.5f;
                Vector3 from = _feet - _forward * Mathf.Lerp(7.5f, 9f, k) + Vector3.up * Mathf.Lerp(4.5f, 5.5f, k) + _right * 1.2f;
                Aim(Clear(look, from) + jolt, look, 62f);
                Tremble(tremble);
            }
        }

        /// <summary>The quick shake as the slow lets go, in real seconds.</summary>
        const float SnapFor = 0.22f;
        float _swayClock, _snapClock;

        /// <summary>
        /// The shake of the great cut. Through the slow, a heavy sway that grows and grows; the moment time comes back,
        /// a short quick shake, and it is still.
        /// </summary>
        void CutSway(float dt, out Vector3 sway, out Quaternion turn)
        {
            float since = _t - CutAt, slowFor = CutSlowHold + CutSlowRelease;
            Vector3 right = _camera.transform.right, up = _camera.transform.up;
            if (since < slowFor)
            {
                // Swells from a tremor to a big slow roll, swinging only a couple of times a second.
                float grow = Mathf.SmoothStep(0.15f, 1f, since / slowFor);
                _swayClock += dt * 2.4f;
                float Slow(float seed) => (Mathf.PerlinNoise(_swayClock, seed) - 0.5f) * 2f;
                sway = (right * Slow(3.1f) + up * Slow(7.7f)) * 0.22f * grow;
                turn = Quaternion.Euler(Slow(11.3f) * 3f * grow, Slow(17.9f) * 3f * grow, Slow(23.5f) * 6f * grow);
                return;
            }
            float snap = 1f - (since - slowFor) / SnapFor;
            if (snap <= 0f)
            {
                sway = Vector3.zero;
                turn = Quaternion.identity;
                return;
            }
            // A sharp little rattle that dies in a moment.
            _snapClock += dt * 30f;
            float Fast(float seed) => (Mathf.PerlinNoise(_snapClock, seed) - 0.5f) * 2f;
            float k = snap * snap;
            sway = (right * Fast(41.3f) + up * Fast(47.9f)) * 0.12f * k;
            turn = Quaternion.Euler(Fast(53.1f) * 2.2f * k, Fast(59.7f) * 2.2f * k, Fast(61.3f) * 2.5f * k);
        }

        /// <summary>The camera shakes in its turn as well as its place, this many degrees at most.</summary>
        void Tremble(float degrees)
        {
            if (degrees <= 0.01f) return;
            _camera.transform.rotation *= Quaternion.Euler(UnityEngine.Random.Range(-1f, 1f) * degrees,
                UnityEngine.Random.Range(-1f, 1f) * degrees, UnityEngine.Random.Range(-1f, 1f) * degrees * 0.6f);
        }

        /// <summary>The camera place, brought in short of any wall or roof between it and what it looks at.</summary>
        static Vector3 Clear(Vector3 look, Vector3 want)
        {
            Vector3 way = want - look;
            float length = way.magnitude;
            if (length < 0.01f) return want;
            float free = length;
            foreach (RaycastHit hit in Physics.SphereCastAll(look, 0.3f, way / length, length, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.distance <= 0f || hit.collider.GetComponentInParent<Health>() != null) continue;
                if (hit.collider is CharacterController) continue;
                free = Mathf.Min(free, hit.distance - 0.15f);
            }
            return look + way / length * Mathf.Max(0.6f, free);
        }

        void Aim(Vector3 from, Vector3 at, float fieldOfView)
        {
            _camera.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from, Vector3.up));
            _camera.fieldOfView = fieldOfView;
        }

        /// <summary>The overlays, the glint and the wave for this moment.</summary>
        void Draw()
        {
            bool grip = _t >= GripAt && _t < CutAt;

            // Letterbox in at the start, out at the end.
            float bars = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.3f, _t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BackAt, EndAt, _t)));
            _top.rectTransform.sizeDelta = _bottom.rectTransform.sizeDelta = new Vector2(0f, 120f * bars);

            // Black at the start, split by the red line; lighter for the rushes, deeper round the hand at the hilt.
            float black = _t < FlashAt ? Mathf.InverseLerp(0f, 0.08f, _t)
                : _t < GripAt ? 0.3f
                : _t < CutAt ? 0.3f
                : 0f;
            // Each shot opens from black, the way a film cuts.
            if (_t >= GripAt && _t < GripAt + 0.1f) black = Mathf.Max(black, 1f - (_t - GripAt) / 0.1f);
            SetAlpha(_black, black);

            float tint = _t < GripAt ? 0.22f
                : _t < CutAt ? 0.18f
                : 0f;
            SetAlpha(_tint, tint);

            foreach (var slash in _slashes)
            {
                float k = (_t - slash.At) / 0.16f;
                Image image = slash.Line.GetComponent<Image>();
                image.enabled = k >= 0f && k < 1f;
                if (!image.enabled) continue;
                // Dragged across like a brush, then it thins and dries away.
                image.fillAmount = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, k * 2.5f));
                slash.Line.localScale = new Vector3(1f, 1f - k * 0.5f, 1f);
                SetAlpha(image, 1f - k);
            }

            // A red glint at the hilt: faint while the hand rests, flaring as the blade comes out.
            if (grip)
            {
                _glint.transform.position = GripHand + (_camera.transform.position - GripHand).normalized * 0.25f;
                float rest = Mathf.InverseLerp(GripAt, DrawnAt, _t);
                float flare = _t >= DrawnAt ? 1f - Mathf.InverseLerp(DrawnAt, CutAt, _t) : 0f;
                _glint.intensity = Mathf.Lerp(0.6f, 1.5f, rest) + flare * 3f;
            }
            else _glint.intensity = 0f;

            if (_wave.activeSelf)
            {
                float k = Mathf.InverseLerp(BurstAt, BurstAt + 0.7f, _t);
                float reach = _settings.Radius * 2f * Mathf.Sqrt(k);
                _wave.transform.localScale = new Vector3(reach, Mathf.Lerp(0.2f, 0.6f, k), reach);
                if (_waveMaterial != null) _waveMaterial.SetFloat("_Progress", Mathf.Lerp(0.15f, 1f, k));
                if (k >= 1f) _wave.SetActive(false);
            }

            // The great cut: drawn across the screen in a tenth of a second, then it widens and fades.
            float draw = Mathf.InverseLerp(CutAt, CutAt + 0.1f, _t), fade = Mathf.InverseLerp(CutAt + 0.15f, BackAt + 0.25f, _t);
            bool great = false; // The brush stroke over the screen bent the picture: the cut is shown in the world only.
            _bigCut.enabled = great;
            if (great)
            {
                float ease = 1f - (1f - draw) * (1f - draw);
                _bigCut.fillAmount = ease;
                _bigCut.rectTransform.localScale = new Vector3(1f, 1f + fade * 0.25f, 1f);
                SetAlpha(_bigCut, 0.92f * (1f - fade * fade));
            }

            // The flashes: white to open, a little as the blade leaves the sheath, and with the great cut.
            float open = _t < FlashAt ? 0f : 1f - Mathf.InverseLerp(FlashAt, FlashAt + 0.18f, _t);
            float flash = _t < DrawnAt ? open * 0.5f : 0f;
            SetAlpha(_flash, flash);
            float spread = Mathf.InverseLerp(BurstAt, BurstAt + 0.6f, _t);
            _radial.enabled = false;
            _radial.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.4f, 2.6f, Mathf.Sqrt(spread));
            SetAlpha(_radial, 1f - spread * spread);
        }

        static void SetAlpha(Graphic graphic, float alpha)
        {
            Color c = graphic.color;
            c.a = Mathf.Clamp01(alpha);
            graphic.color = c;
        }

        void Sound(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;
            var source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            source.pitch = pitch;
            source.volume = volume; // The listener already carries the volume setting.
            source.ignoreListenerPause = true;
            source.clip = clip;
            SoundStart.Play(source);
        }

        void Finish()
        {
            if (_t < CutAt) _owner.Motor.Teleport(_feet, _facing, _aboard);
            Action done = _done;
            _done = null;
            Destroy(gameObject);
            done?.Invoke();
        }

        void OnDestroy()
        {
            Playing = false;
            if (!GameFlow.MenuOpen) Time.timeScale = 1f;
            if (_hitStop != null) _hitStop.Unscaled = false;
            if (_animator != null) _animator.updateMode = _animatorMode;
            foreach (Canvas canvas in _hidden)
                if (canvas != null) canvas.enabled = true;
            _hidden.Clear();
            if (_waveMaterial != null) Destroy(_waveMaterial);
            if (_warpMaterial != null) Destroy(_warpMaterial);
            if (_darkMaterial != null) Destroy(_darkMaterial);
        }

        // ---------------------------------------------------------------- the bend and the dark

        static Mesh s_screenQuad;

        /// <summary>A quad whose corners the shader puts on the corners of the screen; its bounds are huge so it is never culled.</summary>
        static Mesh ScreenQuad
        {
            get
            {
                if (s_screenQuad != null) return s_screenQuad;
                s_screenQuad = new Mesh { name = "Screen quad" };
                s_screenQuad.vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(-1f, 1f, 0f), new Vector3(1f, 1f, 0f) };
                s_screenQuad.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                s_screenQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
                return s_screenQuad;
            }
        }

        void BuildWarp()
        {
            Material source = Resources.Load<Material>("Fx/CutWarp");
            if (source == null) return;
            // The bend first, before the sea and the effects: it can only move what is solid.
            _warpMaterial = new Material(source) { renderQueue = 2940 };
            _warpMaterial.SetFloat("_DarkPass", 0f);
            _warpMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            _warpMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            // The dark after the sea and before the slashes, so they burn bright in it.
            _darkMaterial = new Material(source) { renderQueue = 2995 };
            _darkMaterial.SetFloat("_DarkPass", 1f);
            _darkMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.DstColor);
            _darkMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            _warp = ScreenLayer("Cut Warp", _warpMaterial);
            _dark = ScreenLayer("Cut Dark", _darkMaterial);
            // Only the film camera draws them: they are in front of it and nowhere near the play camera.
            _camera.GetUniversalAdditionalCameraData().requiresColorOption = CameraOverrideOption.On;
        }

        Renderer ScreenLayer(string name, Material material)
        {
            var layer = new GameObject(name);
            layer.transform.SetParent(_camera.transform, false);
            layer.transform.localPosition = Vector3.forward * 1f;
            layer.AddComponent<MeshFilter>().sharedMesh = ScreenQuad;
            var renderer = layer.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return renderer;
        }

        /// <summary>Real seconds the ripple takes to run out, and the dark lasts round the cut.</summary>
        const float WarpFor = 0.75f, DarkIn = 0.06f;

        void DrawWarp()
        {
            if (_warp == null) return;
            float since = _t - CutAt;
            bool on = _camera.enabled && since >= 0f && _t < BackAt;
            float progress = Mathf.Clamp01(since / WarpFor);
            _warp.enabled = on && progress < 1f;
            if (_warp.enabled)
            {
                // Bursts open on the cut, then runs out as a ripple and settles.
                _warpMaterial.SetFloat("_Progress", 1f - (1f - progress) * (1f - progress));
                _warpMaterial.SetFloat("_Strength", 1.3f * (1f - progress * progress));
                _warpMaterial.SetFloat("_Flow", _t * 1.7f);
            }
            // Darkens in a blink as the cut lands, holds through the slow, and lifts before play comes back.
            float dark = Mathf.InverseLerp(0f, DarkIn, since) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CutSlowHold, BackAt - CutAt, since)));
            _dark.enabled = on && dark > 0.001f;
            if (_dark.enabled) _darkMaterial.SetFloat("_Dark", 0.72f * dark);
        }
    }
}
