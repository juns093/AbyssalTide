using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Left-click attack driven by <see cref="ClassDefinition"/>: a melee combo, plus shooting
    /// for classes that have it. Gunners swap to the combo when an enemy is close in front.
    /// </summary>
    [RequireComponent(typeof(Health), typeof(CharacterMotor))]
    public sealed class BasicAttack : MonoBehaviour
    {
        const float ChestHeight = 1.2f;
        const float ComboResetDelay = 0.6f;
        const float LungeReach = 3.6f;
        const float LungeSpacing = 1.35f;
        const float LungeMax = 2f;

        ClassDefinition _class;
        Health _health;
        CharacterMotor _motor;
        CharacterVisual _visual;
        AttackStep _step;
        float _timer, _cooldown, _idleTime;
        int _comboIndex, _shotIndex;
        bool _hitPending, _buffered;

        /// <summary>Step and its index in the combo.</summary>
        public event Action<AttackStep, int> MeleeStarted;
        /// <summary>A melee step hit this many opponents.</summary>
        public event Action<AttackStep, int> MeleeLanded;
        public event Action<int> Fired;
        /// <summary>A shot struck this opponent.</summary>
        public event Action<Health> ShotLanded;
        public event Action Cancelled;

        public bool IsBusy => _cooldown > 0f;
        /// <summary>Replaces the class's hit effect while set.</summary>
        public GameObject HitEffectOverride { get; set; }
        /// <summary>Replaces the class's muzzle flash while set.</summary>
        public GameObject MuzzleOverride { get; set; }
        /// <summary>Attacks this many times faster. 1 is normal.</summary>
        public float SpeedScale { get; set; } = 1f;

        /// <summary>Melee plants the feet; shooting keeps most of the mobility.</summary>
        public float MoveSpeedScale => !IsBusy ? 1f : _step != null ? 0.2f : 0.75f;

        void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<CharacterMotor>();
            _visual = GetComponent<CharacterVisual>();
        }

        public void SetClass(ClassDefinition definition)
        {
            _class = definition;
            Cancel();
        }

        public void Cancel()
        {
            _step = null;
            _hitPending = false;
            _buffered = false;
            _cooldown = 0f;
            _comboIndex = 0;
            Cancelled?.Invoke();
        }

        public void Tick(in CharacterIntent intent, float dt)
        {
            // Clicks made during a swing or hit stop are kept for the next step.
            _buffered |= intent.AttackPressed;
            if (dt <= 0f) return;

            if (IsBusy)
            {
                _timer += dt;
                _cooldown -= dt;
                if (_hitPending && _timer >= _step.Windup) LandMelee();
                if (IsBusy) return;
                _idleTime = 0f;
            }

            if (_buffered || intent.AttackHeld)
            {
                _buffered = false;
                StartAttack(intent);
                return;
            }

            _idleTime += dt;
            if (_idleTime > ComboResetDelay) _comboIndex = 0;
        }

        void StartAttack(in CharacterIntent intent)
        {
            if (_class.Ranged.Enabled) Fire(intent.AimPoint);
            else if (_class.MeleeCombo.Length > 0) StartMelee();
        }

        void StartMelee()
        {
            int index = _comboIndex % _class.MeleeCombo.Length;
            _comboIndex = index + 1;
            _step = _class.MeleeCombo[index];
            _timer = 0f;
            _cooldown = _step.Duration / SpeedScale;
            _hitPending = true;
            Lunge();
            MeleeStarted?.Invoke(_step, index);
        }

        /// <summary>Steps in to sword distance when an enemy is ahead, instead of overshooting or falling short.</summary>
        void Lunge()
        {
            Health target = AimQuery.FindInCone(_health, transform.position + Vector3.up, transform.forward, LungeReach, 50f);
            if (target == null)
            {
                _motor.AddImpulse(transform.forward * _step.Lunge);
                return;
            }
            Vector3 gap = target.transform.position - transform.position;
            gap.y = 0f;
            _motor.Slide(gap.normalized * Mathf.Clamp(gap.magnitude - LungeSpacing, 0f, LungeMax));
        }

        void LandMelee()
        {
            _hitPending = false;
            Vector3 centre = transform.position + Vector3.up * ChestHeight + transform.forward * _step.Reach;
            AttackStep step = _step;
            int hits = DamageSystem.DealInCapsule(centre, centre, _step.Radius, transform.position, _step.Knockback, new DamageInfo
            {
                Attacker = _health,
                Amount = _class.AttackPower * _step.Power,
                Cut = _visual.CutDirection,
                HitStop = _step.HitStop,
                HitEffect = HitEffectOverride != null ? HitEffectOverride : _class.HitEffect,
            });
            if (hits > 0) MeleeLanded?.Invoke(step, hits);
        }

        /// <summary>
        /// A hitscan shot: it lands at once and no bullet is drawn, only the flash at the muzzle and the
        /// hit where it struck. Nothing past the range is reached.
        /// </summary>
        void Fire(Vector3 aimPoint)
        {
            RangedAttack ranged = _class.Ranged;
            _step = null;
            _hitPending = false;
            _cooldown = ranged.Interval / SpeedScale;
            _comboIndex = 0;

            Vector3 chest = transform.position + Vector3.up * ChestHeight;
            Vector3 direction = (aimPoint - chest).normalized;
            GameObject hitEffect = HitEffectOverride != null ? HitEffectOverride : _class.HitEffect;

            if (AimQuery.Raycast(new Ray(chest, direction), ranged.Range, transform, out RaycastHit hit))
            {
                Health target = hit.collider.GetComponentInParent<Health>();
                bool landed = DamageSystem.Deal(target, new DamageInfo
                {
                    Attacker = _health,
                    Amount = _class.AttackPower * ranged.Power,
                    Knockback = new Vector3(direction.x, 0f, direction.z).normalized * ranged.Knockback,
                    HitStop = ranged.HitStop,
                    HitEffect = hitEffect,
                });
                if (landed) ShotLanded?.Invoke(target);
                // Walls and the ground still show where the shot went.
                else if (target == null && hitEffect != null) Instantiate(hitEffect, hit.point, Quaternion.identity).transform.localScale *= 0.6f;
            }

            Fired?.Invoke(_shotIndex);
            _visual.MuzzleFlash(MuzzleOverride != null ? MuzzleOverride : ranged.MuzzleEffect, left: _shotIndex % 2 != 0);
            _shotIndex++;
        }
    }
}
