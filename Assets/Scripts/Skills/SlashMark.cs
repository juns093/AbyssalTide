using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Cut left on the ground. It lies flat and fades on its own unless the swordsman bursts it,
    /// in which case it erupts and everyone above it is hit.
    /// </summary>
    public sealed class SlashMark : MonoBehaviour
    {
        const float RevealTime = 0.3f;
        const float FadeTime = 0.25f;
        const float PathThreshold = 0.5f;
        const float NoKnockback = 0f; // Straight up, so the next flower of a stack still reaches.

        static readonly int Seed = Shader.PropertyToID("_Seed");
        static readonly int Reveal = Shader.PropertyToID("_Reveal");
        static readonly int Fade = Shader.PropertyToID("_Fade");

        [Tooltip("Flat quad with crossing cuts, for skills used on the spot.")]
        [SerializeField] Renderer roundMark;
        [Tooltip("Flat quad with one long cut, for skills that travel.")]
        [SerializeField] Renderer pathMark;
        [Tooltip("Built for a radius of one metre and scaled to fit.")]
        [SerializeField] GameObject burstEffect;
        [Tooltip("Used instead when this burst opens on top of another one, so a stack does not turn white.")]
        [SerializeField] GameObject layerEffect;
        [SerializeField] GameObject burstHitEffect;
        [Tooltip("Streak one metre long on Z, for the cuts of a field: through the air when one shows, up from the ground when it bursts.")]
        [SerializeField] GameObject cutEffect;

        Health _owner;
        // A ship the mark lies on: its points are kept in the ship's space and it sails along.
        Transform _carrier;
        SlashMark[] _field;
        float _fieldTime;
        Vector3 _start, _end, _hitEnd;
        SlashMarkSpec _spec;
        Renderer _mark;
        MaterialPropertyBlock _block;
        float _attackPower, _scale, _burstSize;
        float _hitRadius;
        float _age, _expiresAt, _visibleUntil, _burstAt, _seed;
        bool _armed, _ended, _layered, _harmless, _shown;

        bool IsPath => (End1 - Start).magnitude > PathThreshold;

        Vector3 Start => _carrier != null ? _carrier.TransformPoint(_start) : _start;
        Vector3 End1 => _carrier != null ? _carrier.TransformPoint(_end) : _end;
        Vector3 HitEnd => _carrier != null ? _carrier.TransformPoint(_hitEnd) : _hitEnd;

        /// <summary>Lies on this ship from now on, so it stays where it was cut while the ship sails.</summary>
        public void Carry(Transform carrier)
        {
            if (carrier == null || _carrier != null) return;
            _carrier = carrier;
            _start = carrier.InverseTransformPoint(_start);
            _end = carrier.InverseTransformPoint(_end);
            _hitEnd = carrier.InverseTransformPoint(_hitEnd);
            transform.SetParent(carrier, true);
        }

        /// <param name="start">Ground point where the mark begins.</param>
        /// <param name="end">Ground point where it ends. Same as start for a round mark.</param>
        /// <param name="visibleTime">The cut may fade from the ground earlier than it can be burst.</param>
        public void Init(Health owner, float attackPower, SlashMarkSpec spec, Vector3 start, Vector3 end, float lifetime, float visibleTime)
        {
            _owner = owner;
            _attackPower = attackPower;
            _spec = spec;
            _hitRadius = spec.Radius;
            _start = start;
            _end = _hitEnd = end;
            _expiresAt = Time.time + lifetime;
            _visibleUntil = Time.time + visibleTime;
            _seed = Random.Range(0f, 50f);
            _block = new MaterialPropertyBlock();

            roundMark.gameObject.SetActive(!IsPath);
            pathMark.gameObject.SetActive(IsPath);
            _mark = IsPath ? pathMark : roundMark;

            // Each mark sits a hair higher than the last, so overlapping ones do not flicker.
            Vector3 lift = Vector3.up * Random.Range(0.02f, 0.05f);
            if (IsPath)
            {
                Vector3 along = end - start;
                transform.SetPositionAndRotation((start + end) * 0.5f + lift, Quaternion.LookRotation(along));
                transform.localScale = new Vector3(spec.Radius * 2f * spec.Look, 1f, along.magnitude + 1.6f);
            }
            else
            {
                transform.SetPositionAndRotation(start + lift, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
                transform.localScale = new Vector3(spec.Radius * 2f * spec.Look, 1f, spec.Radius * 2f * spec.Look);
            }
            ApplyLook();
        }

        /// <summary>Surrounds this mark with cuts that burst along with it. It still hits only once, but as far as they reach.</summary>
        /// <param name="hitEnd">The hit goes on from the start of the mark to here.</param>
        public void Surround(SlashMark[] cuts, Vector3 hitEnd, float reach, float burstTime)
        {
            _hitEnd = _carrier != null ? _carrier.InverseTransformPoint(hitEnd) : hitEnd;
            _field = cuts;
            _fieldTime = burstTime;
            _hitRadius = reach;
        }

        /// <summary>Part of another mark's field: shows up after a moment and never hits anything itself.</summary>
        public void JoinField(float delay)
        {
            _harmless = true;
            _age = -delay;
            _visibleUntil += delay;
            ApplyLook();
        }

        /// <summary>Gone at once, together with its field.</summary>
        public void Remove()
        {
            for (int i = 0; _field != null && i < _field.Length; i++)
                if (_field[i] != null) _field[i].Remove();
            Destroy(gameObject);
        }

        /// <summary>Starts the wait for a burst over.</summary>
        public void Refresh(float lifetime)
        {
            if (_ended) return;
            _expiresAt = Time.time + lifetime;
            _visibleUntil = Time.time + lifetime;
        }

        /// <param name="sizeScale">Only changes how large the burst looks.</param>
        /// <param name="layered">Whether it opens on top of another burst.</param>
        /// <param name="density">Share of the surrounding cuts that erupt; the others only vanish.</param>
        public void Burst(float delay, float powerScale, float sizeScale = 1f, bool layered = false, float density = 1f)
        {
            if (_armed) return;
            for (int i = 0; _field != null && i < _field.Length; i++)
            {
                float order = (i + 1f) / _field.Length;
                // Spread the ones that erupt evenly over the field.
                if (Mathf.Floor((i + 1) * density) > Mathf.Floor(i * density)) _field[i].Burst(delay + order * _fieldTime, 0f, 1f, true);
                else _field[i].Invoke(nameof(End), delay + order * _fieldTime);
            }
            _burstSize = sizeScale;
            _layered = layered;
            _armed = true;
            _burstAt = Time.time + delay;
            _scale = powerScale;
        }

        void Update()
        {
            _age += Time.deltaTime;
            if (_harmless && !_shown && _age > 0f)
            {
                _shown = true;
                SpawnCut(Random.Range(0.5f, 2f), Random.Range(-30f, 30f), 1f, 1f);
            }
            if (!_ended)
            {
                if (_armed && Time.time >= _burstAt) Explode();
                else if (!_armed && Time.time >= _expiresAt - FadeTime) End();
            }
            else if (Time.time >= _expiresAt)
            {
                Destroy(gameObject);
                return;
            }
            ApplyLook();
        }

        void End()
        {
            _ended = true;
            _expiresAt = Time.time + FadeTime;
        }

        void ApplyLook()
        {
            // Marks wait out the awakening unseen, and there can be many.
            float fade = Mathf.Clamp01((Mathf.Min(_visibleUntil, _expiresAt) - Time.time) / FadeTime);
            _mark.enabled = fade > 0f && _age > 0f;
            if (!_mark.enabled) return;
            _block.SetFloat(Seed, _seed);
            _block.SetFloat(Reveal, Mathf.Clamp01(_age / RevealTime));
            _block.SetFloat(Fade, fade);
            _mark.SetPropertyBlock(_block);
        }

        void Explode()
        {
            End();
            _visibleUntil = _expiresAt; // The cut lights up once more as it opens.
            if (_harmless)
            {
                SpawnCut(1.3f, Random.Range(50f, 80f) * (Random.value < 0.5f ? 1f : -1f), 1.6f, 1.2f);
                return;
            }
            SpawnBurst();

            // One capsule covers round marks (upright) and path marks (along the path).
            Vector3 start = Start, hitEnd = HitEnd;
            Vector3 from = IsPath ? start + Vector3.up : start;
            Vector3 to = IsPath ? hitEnd + Vector3.up : start + Vector3.up * _spec.Height;
            DamageSystem.DealInCapsule(from, to, _hitRadius, (start + hitEnd) * 0.5f, NoKnockback, new DamageInfo
            {
                Attacker = _owner,
                Amount = _attackPower * _spec.Power * _scale,
                LaunchHeight = _spec.LaunchHeight,
                Stun = 0.6f,
                HitStop = 0.03f,
                Shake = 0.62f,
                HitEffect = burstHitEffect,
            });
        }

        void SpawnCut(float height, float pitch, float width, float length)
        {
            if (cutEffect == null) return;
            Vector3 start = Start, end = End1;
            Vector3 along = end - start;
            if (along.sqrMagnitude < 0.0001f) along = transform.forward;
            Quaternion rotation = Quaternion.LookRotation(along) * Quaternion.Euler(pitch, 0f, Random.Range(0f, 90f));
            GameObject cut = Instantiate(cutEffect, (start + end) * 0.5f + Vector3.up * height, rotation, _carrier);
            cut.transform.localScale = new Vector3(width, width, along.magnitude * length);
        }

        void SpawnBurst()
        {
            GameObject effect = _layered ? layerEffect : burstEffect;
            if (effect == null) return;
            Vector3 start = Start, end = End1;
            int count = IsPath ? Mathf.Max(2, Mathf.RoundToInt((end - start).magnitude / (_spec.Radius * 1.6f))) : 1;
            for (int i = 0; i < count; i++)
            {
                Vector3 position = count == 1 ? start : Vector3.Lerp(start, end, i / (count - 1f));
                GameObject burst = Instantiate(effect, position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), _carrier);
                // Sized in the world, whatever the ship's own scale.
                Vector3 lossy = _carrier != null ? _carrier.lossyScale : Vector3.one;
                float size = _spec.Radius * _spec.Look * _burstSize;
                burst.transform.localScale = new Vector3(size / lossy.x, size / lossy.y, size / lossy.z);
            }
        }
    }
}
