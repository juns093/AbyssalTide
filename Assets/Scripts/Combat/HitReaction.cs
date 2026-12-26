using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Shared response to being hit: knockback, launch, stun, colour flash.</summary>
    [RequireComponent(typeof(Health), typeof(CharacterMotor))]
    public sealed class HitReaction : MonoBehaviour
    {
        const float HeavyKnockbackScale = 0.25f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("Big enemies and bosses: cannot be launched and are barely pushed.")]
        [SerializeField] bool heavy;
        [SerializeField] float stunDuration = 0.2f;
        [Tooltip("How long a hit in mid-air keeps the target up.")]
        [SerializeField] float airHoldDuration = 0.35f;
        [SerializeField] float flashDuration = 0.1f;
        [SerializeField] Color flashColor = new Color(1f, 0.25f, 0.2f);

        Health _health;
        CharacterMotor _motor;
        MaterialPropertyBlock _block;
        Renderer[] _flashed = Array.Empty<Renderer>();
        float _stunUntil, _flashUntil;
        bool _flashing;

        public bool IsHeavy => heavy;
        public bool IsStunned => Time.time < _stunUntil;
        /// <summary>Still takes damage, but is not stunned or moved by it.</summary>
        public bool SuperArmor { get; set; }
        public float LastHitTime { get; private set; } = float.NegativeInfinity;

        void Awake()
        {
            _health = GetComponent<Health>();
            _motor = GetComponent<CharacterMotor>();
            _block = new MaterialPropertyBlock();
            _block.SetColor(BaseColor, flashColor);
        }

        void OnEnable() => _health.Damaged += OnDamaged;

        void OnDisable()
        {
            _health.Damaged -= OnDamaged;
            ClearFlash();
        }

        void OnDamaged(DamageInfo info)
        {
            LastHitTime = Time.time;
            Flash();
            if (info.HitEffect != null) Instantiate(info.HitEffect, HitPoint(info), Quaternion.identity);
            if (SuperArmor || info.Light) return;

            _stunUntil = Mathf.Max(_stunUntil, Time.time + Mathf.Max(stunDuration, info.Stun));
            _motor.AddImpulse(heavy ? info.Knockback * HeavyKnockbackScale : info.Knockback);

            if (heavy) return;
            if (info.LaunchHeight > 0f) _motor.Launch(info.LaunchHeight);
            else if (!_motor.IsGrounded) _motor.Hover(airHoldDuration);
        }

        /// <summary>Chest height, on the side facing the attacker so the spark is not hidden inside the body.</summary>
        Vector3 HitPoint(DamageInfo info)
        {
            Vector3 point = transform.position + Vector3.up * (1.1f * transform.lossyScale.y);
            if (info.Attacker == null) return point;
            Vector3 towards = info.Attacker.transform.position - transform.position;
            towards.y = 0f;
            return point + towards.normalized * (0.35f * transform.lossyScale.x) + UnityEngine.Random.insideUnitSphere * 0.2f;
        }

        void Flash()
        {
            ClearFlash();
            _flashUntil = Time.time + flashDuration;
            _flashing = true;
            _flashed = Array.FindAll(GetComponentsInChildren<Renderer>(), r => r is MeshRenderer || r is SkinnedMeshRenderer);
            foreach (Renderer r in _flashed) r.SetPropertyBlock(_block);
        }

        void Update()
        {
            if (_flashing && Time.time >= _flashUntil) ClearFlash();
        }

        void ClearFlash()
        {
            if (!_flashing) return;
            foreach (Renderer r in _flashed)
                if (r != null) r.SetPropertyBlock(null);
            _flashing = false;
        }
    }
}
