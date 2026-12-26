using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    public enum Team { Players, Enemies }

    public sealed class Health : MonoBehaviour
    {
        static readonly List<Health> s_all = new List<Health>();

        [SerializeField] Team team = Team.Enemies;
        [SerializeField, Min(1f)] float max = 100f;

        public static IReadOnlyList<Health> All => s_all;
        public Team Team => team;
        public float Max => max;
        public float Current { get; private set; }
        public bool IsDead => Current <= 0f;
        public bool Invulnerable { get; set; }
        /// <summary>Everything this character deals is multiplied by this, such as while a buff lasts.</summary>
        public float OutgoingScale { get; set; } = 1f;
        /// <summary>Where an invulnerable dash began, while it lasts. An attack that covers this spot was dodged.</summary>
        public Vector3? DodgedFrom { get; set; }

        public event Action<DamageInfo> Damaged;
        /// <summary>Raised on the attacker for every target its hit landed on.</summary>
        public event Action<DamageInfo> DealtDamage;
        public event Action Died;
        /// <summary>A hit would have landed, but this character was invulnerable.</summary>
        public event Action Evaded;

        void Awake() => Current = max;
        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        public void SetMax(float value)
        {
            max = value;
            Current = max;
        }

        public void Restore() => Current = max;

        public void Heal(float amount) => Current = Mathf.Min(max, Current + amount);

        /// <summary>Straight to a value, such as when a save is loaded. Raises nothing.</summary>
        public void SetCurrent(float value) => Current = Mathf.Clamp(value, 0f, max);

        /// <summary>Called only by <see cref="DamageSystem"/>, which decides the final amount.</summary>
        internal void ApplyDamage(float amount, in DamageInfo info)
        {
            Current = Mathf.Max(0f, Current - amount);
            Damaged?.Invoke(info);
            if (IsDead) Died?.Invoke();
        }

        internal void ReportEvaded() => Evaded?.Invoke();

        internal void ReportDealt(in DamageInfo info) => DealtDamage?.Invoke(info);

        /// <summary>Nearest living member of a team. Never assumes there is only one player.</summary>
        public static Health FindNearest(Team team, Vector3 position, float range)
        {
            Health best = null;
            float bestSqr = range * range;
            foreach (Health candidate in s_all)
            {
                if (candidate.team != team || candidate.IsDead) continue;
                float sqr = (candidate.transform.position - position).sqrMagnitude;
                if (sqr > bestSqr) continue;
                bestSqr = sqr;
                best = candidate;
            }
            return best;
        }
    }
}
