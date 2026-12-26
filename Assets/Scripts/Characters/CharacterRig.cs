using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Poses a Mixamo-style or Humanoid skeleton on top of its Animator. Running and sidestepping come from clips;
    /// standing, walking backwards, jumping, dashing and holding weapons are solved here from the hand targets. Cuts,
    /// throws and aimed shots are authored motions laid over all of that by a <see cref="SwingPlayer"/>. Guns are only
    /// raised to the hand targets to shoot; otherwise they hang in the hands and swing along.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class CharacterRig : BodyRig
    {
        const float RunCycle = 3.5f, WalkCycle = 1.5f; // Metres covered by two steps.
        // Extra degrees of lean when running forwards ready to fight.
        const float ChargeLean = 12f;
        const float CrossCycle = 2.94f; // The same for the sidestep clips.
        // Solved steps backwards: how far a foot reaches from the hips, and the share of a cycle it stays planted.
        const float BackStride = 0.4f, Planted = 0.42f;
        // A planted foot moves exactly as fast as the ground, so it never slides.
        const float BackCycle = 2f * BackStride / Planted;
        // Where a hilt lies in the hand: in front of the palm, short of the knuckles.
        const float PalmDepth = 0.023f, PalmLength = 0.75f;
        // How far a hilt usually and at most lies diagonally across the palm, and how far the wrist bends, in degrees.
        const float GripSlant = 35f, MaxGripSlant = 62f, MaxWristBend = 55f;
        // The same for a plain fist, as the sword motions were made with.
        const float FistSlant = 20f;
        // The grip of a gun leans forward, so the knuckles point below the barrel.
        const float GunSlant = 14f;
        // Two guns firing in turns recover faster than the single shot of the clip.
        const float RecoilStrength = 1.25f, RecoilSpeed = 1.7f, BodyRecoil = 0.6f;
        const float TurnOnSpot = 55f;

        static readonly int RunParameter = Animator.StringToHash("Run");
        static readonly int SideParameter = Animator.StringToHash("Side");
        static readonly int PhaseParameter = Animator.StringToHash("Phase");
        static readonly int DeadParameter = Animator.StringToHash("Dead");
        static readonly int SwimParameter = Animator.StringToHash("Swim");
        // How long the last posed stance takes to give way to the death clip.
        const float FallBlend = 0.3f;

        [SerializeField] Animator animator;
        [Tooltip("Enlarges the hands. The swordsman's are small for her swords.")]
        [SerializeField] float handScale = 1.22f;

        [Header("Guns")]
        [Tooltip("The hands hold guns instead of hilts.")]
        [SerializeField] bool holdsGuns;
        [Tooltip("Stance while standing and aiming. Loops.")]
        [SerializeField] SwingMotion aimStance;
        [Tooltip("The jerk of a shot from either hand.")]
        [SerializeField] SwingMotion leftShot, rightShot;

        Transform _hips, _neck, _head;
        Transform[] _spine;
        Arm _left, _right;
        Leg _leftLeg, _rightLeg;
        SwingPlayer _swing;
        Transform[] _bones;
        Quaternion[] _clip, _clipStart;
        Shot _leftRecoil, _rightRecoil;

        Vector3 _lastPosition, _carried, _velocity, _armSwing, _armCentre;
        float _run, _dash, _airborne, _guard, _leftReach, _phase, _breath, _restHipsHeight;
        float _twist, _bend, _nod, _crouch, _low;
        float _raised, _stance, _free, _charge;
        float _heading, _carriedYaw, _turnSpeed, _aim, _bank, _legYaw;
        float _cross, _crossSide = 1f, _back, _course;
        bool _backwards, _turning;
        // The pose as last solved, so dying starts from it instead of jumping to the clip.
        Quaternion[] _posed;
        Vector3 _posedHips;
        float _deadFor;

        public override float RunAmount => _run;

        void Awake()
        {
            _bones = System.Array.ConvertAll(SwingMotion.Bones, Bone);
            _clip = new Quaternion[_bones.Length];
            _clipStart = new Quaternion[_bones.Length];
            _hips = Bone("Hips");
            _neck = Bone("Neck");
            _head = Bone("Head");
            _spine = new[] { Bone("Spine"), Bone("Spine1"), Bone("Spine2") };
            _left = new Arm(this, "Left", -1f);
            _right = new Arm(this, "Right", 1f);
            _leftLeg = new Leg(this, "Left");
            _rightLeg = new Leg(this, "Right");
            _restHipsHeight = transform.InverseTransformPoint(_hips.position).y;
            _posed = new Quaternion[_bones.Length];
            _swing = new SwingPlayer(Bone, _right.HeldGrip);
            if (!holdsGuns) return;
            aimStance = Fit(aimStance);
            _leftRecoil = new Shot(Fit(leftShot));
            _rightRecoil = new Shot(Fit(rightShot));
        }

        SwingMotion Fit(SwingMotion motion) => motion.FitTo(animator, transform, Bone);

        public override void Swing(SwingMotion motion, float hitTime, float duration) => _swing.Play(Fit(motion), hitTime, duration);

        public override void CutSwingShort() => _swing.CutShort();

        public override void Bind(CharacterMotor motor, HitStop hitStop, Transform leftHand, Transform rightHand)
        {
            base.Bind(motor, hitStop, leftHand, rightHand);
            _lastPosition = motor.transform.position;
            _carried = motor.Carried;
            _carriedYaw = motor.CarriedYaw;
            _heading = motor.transform.eulerAngles.y;
        }

        public override bool Recoil(bool left)
        {
            if (!holdsGuns) return false;
            (left ? _leftRecoil : _rightRecoil).Start();
            return true;
        }

        Transform Bone(string boneName) => HumanoidBones.Find(animator, boneName);

        Vector3 ToLocal(Vector3 world) => Space.InverseTransformPoint(world);
        Vector3 ToWorld(Vector3 local) => Space.TransformPoint(local);

        void LateUpdate()
        {
            if (Motor == null) return;
            float dt = HitStop.DeltaTime;
            animator.SetBool(DeadParameter, Dead);
            if (Dead)
            {
                FallFromPose(dt);
                if (holdsGuns) HoldGuns(); // The guns stay in the hands as she goes down.
                return;
            }
            _deadFor = 0f;
            // A turning ship turns everyone on it; nobody has to step round after it.
            _heading += Motor.CarriedYaw - _carriedYaw;
            _carriedYaw = Motor.CarriedYaw;
            animator.SetBool(SwimParameter, Motor.IsSwimming);
            if (Motor.IsSwimming)
            {
                // The swimming clips have the whole body; nothing is posed over them.
                if (dt > 0f)
                {
                    TrackMovement(dt);
                    TrackHeading(dt);
                }
                Space.rotation = Quaternion.Euler(0f, _heading, 0f);
                if (holdsGuns) HoldGuns();
                KeepPose();
                return;
            }
            if (dt > 0f)
            {
                TrackMovement(dt);
                TrackHeading(dt);
                TrackPose(dt);
            }
            Space.rotation = Quaternion.Euler(0f, _heading, 0f);
            ApplyFlip();

            TakeStance();
            PoseBody();
            PoseLegs();
            PoseArms(dt);
            if (holdsGuns)
            {
                Jerk(_leftRecoil, dt, 6, 10);
                Jerk(_rightRecoil, dt, 10, 14);
            }
            _swing.Apply(Space, RightSocket, dt, _run > 0.3f || _dash > 0f || _airborne > 0.5f, 1f - _airborne);
            if (holdsGuns) HoldGuns();
            KeepPose();
        }

        void KeepPose()
        {
            for (int i = 0; i < _bones.Length; i++) _posed[i] = _bones[i].localRotation;
            _posedHips = _hips.localPosition;
        }

        /// <summary>The death clip has the body; the last solved pose fades out over it.</summary>
        void FallFromPose(float dt)
        {
            _deadFor += dt;
            float stay = 1f - Mathf.SmoothStep(0f, 1f, _deadFor / FallBlend);
            if (stay <= 0f) return;
            for (int i = 0; i < _bones.Length; i++) _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _posed[i], stay);
            _hips.localPosition = Vector3.Lerp(_hips.localPosition, _posedHips, stay);
        }

        static float Blend(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);

        void TrackMovement(float dt)
        {
            // Being taken along by a ship is not running, however fast it sails.
            Vector3 moved = (Motor.transform.position - _lastPosition - (Motor.Carried - _carried)) / dt;
            _lastPosition = Motor.transform.position;
            _carried = Motor.Carried;
            if (moved.magnitude > 60f) moved = Vector3.zero; // Teleported.
            _velocity = Vector3.Lerp(_velocity, moved, Blend(14f, dt));

            float speed = new Vector2(_velocity.x, _velocity.z).magnitude;
            Vector3 own = Motor.OwnVelocity;
            // Lunges and knockback slide the planted feet; only walking moves the legs.
            float walk = Mathf.Min(new Vector2(own.x, own.z).magnitude, speed * 1.2f);
            _run = Mathf.Lerp(_run, Mathf.InverseLerp(0.2f, Attacking ? 5f : 3.5f, walk), Blend(11f, dt));
            _dash = Mathf.MoveTowards(_dash, Mathf.InverseLerp(8.5f, 12f, speed), dt * 9f);
            _airborne = Mathf.MoveTowards(_airborne, Motor.IsGrounded ? 0f : 1f, dt * 8f);
            _charge = Mathf.MoveTowards(_charge, Charging && !_backwards ? 1f : 0f, dt * 4f);

            float cycles = walk / Mathf.Lerp(WalkCycle, Mathf.Lerp(Mathf.Lerp(RunCycle, CrossCycle, _cross), BackCycle, _back), _run) * Mathf.Lerp(1f, 0.25f, _airborne);
            _phase = Mathf.Repeat(_phase + (_backwards ? -cycles : cycles) * dt, 1f);
            _breath += dt;
            // Solved steps keep only part of the clip, so the upper body stays calm.
            animator.SetFloat(RunParameter, _run * Mathf.Lerp(1f, 0.45f, _back));
            animator.SetFloat(SideParameter, _cross * _crossSide);
            animator.SetFloat(PhaseParameter, _phase);
        }

        /// <summary>
        /// The body runs where it is going and only squares up to the aim to fight. Straight sideways it
        /// stays on the aim and the clip crosses its legs, and backwards it backs away without turning round.
        /// </summary>
        void TrackHeading(float dt)
        {
            float aim = Motor.transform.eulerAngles.y;
            Vector3 own = Motor.OwnVelocity;
            bool moving = own.x * own.x + own.z * own.z > 0.3f;
            float course = moving ? Mathf.Atan2(own.x, own.z) * Mathf.Rad2Deg : _heading;
            float away = Mathf.Abs(Mathf.DeltaAngle(_heading, aim));

            float sideways = Mathf.DeltaAngle(aim, course);
            bool free = moving && !Attacking;
            bool backing = free && Mathf.Abs(sideways) > (_back > 0.5f ? 108f : 118f);
            bool crossing = free && !backing && Mathf.Abs(sideways) > 62f;
            _back = Mathf.MoveTowards(_back, backing ? 1f : 0f, dt * 7f);
            // Changing sides passes through a moment of standing, so the legs never jump across.
            bool turnover = crossing && _cross > 0.05f && Mathf.Sign(sideways) != _crossSide;
            _cross = Mathf.MoveTowards(_cross, crossing && !turnover ? 1f : 0f, dt * (turnover ? 14f : 8f));
            if (crossing && !turnover) _crossSide = Mathf.Sign(sideways);

            // Standing, small looks around only move the head.
            if (Attacking || moving || away < 6f) _turning = false;
            else if (away > TurnOnSpot) _turning = true;

            float before = _heading;
            float target = Attacking || _turning || Aiming ? aim
                : backing ? aim + Mathf.DeltaAngle(aim, course + 180f) * 0.6f
                : crossing ? aim
                : course;
            float time = Attacking || Aiming ? 0.035f : moving ? 0.09f : 0.16f;
            _heading = Mathf.SmoothDampAngle(_heading, target, ref _turnSpeed, time, 1600f, dt);
            float rate = Mathf.DeltaAngle(before, _heading) / dt;

            _aim = Mathf.Lerp(_aim, Mathf.DeltaAngle(_heading, aim), Blend(12f, dt));
            _bank = Mathf.Lerp(_bank, (Mathf.Clamp(-rate * 0.022f, -11f, 11f) * (1f - _cross) - _cross * _crossSide * 3f) * _run, Blend(9f, dt));

            // What is left between the body and the movement is taken up by the hips.
            float yaw = Mathf.DeltaAngle(_heading, course);
            _course = yaw;
            _backwards = Attacking && Mathf.Abs(yaw) > (_backwards ? 85f : 100f);
            if (_backwards || backing) yaw -= Mathf.Sign(yaw) * 180f;
            else if (crossing) yaw -= _crossSide * 90f; // The clip already steps sideways.
            float limit = Attacking || (Aiming && !crossing && !backing) ? 75f : Mathf.Lerp(35f, 18f, Mathf.Max(_cross, _back));
            _legYaw = Mathf.Lerp(_legYaw, Mathf.Clamp(yaw, -limit, limit), Blend(12f, dt));
        }

        void TrackPose(float dt)
        {
            _twist = Mathf.Lerp(_twist, Twist, Blend(Attacking ? 22f : 8f, dt));
            _bend = Mathf.Lerp(_bend, Bend, Blend(Attacking ? 20f : 8f, dt));
            _nod = Mathf.Lerp(_nod, Nod, Blend(6f, dt));
            _crouch = Mathf.Lerp(_crouch, Crouch, Blend(Attacking ? 14f : 7f, dt));
            _low = Mathf.Lerp(_low, Low, Blend(Low > _low ? 30f : 9f, dt));
            _guard = Mathf.MoveTowards(_guard, Attacking ? 1f : 0f, dt * (Attacking ? 9f : 4f));
            _leftReach = Mathf.MoveTowards(_leftReach, LeftHandBusy || Attacking ? 1f : 1f - _run, dt * 6f);

            bool raise = holdsGuns && (Aiming || Attacking);
            _raised = Mathf.MoveTowards(_raised, raise ? 1f : 0f, dt * (raise ? 20f : 3.5f));
        }

        /// <summary>Standing with raised guns, the body settles into the stance of the aiming clip.</summary>
        void TakeStance()
        {
            _stance = _raised * (1f - Mathf.Max(_run, _dash)) * (1f - _airborne) * Mathf.Clamp01(1f - _crouch * 2.5f);
            if (!holdsGuns || _stance <= 0f) return;
            aimStance.Sample(Mathf.Repeat(_breath, aimStance.Length), out Vector3 hips, _clip);
            _hips.SetPositionAndRotation(
                Vector3.Lerp(_hips.position, ToWorld(hips), _stance),
                Quaternion.Slerp(_hips.rotation, Space.rotation * _clip[0], _stance));
            for (int i = 1; i < _bones.Length; i++)
                _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, _clip[i], _stance);
        }

        /// <summary>Adds what the shooting clip does to one arm, and some of what it does to the back.</summary>
        void Jerk(Shot shot, float dt, int firstArmBone, int lastArmBone)
        {
            if (!shot.Advance(dt * RecoilSpeed)) return;
            shot.Motion.Sample(0f, out _, _clipStart);
            shot.Motion.Sample(shot.Time, out _, _clip);
            for (int i = 1; i < lastArmBone; i++)
            {
                if (i > 3 && i < firstArmBone) continue;
                Quaternion jerk = Quaternion.Inverse(_clipStart[i]) * _clip[i];
                _bones[i].localRotation *= Quaternion.SlerpUnclamped(Quaternion.identity, jerk, i <= 3 ? BodyRecoil : RecoilStrength);
            }
        }

        /// <summary>Puts the guns where the hands ended up.</summary>
        void HoldGuns()
        {
            _right.PutInHand(RightSocket);
            _left.PutInHand(LeftSocket);
        }

        void PoseBody()
        {
            float moving = Mathf.Max(_run, _dash);
            float planted = (1f - moving) * (1f - _stance);
            // The hips open towards the rear foot.
            float hipYaw = _legYaw * moving + (_twist * 0.4f + _guard * 10f) * planted;
            float chestYaw = _legYaw * moving * 0.4f * (1f - _guard) + _twist;

            // Solved steps: the pelvis follows the leg that reaches, the chest counters it and keeps to the aim.
            float steps = _back * _run * (1f - _airborne) * (1f - _dash);
            float reach = Mathf.Cos(_phase * 2f * Mathf.PI);
            float pelvis = _back * 7f * (1f - _cross) * reach * _run;
            hipYaw += pelvis;
            chestYaw += Mathf.Clamp(_aim, -45f, 45f) * 0.55f * steps - pelvis * 0.5f;
            float breath = Mathf.Sin(_breath * 1.7f) * planted;
            float lean = _crouch * 10f + _bend + _dash * 24f * (_backwards ? -0.4f : 1f) + breath * 0.8f - _back * _run * 4f + _low * 10f
                + _charge * _run * (1f - _back) * ChargeLean;

            Vector3 hips = ToLocal(_hips.position);
            hips = Quaternion.Euler(0f, hipYaw, 0f) * new Vector3(hips.x, 0f, hips.z) + Vector3.up * hips.y;
            hips.y -= planted * (0.035f + _crouch * 0.17f) + _dash * 0.2f - breath * 0.004f + steps * (0.055f + 0.018f * Mathf.Cos(_phase * 4f * Mathf.PI));
            hips.y -= _low * 0.14f;
            hips.z += planted * _crouch * 0.08f;
            _hips.position = ToWorld(hips);
            Turn(_hips, Quaternion.Euler(0f, hipYaw, _bank * 0.6f));

            Quaternion share = Quaternion.Euler(lean / 3f, (chestYaw - hipYaw) / 3f, (_bank * 0.4f - _twist * 0.09f * _guard) / 3f);
            foreach (Transform bone in _spine) Turn(bone, share);

            // The eyes lead: they stay on the aim while the body turns under them.
            float gaze = Mathf.Clamp(_aim, -70f, 70f) * Mathf.Lerp(0.8f, 0.5f, _run) * Mathf.InverseLerp(170f, 110f, Mathf.Abs(_aim));
            Quaternion look = Quaternion.Euler(-lean * 0.35f + _nod * 0.5f, (gaze - chestYaw * 0.75f) * 0.5f, -_bank * 0.4f);
            Turn(_neck, look);
            Turn(_head, look);
        }

        /// <summary>Rotates a bone in the character's own axes.</summary>
        void Turn(Transform bone, Quaternion rotation)
        {
            Quaternion root = Space.rotation;
            bone.rotation = root * rotation * Quaternion.Inverse(root) * bone.rotation;
        }

        void PoseLegs()
        {
            PoseLeg(_leftLeg, -1f);
            PoseLeg(_rightLeg, 1f);
        }

        void PoseLeg(Leg leg, float side)
        {
            Vector3 hips = ToLocal(_hips.position);
            bool back = side > 0f;
            float ankle = leg.AnkleHeight;

            float front = -side; // The left foot stands in front.
            float shuffle = _turning ? Mathf.Max(0f, Mathf.Sin(_breath * 16f + (back ? Mathf.PI : 0f))) : 0f;
            Vector3 foot = new Vector3(
                side * (0.11f + _crouch * 0.08f + _low * 0.06f),
                ankle + shuffle * 0.05f,
                front * (0.1f + _crouch * 0.2f + _low * 0.16f) + _crouch * 0.02f);
            float backing = _back * _run;
            float stepToes = 0f;
            if (backing > 0f)
            {
                foot = Vector3.Lerp(foot, BackStep(hips, side, ankle, out float toes), backing);
                stepToes = toes * backing;
            }
            Quaternion turn = Quaternion.Euler(0f, _legYaw * _dash, 0f);
            Vector3 lunge = turn * new Vector3(side * (0.1f + _low * 0.05f), ankle + (back ? 0.16f : 0.03f), back ? -0.62f - _low * 0.05f : 0.4f + _low * 0.1f);
            foot = Vector3.Lerp(foot, lunge, _dash);
            Vector3 tucked = hips + new Vector3(side * 0.11f, back ? -0.62f : -0.84f, back ? 0.16f : -0.24f);
            foot = Vector3.Lerp(foot, tucked, _airborne);
            // A dash also counts as off the ground; low hips then bend the knees instead of sinking the feet.
            foot.y = Mathf.Max(foot.y, ankle);

            float toesDown = Mathf.Max(_airborne * (back ? 25f : 50f), back ? _dash * 45f : 0f) + stepToes * (1f - _airborne);
            float splay = side * Mathf.Lerp(28f, 6f, (front + 1f) * 0.5f);
            Quaternion sole = turn * Quaternion.Euler(toesDown, Mathf.Lerp(splay, side * 8f, backing) * (1f - _dash), 0f);
            float weight = Mathf.Max(1f - _run, _dash, _airborne, _back) * (1f - _stance);
            Vector3 knee = turn * new Vector3(side * 0.2f, 0f, 1f);
            leg.Pose(ToWorld(foot), Space.rotation * sole, Space.TransformDirection(knee), weight);
        }

        /// <summary>One foot of a backward step: it reaches back, lands on the toes and rolls onto the heel.</summary>
        Vector3 BackStep(Vector3 hips, float side, float ankle, out float toesDown)
        {
            float along = Stride(side > 0f ? _phase : _phase + 0.5f, BackStride, out float planted, out float lift);
            toesDown = lift > 0f
                ? Mathf.Lerp(-12f, 24f, Mathf.SmoothStep(0f, 1f, planted * 1.6f))
                : Mathf.Lerp(24f, 0f, planted * 3.5f) - 12f * Mathf.InverseLerp(0.7f, 1f, planted);
            float yaw = _course - Mathf.Sign(_course) * 180f;
            Vector3 foot = Quaternion.Euler(0f, Mathf.Clamp(yaw, -50f, 50f), 0f) * new Vector3(0f, 0f, -along);
            return new Vector3(hips.x + foot.x + side * 0.1f, ankle + lift * 0.15f + Mathf.Max(0f, toesDown) * 0.0016f, hips.z * 0.5f + foot.z - 0.04f);
        }

        /// <summary>
        /// Where a foot is along the movement. It lands at full reach, rides the ground back at the speed of the
        /// body, and swings through without a jerk at either end.
        /// </summary>
        /// <param name="part">0 to 1 through the planted or the swinging part.</param>
        /// <param name="lift">0 while planted, up to 1 in the middle of the swing.</param>
        static float Stride(float phase, float reach, out float part, out float lift)
        {
            phase = Mathf.Repeat(phase, 1f);
            if (phase < Planted)
            {
                part = phase / Planted;
                lift = 0f;
                return Mathf.Lerp(reach, -reach, part);
            }
            part = (phase - Planted) / (1f - Planted);
            lift = Mathf.Max(0.0001f, Mathf.Sin(Mathf.Pow(part, 0.85f) * Mathf.PI));
            float t = part, t2 = t * t, t3 = t2 * t;
            float slope = -2f * reach * (1f - Planted) / Planted * 0.7f;
            return reach * (-4f * t3 + 6f * t2 - 1f) + slope * (2f * t3 - 3f * t2 + t);
        }

        void PoseArms(float dt)
        {
            // The sword arm keeps some of the clip's swing, so it does not float beside a running body.
            Vector3 clip = ToLocal(_right.HandPosition);
            if (dt > 0f)
            {
                _armCentre = Vector3.Lerp(_armCentre, clip, Blend(2.5f, dt));
                _armSwing = Vector3.Lerp(_armSwing, (clip - _armCentre) * (0.4f * _run * (1f - _guard) * (1f - _raised)), Blend(18f, dt));
            }
            float bob = (ToLocal(_hips.position).y - _restHipsHeight) * _run * (1f - _dash);

            Vector3 right = ToWorld(RightHand.localPosition + _armSwing + Vector3.up * bob);
            Vector3 left = LeftHand.position;
            if (!LeftHandBusy)
            {
                // A free hand follows the shoulders and drops back to balance the cut.
                Vector3 local = LeftHand.localPosition + new Vector3(-0.08f, 0.12f, -0.1f) * _guard;
                left = ToWorld(Quaternion.Euler(0f, _twist * 0.8f, 0f) * local);
            }

            // Pull weapons in until the hands can really hold them.
            right += _right.Overreach(right, RightHand.rotation);
            left += _left.Overreach(left, LeftHand.rotation);

            Quaternion chest = Quaternion.Euler(0f, _twist * 0.6f, 0f);
            // Free arms go over to the clip gradually, so the hands do not snap when the sword is put away.
            // A swing takes the arms at once.
            _free = !ArmsFree && Attacking ? 0f : Mathf.MoveTowards(_free, ArmsFree ? 1f : 0f, dt * 5f);
            float held = 1f - _free;
            _right.Pose(right, RightHand.rotation, Space.TransformDirection(chest * new Vector3(0.7f, -1f, -0.5f)), (holdsGuns ? _raised : 1f) * held, 1f);
            _left.Pose(left, LeftHand.rotation, Space.TransformDirection(chest * new Vector3(-0.7f, -1f, -0.5f)),
                (holdsGuns ? _raised : _leftReach) * held, LeftHandBusy ? 1f : _swing.TwoHanded ? Mathf.Max(0.3f, _swing.Weight) : 0.3f);

            RightSocket.SetPositionAndRotation(right, RightHand.rotation);
            LeftSocket.SetPositionAndRotation(left, LeftHand.rotation);
        }

        /// <summary>Two-bone reach: bends the middle joint towards the hint and puts the end on the target.</summary>
        static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
        {
            Vector3 root = upper.position;
            float a = Vector3.Distance(root, lower.position), b = Vector3.Distance(lower.position, end.position);
            Vector3 span = target - root;
            float distance = Mathf.Clamp(span.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.999f);
            Vector3 direction = span.normalized;

            float along = (a * a - b * b + distance * distance) / (2f * distance);
            float bend = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 joint = root + direction * along + Vector3.ProjectOnPlane(hint, direction).normalized * bend;

            upper.rotation = Quaternion.FromToRotation(lower.position - root, joint - root) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, root + direction * distance - lower.position) * lower.rotation;
        }

        /// <summary>The recoil of one gun, as it runs out.</summary>
        sealed class Shot
        {
            public readonly SwingMotion Motion;
            public float Time { get; private set; }

            public Shot(SwingMotion motion)
            {
                Motion = motion;
                Time = motion.Length;
            }

            public void Start() => Time = 0f;

            public bool Advance(float dt)
            {
                if (Time >= Motion.Length) return false;
                Time += dt;
                return true;
            }
        }

        sealed class Leg
        {
            readonly Transform _thigh, _shin, _foot;
            readonly Quaternion _thighRest, _shinRest, _footRest;

            public readonly float AnkleHeight;

            public Leg(CharacterRig rig, string side)
            {
                _thigh = rig.Bone(side + "UpLeg");
                _shin = rig.Bone(side + "Leg");
                _foot = rig.Bone(side + "Foot");
                _thighRest = _thigh.localRotation;
                _shinRest = _shin.localRotation;
                _footRest = Quaternion.Inverse(rig.transform.rotation) * _foot.rotation;
                AnkleHeight = rig.transform.InverseTransformPoint(_foot.position).y;
            }

            public void Pose(Vector3 ankle, Quaternion sole, Vector3 kneeHint, float weight)
            {
                if (weight <= 0f) return;
                Quaternion thigh = _thigh.localRotation, shin = _shin.localRotation, foot = _foot.localRotation;

                _thigh.localRotation = _thighRest;
                _shin.localRotation = _shinRest;
                Reach(_thigh, _shin, _foot, ankle, kneeHint);
                _foot.rotation = sole * _footRest;

                _thigh.localRotation = Quaternion.Slerp(thigh, _thigh.localRotation, weight);
                _shin.localRotation = Quaternion.Slerp(shin, _shin.localRotation, weight);
                _foot.localRotation = Quaternion.Slerp(foot, _foot.localRotation, weight);
            }
        }

        sealed class Arm
        {
            static readonly string[] CurledBones =
                { "Index1", "Middle1", "Ring1", "Pinky1", "Index3", "Middle3", "Ring3", "Pinky3" };

            readonly bool _gun;
            readonly float _side, _length, _palm;
            readonly Transform _upper, _lower, _hand, _thumb, _thumbTip;
            readonly Quaternion _upperRest, _lowerRest, _handRest, _handNeutral, _thumbRest, _thumbTipRest;
            readonly Transform[] _fingers = new Transform[CurledBones.Length];
            readonly Quaternion[] _fingersRest = new Quaternion[CurledBones.Length];

            public Vector3 HandPosition => _hand.position;

            /// <summary>Puts a gun where this hand holds it.</summary>
            public void PutInHand(Transform gun)
            {
                Pose grip = HeldGrip;
                gun.SetPositionAndRotation(_hand.position + _hand.rotation * grip.position, _hand.rotation * grip.rotation);
            }

            /// <summary>A weapon held in a plain fist, relative to the hand bone: the edge lines up with the knuckles.</summary>
            public Pose HeldGrip
            {
                get
                {
                    Quaternion fromHand = Quaternion.Inverse(_handRest);
                    if (_gun) return new Pose(fromHand * new Vector3(-_side * PalmDepth, 0f, _palm), fromHand * Quaternion.Euler(-GunSlant, 0f, 0f));
                    Vector3 blade = Quaternion.Euler(FistSlant, 0f, 0f) * Vector3.up;
                    Vector3 spine = Vector3.Cross(blade, Vector3.ProjectOnPlane(Vector3.back, blade));
                    return new Pose(fromHand * new Vector3(-_side * PalmDepth, 0f, _palm), fromHand * Quaternion.LookRotation(blade, spine));
                }
            }

            public Arm(CharacterRig rig, string side, float sign)
            {
                _side = sign;
                _gun = rig.holdsGuns;
                _upper = rig.Bone(side + "Arm");
                _lower = rig.Bone(side + "ForeArm");
                _hand = rig.Bone(side + "Hand");
                _hand.localScale = Vector3.one * rig.handScale;
                _thumb = rig.Bone(side + "HandThumb1");
                _upperRest = _upper.localRotation;
                _lowerRest = _lower.localRotation;
                _thumbRest = _thumb.localRotation;
                _thumbTip = rig.Bone(side + "HandThumb3");
                _thumbTipRest = _thumbTip.localRotation;
                for (int i = 0; i < _fingers.Length; i++)
                {
                    _fingers[i] = rig.Bone(side + "Hand" + CurledBones[i]);
                    _fingersRest[i] = _fingers[i].localRotation;
                }

                Vector3 knuckle = rig.Bone(side + "HandMiddle1").position - _hand.position;
                Vector3 across = _fingers[0].position - _fingers[3].position; // Pinky to index.
                _palm = knuckle.magnitude * PalmLength;
                _length = Vector3.Distance(_upper.position, _lower.position) + Vector3.Distance(_lower.position, _hand.position);
                _handNeutral = _hand.localRotation;
                _handRest = Quaternion.Inverse(Quaternion.LookRotation(knuckle, across)) * _hand.rotation;
            }

            /// <summary>Hand frame around a weapon: forward runs wrist to knuckles, up runs little finger to index.</summary>
            Quaternion Frame(Vector3 forearm, Quaternion weapon)
            {
                if (_gun) return weapon * Quaternion.Euler(GunSlant, 0f, 0f);
                Vector3 blade = weapon * Vector3.forward;
                // The fist closes around the hilt, knuckles between the edge and the line of the arm...
                Vector3 knuckles = Vector3.ProjectOnPlane(forearm, blade) * 0.75f + weapon * Vector3.left * 0.5f;
                // ...and lets the hilt slant across the palm before the wrist has to bend.
                knuckles.Normalize();
                float slant = Mathf.Clamp(Vector3.Angle(knuckles, forearm) - MaxWristBend, GripSlant, MaxGripSlant);
                knuckles = Vector3.RotateTowards(knuckles, forearm, slant * Mathf.Deg2Rad, 0f);
                return Quaternion.LookRotation(knuckles, blade);
            }

            Vector3 Wrist(Vector3 grip, Quaternion frame) =>
                grip - frame * new Vector3(-_side * PalmDepth, 0f, _palm);

            /// <summary>How far a grip has to move for this arm to reach it. Zero when it already does.</summary>
            public Vector3 Overreach(Vector3 grip, Quaternion weapon)
            {
                Vector3 span = Wrist(grip, Frame((grip - _upper.position).normalized, weapon)) - _upper.position;
                float excess = span.magnitude - _length * 0.985f;
                return excess > 0f ? span.normalized * -excess : Vector3.zero;
            }

            /// <summary>Turns the hand, sharing the roll with the forearm and upper arm so the wrist never wrings.</summary>
            void RollArm(Quaternion hand)
            {
                Vector3 forearm = (_hand.position - _lower.position).normalized;
                Quaternion turn = hand * Quaternion.Inverse(_lower.rotation * _handNeutral);
                float roll = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(turn.x, turn.y, turn.z), forearm), turn.w) * Mathf.Rad2Deg;
                roll = Mathf.DeltaAngle(0f, roll);

                Quaternion lower = Quaternion.AngleAxis(roll * 0.65f, forearm) * _lower.rotation;
                _upper.rotation = Quaternion.AngleAxis(roll * 0.25f, (_lower.position - _upper.position).normalized) * _upper.rotation;
                _lower.rotation = lower;
                _hand.rotation = hand;
            }

            /// <summary>Degrees a finger joint closes. The index finger lies along the trigger of a gun.</summary>
            float Curl(int finger) => _gun && finger % 4 == 0 ? 38f : finger < 4 ? 72f : 80f;

            public void Pose(Vector3 grip, Quaternion weapon, Vector3 elbowHint, float weight, float fist)
            {
                Quaternion upper = _upper.localRotation, lower = _lower.localRotation, hand = _hand.localRotation;
                Quaternion frame = Frame((grip - _upper.position).normalized, weapon);

                // The grip depends on the forearm and the forearm on the grip, so close in on both.
                for (int i = 0; i < 3; i++)
                {
                    _upper.localRotation = _upperRest;
                    _lower.localRotation = _lowerRest;
                    Reach(_upper, _lower, _hand, Wrist(grip, frame), elbowHint);
                    if (i < 2) frame = Frame((_hand.position - _lower.position).normalized, weapon);
                }
                if (fist > 0.5f) RollArm(frame * _handRest);
                else _hand.localRotation = hand; // An empty hand just hangs from the forearm.

                _upper.localRotation = Quaternion.Slerp(upper, _upper.localRotation, weight);
                _lower.localRotation = Quaternion.Slerp(lower, _lower.localRotation, weight);
                _hand.localRotation = Quaternion.Slerp(hand, _hand.localRotation, weight);

                Vector3 across = _hand.rotation * Quaternion.Inverse(_handRest) * Vector3.up;
                for (int i = 0; i < _fingers.Length; i++) _fingers[i].localRotation = _fingersRest[i];
                for (int i = 0; i < _fingers.Length; i++)
                    _fingers[i].rotation = Quaternion.AngleAxis(-_side * Curl(i) * fist, across) * _fingers[i].rotation;
                _thumb.localRotation = _thumbRest;
                _thumbTip.localRotation = _thumbTipRest;
                // The thumb swings out around the hilt, and its tip closes over the fingers.
                _thumb.rotation = Quaternion.AngleAxis(-_side * 35f * fist, across) * _thumb.rotation;
                _thumbTip.rotation = Quaternion.AngleAxis(_side * 95f * fist, across) * _thumbTip.rotation;
            }
        }
    }
}
