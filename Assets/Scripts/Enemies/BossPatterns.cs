using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// What a raid's master does between plain blows: four set pieces taken in turn, never the same one twice running.
    /// Nothing is shot at the player; everything comes down from above or rushes in, and is there to be dodged.
    /// Every one is shown before it lands, by a cast pose and a dark red warning on the floor, and none of them can be
    /// broken off by hitting the master: it shrugs off blows and finishes what it began.
    /// <list type="bullet">
    /// <item>Cannonballs falling out of the dark onto circles marked round the player, wave after wave.</item>
    /// <item>A leap high into the air and down onto where the player stood.</item>
    /// <item>A charge straight across the room along a marked strip.</item>
    /// <item>Four long strips in a cross that are cut at once; a hurt master follows with a second cross turned half way.</item>
    /// </list>
    /// Below half health it casts faster and does more of each.
    /// </summary>
    [RequireComponent(typeof(MeleeEnemy))]
    public sealed class BossPatterns : MonoBehaviour
    {
        const float RaisedAt = 0.29f; // The moment in the sword swing where the blade is up, before it comes down.
        const int PatternCount = 4;
        static readonly Color StrikeColor = new Color(0.85f, 0.12f, 0.08f, 0.9f);

        MeleeEnemy _melee;
        Health _health;
        CharacterMotor _motor;
        CharacterController _controller;
        Coroutine _running;
        float _damage, _nextAt;
        int _last = -1;
        readonly List<int> _bag = new List<int>();
        readonly List<GroundWarning> _warnings = new List<GroundWarning>();
        readonly List<GameObject> _balls = new List<GameObject>();
        readonly HashSet<Health> _struck = new HashSet<Health>();

        public bool Busy => _running != null;
        /// <summary>The way it faces while casting.</summary>
        public float Yaw { get; private set; }
        /// <summary>True while a set piece moves the body itself (in the air), so nothing else should.</summary>
        public bool Steering { get; private set; }
        bool Hurt => _health.Current < _health.Max * 0.5f;
        /// <summary>Cast times shrink once it is hurt.</summary>
        float Pace => Hurt ? 0.75f : 1f;

        public void Setup(MeleeEnemy melee, float damage)
        {
            _melee = melee;
            _health = GetComponent<Health>();
            _motor = GetComponent<CharacterMotor>();
            _controller = GetComponent<CharacterController>();
            _damage = damage;
            _nextAt = Time.time + 2f;
        }

        /// <summary>Begins the next set piece if it is time. False while it should go on fighting plainly.</summary>
        public bool TryStart(PlayerCharacter player)
        {
            if (Busy || player == null || Time.time < _nextAt) return false;
            if (_bag.Count == 0)
            {
                for (int i = 0; i < PatternCount; i++) _bag.Add(i);
                for (int i = 0; i < _bag.Count; i++)
                {
                    int j = Random.Range(i, _bag.Count);
                    (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
                }
                if (_bag[0] == _last) (_bag[0], _bag[_bag.Count - 1]) = (_bag[_bag.Count - 1], _bag[0]);
            }
            _last = _bag[0];
            _bag.RemoveAt(0);
            Yaw = YawTo(player.transform.position);
            _running = StartCoroutine(Run(_last, player));
            return true;
        }

        public void Stop()
        {
            StopAllCoroutines();
            _running = null;
            Land();
            foreach (GroundWarning warning in _warnings)
                if (warning != null) warning.Cancel();
            _warnings.Clear();
            foreach (GameObject ball in _balls)
                if (ball != null) Destroy(ball);
            _balls.Clear();
        }

        void OnDisable() => Stop();

        IEnumerator Run(int pattern, PlayerCharacter player)
        {
            switch (pattern)
            {
                case 0: yield return Rain(player); break;
                case 1: yield return Leap(player); break;
                case 2: yield return Charge(player); break;
                default: yield return Cross(player); break;
            }
            _melee.Pose("Idle", 1f);
            _warnings.RemoveAll(w => w == null);
            _balls.RemoveAll(b => b == null);
            _running = null;
            // Some plain sword fighting before the next one.
            _nextAt = Time.time + Random.Range(2.5f, 4f) * Pace;
        }

        // ---- The set pieces ----

        /// <summary>Cannonballs out of the dark: circles marked round the player, each with a ball coming down onto it.</summary>
        IEnumerator Rain(PlayerCharacter player)
        {
            yield return Cast(player, 0.7f * Pace, true);
            int waves = Hurt ? 4 : 3, per = Hurt ? 6 : 5;
            for (int w = 0; w < waves; w++)
            {
                Swing();
                Vector3 target = player.transform.position;
                for (int i = 0; i < per; i++)
                {
                    Vector3 at = i == 0 ? target : target + Flat(Random.insideUnitSphere) * Random.Range(3f, 9f);
                    at.y = transform.position.y;
                    float fill = 1.2f * Pace + i * 0.08f;
                    StartCoroutine(Fall(at, 2.4f, fill));
                }
                yield return Wait(0.65f * Pace);
            }
            yield return Wait(1.4f);
        }

        /// <summary>The ball shows high above in the last part of the warning and lands as it fills.</summary>
        IEnumerator Fall(Vector3 at, float radius, float fill)
        {
            const float height = 11f, showFrom = 0.45f;
            GroundWarning warning = GroundWarning.Circle(at, radius, fill).SlowedByBulletTime();
            _warnings.Add(warning);
            GameObject ball = Ball();
            _balls.Add(ball);
            ball.SetActive(false);
            while (warning != null && warning.Progress < 1f)
            {
                float t = Mathf.InverseLerp(showFrom, 1f, warning.Progress);
                ball.SetActive(t > 0f);
                // Falls faster and faster, as a dropped thing does.
                ball.transform.position = at + Vector3.up * (0.45f + height * (1f - t * t));
                yield return null;
            }
            Destroy(ball);
            Ring(at, radius);
            PlayerCharacter player = PlayerCharacter.Local;
            if (player == null) yield break;
            Vector3 to = player.transform.position - at;
            if (Mathf.Abs(to.y) < 2.5f && Flat(to).sqrMagnitude < radius * radius)
                DamageSystem.Deal(player.Health, new DamageInfo
                {
                    Attacker = _health, Amount = _damage * 1.1f, Stun = 0.3f, HitStop = 0.06f, Shake = 0.5f, Knockback = Flat(to).normalized * 8f,
                });
        }

        /// <summary>Crouches, leaps high and comes down on where the player stood, knocking everyone near away.</summary>
        IEnumerator Leap(PlayerCharacter player)
        {
            const float radius = 4f, crouch = 0.35f, peak = 5.5f;
            int leaps = Hurt ? 2 : 1;
            for (int n = 0; n < leaps; n++)
            {
                Vector3 target = player.transform.position;
                target.y = transform.position.y;
                float fill = 1.25f * Pace;
                _warnings.Add(GroundWarning.Circle(target, radius, fill));
                Yaw = YawTo(target);
                Raise();
                yield return Wait(crouch);

                Vector3 from = transform.position;
                Steering = true;
                if (_controller != null) _controller.enabled = false;
                _melee.Pose("Jump", 1f);
                float air = Mathf.Max(0.3f, fill - crouch);
                for (float t = 0f; t < air; t += Time.deltaTime)
                {
                    float s = t / air;
                    transform.position = Vector3.Lerp(from, target, s) + Vector3.up * (Mathf.Sin(s * Mathf.PI) * peak);
                    transform.rotation = Quaternion.Euler(0f, Yaw, 0f);
                    yield return null;
                }
                transform.position = target;
                Land();
                Swing();
                Ring(target, radius);
                Ring(target, radius * 0.6f);
                if (PlayerCharacter.Local != null)
                {
                    Vector3 to = PlayerCharacter.Local.transform.position - target;
                    if (Mathf.Abs(to.y) < 2.5f && Flat(to).sqrMagnitude < radius * radius)
                        DamageSystem.Deal(PlayerCharacter.Local.Health, new DamageInfo
                        {
                            Attacker = _health, Amount = _damage * 1.4f, Stun = 0.5f, HitStop = 0.1f, Shake = 0.9f, Knockback = Flat(to).normalized * 13f,
                        });
                }
                yield return Wait(0.7f * Pace);
            }
        }

        /// <summary>Back on its own feet after being moved by hand.</summary>
        void Land()
        {
            if (!Steering) return;
            Steering = false;
            if (_controller != null) _controller.enabled = true;
            Physics.SyncTransforms();
        }

        IEnumerator Charge(PlayerCharacter player)
        {
            int charges = Hurt ? 2 : 1;
            for (int c = 0; c < charges; c++)
            {
                Yaw = YawTo(player.transform.position);
                Vector3 way = Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward;
                float length = Mathf.Clamp(Flat(player.transform.position - transform.position).magnitude + 7f, 10f, 22f);
                float fill = 1.0f * Pace;
                // The strip stays where it was drawn: one who sees it in time steps out of it.
                _warnings.Add(GroundWarning.Strip(transform.position, way, length, 3.2f, fill));
                Raise();
                yield return Wait(fill);
                const float speed = 30f;
                float time = length / speed;
                _motor.StartDash(way * length, time, true);
                _melee.Pose("Run", 1.6f);
                _struck.Clear();
                for (float t = 0f; t < time + 0.05f; t += Time.deltaTime)
                {
                    Vector3 chest = transform.position + Vector3.up * 1.2f;
                    DamageSystem.DealInCapsule(chest, chest + way * 0.8f, 1.4f, transform.position, 14f,
                        new DamageInfo { Attacker = _health, Amount = _damage * 1.3f, Stun = 0.45f, HitStop = 0.08f, Shake = 0.7f }, _struck);
                    yield return null;
                }
                _melee.Pose("Idle", 1f);
                yield return Wait(0.5f);
            }
        }

        IEnumerator Cross(PlayerCharacter player)
        {
            Yaw = YawTo(player.transform.position);
            yield return Cast(player, 0.5f * Pace, true);
            yield return Cut(Yaw);
            if (Hurt) yield return Cut(Yaw + 45f);
            yield return Wait(0.3f);
        }

        IEnumerator Cut(float yaw)
        {
            const float length = 24f, width = 2.6f;
            float fill = 1.1f * Pace;
            Vector3 from = transform.position;
            var ways = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                ways[i] = Quaternion.Euler(0f, yaw + i * 90f, 0f) * Vector3.forward;
                _warnings.Add(GroundWarning.Strip(from, ways[i], length, width, fill));
            }
            Raise();
            yield return Wait(fill);
            Swing();
            PlayerCharacter player = PlayerCharacter.Local;
            foreach (Vector3 way in ways)
            {
                Slash(from + Vector3.up * 0.3f, from + Vector3.up * 0.3f + way * length);
                if (player == null) continue;
                Vector3 to = Flat(player.transform.position - from);
                float along = Vector3.Dot(to, way), across = Vector3.Cross(way, to).magnitude;
                if (along > 0f && along < length && across < width * 0.5f + 0.35f && Mathf.Abs(player.transform.position.y - from.y) < 2.5f)
                    DamageSystem.Deal(player.Health, new DamageInfo
                    {
                        Attacker = _health, Amount = _damage * 1.2f, Stun = 0.35f, HitStop = 0.07f, Shake = 0.6f, Knockback = Vector3.Cross(Vector3.up, way) * 6f,
                    });
            }
            yield return Wait(0.35f * Pace);
        }

        // ---- Pieces they are made of ----

        /// <summary>Stands with the blade up and a dark ring round its feet, turning to keep the player in front.</summary>
        IEnumerator Cast(PlayerCharacter player, float seconds, bool turn)
        {
            Raise();
            GroundWarning aura = GroundWarning.Circle(transform.position, 2.4f, seconds, transform);
            _warnings.Add(aura);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                if (turn && player != null) Yaw = Mathf.MoveTowardsAngle(Yaw, YawTo(player.transform.position), 200f * Time.deltaTime);
                yield return null;
            }
        }

        void Raise() => _melee.Pose(_melee.AttackClip, 0.02f, RaisedAt);
        void Swing() => _melee.Pose(_melee.AttackClip, 1.5f, RaisedAt);

        float YawTo(Vector3 point)
        {
            Vector3 to = point - transform.position;
            return Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        static IEnumerator Wait(float seconds)
        {
            for (float t = 0f; t < seconds; t += Time.deltaTime) yield return null;
        }

        static Material s_line, s_iron, s_smoke;
        static Mesh s_sphere;

        /// <summary>A dark iron cannonball with a thin trail of smoke.</summary>
        static GameObject Ball()
        {
            if (s_sphere == null)
            {
                var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s_sphere = temp.GetComponent<MeshFilter>().sharedMesh;
                DestroyImmediate(temp);
                Shader painted = Shader.Find("AbyssalTide/PaintedProp");
                s_iron = new Material(painted != null ? painted : Shader.Find("Universal Render Pipeline/Lit")) { name = "Falling Ball" };
                s_iron.SetColor("_BaseColor", new Color(0.16f, 0.13f, 0.13f));
                s_smoke = Resources.Load<Material>("Fx/SoftParticle");
            }
            var ball = new GameObject("Falling Ball");
            var body = new GameObject("Body");
            body.transform.SetParent(ball.transform, false);
            body.transform.localScale = Vector3.one * 0.9f;
            body.AddComponent<MeshFilter>().sharedMesh = s_sphere;
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = s_iron;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var trail = ball.AddComponent<TrailRenderer>();
            trail.sharedMaterial = s_smoke;
            trail.time = 0.3f;
            trail.widthMultiplier = 0.45f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.startColor = new Color(0.25f, 0.2f, 0.2f, 0.55f);
            trail.endColor = new Color(0.25f, 0.2f, 0.2f, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ball;
        }

        /// <summary>A thin bright line along a cut, gone in a moment.</summary>
        static void Slash(Vector3 from, Vector3 to)
        {
            LineRenderer line = Line("Slash", 2);
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.widthMultiplier = 0.35f;
            line.gameObject.AddComponent<FadeLine>().Setup(0.22f, 0.35f, 0.05f);
        }

        /// <summary>A thin ring that opens out where something lands.</summary>
        static void Ring(Vector3 at, float radius)
        {
            const int n = 40;
            LineRenderer line = Line("Burst", n);
            line.loop = true;
            line.useWorldSpace = false;
            line.transform.position = at + Vector3.up * 0.15f;
            for (int i = 0; i < n; i++)
            {
                float a = i * Mathf.PI * 2f / n;
                line.SetPosition(i, new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius);
            }
            line.widthMultiplier = 0.18f;
            line.transform.localScale = Vector3.one * 0.7f;
            line.gameObject.AddComponent<FadeLine>().Setup(0.28f, 0.18f, 0.04f, 1.1f);
        }

        static LineRenderer Line(string name, int points)
        {
            if (s_line == null) s_line = new Material(Shader.Find("Sprites/Default")) { name = "Boss Strike" };
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial = s_line;
            line.positionCount = points;
            line.numCapVertices = 2;
            line.startColor = line.endColor = StrikeColor;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }
    }

    /// <summary>Thins and fades a strike line away, growing it a little if asked.</summary>
    public sealed class FadeLine : MonoBehaviour
    {
        LineRenderer _line;
        float _life, _from, _to, _grow, _age;
        Color _color;

        public void Setup(float life, float fromWidth, float toWidth, float grow = 1f)
        {
            _line = GetComponent<LineRenderer>();
            _life = life;
            _from = fromWidth;
            _to = toWidth;
            _grow = grow;
            _color = _line.startColor;
        }

        void Update()
        {
            _age += Time.deltaTime;
            float t = Mathf.Clamp01(_age / _life);
            _line.widthMultiplier = Mathf.Lerp(_from, _to, t);
            Color c = _color;
            c.a *= 1f - t;
            _line.startColor = _line.endColor = c;
            if (_grow != 1f) transform.localScale = Vector3.one * Mathf.Lerp(0.7f, _grow, Mathf.Sqrt(t));
            if (t >= 1f) Destroy(gameObject);
        }
    }
}
