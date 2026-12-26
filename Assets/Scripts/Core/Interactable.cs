using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>What the F prompt shows: a picture, never words.</summary>
    public enum PromptKind { None, Wheel, Anchor, Door, Chest, Bed, Repair, Cave, Climb, Loot, Cannon }

    /// <summary>
    /// Something the player works with F when standing at it: a chest, a hammock, a hole in the hull, a cave mouth.
    /// The nearest one in reach is the one used.
    /// </summary>
    public abstract class Interactable : MonoBehaviour
    {
        static readonly List<Interactable> s_all = new List<Interactable>();

        [Tooltip("How close the player's feet must be.")]
        [SerializeField] protected float reach = 2.2f;
        [Tooltip("Where the reach is measured from; this object when empty.")]
        [SerializeField] protected Transform point;

        public abstract PromptKind Prompt { get; }
        /// <summary>Kept down while it works, such as patching a hole, instead of a single press.</summary>
        public virtual bool IsHeld => false;
        /// <summary>The point is worked out from where the player is, in <see cref="CanUse"/>.</summary>
        protected virtual bool PointFollows => false;
        public virtual Vector3 Point => point != null ? point.position : transform.position;

        protected virtual void OnEnable() => s_all.Add(this);
        protected virtual void OnDisable() => s_all.Remove(this);

        public virtual bool CanUse(PlayerCharacter player) => true;

        public abstract void Use(PlayerCharacter player);

        /// <summary>Called every frame while F is held, for <see cref="IsHeld"/> ones. Returns false once it is done.</summary>
        public virtual bool Hold(PlayerCharacter player, float dt) => false;

        public virtual void Release(PlayerCharacter player) { }

        public static Interactable Nearest(PlayerCharacter player)
        {
            Vector3 feet = player.transform.position;
            Interactable best = null;
            float bestSqr = float.MaxValue;
            foreach (Interactable candidate in s_all)
            {
                // Ones whose place follows the player, such as a ship's side, settle it in CanUse.
                if (candidate.PointFollows && !candidate.CanUse(player)) continue;
                Vector3 off = candidate.Point - feet;
                if (Mathf.Abs(off.y) > 2.2f) continue;
                off.y = 0f;
                float sqr = off.sqrMagnitude;
                if (sqr > candidate.reach * candidate.reach || sqr >= bestSqr || (!candidate.PointFollows && !candidate.CanUse(player))) continue;
                bestSqr = sqr;
                best = candidate;
            }
            return best;
        }
    }
}
