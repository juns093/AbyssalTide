using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// An authored motion for the whole body. Either it is already fitted to one skeleton, with the hips stored in
    /// the space of the character and every other bone relative to its parent, or it is stored as Humanoid muscles
    /// and fitted to whoever plays it by <see cref="FitTo"/>.
    /// </summary>
    public sealed class SwingMotion : ScriptableObject
    {
        /// <summary>Bones of a frame, in the order they are stored.</summary>
        public static readonly string[] Bones =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head",
            "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "RightShoulder", "RightArm", "RightForeArm", "RightHand",
            "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
        };
        /// <summary>Bones from here on belong to the legs.</summary>
        public const int FirstLeg = 14;

        [SerializeField] float frameRate = 60f;
        [Tooltip("When the blade passes straight ahead, in seconds.")]
        [SerializeField] float hitTime;
        [Tooltip("When the cut has run out. What follows is the way back to a stance.")]
        [SerializeField] float endTime;
        [Tooltip("The left hand closes on the grip as well.")]
        [SerializeField] bool twoHanded;
        [Tooltip("Crescent that follows the path of the blade.")]
        [SerializeField] SwingArc arc;
        [SerializeField, HideInInspector] Vector3[] hips;
        [SerializeField, HideInInspector] Quaternion[] rotations;
        [SerializeField, HideInInspector] Vector3[] bodyPositions;
        [SerializeField, HideInInspector] Quaternion[] bodyRotations;
        [SerializeField, HideInInspector] float[] muscles;

        static readonly Dictionary<(SwingMotion, Avatar), SwingMotion> Fitted = new Dictionary<(SwingMotion, Avatar), SwingMotion>();

        public float HitTime => hitTime;
        public float EndTime => endTime;
        public bool TwoHanded => twoHanded;
        public SwingArc Arc => arc;
        public float Length => (hips.Length - 1) / frameRate;

        /// <summary>The motion as this body performs it. Humanoid motions are worked out once for every avatar.</summary>
        /// <param name="space">The character's own space, which the animator stands in.</param>
        public SwingMotion FitTo(Animator animator, Transform space, Func<string, Transform> findBone)
        {
            if (bodyPositions == null || bodyPositions.Length == 0) return this;
            if (Fitted.TryGetValue((this, animator.avatar), out SwingMotion fitted) && fitted != null) return fitted;

            fitted = Instantiate(this);
            fitted.name = name;
            fitted.hideFlags = HideFlags.DontSave;
            fitted.hips = new Vector3[bodyPositions.Length];
            fitted.rotations = new Quaternion[bodyPositions.Length * Bones.Length];

            // Posing the model is the only way to ask for a pose, so put it back afterwards.
            Transform[] skeleton = animator.GetComponentsInChildren<Transform>(true);
            var before = new Pose[skeleton.Length];
            for (int i = 0; i < skeleton.Length; i++) before[i] = new Pose(skeleton[i].localPosition, skeleton[i].localRotation);

            Transform[] bones = Array.ConvertAll(Bones, name => findBone(name));
            var pose = new HumanPose { muscles = new float[HumanTrait.MuscleCount] };
            using (var handler = new HumanPoseHandler(animator.avatar, animator.transform))
            {
                for (int frame = 0; frame < bodyPositions.Length; frame++)
                {
                    pose.bodyPosition = bodyPositions[frame];
                    pose.bodyRotation = bodyRotations[frame];
                    Array.Copy(muscles, frame * pose.muscles.Length, pose.muscles, 0, pose.muscles.Length);
                    handler.SetHumanPose(ref pose);

                    fitted.hips[frame] = space.InverseTransformPoint(bones[0].position);
                    fitted.rotations[frame * Bones.Length] = Quaternion.Inverse(space.rotation) * bones[0].rotation;
                    for (int i = 1; i < Bones.Length; i++) fitted.rotations[frame * Bones.Length + i] = bones[i].localRotation;
                }
            }

            for (int i = 0; i < skeleton.Length; i++) skeleton[i].SetLocalPositionAndRotation(before[i].position, before[i].rotation);
            Fitted[(this, animator.avatar)] = fitted;
            return fitted;
        }

        /// <param name="pose">Filled with one rotation per bone.</param>
        public void Sample(float time, out Vector3 hipsPosition, Quaternion[] pose)
        {
            float frame = Mathf.Clamp(time * frameRate, 0f, hips.Length - 1);
            int from = Mathf.Min((int)frame, hips.Length - 2);
            float t = frame - from;
            hipsPosition = Vector3.Lerp(hips[from], hips[from + 1], t);
            for (int i = 0; i < Bones.Length; i++)
                pose[i] = Quaternion.Slerp(rotations[from * Bones.Length + i], rotations[(from + 1) * Bones.Length + i], t);
        }
    }
}
