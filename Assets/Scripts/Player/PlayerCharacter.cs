using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Turns a <see cref="CharacterIntent"/> into movement, attacks and skills. Knows nothing about devices.</summary>
    [RequireComponent(typeof(CharacterMotor), typeof(BasicAttack), typeof(HitReaction))]
    [RequireComponent(typeof(Health), typeof(HitStop), typeof(CharacterVisual))]
    public sealed class PlayerCharacter : MonoBehaviour
    {
        [SerializeField] ClassDefinition startingClass;
        [Tooltip("Prototype only: classes the 1/2 keys switch between. The design fixes one class per character.")]
        [SerializeField] ClassDefinition[] testClasses;
        [SerializeField] float respawnDelay = 2f;
        [Tooltip("Falling below this height counts as falling into the sea.")]
        [SerializeField] float seaLevel = -2f;

        BasicAttack _attack;
        HitReaction _reaction;
        HitStop _hitStop;
        Vector3 _spawnPosition;
        Quaternion _spawnRotation;
        // Slept aboard a ship: one wakes on it, wherever it has sailed.
        Ship _spawnShip;
        Vector3 _spawnOnShip;
        float _spawnYawOnShip;
        float _respawnAt;
        // Presses made while the sword was coming out, sent on once it is.
        bool _attackWaiting;
        bool _swimming;
        SkillButton _skillWaiting;
        // Forward running speed with the sword out, as a share of the usual.
        const float FightRunBonus = 1.2f;

        /// <summary>Written by whoever controls this character.</summary>
        public CharacterIntent Intent;

        public ClassDefinition Class { get; private set; }
        public Health Health { get; private set; }
        public CharacterMotor Motor { get; private set; }
        public CharacterVisual Visual { get; private set; }
        /// <summary>Null while the class has no skills yet.</summary>
        public SkillRunner Skills { get; private set; }
        public IReadOnlyList<ClassDefinition> TestClasses => testClasses;

        /// <summary>The one player on this machine.</summary>
        public static PlayerCharacter Local { get; private set; }

        void Awake()
        {
            Local = this;
            Health = GetComponent<Health>();
            Motor = GetComponent<CharacterMotor>();
            Visual = GetComponent<CharacterVisual>();
            _attack = GetComponent<BasicAttack>();
            _reaction = GetComponent<HitReaction>();
            _hitStop = GetComponent<HitStop>();
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            Intent.AimYaw = _spawnRotation.eulerAngles.y;
            if (GetComponent<Breath>() == null) gameObject.AddComponent<Breath>();
        }

        void OnEnable()
        {
            Health.Damaged += OnDamaged;
            Health.Died += OnDied;
            Health.Evaded += OnEvaded;
            Health.DealtDamage += OnDealtDamage;
            _attack.MeleeLanded += OnMeleeLanded;
            _attack.ShotLanded += OnShotLanded;
        }

        void OnDisable()
        {
            Health.Damaged -= OnDamaged;
            Health.Died -= OnDied;
            Health.Evaded -= OnEvaded;
            Health.DealtDamage -= OnDealtDamage;
            _attack.MeleeLanded -= OnMeleeLanded;
            _attack.ShotLanded -= OnShotLanded;
        }

        void Start() => SetClass(startingClass);

        /// <summary>Where one comes back after dying: the bed last slept in.</summary>
        public void SetSpawn(Vector3 position, Quaternion rotation, Ship aboard)
        {
            _spawnPosition = position;
            _spawnRotation = rotation;
            _spawnShip = aboard;
            if (aboard == null) return;
            _spawnOnShip = aboard.transform.InverseTransformPoint(position);
            _spawnYawOnShip = Mathf.DeltaAngle(aboard.Heading, rotation.eulerAngles.y);
        }

        void Respawn()
        {
            if (_spawnShip != null && _spawnShip.isActiveAndEnabled)
                Motor.Teleport(_spawnShip.transform.TransformPoint(_spawnOnShip), Quaternion.Euler(0f, _spawnShip.Heading + _spawnYawOnShip, 0f), _spawnShip);
            // Out at sea with no bed aboard: back on the ship, never left on the dock with it far away.
            else if (Ship.Active != null && Ship.Active.TryGetRescue(out Vector3 deck, out Quaternion facing))
                Motor.Teleport(deck, facing, Ship.Active);
            else Motor.Teleport(_spawnPosition, _spawnRotation);
        }

        public void SetClass(ClassDefinition definition)
        {
            Skills?.Reset();
            Class = definition;
            Health.SetMax(definition.MaxHealth);
            Motor.SetStats(definition.Movement);
            _attack.SetClass(definition);
            OverrideBasicEffects(null, null);
            OverrideShotEffects(null, null);
            _attack.SpeedScale = 1f;
            Visual.ApplyClass(definition);
            Skills = definition.Skills != null ? definition.Skills.CreateRunner(this) : null;
        }

        /// <summary>Takes hold of something that moves with a place, such as a ship's wheel: weapons away, no fighting, no walking.</summary>
        public void TakeHold(Transform place)
        {
            StopActing();
            Visual.NeedHands(true);
            Motor.Sit(place);
        }

        /// <summary>Breaks off whatever the character is doing.</summary>
        public void StopActing()
        {
            _attack.Cancel();
            Skills?.CancelAction();
            _attackWaiting = false;
            _skillWaiting = SkillButton.None;
            Intent.ClearPresses();
        }

        public void LetGo()
        {
            Motor.StandUp();
            Visual.NeedHands(false);
        }

        /// <summary>Called by the skill runner: a skill cuts the basic attack short.</summary>
        public void BeginSkill() => _attack.Cancel();

        /// <summary>Changes how basic attacks look while a skill lasts. Null brings the class's own effects back.</summary>
        public void OverrideBasicEffects(GameObject slash, GameObject hit)
        {
            Visual.SlashOverride = slash;
            _attack.HitEffectOverride = hit;
        }

        /// <summary>Changes how basic shots look. Null brings the class's own effects back.</summary>
        public void OverrideShotEffects(GameObject muzzle, GameObject hit)
        {
            _attack.MuzzleOverride = muzzle;
            _attack.HitEffectOverride = hit;
        }

        /// <summary>Basic attacks come this many times faster. 1 is normal.</summary>
        public void SetAttackSpeed(float scale) => _attack.SpeedScale = Mathf.Max(0.1f, scale);

        void OnDamaged(DamageInfo info)
        {
            Visual.NoteFight();
            if (_reaction.SuperArmor) return;
            _attack.Cancel();
            Skills?.CancelAction();
        }

        void OnEvaded()
        {
            if (Motor.IsDodging) Skills?.OnPerfectDodge();
        }

        void OnDealtDamage(DamageInfo info)
        {
            Visual.NoteFight();
            Skills?.OnHitLanded();
        }

        void OnMeleeLanded(AttackStep step, int hits) => Skills?.OnMeleeHit(step, hits);

        void OnShotLanded(Health target) => Skills?.OnShotHit(target);

        void OnDied()
        {
            _attack.Cancel();
            Skills?.Reset();
            _respawnAt = Time.time + respawnDelay;
            Visual.SetDead(true);
        }

        void Update()
        {
            // Fell through the world: the sea itself is swum in.
            if (transform.position.y < seaLevel - 40f) FishOut();
            else if (Health.IsDead) TickDead();
            else TickAlive(_hitStop.DeltaTime);

            Intent.ClearPresses();
        }

        /// <summary>Out of the sea: back on the ship while it is away from the dock, otherwise back where one started.</summary>
        void FishOut()
        {
            Ship ship = Ship.Active;
            if (ship != null && ship.TryGetRescue(out Vector3 deck, out Quaternion facing)) Motor.Teleport(deck, facing);
            else Respawn();
        }

        void TickAlive(float dt)
        {
            if (_reaction.IsStunned && !_reaction.SuperArmor)
            {
                Motor.Tick(Vector2.zero, Intent.AimYaw, dt);
            }
            else if (Motor.IsSwimming)
            {
                // No fighting in the water: the hands are for swimming.
                if (!_swimming) { StopActing(); Visual.NeedHands(true); _swimming = true; }
                Motor.Dive = Intent.Dive;
                Motor.Tick(Intent.Move, Intent.AimYaw, dt);
            }
            else
            {
                if (_swimming) { Visual.NeedHands(false); _swimming = false; }
                bool fights = Intent.AttackPressed || Intent.SkillPressed != SkillButton.None;
                // Swords come out as soon as a fight starts, before the first swing has even begun.
                // A swing draws as it cuts, so it is never held up; skills still wait for the sword.
                if (fights) Visual.NoteFight(instant: Intent.AttackPressed);
                if (fights || Intent.Move.sqrMagnitude > 0.01f || Intent.JumpPressed || Intent.DashPressed) Visual.NoteActive();
                HoldWhileDrawing();
                TickDash();
                if (Intent.JumpPressed && !IsUsingSkill) Motor.RequestJump();
                Skills?.Tick(Intent, dt);
                TickAttack(dt);
                Motor.Tick(Intent.Move, Intent.AimYaw, dt, (IsUsingSkill ? Skills.MoveSpeedScale : _attack.MoveSpeedScale) * FightRunScale * (Skills != null ? Skills.MoveBoost : 1f));
            }

            _reaction.SuperArmor = Skills != null && Skills.HasSuperArmor;
            // Untouchable only while the dash itself lasts (both classes), not for a moment after it.
            Health.Invulnerable = (Motor.IsDodging && Motor.Stats.DashInvulnerable)
                || (Skills != null && Skills.IsInvulnerable);
            if (!Motor.IsDodging) Health.DodgedFrom = null;
        }

        bool IsUsingSkill => Skills != null && Skills.IsBusy;

        /// <summary>With the sword out, running forwards is faster. Sideways and backwards stay as they were.</summary>
        float FightRunScale
        {
            get
            {
                if (!Visual.InFight || Intent.Move.sqrMagnitude < 0.01f) return 1f;
                return 1f + (FightRunBonus - 1f) * Mathf.Clamp01(Intent.Move.normalized.y);
            }
        }

        void TickDash()
        {
            // Dash cancels attacks and skills so chains stay fluid, except the awakening finishers.
            if (!Intent.DashPressed || (Skills != null && Skills.BlocksDash)) return;
            if (!Motor.TryDash(Intent.Move, Intent.AimYaw)) return;
            if (Motor.Stats.DashInvulnerable) Health.DodgedFrom = transform.position;
            _attack.Cancel();
            Skills?.CancelAction();
            Skills?.OnDash();
        }

        /// <summary>
        /// Attacks and skills pressed while the sword is being drawn wait for it, then go off on their own, so
        /// drawing never eats a press.
        /// </summary>
        void HoldWhileDrawing()
        {
            if (Visual.IsDrawing)
            {
                _attackWaiting |= Intent.AttackPressed;
                if (Intent.SkillPressed != SkillButton.None) _skillWaiting = Intent.SkillPressed;
                Intent.AttackPressed = false;
                Intent.SkillPressed = SkillButton.None;
                return;
            }
            if (_attackWaiting) Intent.AttackPressed = true;
            if (_skillWaiting != SkillButton.None) Intent.SkillPressed = _skillWaiting;
            _attackWaiting = false;
            _skillWaiting = SkillButton.None;
        }

        void TickAttack(float dt)
        {
            if (Visual.IsDrawing) return;
            if (IsUsingSkill)
            {
                if (!Skills.CanCancel || !Intent.AttackPressed) return;
                Skills.CancelAction();
            }
            if (!Motor.IsDashing) _attack.Tick(Intent, dt);
        }

        void TickDead()
        {
            Motor.Tick(Vector2.zero, transform.eulerAngles.y, _hitStop.DeltaTime);
            if (Time.time < _respawnAt) return;
            Health.Restore();
            Visual.SetDead(false);
            Respawn();
            // A moment to stand up before anything can strike again, so one is not killed over and over.
            Skills?.Shield(3f);
            Health.Invulnerable = Skills != null;
        }
    }
}
