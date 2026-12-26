using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The captain of a pirate ship: closes on the player's ship, turns to bring a broadside to bear, fires, and once
    /// alongside sends a boarding party over to fight, hack holes and rob the hold. Sunk, it leaves floating barrels
    /// of loot; left far behind, it gives up.
    /// </summary>
    [RequireComponent(typeof(Ship), typeof(ShipHull), typeof(ShipCannons))]
    public sealed class PirateShip : MonoBehaviour
    {
        const float GiveUpRange = 650f;

        GameObject[] _crew;
        GameObject _barrel;
        int _boarders;
        Ship _ship;
        ShipHull _hull;
        ShipCannons _guns;
        int _side = 1;
        float _nextSideSwap, _boardAfter;
        [SerializeField] float speedScale = 1.2f;
        bool _boarded, _leaving;

        public Ship Ship => _ship;
        public static PirateShip Current { get; private set; }

        public void Setup(GameObject[] crew, int boarders, GameObject barrel)
        {
            _crew = crew;
            _boarders = boarders;
            _barrel = barrel;
        }

        void Awake()
        {
            _ship = GetComponent<Ship>();
            _hull = GetComponent<ShipHull>();
            _guns = GetComponent<ShipCannons>();
            _hull.Sunk += OnSunk;
            _side = Random.value < 0.5f ? -1 : 1;
            _boardAfter = Time.time + 25f;
            _hull.SpeedBonus = speedScale;
            Current = this;
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
        }

        /// <summary>A few hands stay aboard and fight whoever climbs onto their deck.</summary>
        void Start()
        {
            if (_crew == null || _crew.Length == 0) return;
            Physics.SyncTransforms();
            int guards = _ship.HalfLength > 10f ? 3 : 2;
            for (int i = 0; i < guards; i++)
            {
                float x = Random.Range(-0.3f, 0.3f) * _ship.HalfBeam, z = Mathf.Lerp(-0.35f, 0.35f, (i + 0.5f) / guards) * _ship.HalfLength;
                if (!_ship.TryDeckPoint(x, z, out Vector3 spot)) continue;
                GameObject made = Instantiate(_crew[Random.Range(0, _crew.Length)], spot + Vector3.up * 0.1f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (made.TryGetComponent(out CharacterMotor motor)) motor.Teleport(spot + Vector3.up * 0.1f, made.transform.rotation, _ship);
                if (made.TryGetComponent(out MeleeEnemy hand)) hand.Guard(_ship);
            }
        }

        void OnSunk()
        {
            ItemDefinition gold = ItemDatabase.Gold, balls = ItemDatabase.Cannonball, planks = ItemDatabase.Plank;
            int barrels = Random.Range(2, 4);
            for (int i = 0; i < barrels; i++)
            {
                Vector3 at = transform.position + new Vector3(Random.Range(-6f, 6f), 0f, Random.Range(-6f, 6f));
                if (OceanWaves.Active != null) at.y = OceanWaves.Active.HeightAt(new Vector2(at.x, at.z));
                LootBag bag = LootBag.Drop(at, _barrel, 1f, true);
                if (gold != null) bag.Contents.Add(gold, Random.Range(20, 70));
                if (i == 0 && balls != null) bag.Contents.Add(balls, Random.Range(8, 20));
                if (i == 1 && planks != null) bag.Contents.Add(planks, Random.Range(3, 8));
            }
            Destroy(gameObject);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _hull.IsSinking) return;
            Ship target = Ship.Active;
            PlayerCharacter player = PlayerCharacter.Local;
            if (target == null || player == null)
            {
                _ship.Steer(0f, -1f);
                return;
            }
            Vector3 from = transform.position;
            // A ship back in harbour, or one that went down, is left alone: the pirates sail off and are gone.
            if (target.IsMoored || _leaving)
            {
                _leaving = true;
                Vector3 away = from - target.transform.position;
                _ship.Steer(Mathf.Clamp(Mathf.DeltaAngle(_ship.Heading, Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg) / 20f, -1f, 1f), 1f);
                if (away.sqrMagnitude > 380f * 380f) Destroy(gameObject);
                return;
            }
            Vector3 to = target.transform.position - from;
            to.y = 0f;
            float distance = to.magnitude;
            if ((player.transform.position - from).sqrMagnitude > GiveUpRange * GiveUpRange)
            {
                Destroy(gameObject);
                return;
            }

            // Circles the target with it on one side, closing in on a curve: the guns on that side bear the whole
            // way round. Once it may board it draws in until the hulls nearly touch.
            float radius = (_boarded || !CanBoard(target) || Time.time < _boardAfter ? 45f : 7f) + target.HalfBeam + _ship.HalfBeam;
            if (Time.time > _nextSideSwap && distance > 140f)
            {
                _side = Vector3.Dot(transform.right, to) > 0f ? 1 : -1;
                _nextSideSwap = Time.time + 15f;
            }
            float bearingTo = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float closing = Mathf.Clamp((distance - radius) * 1.6f, -50f, 75f);
            float want = bearingTo - _side * (90f - closing);
            float turn = Mathf.Clamp(Mathf.DeltaAngle(_ship.Heading, want) / 20f, -1f, 1f);
            _ship.Steer(turn, 1f);

            Broadside(target, to, distance);
            if (!_boarded && CanBoard(target) && Time.time > _boardAfter && distance < target.HalfLength + _ship.HalfLength + 6f
                && SideGap(target) < 11f) Board(target);
        }

        bool CanBoard(Ship target) => _crew != null && _crew.Length > 0 && _boarders > 0 && !target.IsMoored;

        /// <summary>How far apart the two hulls are, side to side.</summary>
        float SideGap(Ship target)
        {
            Vector3 local = target.transform.InverseTransformPoint(transform.position);
            return Mathf.Max(0f, Mathf.Abs(local.x) - target.HalfBeam - _ship.HalfBeam);
        }

        void Broadside(Ship target, Vector3 to, float distance)
        {
            if (distance < 12f || distance > 150f) return;
            float bearing = Mathf.DeltaAngle(_ship.Heading, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
            int side = bearing > 0f ? 1 : -1;
            if (Mathf.Abs(Mathf.Abs(bearing) - 90f) > 22f) return;
            float lift = Mathf.Clamp01(9.81f * distance / (_guns.MuzzleSpeed * _guns.MuzzleSpeed));
            float elevation = 0.5f * Mathf.Asin(lift) * Mathf.Rad2Deg + Random.Range(-1.2f, 1.6f);
            _guns.Broadside(side, elevation, null, Team.Enemies);
        }

        void Board(Ship target)
        {
            _boarded = true;
            SeaFx.Sound("Boarding", target.transform.position, 1f, 120f);
            bool hasChest = target.GetComponentInChildren<StorageChest>() != null;
            for (int i = 0; i < _boarders; i++)
            {
                float x = Random.Range(-0.35f, 0.35f) * target.HalfBeam, z = Random.Range(-0.4f, 0.3f) * target.HalfLength;
                if (!target.TryDeckPoint(x, z, out Vector3 spot)) continue;
                GameObject made = Instantiate(_crew[Random.Range(0, _crew.Length)], spot + Vector3.up * 0.1f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                if (made.TryGetComponent(out CharacterMotor motor)) motor.Teleport(spot + Vector3.up * 0.1f, made.transform.rotation, target);
                var raider = made.GetComponent<MeleeEnemy>();
                RaidRole job = i == 0 ? RaidRole.Fighter : i == 1 ? RaidRole.Wrecker : hasChest && i == 2 ? RaidRole.Looter : RaidRole.Fighter;
                if (raider != null) raider.Board(target, job);
            }
        }
    }
}
