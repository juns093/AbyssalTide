using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Out at sea, away from the villages, a pirate ship now and then comes over the horizon after the player's ship.
    /// It is a copy of one of the ships in the scene, darkened, with its holds, beds and chests taken out.
    /// </summary>
    public sealed class SeaEncounters : MonoBehaviour
    {
        [Tooltip("Ships to copy for pirates.")]
        [SerializeField] Ship[] hulls;
        [SerializeField] GameObject[] crew;
        [SerializeField] GameObject barrel;
        [SerializeField] Color sailColor = new Color(0.16f, 0.13f, 0.13f);
        [SerializeField] float firstAfter = 120f;
        [SerializeField] Vector2 every = new Vector2(180f, 320f);
        [Tooltip("No pirates this close to a dock.")]
        [SerializeField] float harbourCalm = 260f;
        [SerializeField] float spawnDistance = 300f;

        float _next;

        void Start() => _next = Time.time + firstAfter;

        void Update()
        {
            if (Time.time < _next || PirateShip.Current != null || GameFlow.MenuOpen) return;
            Ship target = Ship.Active;
            PlayerCharacter player = PlayerCharacter.Local;
            if (target == null || player == null || target.IsMoored || target.AnchorDown || player.Health.IsDead) return;
            if (NearHarbour(target.transform.position)) return;
            _next = Time.time + Random.Range(every.x, every.y);
            Spawn(target);
        }

        bool NearHarbour(Vector3 at)
        {
            foreach (Berth dock in Berth.All)
                if ((dock.transform.position - at).sqrMagnitude < harbourCalm * harbourCalm) return true;
            return false;
        }

        /// <summary>Sends one now, behind the target and off to one side.</summary>
        public PirateShip Spawn(Ship target)
        {
            if (hulls == null || hulls.Length == 0) return null;
            Ship template = hulls[Random.Range(0, hulls.Length)];
            float angle = target.Heading + 180f + Random.Range(-70f, 70f);
            Vector3 at = target.transform.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * spawnDistance;
            if (OverLand(at)) at = target.transform.position + Quaternion.Euler(0f, angle + 180f, 0f) * Vector3.forward * spawnDistance;
            if (OverLand(at)) return null;

            // Copied while switched off, so nothing on it wakes up before it is stripped.
            var hold = new GameObject("Pirate (making)");
            hold.SetActive(false);
            GameObject copy = Instantiate(template.gameObject, hold.transform);
            // The player no longer sails some of the hulls, which are kept switched off in the harbour.
            copy.SetActive(true);
            copy.name = "Pirate " + template.name;
            Strip(copy);
            Darken(copy);
            var ship = copy.GetComponent<Ship>();
            ship.IsPirate = true;
            ship.Autopilot = true;
            ship.MinDrive = 0.45f;
            var guns = copy.GetComponent<ShipCannons>();
            if (guns != null) guns.SetFire(9f, 30f);
            var captain = copy.AddComponent<PirateShip>();
            captain.Setup(crew, template.HalfLength > 10f ? 4 : 3, barrel);
            copy.transform.SetParent(transform.parent, true);
            Destroy(hold);
            ship.Restore(at, Mathf.Atan2(target.transform.position.x - at.x, target.transform.position.z - at.z) * Mathf.Rad2Deg, false);
            ship.GetUnderWay(1f);
            return captain;
        }

        static bool OverLand(Vector3 at)
        {
            float sea = OceanWaves.Active != null ? OceanWaves.Active.Level : 0f;
            return Physics.SphereCast(at + Vector3.up * 80f, 12f, Vector3.down, out RaycastHit hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && hit.point.y > sea - 4f;
        }

        static void Strip(GameObject copy)
        {
            foreach (var part in copy.GetComponentsInChildren<ShipHold>(true)) DestroyImmediate(part);
            // Its chests, beds and hatches go; climbing up its side stays, so the player can board it.
            foreach (var part in copy.GetComponentsInChildren<Interactable>(true))
                if (!(part is ShipBoarding)) DestroyImmediate(part);
            foreach (Transform child in copy.GetComponentsInChildren<Transform>(true))
                if (child != null && child != copy.transform && child.name.StartsWith("Cannon ")) DestroyImmediate(child.gameObject);
        }

        void Darken(GameObject copy)
        {
            foreach (Sail sail in copy.GetComponentsInChildren<Sail>(true))
                foreach (Renderer cloth in sail.GetComponentsInChildren<Renderer>(true))
                {
                    var block = new MaterialPropertyBlock();
                    cloth.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", sailColor);
                    block.SetColor("_Color", sailColor);
                    cloth.SetPropertyBlock(block);
                }
        }
    }
}
