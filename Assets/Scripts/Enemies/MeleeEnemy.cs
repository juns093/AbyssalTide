using UnityEngine;

namespace AbyssalTide
{
    public enum RaidRole { Fighter, Wrecker, Looter }

    /// <summary>
    /// A raider with a blade: pirates who board the ship, skeletons in caves. A fighter goes for the player; a wrecker
    /// hacks at the hull for holes; a looter goes for the ship's chest and carries off what it can. Anyone who sees the
    /// player close by turns to fight. The model is a legacy-animated one with Idle, Run, Sword, HitReact and Death.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(CharacterMotor), typeof(HitReaction))]
    [RequireComponent(typeof(HitStop))]
    public sealed class MeleeEnemy : MonoBehaviour
    {
        [SerializeField] Animation animator;
        [SerializeField] RaidRole role = RaidRole.Fighter;
        [SerializeField] float runScale = 0.62f;
        [SerializeField] float noticeRange = 14f;
        [SerializeField] float leash = 34f;
        [SerializeField] float attackRange = 1.7f;
        [SerializeField] float windUp = 0.45f;
        [SerializeField] float recover = 0.8f;
        [SerializeField] float damage = 14f;
        [SerializeField] float hullDamage = 16f;
        [SerializeField] float hackEvery = 2.4f;
        [Tooltip("Seconds a looter takes for each stack it steals.")]
        [SerializeField] float stealEvery = 4.5f;
        [SerializeField] string attackClip = "Sword";

        /// <summary>Every enemy is this much tougher than its prefab says.</summary>
        const float HealthScale = 2f;
        // In the sword swing: the blade is up here, and the blow lands soon after.
        const float RaisedAt = 0.29f, SnapTime = 0.07f;

        Health _health;
        CharacterMotor _motor;
        HitReaction _reaction;
        HitStop _hitStop;
        CharacterController _controller;
        Ship _ship;
        Vector3 _home;
        Vector3 _workSpot;
        bool _hasWorkSpot, _guard;
        float _swingAt = -1f, _swingStarted, _busyUntil, _nextWork, _wetFor, _deadFor = -1f;
        string _playing;
        GroundWarning _warning;
        BossPatterns _patterns;

        /// <summary>Whatever a looter carried off, dropped when it falls.</summary>
        public ItemContainer Carried { get; } = new ItemContainer(8);
        public RaidRole Role => role;
        public Health Health => _health;

        void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<CharacterMotor>();
            _reaction = GetComponent<HitReaction>();
            _hitStop = GetComponent<HitStop>();
            _controller = GetComponent<CharacterController>();
            if (animator == null) animator = GetComponentInChildren<Animation>();
            _home = transform.position;
            _health.SetMax(_health.Max * HealthScale);
            if (animator != null)
            {
                foreach (string once in new[] { "Sword", "Punch", "HitReact", "PickUp" })
                    if (animator[once] != null) animator[once].wrapMode = WrapMode.Once;
                if (animator["Death"] != null) animator["Death"].wrapMode = WrapMode.ClampForever;
                foreach (string loop in new[] { "Idle", "Run", "Walk" })
                    if (animator[loop] != null) animator[loop].wrapMode = WrapMode.Loop;
                Play("Idle");
            }
        }

        /// <summary>The captain at the end of a raid.</summary>
        public bool IsBoss { get; private set; }

        /// <summary>Harder hitting, for deeper caves; a boss also shrugs off being knocked about.</summary>
        public void Strengthen(float hitScale, bool isBoss)
        {
            damage *= hitScale;
            IsBoss |= isBoss;
            if (!isBoss) return;
            _reaction.SuperArmor = true;
            if (_patterns == null) _patterns = gameObject.AddComponent<BossPatterns>();
            _patterns.Setup(this, damage);
            attackRange *= 1.6f;
            noticeRange *= 1.5f;
            leash *= 2f;
        }

        /// <summary>Sent aboard a ship with a job to do.</summary>
        public void Board(Ship ship, RaidRole job)
        {
            _ship = ship;
            role = job;
            _home = ship.transform.InverseTransformPoint(transform.position);
        }

        /// <summary>Stays on its own ship's deck and only fights whoever comes close to it there.</summary>
        public void Guard(Ship ship)
        {
            Board(ship, RaidRole.Fighter);
            _guard = true;
        }

        /// <summary>Where it goes back to: a place on its ship's deck, which sails on, or a spot on land.</summary>
        Vector3 Home => _ship != null ? _ship.transform.TransformPoint(_home) : _home;

        bool OnOwnDeck(Vector3 place)
        {
            Vector3 local = _ship.transform.InverseTransformPoint(place);
            return Mathf.Abs(local.x) < _ship.HalfBeam + 0.5f && Mathf.Abs(local.z) < _ship.HalfLength + 1f;
        }

        /// <summary>Below deck, where no raider follows.</summary>
        static bool InHold(Vector3 feet)
        {
            foreach (ShipHold hold in ShipHold.All)
                if (hold.Contains(feet)) return true;
            return false;
        }

        void OnEnable()
        {
            _health.Died += OnDied;
            _health.Damaged += OnHurt;
        }

        void OnDisable()
        {
            _health.Died -= OnDied;
            _health.Damaged -= OnHurt;
        }

        internal Animation Animator => animator;
        internal string AttackClip => attackClip;

        /// <summary>How long the blade is held up before it comes down: long enough to see the blow coming.</summary>
        float WindUp => IsBoss ? 0.85f : Mathf.Max(windUp, 0.75f);

        /// <summary>Puts on a clip at a given speed, from a given moment if one is given. Used by a boss's set pieces.</summary>
        internal void Pose(string clip, float speed, float atTime = -1f, float fade = 0.12f)
        {
            if (animator == null || animator.GetClip(clip) == null) return;
            AnimationState state = animator[clip];
            if (_playing != clip || atTime >= 0f)
            {
                if (_playing != clip) animator.CrossFade(clip, fade);
                _playing = clip;
            }
            if (atTime >= 0f) state.time = atTime;
            state.speed = speed;
        }

        void SetSwingSpeed(float speed)
        {
            if (animator != null && animator[attackClip] != null) animator[attackClip].speed = speed;
        }

        void DropWarning()
        {
            if (_warning != null) _warning.Cancel();
            _warning = null;
        }

        void OnHurt(DamageInfo info)
        {
            // A boss shrugs blows off and finishes what it began.
            if (_reaction.SuperArmor)
            {
                role = RaidRole.Fighter;
                return;
            }
            _swingAt = -1f;
            DropWarning();
            SetSwingSpeed(1f);
            Play("HitReact", 0.05f, true);
            // Anyone hit stops what they were doing and fights back.
            role = RaidRole.Fighter;
        }

        void OnDied()
        {
            _deadFor = 0f;
            DropWarning();
            if (_patterns != null) _patterns.Stop();
            Play("Death", 0.1f, true);
            _motor.EndHover(); // A juggled body drops at once instead of hanging where it died.
            if (!IsEmpty(Carried))
            {
                LootBag bag = LootBag.Drop(transform.position + Vector3.up * 0.3f, null, 1f, false);
                for (int i = 0; i < Carried.Size; i++)
                    if (!Carried[i].IsEmpty) Carried.MoveTo(i, bag.Contents);
                var sack = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(sack.GetComponent<Collider>());
                sack.transform.SetParent(bag.transform, false);
                sack.transform.localScale = new Vector3(0.55f, 0.45f, 0.5f);
                sack.GetComponent<Renderer>().material.color = new Color(0.55f, 0.42f, 0.27f);
            }
        }

        static bool IsEmpty(ItemContainer box)
        {
            for (int i = 0; i < box.Size; i++)
                if (!box[i].IsEmpty) return false;
            return true;
        }

        void Play(string clip, float fade = 0.15f, bool restart = false)
        {
            if (animator == null || (!restart && _playing == clip)) return;
            if (animator.GetClip(clip) == null) return;
            _playing = clip;
            if (restart) animator.Stop(clip);
            animator.CrossFade(clip, fade);
        }

        void Update()
        {
            float dt = _hitStop.DeltaTime;
            if (_health.IsDead)
            {
                _deadFor += Time.deltaTime;
                // Killed in the air, it still falls to the ground before it lies still.
                if (_controller.enabled)
                {
                    _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
                    if ((_deadFor > 0.6f && _motor.IsGrounded) || _deadFor > 4f) _controller.enabled = false;
                }
                if (_deadFor > 7f) Destroy(gameObject);
                return;
            }
            // Pirates cannot swim for long in their boots.
            _wetFor = _motor.IsSwimming ? _wetFor + Time.deltaTime : 0f;
            if (_wetFor > 5f || transform.position.y < -40f)
            {
                DamageSystem.Deal(_health, new DamageInfo { Amount = 9999f, Light = true });
                return;
            }
            if (_reaction.IsStunned)
            {
                _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
                return;
            }

            PlayerCharacter player = PlayerCharacter.Local;
            bool playerUp = player != null && !player.Health.IsDead && !InHold(player.transform.position);
            Vector3 toPlayer = playerUp ? player.transform.position - transform.position : Vector3.zero;
            bool near = playerUp && Mathf.Abs(toPlayer.y) < 2.5f && Flat(toPlayer).sqrMagnitude < noticeRange * noticeRange;
            // A guard only leaves its post for someone on its own deck.
            if (_guard && near) near = OnOwnDeck(player.transform.position);
            if (near && role != RaidRole.Fighter && Flat(toPlayer).sqrMagnitude < 6f * 6f) role = RaidRole.Fighter;

            if (_patterns != null && _patterns.Busy)
            {
                // In the air a set piece moves the body by hand.
                if (!_patterns.Steering) _motor.Tick(Vector2.zero, _patterns.Yaw, dt);
                return;
            }
            if (_swingAt >= 0f)
            {
                Swing(player, dt);
                return;
            }
            if (Time.time < _busyUntil)
            {
                _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
                return;
            }

            if (_patterns != null && near && _patterns.TryStart(player))
            {
                _motor.Tick(Vector2.zero, _patterns.Yaw, dt);
                return;
            }

            switch (role)
            {
                case RaidRole.Fighter:
                    if (near || (_ship != null && !_guard && playerUp && Flat(toPlayer).sqrMagnitude < leash * leash && Mathf.Abs(toPlayer.y) < 4f)) Fight(player, toPlayer, dt);
                    else GoTo(Home, dt, 1.5f);
                    break;
                case RaidRole.Wrecker:
                    Wreck(dt);
                    break;
                case RaidRole.Looter:
                    Loot(dt);
                    break;
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void Fight(PlayerCharacter player, Vector3 toPlayer, float dt)
        {
            float distance = Flat(toPlayer).magnitude;
            float yaw = Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg;
            if (distance <= attackRange)
            {
                _motor.Tick(Vector2.zero, yaw, dt);
                float wind = WindUp;
                _swingAt = Time.time + wind;
                _swingStarted = Time.time;
                Play(attackClip, 0.08f, true);
                SetSwingSpeed(RaisedAt / (wind * 0.55f));
                // Where the blow will land, filling up until it does.
                DropWarning();
                Vector3 way = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                _warning = GroundWarning.Strip(transform.position, way, attackRange + 0.6f, IsBoss ? 2.6f : 1.6f, wind, transform);
                return;
            }
            _motor.Tick(Vector2.up, yaw, dt, runScale);
            Play("Run");
        }

        void Swing(PlayerCharacter player, float dt)
        {
            float yaw = transform.eulerAngles.y;
            if (player != null)
            {
                Vector3 to = player.transform.position - transform.position;
                yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 240f * dt);
            }
            _motor.Tick(Vector2.zero, yaw, dt);
            // The blade comes up slowly, is held up a moment, then comes down fast.
            float since = Time.time - _swingStarted, wind = _swingAt - _swingStarted;
            if (Time.time >= _swingAt - SnapTime) SetSwingSpeed(1.4f);
            else if (since >= wind * 0.55f) SetSwingSpeed(0.03f);
            if (Time.time < _swingAt) return;
            _swingAt = -1f;
            _warning = null;
            _busyUntil = Time.time + recover;
            // Steps into the blow, so the swing has weight.
            _motor.AddImpulse(transform.forward * 4f);
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            // A blow that is felt: the player is knocked back a step and staggers.
            DamageSystem.DealInCapsule(chest, chest + transform.forward * (attackRange + 0.2f), 0.75f, transform.position, 12f,
                new DamageInfo { Attacker = _health, Amount = damage, Stun = 0.35f, HitStop = 0.08f, Shake = 0.6f });
        }

        void GoTo(Vector3 spot, float dt, float close)
        {
            Vector3 to = spot - transform.position;
            if (Flat(to).sqrMagnitude < close * close)
            {
                _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
                Play("Idle");
                return;
            }
            _motor.Tick(Vector2.up, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, dt, runScale * 0.8f);
            Play("Run");
        }

        /// <summary>Picks a place on deck and hacks at the planks there, knocking holes in the ship.</summary>
        void Wreck(float dt)
        {
            if (_ship == null) { role = RaidRole.Fighter; return; }
            var hull = _ship.GetComponent<ShipHull>();
            if (hull == null || hull.IsSinking) { role = RaidRole.Fighter; return; }
            if (!_hasWorkSpot)
            {
                float x = Random.Range(-0.4f, 0.4f) * _ship.HalfBeam, z = Random.Range(-0.4f, 0.4f) * _ship.HalfLength;
                if (!_ship.TryDeckPoint(x, z, out Vector3 spot)) return;
                _workSpot = _ship.transform.InverseTransformPoint(spot);
                _hasWorkSpot = true;
            }
            Vector3 there = _ship.transform.TransformPoint(_workSpot);
            if (Flat(there - transform.position).sqrMagnitude > 1.2f * 1.2f)
            {
                GoTo(there, dt, 1f);
                return;
            }
            _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
            if (Time.time < _nextWork) return;
            _nextWork = Time.time + hackEvery;
            Play(attackClip, 0.08f, true);
            SetSwingSpeed(1f);
            hull.Damage(hullDamage, transform.position + transform.forward * 0.8f + Vector3.up * 0.1f, Vector3.up, 0.35f);
            // Somewhere else next time, now and then.
            if (Random.value < 0.25f) _hasWorkSpot = false;
        }

        /// <summary>
        /// Goes for the ship's chest: stands at the hatch above it and takes a stack at a time. It never goes down
        /// into the hold, which stays a quiet room.
        /// </summary>
        void Loot(float dt)
        {
            StorageChest chest = _ship != null ? _ship.GetComponentInChildren<StorageChest>() : null;
            if (chest == null || IsFull())
            {
                role = RaidRole.Fighter;
                return;
            }
            ShipHold hold = _ship.GetComponentInChildren<ShipHold>();
            Vector3 at = hold != null && hold.Above != null ? hold.Above.position : chest.Point;
            Vector3 to = at - transform.position;
            if (Flat(to).sqrMagnitude > 1.4f * 1.4f)
            {
                GoTo(at, dt, 1.2f);
                _nextWork = Time.time + stealEvery;
                return;
            }
            _motor.Tick(Vector2.zero, transform.eulerAngles.y, dt);
            Play("Idle");
            if (Time.time < _nextWork) return;
            _nextWork = Time.time + stealEvery;
            Play("PickUp", 0.1f, true);
            for (int i = 0; i < chest.Contents.Size; i++)
            {
                if (chest.Contents[i].IsEmpty) continue;
                chest.Contents.MoveTo(i, Carried);
                SeaFx.Sound("Pickup", at, 0.6f, 25f);
                return;
            }
            // Nothing left to take.
            role = RaidRole.Fighter;
        }

        bool IsFull()
        {
            for (int i = 0; i < Carried.Size; i++)
                if (Carried[i].IsEmpty) return false;
            return true;
        }
    }
}
