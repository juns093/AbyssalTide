using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The space below a ship's deck. Its floor lies under the waterline, so the sea's surface would show inside it;
    /// every hold tells the ocean shader where it is and the water is left out there. The shape is measured when the
    /// hold is built: how wide it is from one end to the other, at its floor and a metre above.
    /// </summary>
    [ExecuteAlways]
    public sealed class ShipHold : MonoBehaviour
    {
        const int Max = 4, Samples = 8;

        static readonly List<ShipHold> s_all = new List<ShipHold>();
        static readonly Matrix4x4[] s_matrices = new Matrix4x4[Max];
        static readonly Vector4[] s_boxes = new Vector4[Max], s_widthsA = new Vector4[Max], s_widthsB = new Vector4[Max],
            s_highA = new Vector4[Max], s_highB = new Vector4[Max];
        static readonly int s_toLocal = Shader.PropertyToID("_HoldToLocal"), s_box = Shader.PropertyToID("_HoldBox"),
            s_widthA = Shader.PropertyToID("_HoldWidthA"), s_widthB = Shader.PropertyToID("_HoldWidthB"), s_count = Shader.PropertyToID("_HoldCount"),
            s_upA = Shader.PropertyToID("_HoldHighA"), s_upB = Shader.PropertyToID("_HoldHighB");
        static int s_pushedFrame = -1;

        [Tooltip("Ends of the hold along the keel (z, this object's space).")]
        [SerializeField] float aft = -5f, fore = 5f;
        [Tooltip("Height range the water is kept out of.")]
        [SerializeField] float bottom = -2f, top = 1.5f;
        [Tooltip("Half the width inside at the bottom, at eight even steps from aft to fore.")]
        [SerializeField] float[] halfWidths = new float[Samples];
        [Tooltip("The same a metre above the bottom.")]
        [SerializeField] float[] halfWidthsHigh = new float[Samples];

        [Tooltip("Where one comes out on deck, where one arrives below, and the foot of the stairs. They face the way one then looks.")]
        [SerializeField] Transform above, below, stairFoot;

        const float Reach = 2f;

        public static IReadOnlyList<ShipHold> All => s_all;
        public Transform Above => above;
        public Transform Below => below;

        public void SetDoor(Transform onDeck, Transform inside, Transform foot)
        {
            above = onDeck; below = inside; stairFoot = foot;
        }

        public bool CanEnter(Vector3 feet) => above != null && Near(feet, above) && !Contains(feet);
        /// <summary>Only right at the foot of the stairs, not anywhere round the room.</summary>
        public bool CanLeave(Vector3 feet) => above != null && Near(feet, stairFoot != null ? stairFoot : below, LeaveReach);

        const float LeaveReach = 1.1f;

        static bool Near(Vector3 feet, Transform place, float reach = Reach)
        {
            Vector3 off = feet - place.position;
            return Mathf.Abs(off.y) < 1.2f && off.x * off.x + off.z * off.z < reach * reach;
        }

        /// <summary>Whether someone standing here is below this deck.</summary>
        public bool Contains(Vector3 feet)
        {
            Vector3 local = transform.InverseTransformPoint(feet);
            if (local.z < aft - 0.5f || local.z > fore + 0.5f || local.y < bottom - 0.6f || local.y > top - 0.5f) return false;
            float at = Mathf.Clamp01(Mathf.InverseLerp(aft, fore, local.z)) * (Samples - 1);
            int i = Mathf.Min((int)at, Samples - 2);
            return Mathf.Abs(local.x) < Mathf.Lerp(halfWidthsHigh[i], halfWidthsHigh[i + 1], at - i) + 0.3f;
        }

        public void Shape(float aftEnd, float foreEnd, float low, float high, float[] widths, float[] widthsHigh)
        {
            aft = aftEnd; fore = foreEnd; bottom = low; top = high;
            halfWidths = new float[Samples];
            halfWidthsHigh = new float[Samples];
            for (int i = 0; i < Samples; i++) { halfWidths[i] = widths[i]; halfWidthsHigh[i] = widthsHigh[i]; }
            if (isActiveAndEnabled) Push();
        }

        void OnEnable()
        {
            if (!s_all.Contains(this)) s_all.Add(this);
            Push();
        }

        void OnDisable()
        {
            s_all.Remove(this);
            if (s_all.Count == 0) Shader.SetGlobalFloat(s_count, 0f);
        }

        void LateUpdate()
        {
            if (Application.isPlaying && s_pushedFrame == Time.frameCount) return;
            s_pushedFrame = Time.frameCount;
            Push();
        }

        static void Push()
        {
            int count = Mathf.Min(Max, s_all.Count);
            for (int i = 0; i < count; i++)
            {
                ShipHold hold = s_all[i];
                float[] w = hold.halfWidths, up = hold.halfWidthsHigh;
                s_matrices[i] = hold.transform.worldToLocalMatrix;
                s_boxes[i] = new Vector4(hold.aft, hold.fore, hold.bottom, hold.top);
                s_widthsA[i] = new Vector4(w[0], w[1], w[2], w[3]);
                s_widthsB[i] = new Vector4(w[4], w[5], w[6], w[7]);
                s_highA[i] = new Vector4(up[0], up[1], up[2], up[3]);
                s_highB[i] = new Vector4(up[4], up[5], up[6], up[7]);
            }
            Shader.SetGlobalMatrixArray(s_toLocal, s_matrices);
            Shader.SetGlobalVectorArray(s_box, s_boxes);
            Shader.SetGlobalVectorArray(s_widthA, s_widthsA);
            Shader.SetGlobalVectorArray(s_widthB, s_widthsB);
            Shader.SetGlobalVectorArray(s_upA, s_highA);
            Shader.SetGlobalVectorArray(s_upB, s_highB);
            Shader.SetGlobalFloat(s_count, count);
        }
    }
}
