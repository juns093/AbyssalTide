using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Movement shared by every class and enemy: walk, jump, dash, knockback, launch.</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class CharacterMotor : MonoBehaviour
    {
        const float CoyoteTime = 0.1f;
        const float JumpBuffer = 0.12f;
        const float GroundedPull = -3f;
        // Walking off a step or down a steep stair this far still keeps the feet on it, instead of a hop.
        const float StepDown = 0.55f;
        // A ship below the feet within this keeps carrying someone who jumps or drops off a step.
        const float DeckBelow = 4f;
        // Swimming: how deep the feet must be to float, where the feet hang below the surface while floating, and how
        // shallow it must get to stand again.
        const float FloatDepth = 1.15f, HangDepth = 1.2f, StandDepth = 0.95f;
        // Deeper than this below the sea is somewhere else altogether, such as a cave, not the sea.
        const float SeaReach = 12f;
        // Diving: as deep as one goes below floating, how fast down and up on purpose, and how fast the body floats
        // back up when let be.
        const float MaxDive = 9f, DiveSpeed = 2.6f, SurfaceSpeed = 3.2f, Buoyancy = 0.8f;

        [SerializeField] MovementStats stats = new MovementStats();
        [SerializeField] float gravity = -25f;
        [SerializeField] float turnSpeed = 900f;
        [SerializeField] float impulseDamping = 9f;

        CharacterController _controller;
        Vector3 _impulse;
        Vector3 _dashVelocity;
        float _verticalVelocity;
        float _dashTimer;
        float _dashSteer;
        float _rechargeTimer;
        float _coyoteTimer;
        float _jumpTimer;
        float _hoverTimer;
        bool _passingThrough;
        Transform _deck;
        Vector3 _onDeck;
        float _deckYaw;
        Transform _seat;
        // The highest thing the feet came to rest on during the last move.
        float _highestHold;

        public MovementStats Stats => stats;
        /// <summary>In open water, floating: slow strokes, no jumping or dashing.</summary>
        public bool IsSwimming { get; private set; }
        /// <summary>Held while swimming: +1 up, -1 down, 0 floats back up. Set before each Tick.</summary>
        public float Dive { get; set; }
        /// <summary>How far below floating the swimmer has dived, in metres.</summary>
        public float DiveDepth => IsSwimming ? _below : 0f;
        float _below;
        [Tooltip("Metres per second swimming.")]
        [SerializeField] float swimSpeed = 3.4f;
        public int DashCharges { get; private set; }
        public bool IsDashing => _dashTimer > 0f;
        /// <summary>A dash the dash key began (not a skill's rush), for exactly as long as it lasts.</summary>
        public bool IsDodging => IsDashing && _dodging;
        bool _dodging;
        public bool IsGrounded => _seat != null || _controller.isGrounded;
        /// <summary>How far a moving deck has taken the character altogether, and turned it, in degrees. None of it is walking.</summary>
        public Vector3 Carried { get; private set; }
        public float CarriedYaw { get; private set; }
        /// <summary>Movement the character does on purpose: walking or a dash, without pushes and lunges.</summary>
        public Vector3 OwnVelocity { get; private set; }

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            DashCharges = stats.DashCharges;
        }

        public void SetStats(MovementStats newStats)
        {
            stats = newStats;
            DashCharges = stats.DashCharges;
            _rechargeTimer = 0f;
        }

        public void RequestJump() => _jumpTimer = JumpBuffer;

        /// <summary>Spends a charge to dash along the move input, or forward when there is none.</summary>
        public bool TryDash(Vector2 move, float yaw)
        {
            if (IsDashing || DashCharges <= 0) return false;

            Vector3 direction = ToWorld(move, yaw);
            if (direction.sqrMagnitude < 0.01f) direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            DashCharges--;
            StartDash(direction.normalized * stats.DashDistance, stats.DashDuration);
            _dodging = true;
            return true;
        }

        /// <summary>Forced straight movement used by dashes, rush skills and dives.</summary>
        /// <param name="steer">Share of the walking speed that move input still adds on the way.</param>
        public void StartDash(Vector3 displacement, float duration, bool passThroughCharacters = false, float steer = 0f)
        {
            _dashTimer = duration;
            _dodging = false;
            _dashSteer = steer;
            _dashVelocity = displacement / duration;
            _impulse = Vector3.zero;
            SetPassThrough(passThroughCharacters);
        }

        /// <summary>Adds a horizontal push that fades out. Used for knockback and attack lunges.</summary>
        public void AddImpulse(Vector3 velocity) => _impulse += new Vector3(velocity.x, 0f, velocity.z);

        /// <summary>Push that carries the character about this far before it fades.</summary>
        public void Slide(Vector3 displacement) => AddImpulse(displacement * impulseDamping);

        /// <summary>Throws the character up so it peaks at this height.</summary>
        public void Launch(float height)
        {
            _verticalVelocity = Mathf.Sqrt(-2f * gravity * height);
            _hoverTimer = 0f;
        }

        /// <summary>Stops falling for a moment. Keeps a juggled enemy up; attackers themselves always fall.</summary>
        public void Hover(float seconds) => _hoverTimer = Mathf.Max(_hoverTimer, seconds);

        public void EndHover() => _hoverTimer = 0f;

        /// <param name="aboard">The ship this place is on, so it carries the character from the first moment.</param>
        public void Teleport(Vector3 position, Quaternion rotation, Ship aboard)
        {
            Teleport(position, rotation);
            if (aboard != null) StandOn(aboard.transform);
        }

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _dashTimer = 0f;
            _below = 0f;
            SetPassThrough(false);
            // Ground far from where one was may have been switched off; it must be there to land on.
            IslandStreamer.Wake(position);
            _controller.enabled = false;
            transform.SetPositionAndRotation(position, rotation);
            _controller.enabled = true;
            _impulse = Vector3.zero;
            _verticalVelocity = 0f;
            _jumpTimer = 0f;
            _hoverTimer = 0f;
            _deck = null;
            _seat = null;
        }

        /// <summary>
        /// Stays exactly at a place, such as a ship's wheel, and goes wherever it goes, until <see cref="StandUp"/>.
        /// Nothing pushes the character about meanwhile.
        /// </summary>
        /// <summary>What carries the character instead of its own legs, or null.</summary>
        public Transform Seat => _seat;
        /// <summary>The ship under the feet, or null on land.</summary>
        public Transform Deck => _deck;

        public void Sit(Transform seat)
        {
            Teleport(seat.position, Quaternion.Euler(0f, seat.eulerAngles.y, 0f));
            _seat = seat;
        }

        public void StandUp()
        {
            if (_seat == null) return;
            Ship ship = _seat.GetComponentInParent<Ship>();
            Teleport(transform.position, transform.rotation, ship);
        }

        public void Tick(Vector2 move, float yaw, float dt, float speedScale = 1f)
        {
            if (_seat != null)
            {
                OwnVelocity = Vector3.zero;
                Carry(_seat.position, _seat.eulerAngles.y - transform.eulerAngles.y);
                TickDashRecharge(dt);
                return;
            }
            Ride();
            if (dt <= 0f) return; // Frozen by hit stop.

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.Euler(0f, yaw, 0f), turnSpeed * dt);

            TickDashRecharge(dt);

            TrackWater();
            if (IsSwimming)
            {
                Swim(move, yaw, dt);
                return;
            }

            Vector3 walk = ToWorld(move, yaw) * (stats.SpeedTowards(move) * speedScale);
            OwnVelocity = IsDashing ? _dashVelocity : walk;

            Vector3 velocity;
            if (IsDashing)
            {
                // The last slice of a dash is cut short so its length does not depend on frame rate.
                float slice = Mathf.Min(_dashTimer, dt);
                _dashTimer -= dt;
                _verticalVelocity = 0f;
                velocity = (_dashVelocity + ToWorld(move, yaw) * (stats.MoveSpeed * _dashSteer)) * (slice / dt);
            }
            else
            {
                TickJumpAndGravity(dt);
                velocity = walk + _impulse;
                velocity.y = _verticalVelocity;
            }

            _impulse *= Mathf.Exp(-impulseDamping * dt);
            Walk(velocity * dt);
            // Only right after standing: a jump, a launch or a long fall is left alone.
            if (!_controller.isGrounded && _coyoteTimer > 0f && !IsDashing && _verticalVelocity <= 0f && _hoverTimer <= 0f) SnapDown();

            if (!IsDashing) SetPassThrough(false);
            FindDeck();
        }

        float _surface;

        /// <summary>Whether the feet are deep enough in the sea to float, or shallow enough to stand again.</summary>
        void TrackWater()
        {
            OceanWaves sea = OceanWaves.Active;
            if (sea == null || _deck != null) { IsSwimming = false; return; }
            Vector3 feet = transform.position;
            _surface = sea.HeightAt(new Vector2(feet.x, feet.z));
            float depth = _surface - feet.y;
            if (depth > SeaReach || InsideHold(feet)) { IsSwimming = false; return; }
            if (!IsSwimming && depth > FloatDepth && _verticalVelocity <= 0f)
            {
                IsSwimming = true;
                _below = 0f;
                _dashTimer = 0f;
                _impulse *= 0.3f;
            }
            else if (IsSwimming && depth < StandDepth && _controller.isGrounded) IsSwimming = false;
        }

        static bool InsideHold(Vector3 feet)
        {
            foreach (ShipHold hold in ShipHold.All)
                if (hold.Contains(feet)) return true;
            return false;
        }

        /// <summary>Strokes across the surface, bobbing with the swell; pushes fade quickly in the water.</summary>
        void Swim(Vector2 move, float yaw, float dt)
        {
            Vector3 stroke = ToWorld(move, yaw) * swimSpeed;
            OwnVelocity = stroke;
            if (Dive < -0.1f) _below += DiveSpeed * dt;
            else _below -= (Dive > 0.1f ? SurfaceSpeed : Buoyancy) * dt;
            float most = MaxDive;
            // Not into the sea bed.
            Vector3 feet = transform.position;
            if (Physics.Raycast(feet + Vector3.up * 0.2f, Vector3.down, out RaycastHit floor, MaxDive + 3f, ~0, QueryTriggerInteraction.Ignore))
                most = Mathf.Min(most, _surface - HangDepth - (floor.point.y + 0.15f));
            _below = Mathf.Clamp(_below, 0f, Mathf.Max(0f, most));
            // Deep down the swell overhead no longer lifts and drops the body.
            OceanWaves sea = OceanWaves.Active;
            float level = sea != null ? Mathf.Lerp(_surface, sea.Level, Mathf.Clamp01(_below / 2.5f)) : _surface;
            float target = level - HangDepth - _below;
            // Sinks in after a fall, then rises back to float.
            _verticalVelocity = Mathf.Lerp(_verticalVelocity, (target - transform.position.y) * 4f, 1f - Mathf.Exp(-5f * dt));
            _impulse *= Mathf.Exp(-impulseDamping * 2f * dt);
            Vector3 velocity = stroke + _impulse;
            velocity.y = _verticalVelocity;
            _jumpTimer = 0f;
            _controller.Move(velocity * dt);
            TickDashRecharge(dt);
        }

        /// <summary>
        /// Moves, but does not let the round bottom of the capsule ride up on an edge too high to step onto, such as a
        /// crate's, only to be pulled down again the next moment.
        /// </summary>
        void Walk(Vector3 step)
        {
            bool standing = _controller.isGrounded && step.y <= 0f;
            Vector3 from = transform.position;
            _highestHold = float.MinValue;
            _controller.Move(step);
            float climbed = transform.position.y - from.y;
            if (!standing || climbed < 0.08f || _highestHold - from.y <= _controller.stepOffset + 0.05f) return;

            transform.position = from;
            Physics.SyncTransforms();
            float offset = _controller.stepOffset;
            _controller.stepOffset = 0f;
            _controller.Move(step);
            _controller.stepOffset = offset;
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            // Whatever is held from below, not walls brushed along the side.
            if (hit.normal.y > 0.1f) _highestHold = Mathf.Max(_highestHold, hit.point.y);
        }

        /// <summary>Whatever moving deck the character stood on last frame takes it along: a sailing ship.</summary>
        void Ride()
        {
            if (_deck == null) return;
            Vector3 carried = _deck.TransformPoint(_onDeck) - transform.position;
            float turned = Mathf.DeltaAngle(_deckYaw, _deck.eulerAngles.y);
            // Anything bigger is a teleport or a respawn, not a ride.
            if (carried.sqrMagnitude > 36f) { _deck = null; return; }
            Carry(transform.position + carried, turned);
            // Put there rather than moved there: on the way it would catch on parts of the ship that have already moved.
            Physics.SyncTransforms();
            StandOn(_deck);
        }

        void Carry(Vector3 place, float turned)
        {
            Carried += place - transform.position;
            CarriedYaw += Mathf.DeltaAngle(0f, turned);
            transform.position = place;
            transform.Rotate(0f, turned, 0f, Space.World);
        }

        void StandOn(Transform deck)
        {
            _deck = deck;
            _onDeck = deck.InverseTransformPoint(transform.position);
            _deckYaw = deck.eulerAngles.y;
        }

        /// <summary>Puts the feet back on ground just below them, so going down stairs is a walk, not a run of small falls.</summary>
        void SnapDown()
        {
            // Straight down from the bottom of the capsule; on a stair the capsule's round end meets it a little higher.
            Vector3 bottom = transform.position + _controller.center + Vector3.down * (_controller.height * 0.5f);
            if (!Physics.Raycast(bottom + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, StepDown + 0.1f + _controller.skinWidth,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return;
            if (Vector3.Angle(hit.normal, Vector3.up) > _controller.slopeLimit) return;
            _controller.Move(Vector3.down * (StepDown + _controller.skinWidth));
            if (_controller.isGrounded) _verticalVelocity = GroundedPull;
        }

        /// <summary>The ship under the feet, also for a moment in the air, so a jump on a sailing deck lands on it.</summary>
        void FindDeck()
        {
            Transform was = _deck;
            _deck = null;
            float reach = _controller.isGrounded ? 0.8f : DeckBelow;
            if (!_controller.isGrounded && was == null) return;
            Vector3 feet = transform.position + Vector3.up * 0.3f;
            // A ray can fall through the seam between two planks; something as wide as a foot cannot.
            if (!Physics.Raycast(feet, Vector3.down, out RaycastHit hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !Physics.SphereCast(feet, 0.2f, Vector3.down, out hit, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (_controller.isGrounded && was != null) StandOn(was);
                return;
            }
            Ship ship = hit.collider.GetComponentInParent<Ship>();
            if (ship == null) return;
            StandOn(ship.transform);
        }

        void SetPassThrough(bool passThrough)
        {
            if (_passingThrough == passThrough) return;
            _passingThrough = passThrough;
            foreach (Health other in Health.All)
                if (other.gameObject != gameObject && other.TryGetComponent(out CharacterController body))
                    Physics.IgnoreCollision(_controller, body, passThrough);
        }

        void TickDashRecharge(float dt)
        {
            if (DashCharges >= stats.DashCharges) return;
            _rechargeTimer += dt;
            if (_rechargeTimer < stats.DashRecharge) return;
            _rechargeTimer = 0f;
            DashCharges++;
        }

        void TickJumpAndGravity(float dt)
        {
            bool grounded = _controller.isGrounded;
            _coyoteTimer = grounded ? CoyoteTime : _coyoteTimer - dt;

            if (grounded && _verticalVelocity < 0f) _verticalVelocity = GroundedPull;

            // Bumping a ceiling ends the rise instead of hovering against it.
            if ((_controller.collisionFlags & CollisionFlags.Above) != 0 && _verticalVelocity > 0f)
                _verticalVelocity = 0f;

            if (_jumpTimer > 0f && _coyoteTimer > 0f)
            {
                Launch(stats.JumpHeight);
                _jumpTimer = 0f;
                _coyoteTimer = 0f;
            }

            _jumpTimer -= dt;
            _verticalVelocity += gravity * dt;

            if (_hoverTimer <= 0f) return;
            _hoverTimer -= dt;
            // Rising still slows down naturally; only falling is held back.
            if (!grounded) _verticalVelocity = Mathf.Max(_verticalVelocity, 0f);
        }

        static Vector3 ToWorld(Vector2 move, float yaw)
        {
            Vector2 clamped = Vector2.ClampMagnitude(move, 1f);
            return Quaternion.Euler(0f, yaw, 0f) * new Vector3(clamped.x, 0f, clamped.y);
        }
    }
}
