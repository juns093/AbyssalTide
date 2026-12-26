using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// At the wheel and below deck the camera sits in the eyes: there is no room behind one in a hold. At the wheel it
    /// moves there from the shoulder and turns with the ship; going below it changes while the screen is dark. Only
    /// the arms are drawn, reaching for the wheel or holding the weapons.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(58)] // After ShoulderCamera and CameraFeel, before MapView.
    public sealed class HelmView : MonoBehaviour
    {
        const float BlendTime = 0.45f, BodyVanishes = 0.6f;

        [SerializeField] PlayerCharacter player;
        [SerializeField] PlayerInputReader input;
        [SerializeField] HoldPassage passage;
        [SerializeField] float eyeHeight = 1.78f;
        [Tooltip("Below deck, where the beams are low.")]
        [SerializeField] float holdEyeHeight = 1.66f;
        [Tooltip("Metres the eyes sit in front of the middle of the body.")]
        [SerializeField] float eyeForward = -0.04f;
        [SerializeField] float fieldOfView = 64f;
        [Tooltip("The same below deck.")]
        [SerializeField] float holdEyeForward = 0.1f, holdFieldOfView = 70f;
        [Tooltip("Behind a cannon, high enough to see the shot fly over the rail.")]
        [SerializeField] float gunEyeHeight = 2f;
        [Tooltip("Looking down bends the neck: metres the eyes go forward and down with it, so one looks past the own shoulders.")]
        [SerializeField] Vector2 lookDownShift = new Vector2(0.16f, 0.05f);

        Camera _camera;
        float _share;
        bool _inHold, _atGun;

        void Awake() => _camera = GetComponent<Camera>();

        void LateUpdate()
        {
            Ship ship = Ship.Active;
            bool atHelm = ship != null && ship.Helmsman == player;
            // Behind a gun the eyes sight along its barrel, low over the breech.
            bool atGun = input.Manning != null;
            // Keeps what it was while fading out.
            if (atHelm || atGun || passage.Inside != null) _inHold = !atHelm && !atGun;
            if (atGun || atHelm) _atGun = atGun;
            bool inEyes = atHelm || atGun || passage.Inside != null;
            _share = passage.IsDark ? (inEyes ? 1f : 0f) : Mathf.MoveTowards(_share, inEyes ? 1f : 0f, Time.deltaTime / BlendTime);
            float t = Mathf.SmoothStep(0f, 1f, _share);
            FirstPersonBody.Ask(this, player.gameObject, t > BodyVanishes ? OwnBody.Arms : OwnBody.Whole);
            if (t <= 0f) return;

            float yaw = atHelm ? ship.Heading + input.HelmLook : input.Yaw;
            Quaternion look = Quaternion.Euler(input.Pitch, yaw, 0f);
            float down = Mathf.InverseLerp(15f, 60f, input.Pitch);
            float height = _inHold ? holdEyeHeight : _atGun ? gunEyeHeight : eyeHeight;
            Vector3 eye = player.transform.position + Vector3.up * (height - lookDownShift.y * down)
                + player.transform.forward * (_inHold ? holdEyeForward : eyeForward)
                + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (lookDownShift.x * down);
            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, eye, t), Quaternion.Slerp(transform.rotation, look, t));
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, _inHold ? holdFieldOfView : fieldOfView, t);
        }
    }
}
