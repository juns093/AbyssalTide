using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>One melee swing of a basic attack combo.</summary>
    [Serializable]
    public class AttackStep
    {
        public string Name = "Swing";
        [Tooltip("Multiplier on the class attack power.")]
        public float Power = 1f;
        [Tooltip("Seconds before the hit lands.")]
        public float Windup = 0.08f;
        [Tooltip("Seconds until the next step can start.")]
        public float Duration = 0.3f;
        [Tooltip("Distance from the character to the centre of the hit sphere.")]
        public float Reach = 1.2f;
        public float Radius = 1.1f;
        public float Lunge = 4f;
        public float Knockback = 3f;
        public float HitStop = 0.05f;
        [Tooltip("How the body cuts.")]
        public SwingMotion Motion;
    }

    [Serializable]
    public class RangedAttack
    {
        public bool Enabled;
        public float Power = 0.5f;
        public float Interval = 0.16f;
        public float Range = 40f;
        public float Knockback = 0.8f;
        public float HitStop = 0.02f;
        [Tooltip("Flies from the muzzle to whatever was hit.")]
        public GameObject Shot;
        public GameObject MuzzleEffect;
    }

    /// <summary>Everything that differs between classes. A new class is a new asset.</summary>
    [CreateAssetMenu(menuName = "AbyssalTide/Class Definition", fileName = "Class_New")]
    public sealed class ClassDefinition : ScriptableObject
    {
        public string DisplayName = "New Class";
        [Tooltip("Colour of this class on the HUD.")]
        public Color Accent = new Color(0.6f, 0.25f, 1f);
        [Tooltip("Shown inside the health ring when the class has no gauge there.")]
        public Sprite Emblem;
        [Min(1f)] public float MaxHealth = 100f;
        [Min(0f)] public float AttackPower = 10f;
        public MovementStats Movement = new MovementStats();

        [Header("Basic attack (left click)")]
        public AttackStep[] MeleeCombo = Array.Empty<AttackStep>();
        public RangedAttack Ranged = new RangedAttack();

        [Header("Skills")]
        [Tooltip("Leave empty for a class whose skills are not built yet.")]
        public SkillSet Skills;

        [Header("Visual")]
        [Tooltip("Model and rig of this class.")]
        public BodyRig Body;
        [Tooltip("Main weapon, held by default. The swordsman's black long sword.")]
        public GameObject RightHandWeapon;
        [Tooltip("Replaces the main weapon in the right hand during skills. Leave empty if the class never swaps.")]
        public GameObject SkillWeapon;
        public GameObject LeftHandWeapon;
        [Tooltip("Worn at the waist, e.g. a Scabbard that shows which sword is put away.")]
        public GameObject HipGear;
        public HandPose RightHandRest = new HandPose(new Vector3(0.36f, 0.86f, 0.12f), new Vector3(35f, 50f, 0f));
        [Tooltip("Where the right hand carries the weapon while running.")]
        public HandPose RightHandRun = new HandPose(new Vector3(0.36f, 0.86f, 0.12f), new Vector3(35f, 50f, 0f));
        public HandPose LeftHandRest = new HandPose(new Vector3(-0.3f, 0.9f, 0.14f), Vector3.zero);

        [Header("Effects")]
        [Tooltip("Crescent drawn by basic attack swings.")]
        public GameObject SlashEffect;
        [Tooltip("How much larger every slash of this class looks than the reach it is built for. Only the look.")]
        [Min(0.1f)] public float SlashScale = 1f;
        [Tooltip("Spawned on whoever this class hits.")]
        public GameObject HitEffect;
    }
}
