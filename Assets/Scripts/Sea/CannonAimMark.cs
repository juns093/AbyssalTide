using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// At the wheel, looking out over a side, a faint ring on the water shows where that side's balls would come down.
    /// It dims while those guns reload.
    /// </summary>
    public sealed class CannonAimMark : MonoBehaviour
    {
        const int Points = 40;
        const float Radius = 2.2f;

        [SerializeField] PlayerInputReader input;
        [SerializeField] Color ready = new Color(0.95f, 0.9f, 0.8f, 0.7f);
        [SerializeField] Color reloading = new Color(0.95f, 0.9f, 0.8f, 0.18f);

        LineRenderer _ring;

        void Awake()
        {
            var go = new GameObject("Cannon Aim");
            go.transform.SetParent(transform, false);
            _ring = go.AddComponent<LineRenderer>();
            _ring.loop = true;
            _ring.positionCount = Points;
            _ring.useWorldSpace = true;
            _ring.widthMultiplier = 0.25f;
            _ring.numCornerVertices = 2;
            _ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _ring.receiveShadows = false;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var material = Resources.Load<Material>("Fx/SoftParticle");
            _ring.sharedMaterial = material != null ? material : new Material(shader);
            _ring.enabled = false;
        }

        void LateUpdate()
        {
            Ship ship = Ship.Active;
            bool show = input != null && ship != null && input.AtHelm && Mathf.Abs(input.HelmLook) > 25f && !GameFlow.MenuOpen;
            ShipCannons guns = show ? ship.GetComponent<ShipCannons>() : null;
            int side = input != null && input.HelmLook > 0f ? 1 : -1;
            if (guns == null || !guns.Muzzle(side, input.CannonElevation, out Vector3 from, out Vector3 velocity) || !Land(from, velocity, out Vector3 at))
            {
                _ring.enabled = false;
                return;
            }
            _ring.enabled = true;
            Color color = guns.ReadyIn(side) > 0f ? reloading : ready;
            _ring.startColor = _ring.endColor = color;
            OceanWaves sea = OceanWaves.Active;
            for (int i = 0; i < Points; i++)
            {
                float a = i * Mathf.PI * 2f / Points;
                Vector3 p = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
                p.y = (sea != null ? sea.HeightAt(new Vector2(p.x, p.z)) : at.y) + 0.15f;
                _ring.SetPosition(i, p);
            }
        }

        /// <summary>Follows the ball down to the sea.</summary>
        static bool Land(Vector3 from, Vector3 velocity, out Vector3 at)
        {
            OceanWaves sea = OceanWaves.Active;
            float level = sea != null ? sea.Level : 0f;
            Vector3 p = from;
            for (int i = 0; i < 400; i++)
            {
                velocity += Vector3.down * (9.81f * 0.02f);
                p += velocity * 0.02f;
                if (p.y < level)
                {
                    at = p;
                    return true;
                }
            }
            at = p;
            return false;
        }
    }
}
