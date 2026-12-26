using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A ship sailed from its wheel: the sails are set or furled, the rudder turns it, the anchor holds it. The anchor
    /// is let go and weighed by someone standing at it in the bow. The ship rides the waves, stops when it runs
    /// aground, and when it is anchored close to its berth, or alongside any village's dock, it is warped in and the
    /// gangway goes out again.
    /// </summary>
    [DefaultExecutionOrder(-90)] // After the input has been read, before anyone walks on the deck.
    public sealed class Ship : MonoBehaviour
    {
        static readonly RaycastHit[] s_hits = new RaycastHit[16];
        static readonly List<Ship> s_all = new List<Ship>();
        static Ship s_active;
        static int s_pickedFrame = -1;

        [Header("Parts")]
        [SerializeField] Sail[] sails;
        [Tooltip("Where the helmsman stands, facing the bow.")]
        [SerializeField] Transform helmStand;
        [Tooltip("The wheel, turned about its own forward axis as the rudder goes over.")]
        [SerializeField] Transform wheel;
        [Tooltip("Degrees the wheel turns with the rudder hard over.")]
        [SerializeField] float wheelTurn = 20f;
        [Tooltip("Handles on the wheel the helmsman's hands hold; they turn with it.")]
        [SerializeField] Transform leftGrip, rightGrip;
        [Tooltip("Where the anchor is let go and weighed, on deck by the bow.")]
        [SerializeField] Transform anchorPost;
        [Tooltip("How close someone must stand to the wheel or the anchor post to work it.")]
        [SerializeField] float reach = 2.2f;
        [SerializeField] Transform anchor;
        [Tooltip("Where the chain leaves the hull.")]
        [SerializeField] Transform hawse;
        [Tooltip("A thin piece stretched from the hawse to the anchor; hidden when a rope is drawn instead.")]
        [SerializeField] Transform chain;
        [Tooltip("The anchor's rope from the hawse down to the ring (Rope shader). Left empty, the stiff piece is shown.")]
        [SerializeField] Material cableRope;
        [SerializeField] float cableRadius = 0.035f;
        [Tooltip("The plank to the dock, only out while moored.")]
        [SerializeField] GameObject gangway;

        [Header("Hull")]
        [Tooltip("Metres from the middle to the bow and to the stern, along the waterline.")]
        [SerializeField] float halfLength = 13f;
        [SerializeField] float halfBeam = 4.5f;
        [Tooltip("How deep the keel goes below the water.")]
        [SerializeField] float draft = 2.6f;

        [Header("Handling")]
        [Tooltip("Metres per second with every sail set.")]
        [SerializeField] float topSpeed = 9f;
        [SerializeField] float acceleration = 0.9f;
        [Tooltip("Degrees per second at full speed with the wheel hard over.")]
        [SerializeField] float turnRate = 22f;
        [Tooltip("Share of the turning left when the ship barely moves.")]
        [SerializeField] float slowTurn = 0.3f;
        [Tooltip("Share of the sails set or furled per second while the key is held.")]
        [SerializeField] float sailRate = 0.45f;
        [SerializeField] float anchorDropTime = 2f;
        [SerializeField] float anchorRaiseTime = 3.5f;
        [Tooltip("How far down the anchor hangs when it is out, below the hawse.")]
        [SerializeField] float anchorDepth = 9f;
        [Tooltip("Degrees the ship leans over in a hard turn at full speed.")]
        [SerializeField] float heel = 2f;

        [Header("Berth")]
        [Tooltip("Anchoring this close to the berth brings the ship back alongside.")]
        [SerializeField] float berthReach = 16f;
        [Tooltip("How much of the swell a moored ship still rides.")]
        [SerializeField] float mooredSwell = 0.2f;

        Vector3 _berth, _anchorRaised, _home, _gangwayFoot;
        Quaternion _wheelRest;
        float _homeYaw, _berthYaw, _restHeight, _heading, _speed, _rudder, _wheel, _sailInput, _sailLevel, _anchorOut = 1f;
        float _pitch, _roll, _heave;
        bool _berthChosen = true;

        /// <summary>Whoever the ships are judged from: the player. Set by the player's input.</summary>
        public static Transform Watcher { get; set; }

        /// <summary>The ship being steered, or else the one the watcher stands on or is nearest to.</summary>
        public static Ship Active
        {
            get
            {
                if (s_pickedFrame != Time.frameCount || s_active == null) Pick();
                return s_active;
            }
        }

        public static IReadOnlyList<Ship> All => s_all;

        public static Ship Find(string shipName)
        {
            foreach (Ship ship in s_all)
                if (ship.name == shipName) return ship;
            return null;
        }

        /// <summary>Sailed by pirates, never by the player: it is left out of everything the player's ship does.</summary>
        public bool IsPirate { get; set; }
        /// <summary>Steered by code that calls <see cref="Steer"/> every frame, with nobody at the wheel.</summary>
        public bool Autopilot { get; set; }
        /// <summary>Multiplies the speed, such as when the hull is holed and takes water.</summary>
        public float SpeedScale { get; set; } = 1f;
        /// <summary>The least share of the wind the sails always get, whatever the heading: pirates are never becalmed.</summary>
        public float MinDrive { get; set; }
        public float TopSpeed => topSpeed;
        public float HalfLength => halfLength;
        public float HalfBeam => halfBeam;
        /// <summary>Extra height to sink by, metres: a wreck going down.</summary>
        public float Sinking { get; set; }

        /// <summary>Puts the ship somewhere straight away, as a save left it.</summary>
        public void Restore(Vector3 position, float heading, bool anchored)
        {
            if (Helmsman != null) LeaveHelm();
            _heading = heading;
            _speed = 0f;
            _sailLevel = 0f;
            AnchorDown = anchored;
            _anchorOut = anchored ? 1f : 0f;
            _berthChosen = false;
            transform.position = new Vector3(position.x, _restHeight, position.z);
            Place(0f);
            Physics.SyncTransforms();
        }

        /// <summary>Back at its home berth, anchored, as if towed there.</summary>
        public void ReturnHome() => Restore(_home, _homeYaw, true);

        public Transform HelmStand => helmStand;
        public GameObject Gangway => gangway;

        static readonly RaycastHit[] s_deckHits = new RaycastHit[24];

        /// <summary>
        /// The open deck under a point of the ship's outline, in the ship's own space: the highest floor that is not
        /// above the wheel, so not a cabin roof or a mast top.
        /// </summary>
        public bool TryDeckPoint(float x, float z, out Vector3 world)
        {
            float helm = helmStand != null ? transform.InverseTransformPoint(helmStand.position).y : 99f;
            Vector3 top = transform.TransformPoint(new Vector3(x, 14f, z));
            int count = Physics.RaycastNonAlloc(top, -transform.up, s_deckHits, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MinValue;
            world = Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                if (!s_deckHits[i].collider.transform.IsChildOf(transform) || Vector3.Dot(s_deckHits[i].normal, transform.up) < 0.8f) continue;
                float y = transform.InverseTransformPoint(s_deckHits[i].point).y;
                if (y > helm + 0.3f || y <= best) continue;
                best = y;
                world = s_deckHits[i].point;
            }
            return best > float.MinValue;
        }
        /// <summary>Which way and how fast the ship is going, metres a second.</summary>
        public Vector3 Velocity => Quaternion.Euler(0f, _heading, 0f) * Vector3.forward * _speed;

        /// <summary>Sets every sail and weighs the anchor at once: a ship that comes out of the fog already under way.</summary>
        public void GetUnderWay(float sails)
        {
            AnchorDown = false;
            _anchorOut = 0f;
            _sailLevel = Mathf.Clamp01(sails);
            _speed = _sailLevel * topSpeed * 0.6f;
            _berthChosen = true;
        }

        static void Pick()
        {
            s_pickedFrame = Time.frameCount;
            s_active = null;
            float best = float.MaxValue;
            Vector3 from = Watcher != null ? Watcher.position : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            foreach (Ship ship in s_all)
            {
                if (ship.IsPirate) continue;
                if (ship.Helmsman != null) { s_active = ship; return; }
                float away = ship.OutsideBy(from);
                if (away < best) { best = away; s_active = ship; }
            }
        }

        /// <summary>How far a point is outside the hull's outline, seen from above; 0 on board.</summary>
        float OutsideBy(Vector3 place)
        {
            Vector3 local = transform.InverseTransformPoint(place);
            float x = Mathf.Max(0f, Mathf.Abs(local.x) - halfBeam), z = Mathf.Max(0f, Mathf.Abs(local.z) - halfLength);
            return x * x + z * z;
        }

        public PlayerCharacter Helmsman { get; private set; }
        /// <summary>The way the bow points, in degrees.</summary>
        public float Heading => _heading;
        public float Speed => _speed;
        public float SailLevel => _sailLevel;
        /// <summary>Let go or lying on the bottom; raising it takes a while.</summary>
        public bool AnchorDown { get; private set; } = true;
        /// <summary>0 hanging at the bow, 1 on the bottom.</summary>
        public float AnchorOut => _anchorOut;
        public bool IsMoored { get; private set; } = true;
        public Transform LeftGrip => leftGrip;
        public Transform AnchorPost => anchorPost;
        /// <summary>Where the anchor's cable leaves the hull.</summary>
        public Transform Hawse => hawse;
        public Transform RightGrip => rightGrip;

        RopeLine _cable;
        static readonly int[] CableLinks = { 22 };
        static readonly float[] CableSlack = { 1.012f };
        readonly Vector3[] _cablePins = new Vector3[2];

        void Awake()
        {
            PaintFollow.Apply(transform);
            if (cableRope != null)
            {
                _cable = RopeLine.Create(transform, "Anchor Rope", cableRope, cableRadius);
                foreach (Renderer piece in chain.GetComponentsInChildren<Renderer>()) piece.enabled = false;
            }
            _home = _berth = transform.position;
            _restHeight = _berth.y;
            _homeYaw = _berthYaw = _heading = transform.eulerAngles.y;
            _gangwayFoot = GangwayFoot();
            _anchorRaised = anchor.localPosition;
            if (wheel != null) _wheelRest = wheel.localRotation;
            foreach (Sail sail in sails) sail.Level = 0f;
            Place(0f);
        }

        void OnEnable() => s_all.Add(this);

        void OnDisable()
        {
            if (Helmsman != null) LeaveHelm();
            s_all.Remove(this);
            if (s_active == this) s_active = null;
        }

        public bool CanReachHelm(Vector3 place) => !IsPirate && Helmsman == null && (place - helmStand.position).sqrMagnitude < reach * reach;
        public bool CanReachAnchor(Vector3 place) => !IsPirate && anchorPost != null && (place - anchorPost.position).sqrMagnitude < reach * reach;

        public void TakeHelm(PlayerCharacter helmsman)
        {
            Helmsman = helmsman;
            helmsman.TakeHold(helmStand);
        }

        public void LeaveHelm()
        {
            if (Helmsman != null) Helmsman.LetGo();
            Helmsman = null;
            _wheel = _sailInput = 0f;
        }

        /// <summary>Called every frame by whoever holds the wheel. Turn: -1 to port, 1 to starboard. Sails: -1 furl, 1 set.</summary>
        public void Steer(float turn, float sailsUp)
        {
            _wheel = Mathf.Clamp(turn, -1f, 1f);
            _sailInput = Mathf.Clamp(sailsUp, -1f, 1f);
        }

        public void ToggleAnchor() => AnchorDown = !AnchorDown;

        /// <summary>Lying at its own berth in the harbour, where whoever falls in is put back ashore instead.</summary>
        public bool AtHome => IsMoored && (_berth - _home).sqrMagnitude < 0.01f;

        /// <summary>Somewhere safe on deck for someone who fell overboard, unless the ship is at home by the harbour.</summary>
        public bool TryGetRescue(out Vector3 place, out Quaternion facing)
        {
            place = helmStand.position + transform.forward * 3.5f + Vector3.up * 0.3f;
            facing = Quaternion.Euler(0f, _heading, 0f);
            return !AtHome;
        }

        /// <summary>The end of the gangway that rests on the dock, in the ship's own space.</summary>
        Vector3 GangwayFoot()
        {
            if (gangway == null) return new Vector3(halfBeam + 2f, 0f, 0f);
            Transform plank = gangway.transform;
            Vector3 half = plank.forward * plank.lossyScale.z * 0.5f;
            Vector3 a = transform.InverseTransformPoint(plank.position + half), b = transform.InverseTransformPoint(plank.position - half);
            return Mathf.Abs(a.x) > Mathf.Abs(b.x) ? a : b;
        }

        /// <summary>Once the anchor is down: the home berth if it is close, else the nearest village dock that is.</summary>
        void ChooseBerth(Vector3 position)
        {
            _berth = _home;
            _berthYaw = _homeYaw;
            float best = berthReach * berthReach;
            if ((position - _home).sqrMagnitude < best) return;
            foreach (Berth dock in Berth.All)
            {
                dock.PoseFor(_gangwayFoot, position, _restHeight, out Vector3 at, out float yaw);
                float away = (at - position).sqrMagnitude;
                if (away >= best) continue;
                best = away;
                _berth = at;
                _berthYaw = yaw;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (Helmsman != null && Helmsman.Health.IsDead) LeaveHelm();
            if (Helmsman == null && !Autopilot) _wheel = _sailInput = 0f;

            _sailLevel = Mathf.Clamp01(_sailLevel + _sailInput * sailRate * dt);
            _anchorOut = Mathf.MoveTowards(_anchorOut, AnchorDown ? 1f : 0f, dt / (AnchorDown ? anchorDropTime : anchorRaiseTime));
            bool held = _anchorOut > 0.6f;

            // The sails only drive the ship as far as the wind lets them: barely into it, best with it on the quarter.
            Vector3 bow = Quaternion.Euler(0f, _heading, 0f) * Vector3.forward;
            float wind = Mathf.Max(MinDrive, Wind.PointOfSail(bow) * Wind.Strength);
            float target = _sailLevel * topSpeed * wind * SpeedScale;
            _speed = held
                ? Mathf.MoveTowards(_speed, 0f, 3f * dt)
                : Mathf.MoveTowards(_speed, target, acceleration * (_speed > target ? 1.5f : 1f) * dt);
            // The wheel can be turned at anchor too; the ship only answers it once it is free.
            _rudder = Mathf.MoveTowards(_rudder, _wheel, 1.2f * dt);
            // Its forward points to the bow, so turning right as the helmsman sees it is the negative way round.
            if (wheel != null) wheel.localRotation = _wheelRest * Quaternion.AngleAxis(-_rudder * wheelTurn, Vector3.forward);
            float pace = Mathf.Clamp01(_speed / topSpeed);
            if (!held) _heading += _rudder * turnRate * Mathf.Lerp(slowTurn, 1f, pace) * dt;

            Vector3 forward = Quaternion.Euler(0f, _heading, 0f) * Vector3.forward;
            Vector3 position = new Vector3(transform.position.x, _restHeight, transform.position.z);
            Vector3 step = forward * (_speed * dt);
            if (_speed > 0.01f && Blocked(position + step, forward, _speed * dt)) _speed = 0f;
            else position += step;

            IsMoored = false;
            // The berth is picked when the anchor first bites, so the ship does not swap docks while hauling in.
            if (_anchorOut >= 1f && !_berthChosen) { ChooseBerth(position); _berthChosen = true; }
            if (_anchorOut < 1f) _berthChosen = false;
            if (_anchorOut >= 1f && (position - _berth).sqrMagnitude < berthReach * berthReach) Warp(ref position);

            foreach (Sail sail in sails)
            {
                sail.Level = _sailLevel;
                // Full of wind on a good heading, slack and flapping head to wind.
                sail.Fill = Mathf.Lerp(0.3f, 1f, Mathf.InverseLerp(0.12f, 0.9f, wind));
            }
            transform.position = position;
            Place(dt);
            ShowAnchor();
            if (gangway != null) gangway.SetActive(IsMoored);
            Physics.SyncTransforms();
        }

        /// <summary>Hauled back to the berth, slowly, then held there.</summary>
        void Warp(ref Vector3 position)
        {
            position = Vector3.MoveTowards(position, _berth, 1.5f * Time.deltaTime);
            _heading = Mathf.MoveTowardsAngle(_heading, _berthYaw, 8f * Time.deltaTime);
            IsMoored = (position - _berth).sqrMagnitude < 0.01f && Mathf.Abs(Mathf.DeltaAngle(_heading, _berthYaw)) < 0.5f;
        }

        /// <summary>Rides the waves: rises and falls with them and tips along their slope.</summary>
        void Place(float dt)
        {
            Vector3 position = transform.position;
            Quaternion turn = Quaternion.Euler(0f, _heading, 0f);
            float heave = 0f, pitch = 0f, roll = 0f;
            OceanWaves sea = OceanWaves.Active;
            if (sea != null)
            {
                Vector3 forward = turn * Vector3.forward, right = turn * Vector3.right;
                float bow = Wave(sea, position + forward * halfLength), stern = Wave(sea, position - forward * halfLength);
                float port = Wave(sea, position - right * halfBeam), starboard = Wave(sea, position + right * halfBeam);
                float calm = Mathf.Lerp(mooredSwell, 1f, Mathf.InverseLerp(2f, berthReach + 8f, Vector3.Distance(position, _berth)));
                heave = (bow + stern + port + starboard) * 0.25f * calm * 0.8f;
                // A big hull does not follow every wave, and a deck that tips too much is hard to stand on.
                pitch = -Mathf.Atan2(bow - stern, halfLength * 2f) * Mathf.Rad2Deg * 0.45f * calm;
                roll = Mathf.Atan2(starboard - port, halfBeam * 2f) * Mathf.Rad2Deg * 0.35f * calm;
            }
            // Leans out of the turn.
            roll += _rudder * heel * Mathf.Clamp01(_speed / topSpeed);

            float ease = dt > 0f ? 1f - Mathf.Exp(-2.2f * dt) : 1f;
            _heave = Mathf.Lerp(_heave, heave, ease);
            _pitch = Mathf.Lerp(_pitch, pitch, ease);
            _roll = Mathf.Lerp(_roll, roll, ease);
            transform.SetPositionAndRotation(
                new Vector3(position.x, _restHeight + _heave - Sinking, position.z),
                turn * Quaternion.Euler(_pitch, 0f, _roll));
        }

        static float Wave(OceanWaves sea, Vector3 place) => sea.HeightAt(new Vector2(place.x, place.z)) - sea.Level;

        /// <summary>Land under the bow, or something solid right ahead of it.</summary>
        bool Blocked(Vector3 position, Vector3 forward, float travel)
        {
            float water = OceanWaves.Active != null ? OceanWaves.Active.Level : -1f;
            Vector3 bow = position + forward * halfLength;
            for (int side = -1; side <= 1; side++)
            {
                Vector3 probe = bow + Quaternion.Euler(0f, _heading, 0f) * Vector3.right * (side * halfBeam * 0.6f);
                int count = Physics.RaycastNonAlloc(probe + Vector3.up * 40f, Vector3.down, s_hits, 80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!IsOwn(s_hits[i].collider) && s_hits[i].point.y > water - draft) return true;
            }
            int ahead = Physics.SphereCastNonAlloc(bow + Vector3.up * (water + 1.2f - position.y), 1.2f, forward, s_hits, travel + 0.5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < ahead; i++)
                if (!IsOwn(s_hits[i].collider) && s_hits[i].distance > 0f) return true;
            return false;
        }

        bool IsOwn(Collider other) => other.transform.IsChildOf(transform) || other is CharacterController;

        void ShowAnchor()
        {
            float drop = _anchorOut * _anchorOut * (3f - 2f * _anchorOut);
            // Straight down from where it hangs, whichever way the ship leans.
            Vector3 hanging = anchor.parent.TransformPoint(_anchorRaised);
            anchor.position = hanging + Vector3.down * (anchorDepth * drop);
            Vector3 from = hawse.position, to = anchor.position + anchor.up * 0.9f;
            if (_cable != null)
            {
                // A heavy anchor keeps it nearly straight; it still swings and bows a little as the ship moves.
                _cablePins[0] = from;
                _cablePins[1] = to;
                _cable.Step(_cablePins, CableLinks, CableSlack, 0f, 0, -1000f, Time.deltaTime);
            }
            Vector3 span = to - from;
            chain.position = from + span * 0.5f;
            chain.rotation = Quaternion.LookRotation(span.sqrMagnitude > 1e-4f ? span : Vector3.down, transform.forward);
            Vector3 size = chain.localScale;
            chain.localScale = new Vector3(size.x, size.y, span.magnitude / Mathf.Max(1e-4f, chain.parent.lossyScale.z));
        }
    }
}
