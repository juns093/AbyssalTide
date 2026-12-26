using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Swimming alongside a ship, F climbs up its side and over the rail: the screen does not go dark, one is simply on
    /// deck at the nearest place along that side.
    /// </summary>
    [RequireComponent(typeof(Ship))]
    public sealed class ShipBoarding : Interactable
    {
        static readonly RaycastHit[] s_hits = new RaycastHit[16];

        [Tooltip("How far from the hull one can still reach it.")]
        [SerializeField] float sideReach = 3.2f;

        Ship _ship;
        Vector3 _point;

        public override PromptKind Prompt => PromptKind.Climb;
        public override Vector3 Point => _point;
        protected override bool PointFollows => true;

        void Awake()
        {
            _ship = GetComponent<Ship>();
            reach = sideReach + 0.5f;
        }

        public override bool CanUse(PlayerCharacter player)
        {
            // Pirate ships too: one can swim over and climb aboard to fight their crew.
            if (!player.Motor.IsSwimming) return false;
            // The nearest point of the hull's outline, at the swimmer's height.
            Vector3 local = transform.InverseTransformPoint(player.transform.position);
            float x = Mathf.Clamp(local.x, -_ship.HalfBeam, _ship.HalfBeam), z = Mathf.Clamp(local.z, -_ship.HalfLength * 0.8f, _ship.HalfLength * 0.8f);
            if (Mathf.Abs(local.x) < _ship.HalfBeam && Mathf.Abs(local.z) < _ship.HalfLength) x = Mathf.Sign(local.x) * _ship.HalfBeam;
            Vector3 onHull = transform.TransformPoint(new Vector3(x, 0f, z));
            _point = new Vector3(onHull.x, player.transform.position.y, onHull.z);
            return (_point - player.transform.position).sqrMagnitude < sideReach * sideReach;
        }

        public override void Use(PlayerCharacter player)
        {
            Vector3 local = transform.InverseTransformPoint(player.transform.position);
            float side = Mathf.Sign(local.x == 0f ? 1f : local.x);
            float z = Mathf.Clamp(local.z, -_ship.HalfLength * 0.6f, _ship.HalfLength * 0.6f);
            // Find the deck just inside the rail, from above.
            for (float inward = 1.4f; inward < _ship.HalfBeam; inward += 0.6f)
            {
                Vector3 above = transform.TransformPoint(new Vector3(side * (_ship.HalfBeam - inward), 12f, z));
                int count = Physics.RaycastNonAlloc(above, Vector3.down, s_hits, 20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                float best = float.MinValue;
                for (int i = 0; i < count; i++)
                    if (s_hits[i].collider.transform.IsChildOf(transform) && s_hits[i].point.y > best && s_hits[i].normal.y > 0.7f) best = s_hits[i].point.y;
                if (best == float.MinValue) continue;
                Vector3 deck = new Vector3(above.x, best + 0.1f, above.z);
                player.Motor.Teleport(deck, Quaternion.LookRotation(transform.TransformDirection(new Vector3(-side, 0f, 0f))), _ship);
                return;
            }
            if (_ship.TryGetRescue(out Vector3 place, out Quaternion facing))
                player.Motor.Teleport(place, facing, _ship);
        }
    }
}
