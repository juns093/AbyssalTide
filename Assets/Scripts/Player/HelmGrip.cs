using UnityEngine;

namespace AbyssalTide
{
    /// <summary>At the wheel the helmsman's hands keep hold of two handles and go along as it turns.</summary>
    [DefaultExecutionOrder(105)] // After CharacterRig has posed the body, or it would take the hands off the wheel again.
    public sealed class HelmGrip : MonoBehaviour
    {
        [SerializeField] PlayerCharacter player;
        [Tooltip("Bones, found by their Mixamo names when left empty.")]
        [SerializeField] Transform leftArm, leftForeArm, leftHand, rightArm, rightForeArm, rightHand;
        [Tooltip("Seconds for the hands to reach the wheel or let go of it.")]
        [SerializeField] float reachTime = 0.35f;

        float _weight;

        void Awake()
        {
            if (player == null) player = GetComponent<PlayerCharacter>();
        }

        /// <summary>The model is put in at run time, so its bones are looked up when first needed.</summary>
        bool Bind()
        {
            if (leftHand != null && rightHand != null) return true;
            leftArm = Bone("LeftArm");
            leftForeArm = Bone("LeftForeArm");
            leftHand = Bone("LeftHand");
            rightArm = Bone("RightArm");
            rightForeArm = Bone("RightForeArm");
            rightHand = Bone("RightHand");
            return leftHand != null && rightHand != null;
        }

        Transform Bone(string name)
        {
            foreach (Transform bone in GetComponentsInChildren<Transform>(true))
                if (bone.name == "mixamorig:" + name || bone.name == name) return bone;
            return null;
        }

        void LateUpdate()
        {
            Ship ship = Ship.Active;
            bool atHelm = ship != null && ship.Helmsman == player && ship.LeftGrip != null && ship.RightGrip != null;
            if (!atHelm && _weight <= 0f || !Bind()) return;
            // The weapon goes away first.
            bool holding = atHelm && player.Visual.HandsFree;
            _weight = Mathf.MoveTowards(_weight, holding ? 1f : 0f, Time.deltaTime / reachTime);
            if (_weight <= 0f || ship == null || ship.LeftGrip == null) return;

            float w = Mathf.SmoothStep(0f, 1f, _weight);
            Vector3 side = transform.right;
            Reach(leftArm, leftForeArm, leftHand, ship.LeftGrip, -side, w);
            Reach(rightArm, rightForeArm, rightHand, ship.RightGrip, side, w);
        }

        /// <summary>
        /// Two-bone reach: the elbow bends down and out to the given side, the hand lands on the grip with its fingers
        /// round the handle. The pose is blended from the animation by weight.
        /// </summary>
        void Reach(Transform upper, Transform lower, Transform hand, Transform grip, Vector3 side, float weight)
        {
            Quaternion upperWas = upper.localRotation, lowerWas = lower.localRotation, handWas = hand.localRotation;
            Vector3 shoulder = upper.position, goal = grip.position;
            float a = Vector3.Distance(shoulder, lower.position), b = Vector3.Distance(lower.position, hand.position);
            Vector3 toGoal = goal - shoulder;
            float d = Mathf.Clamp(toGoal.magnitude, 0.01f, (a + b) * 0.999f);
            Vector3 along = toGoal.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(side * 0.6f - transform.up, along);
            bend = bend.sqrMagnitude > 1e-6f ? bend.normalized : -transform.up;
            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 elbow = shoulder + along * (a * cos) + bend * (a * Mathf.Sqrt(1f - cos * cos));

            upper.rotation = Quaternion.FromToRotation(lower.position - shoulder, elbow - shoulder) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, goal - lower.position) * lower.rotation;
            // Fingers over the top of the handle, pointing into the wheel.
            if (hand.childCount > 0)
            {
                Vector3 fingers = hand.GetChild(0).position - hand.position;
                hand.rotation = Quaternion.FromToRotation(fingers, grip.forward + transform.up * -0.4f) * hand.rotation;
            }

            upper.localRotation = Quaternion.Slerp(upperWas, upper.localRotation, weight);
            lower.localRotation = Quaternion.Slerp(lowerWas, lower.localRotation, weight);
            hand.localRotation = Quaternion.Slerp(handWas, hand.localRotation, weight);
        }
    }
}
