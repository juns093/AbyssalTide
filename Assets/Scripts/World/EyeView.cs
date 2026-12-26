using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AbyssalTide
{
    /// <summary>
    /// What the gunner's eye potion does to the view (<c>EyeStrain.shader</c>, on a quad in front of the camera, drawn
    /// after everything in the world and before the HUD, so the skills stay readable). While it works the edges
    /// close in a little and the middle stands out sharp; when it wears off the left eye gives out: the left edge
    /// goes dark and the left part of the view blurs, easing back over the last few seconds.
    /// </summary>
    [DefaultExecutionOrder(510)]
    public sealed class EyeView : MonoBehaviour
    {
        const float EaseBack = 4f, FlashTime = 0.45f;

        static EyeView s_one;

        Material _material;
        Renderer _quad;
        Camera _camera;
        float _focusStart, _focusUntil = float.NegativeInfinity, _blindStart, _blindUntil = float.NegativeInfinity;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Make()
        {
            if (s_one != null) return;
            var go = new GameObject("Eye View");
            DontDestroyOnLoad(go);
            s_one = go.AddComponent<EyeView>();
        }

        /// <summary>Sharp sight for this long, starting with a flash.</summary>
        public static void Focus(float seconds)
        {
            if (s_one == null) return;
            s_one._focusStart = Time.time;
            s_one._focusUntil = Time.time + seconds;
            s_one._blindUntil = float.NegativeInfinity;
        }

        /// <summary>The left eye dark and blurred for this long.</summary>
        public static void Blind(float seconds)
        {
            if (s_one == null) return;
            s_one._focusUntil = float.NegativeInfinity;
            s_one._blindStart = Time.time;
            s_one._blindUntil = Time.time + seconds;
        }

        public static void Clear()
        {
            if (s_one == null) return;
            s_one._focusUntil = s_one._blindUntil = float.NegativeInfinity;
        }

        void Awake()
        {
            Material source = Resources.Load<Material>("Fx/EyeStrain");
            Shader shader = Shader.Find("AbyssalTide/EyeStrain");
            if (source != null) _material = new Material(source);
            else if (shader != null) _material = new Material(shader);
            if (_material != null) _material.renderQueue = 3990;
        }

        void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != _camera) Follow(cam);
            if (_material == null || _quad == null) return;

            float now = Time.time;
            float focus = now < _focusUntil ? Mathf.Clamp01((now - _focusStart) / 0.25f) * Mathf.Clamp01((_focusUntil - now) / 0.6f) : 0f;
            float flash = now - _focusStart < FlashTime && now < _focusUntil ? 1f - (now - _focusStart) / FlashTime : 0f;
            // Comes on fast, stays, and eases back over the last few seconds.
            float blind = now < _blindUntil ? Mathf.Clamp01((now - _blindStart) / 0.35f) * Mathf.Clamp01((_blindUntil - now) / EaseBack) : 0f;
            bool on = focus > 0.001f || flash > 0.001f || blind > 0.001f;
            _quad.enabled = on;
            if (!on) return;
            _material.SetFloat("_Focus", focus);
            _material.SetFloat("_Flash", flash);
            _material.SetFloat("_Blind", blind);
            _material.SetFloat("_Clock", now);
        }

        void Follow(Camera cam)
        {
            _camera = cam;
            if (cam == null || _material == null) return;
            if (_quad == null)
            {
                var go = new GameObject("Eye Screen");
                go.AddComponent<MeshFilter>().sharedMesh = ScreenQuad();
                _quad = go.AddComponent<MeshRenderer>();
                _quad.sharedMaterial = _material;
                _quad.shadowCastingMode = ShadowCastingMode.Off;
                _quad.receiveShadows = false;
                _quad.enabled = false;
            }
            _quad.transform.SetParent(cam.transform, false);
            _quad.transform.localPosition = new Vector3(0f, 0f, 1f);
            _quad.transform.localRotation = Quaternion.identity;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null) data.requiresColorOption = CameraOverrideOption.On;
        }

        static Mesh s_mesh;

        static Mesh ScreenQuad()
        {
            if (s_mesh != null) return s_mesh;
            s_mesh = new Mesh { name = "Eye Screen" };
            s_mesh.vertices = new[] { new Vector3(-1, -1, 0), new Vector3(1, -1, 0), new Vector3(1, 1, 0), new Vector3(-1, 1, 0) };
            s_mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            // Always on screen whatever the camera does: the shader puts it there, not the transform.
            s_mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            return s_mesh;
        }

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}
