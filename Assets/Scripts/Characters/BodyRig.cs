using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The visible body of a class. CharacterVisual says what the body is doing and where the hands
    /// belong; each kind of body decides how to pose itself for that.
    /// </summary>
    public abstract class BodyRig : MonoBehaviour
    {
        [Tooltip("Weapons are put in here.")]
        [SerializeField] Transform leftSocket, rightSocket;
        [Tooltip("Where sheaths hang.")]
        [SerializeField] Transform waist;

        public Transform LeftSocket => leftSocket;
        public Transform RightSocket => rightSocket;
        public Transform Waist => waist;

        protected CharacterMotor Motor { get; private set; }
        protected HitStop HitStop { get; private set; }
        /// <summary>Hand targets. Their parent is the space every pose is worked out in.</summary>
        protected Transform LeftHand { get; private set; }
        protected Transform RightHand { get; private set; }
        protected Transform Space => RightHand.parent;

        /// <summary>0 to 1: lowers the body, for draws and heavy swings.</summary>
        public float Crouch { get; set; }
        /// <summary>Degrees the upper body should turn towards a swing.</summary>
        public float Twist { get; set; }
        /// <summary>Degrees the upper body bends forward. Negative arches back.</summary>
        public float Bend { get; set; }
        /// <summary>Degrees the head drops to look down, on top of the bend.</summary>
        public float Nod { get; set; }
        /// <summary>0 to 1: drops the hips, spreads the legs and leans in, even while dashing. For low, fast moves.</summary>
        public float Low { get; set; }
        /// <summary>Faces the aim and stands firm instead of following the movement.</summary>
        public bool Attacking { get; set; }
        /// <summary>Guns are raised at the aim. The legs stay free to walk anywhere.</summary>
        public bool Aiming { get; set; }
        /// <summary>Degrees the aim points down. Negative points up.</summary>
        public float Pitch { get; set; }
        /// <summary>The left hand has something to hold, so it never swings along while running.</summary>
        public bool LeftHandBusy { get; set; }
        /// <summary>Nothing is in the hands, so the arms swing with the clip as in an ordinary run.</summary>
        public bool ArmsFree { get; set; }
        /// <summary>Ready to fight: running forwards, the body leans further into the run.</summary>
        public bool Charging { get; set; }
        /// <summary>0 standing, 1 running.</summary>
        public virtual float RunAmount => 0f;
        /// <summary>Degrees the whole body is turned over backwards around the hips, for flips.</summary>
        public float Flip { get; set; }
        /// <summary>Down and dying: the animator's death clip plays and nothing is posed on top of it.</summary>
        public bool Dead { get; set; }

        const float FlipPivot = 1f;
        Vector3 _rest;

        public virtual void Bind(CharacterMotor motor, HitStop hitStop, Transform leftHand, Transform rightHand)
        {
            Motor = motor;
            HitStop = hitStop;
            LeftHand = leftHand;
            RightHand = rightHand;
            // A character controller hovers by its skin, so the body is drawn that much lower to stand on the ground.
            float skin = motor.TryGetComponent(out CharacterController controller) ? controller.skinWidth : 0f;
            _rest = Vector3.down * skin;
            Space.SetLocalPositionAndRotation(_rest, Quaternion.identity);
        }

        /// <summary>Turns the body over by <see cref="Flip"/>, keeping the hips where they were. Call after facing it.</summary>
        protected void ApplyFlip()
        {
            Quaternion upright = Space.rotation;
            Vector3 rest = Space.parent.TransformPoint(_rest);
            if (Mathf.Approximately(Flip, 0f))
            {
                Space.position = rest;
                return;
            }
            Quaternion turned = upright * Quaternion.Euler(-Flip, 0f, 0f);
            Vector3 pivot = Vector3.up * FlipPivot;
            Space.SetPositionAndRotation(rest + upright * pivot - turned * pivot, turned);
        }

        /// <summary>Plays a cut whose blade passes ahead after <paramref name="hitTime"/> seconds.</summary>
        public virtual void Swing(SwingMotion motion, float hitTime, float duration) { }

        /// <summary>Lets go of a cut that has not run out yet.</summary>
        public virtual void CutSwingShort() { }

        /// <summary>Jerks the arm that just fired.</summary>
        /// <returns>False when this body leaves that to whoever moves the hands.</returns>
        public virtual bool Recoil(bool left) => false;

        public void Relax()
        {
            Attacking = false;
            Crouch = Twist = Bend = Nod = Low = 0f;
        }
    }
}
