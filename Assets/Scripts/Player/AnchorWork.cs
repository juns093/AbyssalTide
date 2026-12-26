using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Working the anchor at the bow: F is held down while the player hauls the cable in hand over hand (or pays it
    /// out to let the anchor go). Letting go of F early stops the work; held long enough, the anchor goes.
    /// </summary>
    [DefaultExecutionOrder(106)] // After CharacterRig has posed the body.
    public sealed class AnchorWork : MonoBehaviour
    {
        [SerializeField] PlayerCharacter player;
        [Tooltip("The rope drawn from the hawse into the hands (Rope shader).")]
        [SerializeField] Material cable;
        [Tooltip("Radius of the rope, in metres.")]
        [SerializeField] float cableRadius = 0.028f;
        [Tooltip("Radius of the coil the hauled-in rope is laid down in beside the feet.")]
        [SerializeField] float coilRadius = 0.28f;
        [Tooltip("Turns in the coil at the start and the end of hauling in (paying out runs the other way).")]
        [SerializeField] Vector2 coilTurns = new Vector2(1.2f, 2.8f);
        [Tooltip("Seconds F has to be held.")]
        [SerializeField] float workTime = 1.6f;
        [Tooltip("Seconds for one hand to reach out and pull back in.")]
        [SerializeField] float stroke = 0.75f;

        Ship _ship;
        Transform _grip;
        Vector3 _coilAt; // Where the coil lies, in the ship's own space.
        Vector3 _frontGrip, _backGrip;
        bool _gripsSet;
        RopeLine _rope;
        readonly Vector3[] _pins = new Vector3[3];
        // Hawse to the forward hand: nearly taut under the anchor's weight. Between the hands: a loose bight.
        static readonly int[] Links = { 16, 4 };
        static readonly float[] Slack = { 1.015f, 1.07f };
        const int DropLinks = 8, CoilLinks = 40;
        bool _raising;
        float _progress, _cycle, _weight;
        Transform _hips, _spine, _leftArm, _leftForeArm, _leftHand, _rightArm, _rightForeArm, _rightHand;

        public bool IsWorking => _ship != null;

        void Awake()
        {
            if (player == null) player = GetComponent<PlayerCharacter>();
            _rope = RopeLine.Create(transform, "Anchor Cable", cable, cableRadius);
            _rope.Keep = 0.9f; // Heavy wet rope: it sways, it does not whip about.
        }

        /// <summary>Takes hold of the cable, if the player stands at the anchor post.</summary>
        public bool Begin(Ship ship)
        {
            if (IsWorking || ship == null || ship.AnchorPost == null || !ship.CanReachAnchor(player.transform.position)) return false;
            _ship = ship;
            _raising = ship.AnchorDown;
            _progress = _cycle = 0f;
            Vector3 toHawse = Vector3.ProjectOnPlane(ship.Hawse.position - ship.AnchorPost.position, Vector3.up);
            _grip = new GameObject("Anchor Grip").transform;
            _grip.SetParent(ship.transform, false);
            _grip.SetPositionAndRotation(ship.AnchorPost.position, Quaternion.LookRotation(toHawse.sqrMagnitude > 0.01f ? toHawse : ship.transform.forward));
            player.TakeHold(_grip);
            _coilAt = ship.transform.InverseTransformPoint(CoilSpot(_grip.position, _grip.forward, _grip.right));
            return true;
        }

        /// <summary>Called every frame with whether F is still down.</summary>
        public void Hold(bool held)
        {
            if (IsWorking && !held) Stop();
        }

        public void Stop()
        {
            if (!IsWorking) return;
            _ship = null;
            _weight = 0f;
            _rope.Visible = false;
            if (player.Motor.Seat == _grip) player.LetGo();
            else player.Visual.NeedHands(false);
            if (_grip != null) Destroy(_grip.gameObject);
            _grip = null;
        }

        void Update()
        {
            if (!IsWorking) return;
            if (player.Health.IsDead || _grip == null || player.Motor.Seat != _grip)
            {
                Stop();
                return;
            }
            // Hands first: the weapons go away before the work starts.
            if (!player.Visual.HandsFree) return;
            float dt = Time.deltaTime;
            _progress += dt;
            _cycle += (_raising ? 1f : -1f) * dt / stroke;
            if (_progress >= workTime)
            {
                Ship ship = _ship;
                Stop();
                ship.ToggleAnchor();
            }
        }

        void Bind()
        {
            if (_rightHand != null && _rightHand.gameObject.activeInHierarchy) return;
            _hips = Bone("Hips"); _spine = Bone("Spine1") ?? Bone("Spine");
            _leftArm = Bone("LeftArm"); _leftForeArm = Bone("LeftForeArm"); _leftHand = Bone("LeftHand");
            _rightArm = Bone("RightArm"); _rightForeArm = Bone("RightForeArm"); _rightHand = Bone("RightHand");
        }

        Transform Bone(string name)
        {
            foreach (Transform bone in GetComponentsInChildren<Transform>(false))
                if (bone.name == "mixamorig:" + name || bone.name == name) return bone;
            return null;
        }

        void LateUpdate()
        {
            bool working = IsWorking && player.Visual.HandsFree;
            _weight = Mathf.MoveTowards(_weight, working ? 1f : 0f, Time.deltaTime / 0.2f);
            _rope.Visible = working && _weight > 0.5f;
            if (_weight <= 0f || !IsWorking) return;
            Bind();
            if (_leftHand == null || _rightHand == null) return;

            float w = Mathf.SmoothStep(0f, 1f, _weight);
            Vector3 forward = transform.forward, side = transform.right, up = Vector3.up;
            Vector3 feet = transform.position;

            // Leaning back into each pull, the knees giving a little.
            float pull = Mathf.Sin(_cycle * Mathf.PI * 4f);
            if (_hips != null)
            {
                _hips.position += (-forward * 0.06f + up * (-0.05f + pull * 0.015f)) * w;
                if (_spine != null) _spine.rotation = Quaternion.AngleAxis((-9f + pull * 3f) * w, side) * _spine.rotation;
            }

            Vector3 left = Hand(_cycle, -1f, feet, forward, side, up, out bool leftHolds);
            Vector3 right = Hand(_cycle + 0.5f, 1f, feet, forward, side, up, out bool rightHolds);
            // Elbows go out and back past the body as the hands come in, as when hauling.
            Reach(_leftArm, _leftForeArm, _leftHand, left, -side * 0.6f - forward * 0.7f - up * 0.4f, w);
            Reach(_rightArm, _rightForeArm, _rightHand, right, side * 0.6f - forward * 0.7f - up * 0.4f, w);
            // The rope goes through the palms where the arms actually got to.
            left = Palm(_leftForeArm, _leftHand);
            right = Palm(_rightForeArm, _rightHand);

            // The rope runs from the hawse through the forward hand and the other one, and its end falls to the deck.
            Vector3 front = Vector3.Dot(left - right, forward) > 0f ? left : right, back = front == left ? right : left;
            Vector3 frontGrip = front + forward * 0.04f, backGrip = back;
            if (!leftHolds && !rightHolds) backGrip = Vector3.Lerp(front, back, 0.5f);
            // When the hands change over, the rope slides across to the other hand rather than jumping to it.
            float ease = _rope.Visible && _gripsSet ? 1f - Mathf.Exp(-Time.deltaTime * 16f) : 1f;
            _frontGrip = Vector3.Lerp(_frontGrip, frontGrip, ease);
            _backGrip = Vector3.Lerp(_backGrip, backGrip, ease);
            _gripsSet = true;
            if (!_rope.Visible) { _gripsSet = false; return; }
            _pins[0] = _ship.Hawse.position;
            _pins[1] = _frontGrip;
            _pins[2] = _backGrip;
            // What comes in through the hands is laid down in a coil beside the feet, growing as the anchor comes up.
            float done = Mathf.Clamp01(_progress / workTime);
            float turns = Mathf.Lerp(coilTurns.x, coilTurns.y, _raising ? done : 1f - done);
            _rope.Coil(_ship.transform.TransformPoint(_coilAt), coilRadius, turns, DropLinks);
            _rope.Step(_pins, Links, Slack, 1f, DropLinks + CoilLinks, feet.y, Time.deltaTime);
        }

        static readonly Collider[] s_near = new Collider[16];

        /// <summary>
        /// A clear patch of deck beside or behind the feet for the coil: flat under the whole ring and with nothing
        /// standing on it (a rail, a hatch, a post). The first of a few spots that is clear, else the first.
        /// </summary>
        Vector3 CoilSpot(Vector3 feet, Vector3 forward, Vector3 side)
        {
            Vector3[] spots =
            {
                feet - forward * 0.45f + side * 0.45f, feet - forward * 0.45f - side * 0.45f,
                feet + side * 0.6f, feet - side * 0.6f, feet - forward * 0.75f, feet + forward * 0.2f + side * 0.6f,
            };
            foreach (Vector3 spot in spots)
                if (Clear(spot, feet.y)) return spot;
            return spots[0];
        }

        bool Clear(Vector3 spot, float deck)
        {
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                Vector3 at = spot + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (coilRadius + cableRadius);
                if (!Physics.Raycast(new Vector3(at.x, deck + 0.5f, at.z), Vector3.down, out RaycastHit hit, 0.8f, ~0, QueryTriggerInteraction.Ignore)) return false;
                if (Mathf.Abs(hit.point.y - deck) > 0.12f) return false;
            }
            int n = Physics.OverlapSphereNonAlloc(new Vector3(spot.x, deck + 0.42f, spot.z), coilRadius * 0.9f, s_near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!(s_near[i] is CharacterController)) return false;
            return true;
        }

        /// <summary>
        /// One hand's place in the stroke: it reaches out along the cable with the hand open, then pulls back to the hip
        /// holding it. Paying out runs the same stroke backwards.
        /// </summary>
        static Vector3 Hand(float cycle, float sideSign, Vector3 feet, Vector3 forward, Vector3 side, Vector3 up, out bool holds)
        {
            float p = cycle - Mathf.Floor(cycle);
            // Within the arm's reach (shoulder about 1.36 m up, arm 0.43 m), so the elbow straightens out front and folds
            // back past the ribs on the pull rather than the arm swinging straight from the shoulder.
            Vector3 outFront = feet + up * 1.22f + forward * 0.37f + side * sideSign * 0.07f;
            Vector3 atHip = feet + up * 1.06f + forward * 0.05f + side * sideSign * 0.17f;
            holds = p >= 0.35f;
            if (!holds)
            {
                float t = Mathf.SmoothStep(0f, 1f, p / 0.35f);
                // Over the top of the cable on the way out.
                return Vector3.Lerp(atHip, outFront, t) + up * (Mathf.Sin(t * Mathf.PI) * 0.12f);
            }
            float s = Mathf.SmoothStep(0f, 1f, (p - 0.35f) / 0.65f);
            return Vector3.Lerp(outFront, atHip, s);
        }

        /// <summary>Middle of the palm: a little past the wrist, along the forearm.</summary>
        static Vector3 Palm(Transform fore, Transform hand)
        {
            Vector3 along = hand.position - fore.position;
            return hand.position + (along.sqrMagnitude > 1e-6f ? along.normalized * 0.07f : Vector3.zero);
        }

        /// <summary>Two-bone reach, bending the middle joint towards the hint, blended in by weight.</summary>
        static void Reach(Transform upper, Transform lower, Transform end, Vector3 goal, Vector3 hint, float weight)
        {
            if (upper == null || lower == null || end == null) return;
            Quaternion upperWas = upper.localRotation, lowerWas = lower.localRotation;
            Vector3 root = upper.position;
            float a = Vector3.Distance(root, lower.position), b = Vector3.Distance(lower.position, end.position);
            Vector3 toGoal = goal - root;
            float d = Mathf.Clamp(toGoal.magnitude, 0.01f, (a + b) * 0.999f);
            Vector3 along = toGoal.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(hint, along);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : Vector3.down;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 middle = root + along * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));
            upper.rotation = Quaternion.FromToRotation(lower.position - root, middle - root) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, goal - lower.position) * lower.rotation;
            upper.localRotation = Quaternion.Slerp(upperWas, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(lowerWas, lower.localRotation, weight);
        }
    }
}
