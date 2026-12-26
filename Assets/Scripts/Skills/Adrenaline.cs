using System;
using UnityEngine;

namespace AbyssalTide
{
    [Serializable]
    public class AdrenalineSettings
    {
        [Tooltip("Share of the gauge every landed hit adds.")]
        [Range(0f, 1f)] public float GainPerHit = 0.025f;
        [Tooltip("Added on top when a basic attack lands.")]
        [Range(0f, 1f)] public float BasicAttackBonus = 0.055f;
        [Tooltip("Seconds without landing a hit before it starts to fall.")]
        public float DecayDelay = 3f;
        [Tooltip("Share of the gauge lost per second after that.")]
        [Range(0f, 1f)] public float DecayPerSecond = 0.08f;
        [Header("What it strengthens: the swordsman's wild flowers, the gunner's attack speed")]
        public float EmptyPower = 0.4f;
        [Tooltip("Just short of full.")]
        public float HighPower = 1f;
        public float FullPower = 1.5f;
    }

    /// <summary>
    /// Rises with every hit and falls when the fighting stops. A full gauge is worth more than the last step towards it.
    /// <see cref="Power"/> is whatever the class makes of it: damage of the wild flowers, or attack speed.
    /// </summary>
    public sealed class Adrenaline
    {
        readonly AdrenalineSettings _settings;
        float _fallsAt;
        bool _held;

        public Adrenaline(AdrenalineSettings settings) => _settings = settings;

        /// <summary>0 to 1.</summary>
        public float Level { get; private set; }
        public bool IsFull => Level >= 1f;
        public float Power => IsFull ? _settings.FullPower : Mathf.Lerp(_settings.EmptyPower, _settings.HighPower, Level);

        public void OnHit() => Gain(_settings.GainPerHit);
        public void OnBasicAttackHit() => Gain(_settings.BasicAttackBonus);

        /// <summary>Full, and stays so until it is released.</summary>
        public void Hold()
        {
            _held = true;
            Level = 1f;
        }

        public void Release()
        {
            if (!_held) return;
            _held = false;
            _fallsAt = Time.time + _settings.DecayDelay;
        }

        public void Clear()
        {
            _held = false;
            Level = 0f;
        }

        public void Tick(float dt)
        {
            if (!_held && Time.time >= _fallsAt) Level = Mathf.Max(0f, Level - _settings.DecayPerSecond * dt);
        }

        void Gain(float amount)
        {
            Level = Mathf.Min(1f, Level + amount);
            _fallsAt = Time.time + _settings.DecayDelay;
        }
    }
}
