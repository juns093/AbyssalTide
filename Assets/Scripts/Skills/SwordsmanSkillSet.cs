using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Power is a multiplier on the class attack power.</summary>
    [Serializable]
    public class SkillHit
    {
        public float Power = 1f;
        public float Reach = 1f;
        public float Radius = 1.5f;
        public float Knockback = 1f;
        public float LaunchHeight;
        public float Stun = 0.4f;
        public float HitStop = 0.05f;
    }

    /// <summary>A slash mark left on the ground, and the burst it turns into.</summary>
    [Serializable]
    public class SlashMarkSpec
    {
        public float Power = 4f;
        public float Radius = 2f;
        [Tooltip("How far up the burst reaches.")]
        public float Height = 2f;
        public float LaunchHeight = 1.5f;
        [Tooltip("How large it looks against how far it reaches.")]
        [Range(0.3f, 1.5f)] public float Look = 1f;
    }

    /// <summary>Cuts scattered around a mark. They burst with it and share its one hit, so they only widen it.</summary>
    [Serializable]
    public class CutField
    {
        public int Cuts = 22;
        [Tooltip("How far the cuts spread to each side, and how far the burst reaches.")]
        public float Reach = 6f;
        [Tooltip("How far past the end of the rush they go on, where the player is looking.")]
        public float Ahead = 8f;
        public float MinLength = 3f, MaxLength = 6f;
        [Tooltip("Half the width of one cut.")]
        public float Radius = 0.75f;
        [Tooltip("How long each cut stays visible. They still burst after that.")]
        public float Visible = 1.6f;
        [Tooltip("Time from the first cut showing to the last.")]
        public float SpreadTime = 0.28f;
        [Tooltip("Time from the first cut bursting to the last.")]
        public float BurstTime = 0.3f;
    }

    /// <summary>One look of every skill effect.</summary>
    [Serializable]
    public class SkillEffects
    {
        [Tooltip("Crescent of the short sword.")]
        public GameObject Slash;
        [Tooltip("Streak along a rush or a dive, one metre long on Z.")]
        public GameObject Streak;
        [Tooltip("Spawned on every target that is hit.")]
        public GameObject Hit;
        public SlashMark Mark;
        [Tooltip("Crescent of the black sword for C and V.")]
        public GameObject FinisherSlash;
        [Tooltip("Long level cut of the C that opens a combo.")]
        public GameObject OpenerSlash;
        public GameObject FinisherHit;
        [Tooltip("Where the falling slash meets the ground. Built for a radius of one metre.")]
        public GameObject Slam;
        [Tooltip("Crescent that flies ahead. Built for a radius of one metre.")]
        public SlashWave Wave;
        [Tooltip("Replace the class's basic attack effects. Empty keeps them.")]
        public GameObject BasicSlash, BasicHit;
    }

    /// <summary>How the body moves for each skill.</summary>
    [System.Serializable]
    public class SwordsmanMotions
    {
        public SwingMotion Rising, Rush, Slam, Wave, Opener, Closer, Finisher;
        [Tooltip("Cuts of the flurry, one after the other.")]
        public SwingMotion[] Flurry;
    }

    /// <summary>The second awakening: the world stops, a short cutscene, a red moon that bursts over everything near.</summary>
    [Serializable]
    public class BloodMoonSettings
    {
        public float Cooldown = 150f;
        [Tooltip("Everything within this many metres of the swordsman is caught.")]
        public float Radius = 16f;
        public SkillHit Hit = new SkillHit { Power = 90f, Knockback = 3f, LaunchHeight = 3.2f, Stun = 2.2f, HitStop = 0.2f };
        [Tooltip("The great cut itself, the moment the sword comes out: whatever is in front within Cut Reach.")]
        public SkillHit CutHit = new SkillHit { Power = 120f, Knockback = 8f, LaunchHeight = 1.6f, Stun = 1.8f, HitStop = 0.25f };
        [Tooltip("Metres the great cut reaches in front, round half a circle.")]
        public float CutReach = 10f;
        [Tooltip("Each rush before the great cut hurts whoever is in its way for this share of the great cut's power.")]
        public float RushShare = 0.12f;
        [Tooltip("The name written across the cut-in.")]
        public string Title = "혈월참";
        public string Subtitle = "피로 물든 달이 떨어진다";
        public Material Moon;
        [Tooltip("Additive shell round the moon and the wave along the ground.")]
        public Material Glow;
        [Tooltip("Smoke and sparks where the moon bursts.")]
        public GameObject Burst;
        [Tooltip("Played as the world stops, as the sword comes down, and as the moon bursts.")]
        public AudioClip Rise, Cut, Boom;
        [Header("Rushes before the great cut")]
        [Tooltip("How many rushes the swordsman makes, wild flowers opening along each.")]
        public int Cuts = 8;
        [Tooltip("The flower that opens at each cut, the cut itself, the streak along the flight, and a spark on whoever is there.")]
        public GameObject Flower, Slash, Streak, Spark;
        public Material Wire;
    }

    /// <summary>All swordsman skill numbers. Timings marked in the design document as drafts live here.</summary>
    [CreateAssetMenu(menuName = "AbyssalTide/Swordsman Skill Set", fileName = "Skills_Swordsman")]
    public sealed class SwordsmanSkillSet : SkillSet
    {
        public SwordsmanMotions Motions;

        [Header("Q - rising slash")]
        public float RisingCooldown = 4f;
        public SkillHit Rising = new SkillHit { Power = 1.8f, Reach = 1.1f, Radius = 1.5f, LaunchHeight = 2.4f, Stun = 0.8f };
        [Tooltip("Pressing Q again within this time follows the enemy up.")]
        public float FollowWindow = 0.8f;

        [Header("Right click - wire blade")]
        [Tooltip("The short sword flies this far on its wire.")]
        public float WireRange = 16f;
        public float WireSpeed = 45f;
        public float WireCooldown = 5f;
        [Tooltip("Time after the blade sticks to press right click again and be pulled to the enemy.")]
        public float WireWindow = 2f;
        [Tooltip("Metres per second when pulled along the wire.")]
        public float ReelSpeed = 30f;
        [Tooltip("Where the pull stops, short of the enemy, so the opening cut lands in front.")]
        public float ReelStop = 1.4f;
        public SkillHit WireHit = new SkillHit { Power = 0.8f, Knockback = 0f, Stun = 0.6f, HitStop = 0.04f };
        public Material WireMaterial;

        [Header("E - rush slash")]
        public float RushCooldown = 5f;
        public float RushDistance = 6f;
        public float RushDuration = 0.2f;
        [Tooltip("Share of the walking speed the player keeps while rushing.")]
        [Range(0f, 1f)] public float RushMoveScale = 0.7f;
        public SkillHit Rush = new SkillHit { Power = 2.2f, Radius = 1.3f, Knockback = 0f, Stun = 1f, HitStop = 0.08f };

        [Header("R - flurry")]
        public float FlurryCooldown = 6f;
        public int FlurryHits = 6;
        public float FlurryDuration = 0.6f;
        [Tooltip("Share of the walking speed the player keeps while cutting.")]
        [Range(0f, 1f)] public float FlurryMoveScale = 0.4f;
        public SkillHit Flurry = new SkillHit { Power = 0.6f, Reach = 0.8f, Radius = 2f, Knockback = 0.5f, HitStop = 0.03f };

        [Header("Z - falling slash")]
        public float SlamCooldown = 5f;
        [Tooltip("How far it carries forward.")]
        public float SlamDistance = 1.6f;
        [Tooltip("Metres per second on the way down when used in the air.")]
        public float SlamDiveSpeed = 24f;
        public SkillHit Slam = new SkillHit { Power = 3f, Reach = 1.5f, Radius = 2.6f, Knockback = 0.5f, LaunchHeight = 1.6f, Stun = 0.8f, HitStop = 0.1f };

        [Header("X - flying slash")]
        public float WaveCooldown = 4f;
        public float WaveRange = 14f;
        public float WaveSpeed = 30f;
        public SkillHit Wave = new SkillHit { Power = 2.2f, Reach = 0.9f, Radius = 1.4f, Knockback = 1f, Stun = 0.5f, HitStop = 0.05f };

        [Header("C - finisher")]
        [Tooltip("Starts over with the C that bursts the flowers, which never has to wait for it.")]
        public float FinisherCooldown = 13f;
        public SkillHit Finisher = new SkillHit { Power = 4f, Reach = 1.3f, Radius = 1.6f, Knockback = 1.5f, Stun = 0.9f, HitStop = 0.12f };

        [Header("Wild flower: R up to four times, then C")]
        [Tooltip("How many times R can be pressed before C. Each press adds one flower.")]
        public int MaxFlowers = 4;
        [Tooltip("Time left to press R or C again. Every R starts it over.")]
        public float MarkLifetime = 2.5f;
        [Tooltip("How long after C or V the first R still leaves a wild flower.")]
        public float FlowerWindow = 3f;
        [Tooltip("Cooldown between one R and the next while adding flowers.")]
        public float FlowerCooldown = 0.8f;
        [Tooltip("Pause between one stacked flower and the next. The first opens together with the finisher.")]
        public float FlowerInterval = 0.14f;
        [Tooltip("How much larger each further flower looks. Damage reach stays the same.")]
        public float FlowerGrowth = 0.08f;
        public SlashMarkSpec WildFlower = new SlashMarkSpec { Power = 8f, Radius = 3.2f, Height = 2.5f, LaunchHeight = 1.8f };

        [Header("Adrenaline: filled by hits, strengthens every burst")]
        public AdrenalineSettings Adrenaline = new AdrenalineSettings();

        [Header("V - awakening")]
        public float AwakeningCooldown = 80f;
        public float AwakeningDuration = 10f;
        [Tooltip("Cooldown of every skill while awakened.")]
        public float AwakenedCooldown = 0.2f;
        public float AwakenedActionTime = 0.24f;
        public int MaxMarks = 9;
        [Tooltip("Unused: awakened R cuts stay visible until they burst.")]
        public float AwakenedMarkVisible = 1f;
        [Tooltip("Strength of the burst for cuts still open when the awakening runs out.")]
        [Range(0f, 1f)] public float AutoBurstScale = 0.6f;
        [Tooltip("Pause between one mark bursting and the next.")]
        public float BurstInterval = 0.07f;
        [Tooltip("Unused: while awakened only R cuts the ground.")]
        public SlashMarkSpec RisingMark = new SlashMarkSpec { Power = 4f, Radius = 1.8f, Height = 5f, LaunchHeight = 3f };
        [Tooltip("Unused: while awakened only R cuts the ground.")]
        public SlashMarkSpec RushMark = new SlashMarkSpec { Power = 4f, Radius = 1.4f, Height = 2f, LaunchHeight = 1.5f };
        [Tooltip("Unused: while awakened only R cuts the ground.")]
        public CutField RushField = new CutField();
        [Tooltip("Unused: while awakened only R cuts the ground.")]
        public SlashMarkSpec SlamMark = new SlashMarkSpec { Power = 5f, Radius = 3f, Height = 2.5f, LaunchHeight = 2.5f };
        [Tooltip("Unused: while awakened only R cuts the ground.")]
        public float WaveMarkLength = 8f;
        public SlashMarkSpec FlurryMark = new SlashMarkSpec { Power = 6f, Radius = 3.6f, Height = 2.5f, LaunchHeight = 2f };

        [Header("T - second awakening")]
        public BloodMoonSettings BloodMoon = new BloodMoonSettings();

        [Header("Effects")]
        [Tooltip("White, except for C and V.")]
        public SkillEffects NormalEffects;
        [Tooltip("Dark red and thicker: everything while awakened.")]
        public SkillEffects AwakenedEffects;
        public GameObject AwakeningFlash;
        [Tooltip("Loops on the character for as long as the awakening lasts.")]
        public GameObject AwakeningAura;

        public override SkillRunner CreateRunner(PlayerCharacter owner) => new SwordsmanSkillRunner(owner, this);
    }
}
