using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A lightning strike from high above down to where it stands, with a few forks off the main bolt.
    /// Redrawn a few times while it lasts, thinning out, like a real strike.
    /// </summary>
    public sealed class SkyBolt : MonoBehaviour
    {
        const int Joints = 16, ForkJoints = 6;

        [SerializeField] Material material;
        [SerializeField] float height = 16f, width = 0.32f;
        [Tooltip("Sideways wander of the bolt, in metres.")]
        [SerializeField] float jitter = 0.7f;
        [SerializeField, Min(0)] int forks = 3;
        [SerializeField] float lifetime = 0.35f, redrawEvery = 0.05f;

        LineRenderer _bolt;
        LineRenderer[] _forks;
        float _time, _nextDraw;

        void Awake()
        {
            _bolt = NewLine("Bolt", Joints);
            _forks = new LineRenderer[forks];
            for (int i = 0; i < forks; i++) _forks[i] = NewLine("Fork", ForkJoints);
        }

        LineRenderer NewLine(string lineName, int joints)
        {
            var line = new GameObject(lineName).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.positionCount = joints;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        void Update()
        {
            _time += Time.deltaTime;
            if (_time >= lifetime)
            {
                Destroy(gameObject);
                return;
            }
            if (_time < _nextDraw) return;
            _nextDraw = _time + redrawEvery;

            float left = 1f - _time / lifetime;
            float thickness = width * (0.3f + 0.7f * left);
            // From the sky down: it wanders more in the middle than at either end.
            for (int joint = 0; joint < Joints; joint++)
            {
                float t = joint / (Joints - 1f);
                Vector3 point = Vector3.up * (height * (1f - t));
                if (joint > 0 && joint < Joints - 1)
                {
                    Vector2 wander = Random.insideUnitCircle * (jitter * Mathf.Sin(t * Mathf.PI));
                    point += new Vector3(wander.x, 0f, wander.y);
                }
                _bolt.SetPosition(joint, point);
            }
            _bolt.startWidth = thickness * 0.6f;
            _bolt.endWidth = thickness;

            foreach (LineRenderer fork in _forks)
            {
                int from = Random.Range(2, Joints - 4);
                Vector3 start = _bolt.GetPosition(from);
                Vector2 away = Random.insideUnitCircle.normalized * Random.Range(1f, 2.5f);
                Vector3 end = start + new Vector3(away.x, -Random.Range(1.5f, 3.5f), away.y);
                for (int joint = 0; joint < ForkJoints; joint++)
                {
                    float t = joint / (ForkJoints - 1f);
                    Vector3 point = Vector3.Lerp(start, end, t);
                    if (joint > 0) point += Random.insideUnitSphere * (jitter * 0.35f);
                    fork.SetPosition(joint, point);
                }
                fork.startWidth = thickness * 0.45f;
                fork.endWidth = thickness * 0.1f;
            }
        }
    }
}
