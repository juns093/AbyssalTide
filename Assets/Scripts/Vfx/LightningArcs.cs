using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Jagged sparks jumping from the middle to points around it. Redrawn a few times, like a real discharge.</summary>
    public sealed class LightningArcs : MonoBehaviour
    {
        const int Joints = 9;

        [SerializeField] Material material;
        [SerializeField, Min(1)] int arcs = 6;
        [SerializeField] float radius = 3f, height = 1.4f, width = 0.09f;
        [SerializeField] float jitter = 0.35f;
        [SerializeField] float lifetime = 0.4f, redrawEvery = 0.05f;

        LineRenderer[] _lines;
        float _time, _nextDraw;

        void Awake()
        {
            _lines = new LineRenderer[arcs];
            for (int i = 0; i < arcs; i++)
            {
                var line = new GameObject("Arc").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.useWorldSpace = false;
                line.sharedMaterial = material;
                line.positionCount = Joints;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _lines[i] = line;
            }
        }

        void Update()
        {
            _time += Time.deltaTime;
            if (_time >= lifetime)
            {
                foreach (LineRenderer line in _lines) line.enabled = false;
                enabled = false;
                return;
            }
            if (_time < _nextDraw) return;
            _nextDraw = _time + redrawEvery;

            float left = 1f - _time / lifetime;
            for (int i = 0; i < _lines.Length; i++)
            {
                float angle = (i + Random.value * 0.8f) * 360f / _lines.Length;
                Vector3 end = Quaternion.Euler(0f, angle, 0f) * Vector3.forward * (radius * Random.Range(0.55f, 1f));
                end.y = Random.Range(-0.2f, 1f) * height * 0.5f;
                for (int joint = 0; joint < Joints; joint++)
                {
                    float t = joint / (Joints - 1f);
                    Vector3 point = Vector3.Lerp(Vector3.zero, end, t) + Vector3.up * (Mathf.Sin(t * Mathf.PI) * height * 0.35f);
                    if (joint > 0 && joint < Joints - 1) point += Random.insideUnitSphere * jitter;
                    _lines[i].SetPosition(joint, point);
                }
                _lines[i].startWidth = _lines[i].endWidth = width * (0.35f + 0.65f * left);
            }
        }
    }
}
