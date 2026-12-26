using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Health bars above hurt enemies.</summary>
    public sealed class EnemyBars : MonoBehaviour
    {
        const float HeadHeight = 2.2f, MaxDistance = 30f;

        [SerializeField] Camera view;
        [SerializeField] Canvas canvas;
        [SerializeField] HudBar template;
        [SerializeField] Color color = new Color(0.78f, 0.16f, 0.13f);

        readonly Dictionary<Health, HudBar> _bars = new Dictionary<Health, HudBar>();
        readonly List<Health> _gone = new List<Health>();

        void Awake() => template.gameObject.SetActive(false);

        void LateUpdate()
        {
            foreach (Health health in Health.All)
                if (health.Team == Team.Enemies && !health.IsDead && health.Current < health.Max && !_bars.ContainsKey(health))
                {
                    HudBar bar = Instantiate(template, transform);
                    bar.ResetTrail(1f);
                    _bars.Add(health, bar);
                }

            foreach (KeyValuePair<Health, HudBar> entry in _bars)
            {
                if (entry.Key == null || !entry.Key.isActiveAndEnabled || entry.Key.IsDead || entry.Key.Current >= entry.Key.Max) _gone.Add(entry.Key);
                else Place(entry.Key, entry.Value);
            }
            foreach (Health health in _gone)
            {
                Destroy(_bars[health].gameObject);
                _bars.Remove(health);
            }
            _gone.Clear();
        }

        void Place(Health health, HudBar bar)
        {
            Vector3 screen = view.WorldToScreenPoint(health.transform.position + Vector3.up * HeadHeight);
            bool visible = screen.z > 0f && screen.z <= MaxDistance;
            bar.gameObject.SetActive(visible);
            if (!visible) return;
            ((RectTransform)bar.transform).anchoredPosition = new Vector2(screen.x, screen.y) / canvas.scaleFactor;
            bar.Show(health.Current / health.Max, color);
        }
    }
}
