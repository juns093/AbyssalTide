using System;
using UnityEngine;

namespace AbyssalTide
{
    [Serializable]
    public class MovementStats
    {
        [Min(0f)] public float MoveSpeed = 6f;
        [Tooltip("Share of the speed left when stepping straight sideways and straight back.")]
        [Range(0.1f, 1f)] public float SidewaysScale = 0.88f, BackwardScale = 0.7f;
        [Min(0f)] public float JumpHeight = 1.6f;

        [Header("Dash")]
        [Min(0f)] public float DashDistance = 4f;
        [Min(0.01f)] public float DashDuration = 0.18f;
        [Min(1)] public int DashCharges = 1;
        [Tooltip("Seconds to recover one charge.")]
        [Min(0.01f)] public float DashRecharge = 1f;
        public bool DashInvulnerable;

        /// <summary>Speed towards a move input. Full up to 45 degrees off the aim, then less the further back it goes.</summary>
        public float SpeedTowards(Vector2 move)
        {
            float angle = Mathf.Abs(Mathf.Atan2(move.x, move.y)) * Mathf.Rad2Deg;
            float scale = angle < 90f
                ? Mathf.Lerp(1f, SidewaysScale, Mathf.InverseLerp(45f, 90f, angle))
                : Mathf.Lerp(SidewaysScale, BackwardScale, Mathf.InverseLerp(90f, 135f, angle));
            return MoveSpeed * scale;
        }
    }
}
