using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A bullet to look at. The hit itself is instant; this races after it, growing out of the muzzle and
    /// running into the end point. Its model reaches from -1 to 0 on Z, nose at the origin.
    /// </summary>
    public sealed class FlyingShot : MonoBehaviour
    {
        static readonly int Seed = Shader.PropertyToID("_Seed");

        [SerializeField, Min(1f)] float speed = 75f;
        [SerializeField, Min(0.1f)] float length = 3f;
        [SerializeField, Min(0.1f)] float width = 1f;

        Vector3 _from, _direction;
        float _distance, _travelled;

        public static void Fire(GameObject prefab, Vector3 from, Vector3 to)
        {
            if (prefab == null || (to - from).sqrMagnitude < 0.01f) return;
            Instantiate(prefab, from, Quaternion.LookRotation(to - from)).GetComponent<FlyingShot>().Launch(to);
        }

        void Launch(Vector3 to)
        {
            _from = transform.position;
            _distance = Vector3.Distance(_from, to);
            _direction = (to - _from) / _distance;
            var block = new MaterialPropertyBlock();
            block.SetFloat(Seed, Random.Range(0f, 20f));
            foreach (Renderer part in GetComponentsInChildren<Renderer>()) part.SetPropertyBlock(block);
            // Already out of the barrel on the first frame.
            _travelled = Mathf.Min(length * 0.6f, _distance);
            Place();
        }

        void Update()
        {
            _travelled += speed * Time.deltaTime;
            if (_travelled >= _distance + length) Destroy(gameObject);
            else Place();
        }

        void Place()
        {
            float nose = Mathf.Min(_travelled, _distance);
            float tail = Mathf.Max(_travelled - length, 0f);
            transform.position = _from + _direction * nose;
            transform.localScale = new Vector3(width, width, Mathf.Max(nose - tail, 0.01f));
        }
    }
}
