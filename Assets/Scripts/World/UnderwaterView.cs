using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AbyssalTide
{
    /// <summary>
    /// When the eye goes under the sea: the world sinks into blue-green fog, the picture sways with light rippling down
    /// from the surface (<c>Underwater.shader</c>, on a quad in front of the camera), and sounds go dull. All of it is
    /// put back the moment the eye comes up. Lives on its own object and follows whichever camera is the main one.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public sealed class UnderwaterView : MonoBehaviour
    {
        const float FogDensity = 0.07f;
        static readonly Color Water = new Color(0.04f, 0.22f, 0.25f);
        static readonly Color DeepWater = new Color(0.01f, 0.07f, 0.1f);

        static UnderwaterView s_one;

        /// <summary>Whether the main camera is under the sea right now.</summary>
        public static bool CameraUnder => s_one != null && s_one._under;

        Material _material;
        Renderer _quad;
        Camera _camera;
        AudioLowPassFilter _muffle;
        bool _under;
        float _savedDensity;
        Color _savedColor;
        bool _savedFog;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            if (s_one != null) return;
            var go = new GameObject("Underwater View");
            DontDestroyOnLoad(go);
            s_one = go.AddComponent<UnderwaterView>();
        }

        void Awake()
        {
            var source = Resources.Load<Material>("Fx/Underwater");
            if (source != null)
            {
                _material = new Material(source) { renderQueue = 2940 };
            }
        }

        void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != _camera) Follow(cam);
            OceanWaves sea = OceanWaves.Active;
            bool under = false;
            float depth = 0f;
            if (cam != null && sea != null && _material != null)
            {
                Vector3 eye = cam.transform.position;
                depth = sea.HeightAt(new Vector2(eye.x, eye.z)) - eye.y;
                under = depth > 0.05f && depth < 40f && !InsideHold(eye);
            }

            if (under != _under)
            {
                _under = under;
                if (under)
                {
                    _savedFog = RenderSettings.fog;
                    _savedDensity = RenderSettings.fogDensity;
                    _savedColor = RenderSettings.fogColor;
                }
                else
                {
                    RenderSettings.fog = _savedFog;
                    RenderSettings.fogDensity = _savedDensity;
                    RenderSettings.fogColor = _savedColor;
                }
                if (_quad != null) _quad.enabled = under;
                if (_muffle != null) _muffle.enabled = under;
            }
            if (!under) return;

            // Darker the deeper, and with the day: at night the sea is black.
            float shallow = Mathf.Exp(-depth / 8f);
            float day = RenderSettings.sun != null ? Mathf.Clamp01(RenderSettings.sun.intensity) : 1f;
            Color water = Color.Lerp(DeepWater, Water, shallow) * Mathf.Lerp(0.25f, 1f, day);
            RenderSettings.fog = true;
            RenderSettings.fogColor = water;
            RenderSettings.fogDensity = FogDensity;
            _material.SetColor("_Tint", Water * Mathf.Lerp(0.3f, 1f, day));
            _material.SetColor("_Deep", DeepWater * Mathf.Lerp(0.3f, 1f, day));
            _material.SetFloat("_Depth", depth);
            _material.SetFloat("_Flow", Time.time);
            if (_muffle != null) _muffle.cutoffFrequency = Mathf.Lerp(500f, 1400f, shallow);
        }

        void Follow(Camera cam)
        {
            _camera = cam;
            if (cam == null || _material == null) return;
            if (_quad == null)
            {
                var go = new GameObject("Underwater Screen");
                go.AddComponent<MeshFilter>().sharedMesh = ScreenQuad();
                _quad = go.AddComponent<MeshRenderer>();
                _quad.sharedMaterial = _material;
                _quad.shadowCastingMode = ShadowCastingMode.Off;
                _quad.receiveShadows = false;
            }
            _quad.transform.SetParent(cam.transform, false);
            _quad.transform.localPosition = new Vector3(0f, 0f, 1f);
            _quad.transform.localRotation = Quaternion.identity;
            _quad.enabled = _under;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.requiresColorOption = CameraOverrideOption.On;

            if (_muffle != null) Destroy(_muffle);
            var listener = cam.GetComponent<AudioListener>();
            if (listener != null)
            {
                _muffle = cam.gameObject.AddComponent<AudioLowPassFilter>();
                _muffle.cutoffFrequency = 900f;
                _muffle.enabled = _under;
            }
        }

        static bool InsideHold(Vector3 point)
        {
            foreach (ShipHold hold in ShipHold.All)
                if (hold.Contains(point)) return true;
            return false;
        }

        static Mesh s_quad;

        static Mesh ScreenQuad()
        {
            if (s_quad != null) return s_quad;
            s_quad = new Mesh { name = "Underwater Screen" };
            s_quad.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            s_quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            // Always on screen whatever the camera does: the shader puts it there, not the transform.
            s_quad.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            return s_quad;
        }

        void OnDestroy()
        {
            if (_under)
            {
                RenderSettings.fog = _savedFog;
                RenderSettings.fogDensity = _savedDensity;
                RenderSettings.fogColor = _savedColor;
            }
            if (_material != null) Destroy(_material);
        }
    }
}
