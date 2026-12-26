using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace AbyssalTide
{
    /// <summary>
    /// Health as a ring around an orb. Adrenaline burns as blue fire: out of the rim all round, taller as the gauge
    /// fills and blazing up once it is full, when a compass sits inside the orb; else inside the orb itself.
    /// Dash charges sit beside it.
    /// </summary>
    public sealed class VitalsOrb : MonoBehaviour
    {
        const float LevelSpeed = 6f, BlazeSpeed = 5f;
        const float TrailDelay = 0.35f, TrailSpeed = 0.6f;

        static readonly int Level = Shader.PropertyToID("_Level");
        static readonly int Blaze = Shader.PropertyToID("_Blaze");
        static readonly int Fill = Shader.PropertyToID("_Fill");
        static readonly int Trail = Shader.PropertyToID("_Trail");
        static readonly int Tint = Shader.PropertyToID("_Tint");
        static readonly int FlameTime = Shader.PropertyToID("_FlameTime");
        static readonly int InsideFire = Shader.PropertyToID("_InsideFire");

        [SerializeField] Image fire, health;
        [Tooltip("Shown in place of the fire for classes without adrenaline.")]
        [SerializeField] Image emblem;
        [Tooltip("The small map in the orb. With it, the fire moves out onto the rim.")]
        [SerializeField] CompassMap compass;
        [SerializeField] Image dashTemplate;
        [SerializeField] Sprite dashReady, dashSpent;
        [SerializeField] float dashSpacing = 26f;

        readonly List<Image> _dashes = new List<Image>();
        Material _fire, _health;
        float _level, _blaze, _trail = 1f, _lastHealth = 1f, _trailFallsAt, _flameTime;

        void Awake()
        {
            // Own copies, so the shared assets are never written to.
            _fire = fire.material = new Material(fire.material);
            _health = health.material = new Material(health.material);
            _fire.SetFloat(InsideFire, compass != null ? 0f : 1f);
            dashTemplate.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            Destroy(_fire);
            Destroy(_health);
        }

        public void Show(PlayerCharacter player)
        {
            ShowHealth(player.Health.Current / player.Health.Max, player.Class.Accent);
            ShowAdrenaline(player.Skills?.Adrenaline);
            emblem.enabled = compass == null && player.Skills?.Adrenaline == null && player.Class.Emblem != null;
            emblem.sprite = player.Class.Emblem;
            ShowDashes(player.Motor);
        }

        void ShowHealth(float ratio, Color tint)
        {
            if (ratio < _lastHealth) _trailFallsAt = Time.time + TrailDelay;
            _lastHealth = ratio;
            if (Time.time >= _trailFallsAt) _trail = Mathf.MoveTowards(_trail, ratio, TrailSpeed * Time.deltaTime);
            _trail = Mathf.Max(_trail, ratio);
            _health.SetFloat(Fill, ratio);
            _health.SetFloat(Trail, _trail);
            _health.SetColor(Tint, tint);
        }

        void ShowAdrenaline(Adrenaline adrenaline)
        {
            float dt = Time.deltaTime;
            _level = Mathf.Lerp(_level, adrenaline != null ? adrenaline.Level : 0f, 1f - Mathf.Exp(-LevelSpeed * dt));
            _blaze = Mathf.Lerp(_blaze, adrenaline != null && adrenaline.IsFull ? 1f : 0f, 1f - Mathf.Exp(-BlazeSpeed * dt));
            // Burns faster the fuller it is. Adding it up here keeps the flames from jumping when the speed changes.
            _flameTime += dt * Mathf.Lerp(0.55f, 1.15f, _level) * (1f + 0.5f * _blaze);
            fire.enabled = true;
            _fire.SetFloat(Level, adrenaline != null ? _level : -1f);
            _fire.SetFloat(Blaze, _blaze);
            _fire.SetFloat(FlameTime, _flameTime);
        }

        void ShowDashes(CharacterMotor motor)
        {
            while (_dashes.Count < motor.Stats.DashCharges)
            {
                Image dash = Instantiate(dashTemplate, dashTemplate.transform.parent);
                dash.rectTransform.anchoredPosition += new Vector2(dashSpacing * _dashes.Count, 0f);
                _dashes.Add(dash);
            }
            for (int i = 0; i < _dashes.Count; i++)
            {
                _dashes[i].gameObject.SetActive(i < motor.Stats.DashCharges);
                _dashes[i].sprite = i < motor.DashCharges ? dashReady : dashSpent;
            }
        }
    }
}
