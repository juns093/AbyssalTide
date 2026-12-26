using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The time of day. The sun crosses the sky from six to six, then the moon (the same light, cold and dim) takes its
    /// place; light, sky, fog and ambient follow. The scene as built is the look of the day. Sleeping in a hammock or a
    /// bed skips on to the evening if it is day and to the morning if it is night. The hour is kept in the save.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class WorldClock : MonoBehaviour
    {
        const string SaveKey = "clock:hour";
        public const float Dawn = 6f, Dusk = 18f;

        [SerializeField] Light sun;
        [Range(0f, 24f)]
        [SerializeField] float hour = 9f;
        [Tooltip("Real minutes a whole day and night takes.")]
        [SerializeField] float minutesPerDay = 24f;
        [Tooltip("Highest the sun and the moon climb, in degrees.")]
        [SerializeField] float sunHeight = 58f, moonHeight = 38f;
        [Tooltip("Where they rise, as a compass heading.")]
        [SerializeField] float riseHeading = -32f;
        [Tooltip("Hours slept are skipped to these.")]
        [SerializeField] float wakeMorning = 7f, wakeEvening = 20.5f;

        [Header("Night")]
        [SerializeField] Color moonColor = new Color(0.55f, 0.66f, 0.95f);
        [SerializeField] float moonIntensity = 0.45f;
        [SerializeField] Color nightSky = new Color(0.14f, 0.17f, 0.28f), nightEquator = new Color(0.1f, 0.11f, 0.18f), nightGround = new Color(0.06f, 0.06f, 0.09f);
        [SerializeField] Color nightFog = new Color(0.06f, 0.07f, 0.11f);
        [SerializeField] Color nightZenith = new Color(0.01f, 0.015f, 0.05f), nightHorizon = new Color(0.07f, 0.08f, 0.15f);
        [SerializeField] Color nightGlow = new Color(0.5f, 0.6f, 0.9f), nightCloudLit = new Color(0.25f, 0.3f, 0.45f), nightCloudShade = new Color(0.03f, 0.04f, 0.08f);
        [Header("Sunrise and sunset")]
        [SerializeField] Color lowSun = new Color(1f, 0.55f, 0.32f);
        [SerializeField] Color lowSky = new Color(0.62f, 0.36f, 0.3f);

        static readonly int s_zenith = Shader.PropertyToID("_Zenith"), s_horizon = Shader.PropertyToID("_Horizon"),
            s_glow = Shader.PropertyToID("_SunGlow"), s_cloudLit = Shader.PropertyToID("_CloudLit"), s_cloudShade = Shader.PropertyToID("_CloudShade");

        Color _dayLight, _daySky, _dayEquator, _dayGround, _dayFog, _dayZenith, _dayHorizon, _dayGlow, _dayCloudLit, _dayCloudShade;
        float _dayIntensity;
        Material _skyAsset, _sky;

        public static WorldClock Instance { get; private set; }
        /// <summary>0 to 24.</summary>
        public float Hour => hour;
        public bool IsDay => hour >= Dawn && hour < Dusk;
        /// <summary>1 in full day, 0 at night, in between at dawn and dusk.</summary>
        public float Daylight { get; private set; } = 1f;

        void Awake()
        {
            Instance = this;
            if (sun == null) sun = RenderSettings.sun;
            if (sun != null)
            {
                _dayLight = sun.color;
                _dayIntensity = sun.intensity;
            }
            _daySky = RenderSettings.ambientSkyColor;
            _dayEquator = RenderSettings.ambientEquatorColor;
            _dayGround = RenderSettings.ambientGroundColor;
            _dayFog = RenderSettings.fogColor;
            _skyAsset = RenderSettings.skybox;
            if (_skyAsset != null && _skyAsset.HasProperty(s_zenith))
            {
                // A copy, so the material asset is never changed by playing.
                _sky = new Material(_skyAsset) { name = _skyAsset.name + " (Clock)" };
                RenderSettings.skybox = _sky;
                _dayZenith = _sky.GetColor(s_zenith);
                _dayHorizon = _sky.GetColor(s_horizon);
                _dayGlow = _sky.GetColor(s_glow);
                _dayCloudLit = _sky.GetColor(s_cloudLit);
                _dayCloudShade = _sky.GetColor(s_cloudShade);
            }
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

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_sky != null)
            {
                if (RenderSettings.skybox == _sky) RenderSettings.skybox = _skyAsset;
                Destroy(_sky);
            }
            // The scene keeps its daytime look when play stops.
            if (sun != null)
            {
                sun.color = _dayLight;
                sun.intensity = _dayIntensity;
            }
            RenderSettings.ambientSkyColor = _daySky;
            RenderSettings.ambientEquatorColor = _dayEquator;
            RenderSettings.ambientGroundColor = _dayGround;
            RenderSettings.fogColor = _dayFog;
        }

        void OnSaving(SaveData data) => data.SetNumber(SaveKey, hour);

        void OnLoaded(SaveData data)
        {
            hour = Mathf.Repeat(data.Number(SaveKey, hour), 24f);
            Apply();
        }

        /// <summary>Sleeping: day turns to evening, night to morning.</summary>
        public void SleepThrough()
        {
            hour = IsDay ? wakeEvening : wakeMorning;
            Apply();
        }

        public void SetHour(float value)
        {
            hour = Mathf.Repeat(value, 24f);
            Apply();
        }

        void Update()
        {
            if (!GameFlow.MenuOpen && minutesPerDay > 0f) hour = Mathf.Repeat(hour + Time.deltaTime * 24f / (minutesPerDay * 60f), 24f);
            Apply();
        }

        void Apply()
        {
            // A dungeon has its own dark and the blood moon its own red: the sky waits till they are over.
            if (DungeonRunner.Instance != null && DungeonRunner.Instance.IsInside) return;
            if (BloodMoonCutscene.Playing) return;

            // How high the sun is: below the horizon at night.
            float sunArc = (hour - Dawn) / (Dusk - Dawn);
            float sunUp = Mathf.Sin(sunArc * Mathf.PI) * sunHeight;
            Daylight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-7f, 10f, sunUp));
            // Sunrise and sunset colour, strongest with the sun on the horizon.
            float low = Mathf.Clamp01(1f - Mathf.Abs(sunUp) / 16f) * Mathf.Clamp01((sunUp + 10f) / 10f);

            if (sun != null)
            {
                bool day = sunUp > 0f;
                float arc = day ? sunArc : Mathf.Repeat(hour - Dusk, 24f) / (24f - (Dusk - Dawn));
                float up = Mathf.Sin(Mathf.Clamp01(arc) * Mathf.PI) * (day ? sunHeight : moonHeight);
                // Swapping sun for moon happens with both on the horizon, where the light has faded out.
                float fade = Mathf.Clamp01(up / 5f);
                sun.transform.rotation = Quaternion.Euler(Mathf.Max(up, 2f), riseHeading + Mathf.Clamp01(arc) * 180f, 0f);
                Color dayColor = Color.Lerp(_dayLight, lowSun, low);
                sun.color = day ? dayColor : moonColor;
                sun.intensity = (day ? Mathf.Lerp(_dayIntensity * 0.6f, _dayIntensity, Daylight) : moonIntensity) * fade;
            }

            float d = Daylight;
            RenderSettings.ambientSkyColor = Color.Lerp(nightSky, Color.Lerp(_daySky, lowSky, low * 0.5f), d);
            RenderSettings.ambientEquatorColor = Color.Lerp(nightEquator, Color.Lerp(_dayEquator, lowSky, low * 0.6f), d);
            RenderSettings.ambientGroundColor = Color.Lerp(nightGround, _dayGround, d);
            RenderSettings.fogColor = Color.Lerp(nightFog, Color.Lerp(_dayFog, lowSky * 0.5f, low * 0.5f), d);
            if (_sky != null)
            {
                _sky.SetColor(s_zenith, Color.Lerp(nightZenith, _dayZenith, d));
                _sky.SetColor(s_horizon, Color.Lerp(nightHorizon, Color.Lerp(_dayHorizon, lowSky, low), d));
                _sky.SetColor(s_glow, Color.Lerp(nightGlow, Color.Lerp(_dayGlow, lowSun * 1.6f, low), d));
                _sky.SetColor(s_cloudLit, Color.Lerp(nightCloudLit, Color.Lerp(_dayCloudLit, lowSun, low * 0.6f), d));
                _sky.SetColor(s_cloudShade, Color.Lerp(nightCloudShade, _dayCloudShade, d));
            }
        }
    }
}
