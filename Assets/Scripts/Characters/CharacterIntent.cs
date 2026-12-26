using UnityEngine;

namespace AbyssalTide
{
    /// <summary>The shared skill keys. What each one does depends on the class.</summary>
    public enum SkillButton { None, Secondary, Q, E, R, Z, X, C, V, T }

    /// <summary>
    /// What a character wants to do this frame. Local input fills it today; a network
    /// peer or an AI can fill the same struct later without touching character code.
    /// </summary>
    public struct CharacterIntent
    {
        public Vector2 Move;
        public float AimYaw;
        public Vector3 AimPoint;
        public bool AttackHeld;
        /// <summary>Held in the water: +1 swims up (Space), -1 dives (Ctrl), 0 lets the body float back up.</summary>
        public float Dive;

        // One-shot presses, cleared by the character once it has used them.
        public bool AttackPressed;
        public bool JumpPressed;
        public bool DashPressed;
        public SkillButton SkillPressed;

        public void ClearPresses()
        {
            AttackPressed = false;
            JumpPressed = false;
            DashPressed = false;
            SkillPressed = SkillButton.None;
        }
    }
}
