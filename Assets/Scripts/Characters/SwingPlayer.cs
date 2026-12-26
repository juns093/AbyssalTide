using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Lays a <see cref="SwingMotion"/> over whatever pose the body has. A new cut starts from the pose on screen,
    /// speeds up into the hit, runs out slowly, and hands back to the normal pose while the stance recovers.
    /// </summary>
    public sealed class SwingPlayer
    {
        const float FadeIn = 0.07f;
        // Most a cut is sped up before and after the hit. Quicker attacks leave out the far ends instead.
        const float MaxSpeedBefore = 2.6f, MaxSpeedAfter = 2.2f;
        const float RecoverySpeed = 1.5f;
        const float StandingRelease = 0.5f, MovingRelease = 0.2f, CutShortRelease = 0.12f;

        readonly Transform[] _bones = new Transform[SwingMotion.Bones.Length];
        readonly Quaternion[] _pose = new Quaternion[SwingMotion.Bones.Length];
        readonly Pose _heldGrip;
        Snapshot _from = new Snapshot(), _shown = new Snapshot();

        SwingMotion _motion;
        float _time, _hit, _duration, _start, _end, _release;
        bool _cutShort;

        /// <summary>0 to 1: how much of the shown pose comes from the motion.</summary>
        public float Weight { get; private set; }
        public bool TwoHanded => _motion != null && _motion.TwoHanded;

        /// <param name="heldGrip">Where the weapon lies in the right hand during a motion, relative to the hand bone.</param>
        public SwingPlayer(System.Func<string, Transform> findBone, Pose heldGrip)
        {
            for (int i = 0; i < _bones.Length; i++) _bones[i] = findBone(SwingMotion.Bones[i]);
            _heldGrip = heldGrip;
        }

        Transform RightHand => _bones[SwingMotion.FirstLeg - 1];

        /// <param name="hit">Seconds until the blade has to pass ahead.</param>
        /// <param name="duration">Seconds until the cut has run out.</param>
        public void Play(SwingMotion motion, float hit, float duration)
        {
            (_from, _shown) = (_shown, _from);
            _motion = motion;
            _time = _release = 0f;
            _cutShort = false;
            _hit = hit;
            _duration = duration;
            _start = Mathf.Max(0f, motion.HitTime - hit * MaxSpeedBefore);
            _end = Mathf.Min(motion.EndTime, motion.HitTime + (duration - hit) * MaxSpeedAfter);
        }

        /// <summary>Gives way quickly, because the character does something else now.</summary>
        public void CutShort() => _cutShort = true;

        float MotionTime()
        {
            if (_time < _hit) return Mathf.Lerp(_start, _motion.HitTime, Mathf.Pow(_time / _hit, 1.3f));
            if (_time >= _duration) return _end + (_time - _duration) * RecoverySpeed;
            float left = 1f - (_time - _hit) / (_duration - _hit);
            return Mathf.Lerp(_motion.HitTime, _end, 1f - Mathf.Pow(left, 1.8f));
        }

        /// <summary>Call after the normal pose is complete, weapon included.</summary>
        /// <param name="grounded">0 leaves the legs to the normal pose, 1 plants them as the motion does.</param>
        public void Apply(Transform space, Transform weapon, float dt, bool moving, float grounded)
        {
            if (_motion != null) Blend(space, weapon, dt, moving, grounded);
            else Weight = 0f;
            _shown.Take(space, _bones, GripOf(weapon));
        }

        void Blend(Transform space, Transform weapon, float dt, bool moving, float grounded)
        {
            _time += dt;
            if (_cutShort || _time >= _duration)
                _release += dt / (_cutShort ? CutShortRelease : moving ? MovingRelease : StandingRelease);
            if (_release >= 1f)
            {
                _motion = null;
                Weight = 0f;
                return;
            }

            Weight = 1f - Mathf.SmoothStep(0f, 1f, _release);
            float fade = Mathf.SmoothStep(0f, 1f, _time / Mathf.Min(FadeIn, _hit));
            _motion.Sample(MotionTime(), out Vector3 hips, _pose);
            Pose grip = GripOf(weapon);

            Transform root = _bones[0];
            Quaternion turn = Quaternion.Slerp(_from.Rotations[0], _pose[0], fade);
            hips = Vector3.Lerp(_from.Hips, hips, fade);
            root.SetPositionAndRotation(
                Vector3.Lerp(root.position, space.TransformPoint(hips), Weight * grounded),
                Quaternion.Slerp(root.rotation, space.rotation * turn, Weight));
            for (int i = 1; i < _bones.Length; i++)
            {
                Quaternion rotation = Quaternion.Slerp(_from.Rotations[i], _pose[i], fade);
                float weight = i < SwingMotion.FirstLeg ? Weight : Weight * grounded;
                _bones[i].localRotation = Quaternion.Slerp(_bones[i].localRotation, rotation, weight);
            }

            grip = Lerp(grip, Lerp(_from.Grip, _heldGrip, fade), Weight);
            Transform hand = RightHand;
            weapon.SetPositionAndRotation(hand.position + hand.rotation * grip.position, hand.rotation * grip.rotation);
        }

        /// <summary>The weapon relative to the right hand, free of the scale of the hand.</summary>
        Pose GripOf(Transform weapon)
        {
            Quaternion inverse = Quaternion.Inverse(RightHand.rotation);
            return new Pose(inverse * (weapon.position - RightHand.position), inverse * weapon.rotation);
        }

        static Pose Lerp(Pose a, Pose b, float t) =>
            new Pose(Vector3.Lerp(a.position, b.position, t), Quaternion.Slerp(a.rotation, b.rotation, t));

        sealed class Snapshot
        {
            public readonly Quaternion[] Rotations = new Quaternion[SwingMotion.Bones.Length];
            public Vector3 Hips;
            public Pose Grip;

            public void Take(Transform space, Transform[] bones, Pose grip)
            {
                Hips = space.InverseTransformPoint(bones[0].position);
                Rotations[0] = Quaternion.Inverse(space.rotation) * bones[0].rotation;
                for (int i = 1; i < bones.Length; i++) Rotations[i] = bones[i].localRotation;
                Grip = grip;
            }
        }
    }
}
