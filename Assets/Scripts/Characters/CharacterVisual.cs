using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Which of a class's right-hand weapons is out of its sheath. None: both are put away.</summary>
    public enum HeldWeapon { Main, Skill, None }

    /// <summary>
    /// Path of the crescent a cut leaves: a flat arc, tilted by Roll. Angles are degrees from straight ahead,
    /// positive to the right. Roll 90 stands the arc upright, so positive angles point up.
    /// </summary>
    [Serializable]
    public struct SwingArc
    {
        public float Roll, From, To;

        public SwingArc(float roll, float from, float to)
        {
            Roll = roll;
            From = from;
            To = to;
        }

        /// <summary>Which way the blade moves as it passes ahead, as seen by the one who swings it.</summary>
        public Vector3 Travel => Quaternion.Euler(0f, 0f, Roll) * (From >= To ? Vector3.left : Vector3.right);
    }

    [Serializable]
    public struct HandPose
    {
        public Vector3 Position, Euler;

        public HandPose(Vector3 position, Vector3 euler)
        {
            Position = position;
            Euler = euler;
        }

        public static HandPose Lerp(HandPose from, HandPose to, float t) => new HandPose(
            Vector3.Lerp(from.Position, to.Position, t),
            Quaternion.Slerp(Quaternion.Euler(from.Euler), Quaternion.Euler(to.Euler), t).eulerAngles);
    }

    /// <summary>Held pose of both hands and the body while a skill is shooting or throwing.</summary>
    public struct Gesture
    {
        public HandPose Right, Left;
        public float Crouch, Twist, Bend;
        /// <summary>0 to 1: hips down, legs wide, body leaning in, also while dashing.</summary>
        public float Low;
    }

    /// <summary>Starts body motions, swaps weapons and spawns the slash effects that go with a swing.</summary>
    [RequireComponent(typeof(BasicAttack), typeof(HitStop))]
    public sealed partial class CharacterVisual : MonoBehaviour
    {
        const float ReturnToMainDelay = 0.9f;
        // Guns stay raised this long after a shot.
        const float AimTime = 1.1f;
        const float ShoulderHeight = 1.42f, MaxPitch = 50f;
        static readonly HandPose Holstered = new HandPose(new Vector3(-0.19f, 0f, 0f), new Vector3(75f, 0f, 0f));

        static readonly Vector3 SwingPivot = new Vector3(0.04f, 1.22f, 0.08f);
        // Crescents appear this long before the hit, so they are fully there when it lands.
        const float SlashLead = 0.05f;
        // Lowest a slash may reach above the floor, and how long its flattening holder outlives it at most.
        const float SlashClearance = 0.08f, SquashLifetime = 3f;
        // Diagonal crescents are tipped slightly, so their curve shows while they still pass through the target.
        static readonly Vector3 DiagonalLift = new Vector3(0.25f, 0.15f, 0f);
        const float DiagonalTip = -10f;

        [Tooltip("Body shown in the editor. Replaced by the body of the class.")]
        [SerializeField] BodyRig rig;
        [Tooltip("Hand targets. The rig moves the arms after them.")]
        [SerializeField] Transform leftHand, rightHand;

        BodyRig _bodyPrefab;
        ClassDefinition _class;
        BasicAttack _attack;
        HitStop _hitStop;
        GameObject _mainWeapon, _skillWeapon, _leftWeapon;
        PlayerCharacter _player;
        Vector3 _muzzle;
        float _aimUntil;
        bool _holstered, _gunsAway;
        Scabbard _scabbard;
        HeldWeapon _held;
        float _returnToMainAt = float.PositiveInfinity;

        SwingArc _arc;
        GameObject _slashEffect;
        float _time, _slashTime, _duration, _effectSize;
        bool _swinging, _twoHanded, _gesturing, _effectPending;
        Gesture _gesture;
        Func<float, Gesture> _curve;
        float _flipTime, _flipDuration, _flipDegrees;

        Transform _recoilHand;
        float _recoil;

        Transform _rightMuzzle, _leftMuzzle;
        bool _skillThrown;

        void Awake()
        {
            _attack = GetComponent<BasicAttack>();
            _hitStop = GetComponent<HitStop>();
            _player = GetComponent<PlayerCharacter>();
        }

        void OnEnable()
        {
            _attack.MeleeStarted += OnMelee;
            _attack.Fired += OnFired;
            _attack.Cancelled += StopMotion;
        }

        void OnDisable()
        {
            _attack.MeleeStarted -= OnMelee;
            _attack.Fired -= OnFired;
            _attack.Cancelled -= StopMotion;
        }

        public void ApplyClass(ClassDefinition definition)
        {
            _class = definition;
            WearBody(definition.Body);
            _flipDuration = 0f;
            rig.Flip = 0f;
            StopMotion();
            rig.LeftHandBusy = definition.LeftHandWeapon != null;

            _holstered = _gunsAway = _skillThrown = false;
            PutSwordBack(); // A sword in the air belongs to no socket, so it would not be cleared.
            Clear(rig.LeftSocket);
            Clear(rig.RightSocket);
            Clear(rig.Waist);
            _mainWeapon = Equip(definition.RightHandWeapon, rig.RightSocket);
            _skillWeapon = Equip(definition.SkillWeapon, rig.RightSocket);
            _leftWeapon = Equip(definition.LeftHandWeapon, rig.LeftSocket);
            Transform muzzle = _mainWeapon != null ? _mainWeapon.transform.Find("Muzzle") : null;
            _muzzle = muzzle != null ? muzzle.localPosition : new Vector3(0f, 0.05f, 0.45f);
            _rightMuzzle = definition.Ranged.Enabled ? muzzle : null;
            _leftMuzzle = definition.Ranged.Enabled && _leftWeapon != null ? _leftWeapon.transform.Find("Muzzle") : null;
            ResetSword();
            _aimUntil = 0f;
            GameObject worn = Equip(definition.HipGear, rig.Waist);
            _scabbard = worn != null ? worn.GetComponent<Scabbard>() : null;

            SnapTo(rightHand, definition.RightHandRest);
            SnapTo(leftHand, definition.LeftHandRest);
            Hold(HeldWeapon.Main);
            PutGunsAway(_handsNeeded);
        }

        void WearBody(BodyRig prefab)
        {
            if (_bodyPrefab == prefab) return;
            _bodyPrefab = prefab;
            Transform space = rig.transform.parent;
            rig.gameObject.SetActive(false);
            Destroy(rig.gameObject);
            rig = Instantiate(prefab, space, false);
            rig.Bind(GetComponent<CharacterMotor>(), _hitStop, leftHand, rightHand);
        }

        /// <summary>Puts one sword away and draws the other.</summary>
        public void Hold(HeldWeapon weapon)
        {
            if (_skillWeapon == null) return; // Only one weapon to hold.
            _held = weapon;
            Show(weapon);
        }

        /// <summary>The short sword is out on its wire, so the hand that would hold it is empty.</summary>
        public bool SkillThrown
        {
            get => _skillThrown;
            set
            {
                _skillThrown = value;
                if (_skillWeapon != null && !_sheathed) Show(_held);
            }
        }

        /// <summary>Where the sword hand really is.</summary>
        public Transform WeaponHand => rig.RightSocket;

        void Show(HeldWeapon weapon)
        {
            _mainWeapon.SetActive(weapon == HeldWeapon.Main);
            _skillWeapon.SetActive(weapon == HeldWeapon.Skill && !_skillThrown);
            if (_scabbard != null) _scabbard.Show(weapon);
        }

        /// <param name="hitTime">When the blade should pass in front, matching the damage.</param>
        /// <param name="effect">Crescent spawned with the sweep. May be null.</param>
        /// <param name="effectSize">Outer radius of the crescent in metres.</param>
        public void Swing(HeldWeapon weapon, SwingMotion motion, float hitTime, float duration, GameObject effect, float effectSize)
        {
            NoteFight(instant: true);
            StopMotion();
            if (_held != weapon) Hold(weapon);

            _arc = motion.Arc;
            _twoHanded = motion.TwoHanded;
            _time = 0f;
            _duration = duration;
            _slashTime = Mathf.Max(0f, hitTime - SlashLead);
            _slashEffect = effect;
            _effectSize = effectSize;
            _effectPending = effect != null;
            _swinging = rig.Attacking = true;
            rig.Swing(motion, hitTime, duration);
        }

        /// <summary>Throws something with the left hand. Its gun hangs at the hip meanwhile.</summary>
        public void Throw(SwingMotion motion, float release, float duration)
        {
            Swing(HeldWeapon.Main, motion, release, duration, null, 0f);
            Holster(true);
        }

        void Holster(bool away)
        {
            if (_leftWeapon == null || _holstered == away) return;
            _holstered = away;
            _leftWeapon.transform.SetParent(away ? rig.Waist : rig.LeftSocket, false);
            SnapTo(_leftWeapon.transform, away ? Holstered : new HandPose(Vector3.zero, Vector3.zero));
        }

        /// <summary>Both guns hang at the hips while the hands are needed for something else.</summary>
        void PutGunsAway(bool away)
        {
            if (_class == null || !_class.Ranged.Enabled || _gunsAway == away) return;
            _gunsAway = away;
            _aimUntil = 0f;
            rig.LeftHandBusy = !away && _leftWeapon != null;
            Wear(_leftWeapon, rig.LeftSocket, Holstered);
            Wear(_mainWeapon, rig.RightSocket, new HandPose(Vector3.Scale(Holstered.Position, new Vector3(-1f, 1f, 1f)), Holstered.Euler));

            void Wear(GameObject gun, Transform hand, HandPose hip)
            {
                if (gun == null) return;
                gun.transform.SetParent(away ? rig.Waist : hand, false);
                SnapTo(gun.transform, away ? hip : new HandPose(Vector3.zero, Vector3.zero));
            }
        }

        /// <summary>Takes up a pose for a while, then goes back to rest.</summary>
        public void Pose(in Gesture gesture, float duration)
        {
            NoteFight(instant: true);
            StopMotion();
            _gesture = gesture;
            _time = 0f;
            _duration = duration;
            _gesturing = rig.Attacking = true;
            rig.Crouch = gesture.Crouch;
            rig.Twist = gesture.Twist;
            rig.Bend = gesture.Bend;
            rig.Low = gesture.Low;
        }

        /// <summary>A pose that changes over time: <paramref name="curve"/> gets the seconds since the start.</summary>
        public void Pose(Func<float, Gesture> curve, float duration)
        {
            Pose(curve(0f), duration);
            _curve = curve;
            // Hands start where the motion starts, not on their way from wherever they were.
            SnapTo(rightHand, _gesture.Right);
            SnapTo(leftHand, _gesture.Left);
        }

        /// <summary>Turns the whole body over backwards once around the hips. Runs on even if the pose is cut short.</summary>
        public void Flip(float duration, float degrees = 360f)
        {
            _flipTime = 0f;
            _flipDuration = duration;
            _flipDegrees = degrees;
        }

        /// <summary>How far the body is turned over right now, in degrees.</summary>
        public float FlipAngle => rig.Flip;

        /// <summary>Leaves a held pose early, when its skill was cut short.</summary>
        public void EndPose()
        {
            if (_gesturing) StopMotion();
        }

        /// <summary>Where shots leave the gun in this hand.</summary>
        public Vector3 Muzzle(bool left)
        {
            Transform hand = left ? leftHand : rightHand;
            return hand.TransformPoint(_muzzle);
        }

        /// <summary>Which way the gun in this hand points.</summary>
        public Vector3 Barrel(bool left) => (left ? leftHand : rightHand).forward;

        /// <summary>
        /// A muzzle flash on the gun in this hand, pointing along it and carried with it, so it never hangs in the
        /// air when the body turns, dashes or flips.
        /// </summary>
        public GameObject MuzzleFlash(GameObject effect, bool left, float scale = 1f)
        {
            if (effect == null) return null;
            // The gun itself, wherever it is: with lowered guns the hand targets stay up where the aim would be.
            Transform muzzle = left ? _leftMuzzle : _rightMuzzle;
            Transform gun = muzzle != null ? muzzle.parent : left ? leftHand : rightHand;
            Vector3 position = muzzle != null ? muzzle.position : Muzzle(left);
            GameObject flash = Instantiate(effect, position, gun.rotation);
            flash.transform.localScale = effect.transform.localScale * scale; // Keeps the size the prefab was made at.
            flash.transform.SetParent(muzzle != null ? muzzle : gun, true);
            return flash;
        }

        public void Recoil(bool left)
        {
            _aimUntil = Time.time + AimTime;
            if (rig.Recoil(left)) return;
            _recoilHand = left ? leftHand : rightHand;
            _recoil = 1f;
        }

        /// <summary>Which way the blade or foot is moving, in the world. Zero between cuts.</summary>
        public Vector3 CutDirection => _swinging ? transform.rotation * _arc.Travel : Vector3.zero;

        /// <summary>Replaces the crescent of basic attacks while set.</summary>
        public GameObject SlashOverride { get; set; }

        static GameObject Equip(GameObject prefab, Transform parent) =>
            prefab != null ? Instantiate(prefab, parent, false) : null;

        static void Clear(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--) Destroy(parent.GetChild(i).gameObject);
        }

        static void SnapTo(Transform hand, HandPose pose) =>
            hand.SetLocalPositionAndRotation(pose.Position, Quaternion.Euler(pose.Euler));

        void OnMelee(AttackStep step, int index) =>
            Swing(HeldWeapon.Main, step.Motion, step.Windup, step.Duration, SlashOverride != null ? SlashOverride : _class.SlashEffect, step.Reach + step.Radius);

        void OnFired(int shotIndex)
        {
            StopMotion();
            Recoil(left: shotIndex % 2 != 0);
        }

        /// <summary>Falls down dead, or stands up again to be brought back.</summary>
        public void SetDead(bool dead)
        {
            rig.Dead = dead;
            _deadFor = 0f;
            if (!dead)
            {
                // Back in the hand, however it fell.
                _dropped = false;
                PutSwordBack();
                return;
            }
            StopMotion();
            NoteActive(); // Any trick with the sword stops, and none starts while lying there.
        }

        void StopMotion()
        {
            if (_swinging && _time < _duration) rig.CutSwingShort();
            _swinging = false;
            _gesturing = false;
            _curve = null;
            _effectPending = false;
            Holster(false);
            rig.Relax();
            // The skill sword stays out briefly, so chained skills do not sheathe in between.
            _returnToMainAt = Time.time + ReturnToMainDelay;
        }

        void Update()
        {
            if (_class == null) return;
            float dt = _hitStop.DeltaTime;
            if (rig.Dead)
            {
                TickDeadSword(dt);
                return;
            }
            rig.Aiming = Time.time < _aimUntil;
            rig.Pitch = AimPitch();
            rig.ArmsFree = _gunsAway || _sheathed && _move == SwordMove.None;
            rig.Charging = InFight;
            TickFlip(dt);

            if (_swinging) TickSwing(dt);
            else if (_gesturing) TickGesture(dt);

            if (_gesturing)
            {
                float rate = 26f;
                if (_curve != null)
                {
                    _gesture = _curve(_time);
                    rig.Crouch = _gesture.Crouch;
                    rig.Twist = _gesture.Twist;
                    rig.Bend = _gesture.Bend;
                    rig.Low = _gesture.Low;
                    rate = 45f;
                }
                MoveToRest(rightHand, _gesture.Right, dt, rate);
                MoveToRest(leftHand, _gesture.Left, dt, rate);
                return;
            }
            if (_class.Ranged.Enabled)
            {
                // Raised guns follow the crosshair up and down.
                MoveToRest(rightHand, Pitched(_class.RightHandRest), dt, 30f);
                MoveToRest(leftHand, Pitched(_class.LeftHandRest), dt, 30f);
                return;
            }
            if (TickSword(dt)) return;

            HandPose rest = _sheathed ? HandPose.Lerp(EmptyHand, EmptyHandRun, rig.RunAmount)
                : HandPose.Lerp(_class.RightHandRest, _class.RightHandRun, rig.RunAmount);
            MoveToRest(rightHand, rest, dt);
            MoveToRest(leftHand, _class.LeftHandRest, dt);

            if (!_swinging && !_sheathed && _held == HeldWeapon.Skill && Time.time >= _returnToMainAt) Hold(HeldWeapon.Main);
        }

        float AimPitch()
        {
            if (_player == null) return 0f;
            Vector3 aim = _player.Intent.AimPoint - transform.position - Vector3.up * ShoulderHeight;
            float distance = new Vector2(aim.x, aim.z).magnitude;
            return Mathf.Clamp(-Mathf.Atan2(aim.y, distance) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
        }

        HandPose Pitched(HandPose pose)
        {
            Vector3 shoulder = new Vector3(0f, ShoulderHeight, 0f);
            pose.Position = shoulder + Quaternion.Euler(rig.Pitch, 0f, 0f) * (pose.Position - shoulder);
            pose.Euler.x += rig.Pitch;
            return pose;
        }

        void TickSwing(float dt)
        {
            _time += dt;
            if (_effectPending && _time >= _slashTime) SpawnSlash();
            if (_time >= _duration) StopMotion();
        }

        void TickFlip(float dt)
        {
            if (_flipDuration <= 0f) return;
            _flipTime += dt;
            float t = Mathf.Clamp01(_flipTime / _flipDuration);
            // Quick through the top, gentle at both ends.
            rig.Flip = _flipDegrees * Mathf.SmoothStep(0f, 1f, Mathf.SmoothStep(0f, 1f, t));
            if (t < 1f) return;
            rig.Flip = 0f;
            _flipDuration = 0f;
        }

        void TickGesture(float dt)
        {
            _time += dt;
            if (_time >= _duration) StopMotion();
        }

        void MoveToRest(Transform hand, HandPose rest, float dt, float rate = 9f)
        {
            float blend = 1f - Mathf.Exp(-rate * dt);
            Vector3 position = rest.Position;
            Quaternion rotation = Quaternion.Euler(rest.Euler);

            if (hand == _recoilHand && _recoil > 0f)
            {
                _recoil = Mathf.Max(0f, _recoil - dt * 9f);
                position += new Vector3(0f, 0.05f, -0.14f) * _recoil;
                rotation *= Quaternion.Euler(-28f * _recoil, 0f, 0f);
                blend = 1f; // Snappy on purpose.
            }

            hand.SetLocalPositionAndRotation(
                Vector3.Lerp(hand.localPosition, position, blend), Quaternion.Slerp(hand.localRotation, rotation, blend));
        }

        void SpawnSlash()
        {
            _effectPending = false;
            // The crescent mesh sweeps from right to left; turn it over for the other direction.
            float roll = _arc.From >= _arc.To ? _arc.Roll : _arc.Roll + 180f;
            Quaternion rotation = transform.rotation * Quaternion.Euler(0f, 0f, roll);
            Vector3 centre = SwingPivot;
            if (_twoHanded)
            {
                rotation *= Quaternion.Euler(DiagonalTip, 0f, 0f);
                centre += DiagonalLift;
            }
            GameObject slash = Instantiate(_slashEffect, transform.position + transform.rotation * centre, rotation);
            slash.transform.localScale = Vector3.one * _effectSize * (_class != null ? _class.SlashScale : 1f);
            KeepAboveGround(slash.transform);
        }

        /// <summary>
        /// A steep slash would reach below the floor, so it is flattened upright just enough to stay above it,
        /// keeping its width and its place on the blade.
        /// </summary>
        void KeepAboveGround(Transform slash)
        {
            float floor = AimQuery.GroundBelow(transform.position + Vector3.up * 0.5f).y + SlashClearance;
            float centre = slash.position.y;
            float lowest = centre;
            foreach (MeshFilter filter in slash.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                Matrix4x4 world = filter.transform.localToWorldMatrix;
                foreach (Vector3 vertex in filter.sharedMesh.vertices) lowest = Mathf.Min(lowest, world.MultiplyPoint3x4(vertex).y);
            }
            if (lowest >= floor || centre <= floor) return;

            var squash = new GameObject("SlashSquash").transform;
            squash.SetPositionAndRotation(slash.position, Quaternion.identity);
            squash.localScale = new Vector3(1f, (centre - floor) / (centre - lowest), 1f);
            Quaternion rotation = slash.rotation;
            Vector3 scale = slash.localScale;
            slash.SetParent(squash, false);
            slash.SetLocalPositionAndRotation(Vector3.zero, rotation);
            slash.localScale = scale;
            Destroy(squash.gameObject, SquashLifetime);
        }
    }
}
