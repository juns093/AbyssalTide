using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Effect that sits on a character for as long as a status lasts, and goes when the character dies.</summary>
    public sealed class StatusShell : MonoBehaviour
    {
        const float FadeTime = 0.18f;

        Health _wearer;
        float _time, _duration;
        Vector3 _scale;

        public static void Attach(GameObject prefab, Health wearer, float duration)
        {
            if (prefab == null || wearer.IsDead) return;
            StatusShell shell = Instantiate(prefab, wearer.transform, false).GetComponent<StatusShell>();
            shell._wearer = wearer;
            shell._duration = duration;
            shell._scale = shell.transform.localScale;
            shell.Update();
        }

        void Update()
        {
            if (_wearer == null || _wearer.IsDead || _time >= _duration)
            {
                Destroy(gameObject);
                return;
            }
            _time += Time.deltaTime;
            float shown = Mathf.Min(_time / 0.06f, (_duration - _time) / FadeTime);
            transform.localScale = _scale * Mathf.Clamp01(shown);
        }
    }
}
