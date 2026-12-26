using System;
using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>One skill motion: things that happen at set times, and when it may be cancelled.</summary>
    public sealed class SkillAction
    {
        readonly List<(float Time, Action Run)> _cues = new List<(float, Action)>();

        public readonly float Duration;
        /// <summary>From this time on, another skill or basic attack may cut the motion short.</summary>
        public readonly float CancelTime;
        public bool Invulnerable;
        /// <summary>Share of the walking speed left during the motion. Zero roots the character.</summary>
        public float MoveScale;

        public SkillAction(float duration, float cancelTime)
        {
            Duration = duration;
            CancelTime = cancelTime;
        }

        public IReadOnlyList<(float Time, Action Run)> Cues => _cues;

        /// <summary>Cues must be added in time order.</summary>
        public SkillAction At(float time, Action run)
        {
            _cues.Add((time, run));
            return this;
        }
    }

    /// <summary>What the HUD needs to draw one skill.</summary>
    public struct SkillSlotView
    {
        public SkillButton Button;
        public string Key;
        public string Name;
        public Sprite Icon;
        public float CooldownLeft;
        /// <summary>How long the running cooldown is in all.</summary>
        public float Cooldown;
        public bool Highlighted;
        /// <summary>At its strongest right now.</summary>
        public bool Burning;
        /// <summary>Uses stored up for a later skill, drawn as pips.</summary>
        public int Stacks;
        /// <summary>Seconds the skill's effect still lasts. Zero when it is not running.</summary>
        public float TimeLeft;
    }

    /// <summary>A temporary state of the whole character, drawn above the skills.</summary>
    public struct TimedStateView
    {
        public string Name;
        public float TimeLeft, Duration;
    }

    /// <summary>Runs a class's skills: input buffering, cooldowns, timing and cancels.</summary>
    public abstract class SkillRunner
    {
        const float BufferTime = 0.6f;
        const int MaxQueuedRepeats = 3;
        // A press this shortly before a cooldown ends waits for it instead of being lost.
        const float EarlyPress = 0.3f;

        static readonly int ButtonCount = Enum.GetValues(typeof(SkillButton)).Length;

        readonly SkillSet _skillSet;
        readonly float[] _readyAt = new float[ButtonCount];
        readonly float[] _cooldowns = new float[ButtonCount];
        SkillAction _action;
        float _elapsed;
        int _nextCue;
        readonly List<SkillButton> _queue = new List<SkillButton>();
        float _queueTouchedAt;

        protected SkillRunner(PlayerCharacter owner, SkillSet set)
        {
            Owner = owner;
            _skillSet = set;
        }

        protected PlayerCharacter Owner { get; }
        protected Vector3 AimPoint { get; private set; }
        protected Vector3 Facing { get; private set; } = Vector3.forward;

        public bool IsBusy => _action != null;
        public bool CanCancel => _action == null || _elapsed >= _action.CancelTime;
        public float MoveSpeedScale => _action != null ? _action.MoveScale : 1f;
        /// <summary>Walking speed on top of everything else, such as while a buff lasts.</summary>
        public virtual float MoveBoost => 1f;
        public bool IsInvulnerable => (_action != null && _action.Invulnerable) || Time.time < _shieldUntil;
        float _shieldUntil;

        /// <summary>Nothing touches the character for this long, whatever it does meanwhile.</summary>
        public void Shield(float seconds) => _shieldUntil = Mathf.Max(_shieldUntil, Time.time + seconds);
        /// <summary>True while a dash must not cut the motion short.</summary>
        public virtual bool BlocksDash => IsInvulnerable;
        /// <summary>True while hits must not stun or push the character.</summary>
        public virtual bool HasSuperArmor => false;

        public abstract IEnumerable<SkillSlotView> Slots { get; }

        /// <summary>Null while nothing special is going on.</summary>
        public virtual TimedStateView? State => null;

        /// <summary>Null for classes without this gauge.</summary>
        public virtual Adrenaline Adrenaline => null;

        /// <summary>Whether a press does anything right now.</summary>
        protected abstract bool CanUse(SkillButton button);

        protected abstract void Use(SkillButton button);

        /// <summary>A key went down, whether or not its skill can be used now.</summary>
        protected virtual void OnPressed(SkillButton button) { }
        /// <summary>The character has just started a dash.</summary>
        public virtual void OnDash() { }
        /// <summary>Any hit of this character landed, once per target.</summary>
        public virtual void OnHitLanded() { }
        /// <summary>A basic shot struck this opponent.</summary>
        public virtual void OnShotHit(Health target) { }
        /// <summary>A basic melee step landed.</summary>
        public virtual void OnMeleeHit(AttackStep step, int hits) { }
        /// <summary>The dash went through an attack that would have hit.</summary>
        public virtual void OnPerfectDodge() { }

        /// <summary>Runs every frame the character is alive, also during hit stop.</summary>
        protected virtual void OnTick() { }

        /// <summary>Removes everything this runner left in the world.</summary>
        public virtual void Reset()
        {
            CancelAction();
            Array.Clear(_readyAt, 0, _readyAt.Length);
            _shieldUntil = 0f;
        }

        public void CancelAction()
        {
            _action = null;
            _queue.Clear();
            Owner.Visual.EndPose();
        }

        public void Tick(in CharacterIntent intent, float dt)
        {
            AimPoint = intent.AimPoint;
            Facing = Quaternion.Euler(0f, intent.AimYaw, 0f) * Vector3.forward;

            if (intent.SkillPressed != SkillButton.None) OnPressed(intent.SkillPressed);
            Enqueue(intent.SkillPressed);

            OnTick();
            if (dt <= 0f) return;

            AdvanceAction(dt);
            UseQueued();
        }

        protected SkillSlotView Slot(SkillButton button, string key, string name, bool highlighted) => new SkillSlotView
        {
            Button = button,
            Key = key,
            Name = name,
            Icon = _skillSet.IconOf(button),
            CooldownLeft = CooldownLeft(button),
            Cooldown = _cooldowns[(int)button],
            Highlighted = highlighted,
        };

        protected void Play(SkillAction action)
        {
            _action = action;
            _elapsed = 0f;
            _nextCue = 0;
        }

        /// <summary>Whether an earlier press is still waiting its turn, so a fast follow-up can count on it.</summary>
        protected bool IsQueued(SkillButton button) => _queue.Contains(button);
        protected bool IsReady(SkillButton button) => Time.time >= _readyAt[(int)button];
        protected float CooldownLeft(SkillButton button) => Mathf.Max(0f, _readyAt[(int)button] - Time.time);
        bool AlmostReady(SkillButton button) => CooldownLeft(button) > 0f && CooldownLeft(button) <= EarlyPress;
        /// <summary>Every skill is ready again at once (a test cheat).</summary>
        public virtual void ResetCooldowns()
        {
            for (int i = 0; i < ButtonCount; i++)
            {
                _readyAt[i] = 0f;
                _cooldowns[i] = 0f;
            }
        }

        protected void StartCooldown(SkillButton button, float seconds)
        {
            _readyAt[(int)button] = Time.time + seconds;
            _cooldowns[(int)button] = seconds;
        }

        void AdvanceAction(float dt)
        {
            if (_action == null) return;

            _elapsed += dt;
            SkillAction running = _action;
            while (_action == running && _nextCue < running.Cues.Count && _elapsed >= running.Cues[_nextCue].Time)
                running.Cues[_nextCue++].Run();

            if (_action == running && _elapsed >= running.Duration) _action = null;
        }

        /// <summary>Fast presses such as R R R R C line up and play in order.</summary>
        void Enqueue(SkillButton button)
        {
            if (button == SkillButton.None || !(CanUse(button) || AlmostReady(button))) return;
            if (_queue.FindAll(queued => queued == button).Count >= MaxQueuedRepeats) return;
            _queue.Add(button);
            _queueTouchedAt = Time.time;
        }

        void UseQueued()
        {
            if (_queue.Count == 0) return;
            if (Time.time - _queueTouchedAt > BufferTime)
            {
                _queue.Clear();
                return;
            }
            if (!CanCancel) return;

            // The situation may have changed while a press waited, so skip what no longer works.
            while (_queue.Count > 0)
            {
                SkillButton button = _queue[0];
                if (!CanUse(button) && AlmostReady(button)) return;
                _queue.RemoveAt(0);
                if (!CanUse(button)) continue;

                _queueTouchedAt = Time.time; // The rest of the line gets its full wait again.
                Owner.BeginSkill();
                Use(button);
                return;
            }
        }
    }
}
