using System;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>What one element does and looks like.</summary>
    [Serializable]
    public class ElementSpec
    {
        public string Name = "화염";
        [Tooltip("Decides what the passive does when a skill sets its charge off.")]
        public GunElement Kind;
        [Tooltip("The bomb's hit. Radius is its blast.")]
        public SkillHit Bomb = new SkillHit { Power = 2.5f, Radius = 3f, Knockback = 2f };
        [Tooltip("Pulls everyone in the blast to the middle.")]
        public bool PullsIn;
        [Tooltip("Small hits after the blast, one every Shock Interval.")]
        public int Shocks;
        public float ShockPower = 0.3f, ShockInterval = 0.18f;

        [Header("Looks")]
        [Tooltip("Shown on the slot that swaps elements.")]
        public Sprite Icon;
        public GameObject BombShell;
        public GameObject Explosion;
        [Tooltip("Sits on enemies for as long as the bomb stuns them. May be empty.")]
        public GameObject Status;
        public GameObject Mark;
        public GameObject Hit;
        public GameObject Muzzle;
        [Tooltip("Unused: shots are hitscan and only show their muzzle flash and hit.")]
        public GameObject Shot;
        [Tooltip("Around both guns when this element is picked.")]
        public GameObject Swap;
        [Tooltip("Glow of the passive charge on an enemy. The mark is used when empty.")]
        public GameObject Charge;
        [Tooltip("When a skill sets the charge off. The hit is used when empty.")]
        public GameObject ChargeBurst;

        [Header("Awakening finale (fire uses the shells below)")]
        [Tooltip("Electricity: drawn from the sky onto every marked enemy. Ice: unused.")]
        public GameObject FinaleBolt;
        [Tooltip("Where the finale lands. Electricity: the blast under the bolt. Ice: the shattering.")]
        public GameObject FinaleEffect;
    }

    /// <summary>
    /// The second awakening: a potion that sharpens the eyes. While it works the gunner sees every enemy's weak point,
    /// hits far harder, runs faster and sees whatever flies at it crawl. When it wears off the left eye gives out for
    /// a while: that side of the view goes dark and the rest of it blurs.
    /// </summary>
    [Serializable]
    public class FocusSettings
    {
        public float Cooldown = 120f;
        [Tooltip("Seconds to drink it, untouchable all the while.")]
        public float DrinkTime = 0.8f;
        [Tooltip("Seconds the sharp sight lasts.")]
        public float Time = 12f;
        [Tooltip("Everything the gunner deals meanwhile is multiplied by this.")]
        public float Damage = 2.5f;
        [Tooltip("Walking and running speed meanwhile.")]
        public float Speed = 1.35f;
        [Tooltip("Speed of whatever flies or falls at the gunner meanwhile.")]
        [Range(0.05f, 1f)] public float BulletTime = 0.3f;
        [Tooltip("Seconds the left eye stays dark and blurred afterwards.")]
        public float BlindTime = 15f;
        [Tooltip("Enemies this close show their weak point.")]
        public float WeakPointRange = 35f;
    }

    /// <summary>All gunner skill numbers. Fire is orange, ice cyan, electricity blue-white, each with its own shapes.</summary>
    [CreateAssetMenu(menuName = "AbyssalTide/Gunner Skill Set", fileName = "Skills_Gunner")]
    public sealed class GunnerSkillSet : SkillSet
    {
        [Header("Elements, in the order right click goes through them")]
        public ElementSpec[] Elements = { new ElementSpec(), new ElementSpec(), new ElementSpec() };
        public GameObject SwapEffect;

        [Header("Special rounds and marks")]
        public int MaxRounds = 4;
        public int MaxMarks = 6;
        public float MarkLifetime = 8f;
        [Tooltip("A round of the chosen element.")]
        public SkillHit SpecialRound = new SkillHit { Power = 0.6f, Knockback = 0.5f, Stun = 0.3f, HitStop = 0.02f };
        public GameObject PerfectDodgeEffect;

        [Header("Passive: basic shots charge an enemy with the element, the next skill hit sets it off")]
        public int MaxCharge = 5;
        public float ChargeLifetime = 6f;
        [Tooltip("Extra damage per stack, times attack power.")]
        public float ChargePower = 0.9f;
        [Tooltip("Fire: the burst also hits everyone this close for half.")]
        public float ChargeSplashRadius = 2.2f;
        [Tooltip("Ice: seconds the enemy is frozen.")]
        public float ChargeFreeze = 0.9f;
        [Tooltip("Electricity: jumps to this many enemies nearby for half.")]
        public int ChargeChains = 2;
        public float ChargeChainRange = 5f;

        [Header("Adrenaline: filled by hits, speeds up basic shots")]
        public AdrenalineSettings Adrenaline = new AdrenalineSettings
        {
            GainPerHit = 0.012f, BasicAttackBonus = 0.012f, DecayDelay = 3f, DecayPerSecond = 0.1f,
            EmptyPower = 1f, HighPower = 1.35f, FullPower = 1.6f,
        };

        [Header("Q - element bomb")]
        public float BombCooldown = 5f;
        public float BombRange = 14f, BombSpeed = 20f;
        [Tooltip("Degrees off the crosshair that still throw at an enemy.")]
        public float BombAimAngle = 8f;
        public int BombMarks = 2;
        [Tooltip("The left hand throws while the right keeps its gun.")]
        public SwingMotion ThrowMotion;

        [Header("Shift - flash")]
        [Tooltip("Shots while the arms open from crossed to behind the back, each where its gun points.")]
        public int FlashShots = 8;
        public float FlashRange = 8f;
        [Tooltip("Degrees around a gun that a dash shot still finds an enemy in.")]
        public float FlashAngle = 30f;
        [Tooltip("No stun: it would stop the very attack a perfect dodge slips through.")]
        public SkillHit FlashShot = new SkillHit { Power = 0.4f, Knockback = 0f, Stun = 0f, HitStop = 0f };
        [Tooltip("Both guns at the end of the dash, throwing back everyone in front. Reach is how far ahead the circle lies.")]
        public SkillHit FlashPush = new SkillHit { Power = 1f, Reach = 1.2f, Radius = 2.4f, Knockback = 11f, Stun = 0.5f, HitStop = 0.05f };
        public SkillHit FlashFinish = new SkillHit { Power = 1.8f, Knockback = 5f, Stun = 0.5f, HitStop = 0.07f };
        public float FlashFinishRange = 18f;
        [Tooltip("Unused: nothing flies any more, the dash shot shows only muzzles and hits.")]
        public GameObject FlashStreak, FlashPushEffect;
        public GameObject FlashFinishHit;

        [Header("E - power shot")]
        public float BlastCooldown = 5f;
        [Tooltip("Both guns at once into everyone ahead.")]
        public SkillHit Blast = new SkillHit { Power = 5f, Knockback = 7f, Stun = 0.7f, HitStop = 0.12f };
        public float BlastRange = 10f, BlastAngle = 22f;
        [Tooltip("Fired downwards in mid-air instead. Stronger, and hits a circle on the ground.")]
        public SkillHit DownBlast = new SkillHit { Power = 8f, Radius = 4f, Knockback = 4f, LaunchHeight = 1.4f, Stun = 1f, HitStop = 0.16f };
        public float DownBlastRange = 12f;
        [Tooltip("In mid-air the gunner jumps again and flips over backwards, firing upside down.")]
        public float FlipHeight = 1.4f, FlipDistance = 2.4f, FlipTime = 0.62f;
        [Tooltip("Added to the power for every special round that was loaded.")]
        public float BlastRoundPower = 0.6f;
        [Tooltip("Unused: E flashes the element muzzle on both guns.")]
        public GameObject BlastMuzzle;
        public GameObject DownBlastExplosion;

        [Header("R - aerial fire")]
        public float AerialCooldown = 6f;
        public float AerialHeight = 2.2f, AerialDistance = 3.4f;
        public int AerialShots = 6;
        public float AerialRange = 14f;

        [Header("C - headshot")]
        public float HeadshotCooldown = 5f;
        public float HeadshotRange = 45f;
        [Tooltip("Degrees off the crosshair that still hit, and how much further off a marked enemy may be.")]
        public float HeadshotAngle = 5f, MarkedBonusAngle = 4f;
        public SkillHit Headshot = new SkillHit { Power = 4f, Knockback = 4f, Stun = 0.8f, HitStop = 0.12f };
        [Tooltip("Blast of the marks. Power counts once per mark.")]
        public SkillHit MarkBurst = new SkillHit { Power = 4f, Radius = 2f, Knockback = 3f, LaunchHeight = 1.2f, Stun = 0.8f, HitStop = 0.06f };
        [Tooltip("The big bullet of finishing shots.")]
        public GameObject HeavyShot;
        [Tooltip("Unused: C flashes the element muzzle on both guns.")]
        public GameObject HeadshotMuzzle;
        public GameObject HeadshotHit, MarkBurstEffect;

        [Header("V - awakening")]
        public float AwakeningCooldown = 80f;
        [Tooltip("Seconds of the barrage on the ground, then in the air, then left to press C.")]
        public float GroundTime = 2f, AirTime = 2f, BombardWindow = 1f;
        public float AwakeningShotInterval = 0.09f;
        public float AwakeningRange = 10f;
        [Tooltip("Degrees to each side of the view that the barrage on the ground reaches.")]
        public float AwakeningAngle = 60f;
        public SkillHit AwakeningShot = new SkillHit { Power = 0.45f, Knockback = 0f, Stun = 0.4f, HitStop = 0f };
        public float AirHeight = 3.2f;
        [Range(0f, 1f)] public float AwakeningMoveScale = 0.5f;
        [Tooltip("One shell on every marked enemy. Every mark adds Bombard Mark Power, on that enemy only.")]
        public SkillHit Bombard = new SkillHit { Power = 8f, Radius = 3f, Knockback = 3f, LaunchHeight = 2f, Stun = 1f, HitStop = 0.1f };
        public float BombardMarkPower = 3f;
        public float BombardInterval = 0.12f;
        [Tooltip("Ice finale: marked enemies freeze solid for this long, then shatter and die, one after another.")]
        public float ShatterDelay = 0.45f;
        public float ShatterInterval = 0.08f;
        [Tooltip("Strength when C was not pressed in time.")]
        [Range(0f, 1f)] public float AutoBombardScale = 0.6f;
        public FallingShell Shell;
        [Tooltip("Keeps time for the electric and ice finales: a falling shell with nothing to show.")]
        public FallingShell FinaleTimer;
        public GameObject BombardExplosion, AwakeningFlash, AwakeningAura;

        [Header("T - second awakening: the eye potion")]
        public FocusSettings Focus = new FocusSettings();

        public override SkillRunner CreateRunner(PlayerCharacter owner) => new GunnerSkillRunner(owner, this);
    }
}
