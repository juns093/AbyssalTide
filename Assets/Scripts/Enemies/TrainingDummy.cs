using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Target for testing hits. With attacks on, it warns with a ground marker and strikes, so
    /// player damage can be tested before real enemies exist.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(CharacterMotor), typeof(HitReaction))]
    [RequireComponent(typeof(HitStop))]
    public sealed class TrainingDummy : MonoBehaviour
    {
        const float HomeTolerance = 0.3f;

        [SerializeField] GameObject visual;
        [SerializeField] float respawnDelay = 2.5f;
        [SerializeField] float returnHomeDelay = 3f;

        [Header("Attack")]
        [SerializeField] bool attacks;
        [SerializeField] GameObject warningMarker;
        [SerializeField] float attackRange = 2.5f;
        [SerializeField] float warningTime = 0.8f;
        [SerializeField] float attackInterval = 2f;
        [SerializeField] float damage = 15f;
        [SerializeField] float knockback = 9f;

        Health _health;
        CharacterMotor _motor;
        HitReaction _reaction;
        HitStop _hitStop;
        CharacterController _controller;
        Vector3 _home;
        Quaternion _homeRotation;
        float _respawnAt, _cooldown, _warning;

        void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<CharacterMotor>();
            _reaction = GetComponent<HitReaction>();
            _hitStop = GetComponent<HitStop>();
            _controller = GetComponent<CharacterController>();
            _home = transform.position;
            _homeRotation = transform.rotation;
            warningMarker.transform.localScale = new Vector3(attackRange * 2f, 0.02f, attackRange * 2f);
            warningMarker.SetActive(false);
        }

        void OnEnable() => _health.Died += OnDied;
        void OnDisable() => _health.Died -= OnDied;

        void OnDied()
        {
            _respawnAt = Time.time + respawnDelay;
            StopWarning();
            visual.SetActive(false);
            _controller.enabled = false;
        }

        void Update()
        {
            if (_health.IsDead)
            {
                if (Time.time >= _respawnAt) Respawn();
                return;
            }

            float dt = _hitStop.DeltaTime;
            Vector2 move = Vector2.zero;
            float yaw = transform.eulerAngles.y;

            if (_reaction.IsStunned)
            {
                _motor.Tick(move, yaw, dt);
                return;
            }

            Vector3 toHome = _home - transform.position;
            toHome.y = 0f;
            bool rested = Time.time > _reaction.LastHitTime + returnHomeDelay;
            if (rested) _health.Restore(); // Ready for the next combo.
            bool returning = rested && _warning <= 0f && toHome.magnitude > HomeTolerance;

            if (returning)
            {
                yaw = Quaternion.LookRotation(toHome).eulerAngles.y;
                move = Vector2.up;
            }
            else if (attacks)
            {
                yaw = TickAttack(yaw, dt);
            }

            _motor.Tick(move, yaw, dt);
        }

        float TickAttack(float yaw, float dt)
        {
            if (_warning > 0f)
            {
                _warning -= dt;
                if (_warning <= 0f) Strike();
                return yaw;
            }

            _cooldown -= dt;
            Health target = Health.FindNearest(Team.Players, transform.position, attackRange * 2f);
            if (target == null) return yaw;

            Vector3 offset = target.transform.position - transform.position;
            offset.y = 0f;
            if (_cooldown <= 0f && offset.magnitude <= attackRange)
            {
                _warning = warningTime;
                warningMarker.SetActive(true);
            }
            return offset.sqrMagnitude > 0.01f ? Quaternion.LookRotation(offset).eulerAngles.y : yaw;
        }

        void Strike()
        {
            StopWarning();
            _cooldown = attackInterval;

            foreach (Health other in Health.All)
            {
                if (other.Team == _health.Team) continue;
                Vector3 offset = other.transform.position - transform.position;
                bool dodged = other.DodgedFrom is Vector3 from && Reaches(from - transform.position);
                if (!dodged && !Reaches(offset)) continue;
                offset.y = 0f;

                DamageSystem.Deal(other, new DamageInfo
                {
                    Attacker = _health,
                    Amount = damage,
                    Knockback = offset.normalized * knockback,
                    HitStop = 0.06f,
                });
            }
        }

        /// <summary>The marker is on the ground, so jumping over the strike avoids it.</summary>
        bool Reaches(Vector3 offset) =>
            Mathf.Abs(offset.y) <= 1f && new Vector2(offset.x, offset.z).magnitude <= attackRange;

        void StopWarning()
        {
            _warning = 0f;
            warningMarker.SetActive(false);
        }

        void Respawn()
        {
            visual.SetActive(true);
            _motor.Teleport(_home, _homeRotation);
            _health.Restore();
            _cooldown = attackInterval;
        }
    }
}
