using UnityEngine;
using UnityEngine.Rendering;

namespace AbyssalTide
{
    /// <summary>While the map is out, the camera moves from the shoulder into the character's eyes and the world behind the map blurs.</summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(60)] // After ShoulderCamera and CameraFeel, whose view it starts from, and after MapScreen.
    public sealed class MapView : MonoBehaviour
    {
        // Part of the way at which the body is too close to be drawn.
        const float BodyVanishes = 0.6f;

        [SerializeField] PlayerCharacter player;
        [SerializeField] MapScreen map;
        [SerializeField] Volume blur;
        [SerializeField] Vector3 eyes = new Vector3(0f, 1.52f, 0.14f);
        [Tooltip("Degrees the view looks down.")]
        [SerializeField] float lookDown = 30f;
        [SerializeField] float fieldOfView = 50f;

        Camera _camera;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            blur.enabled = false;
        }

        void LateUpdate()
        {
            float t = Mathf.SmoothStep(0f, 1f, map.ViewShare);
            blur.enabled = t > 0f;
            blur.weight = t;
            ShowBody(t < BodyVanishes);
            if (t <= 0f) return;

            Quaternion turn = Quaternion.Euler(0f, player.Intent.AimYaw, 0f);
            transform.SetPositionAndRotation(
                Vector3.Lerp(transform.position, player.transform.position + turn * eyes, t),
                Quaternion.Slerp(transform.rotation, turn * Quaternion.Euler(lookDown, 0f, 0f), t));
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, fieldOfView, t);
        }

        void ShowBody(bool show) => FirstPersonBody.Ask(this, player.gameObject, show ? OwnBody.Whole : OwnBody.Nothing);
    }
}
