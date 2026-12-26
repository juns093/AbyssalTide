using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// The black sword finishes (C, V); every other skill sheathes it and uses the short sword.
    /// C alternates: a long level cut opens, and the next one closes with both hands on the sword.
    /// The core loop is C or V, then R up to four times, each leaving a wild flower on the ground,
    /// then C or V again: the finisher lands while every flower bursts. No other skill sets the flowers
    /// off, and R without the opening C or V is only a flurry.
    /// V also awakens for a while: cooldowns all but vanish, every skill but C and V leaves a mark that those two
    /// burst as often as wanted, and every effect turns dark red and heavier.
    /// Landing hits builds adrenaline. Everything that bursts is weak without it and strongest while it is full,
    /// which it is for as long as the awakening lasts.
    /// </summary>
    public sealed class SwordsmanSkillRunner : SkillRunner
    {
        const float ChestHeight = 1.1f;
        const float FinisherHitTime = 0.16f, CloserHitTime = 0.2f;
        const float CloserSize = 5f;
        // How far the ground may rise or drop under the cuts around a rush.
        const float FieldStep = 0.6f;
        // Lower than this the falling slash stays an ordinary one.
        const float DiveHeight = 0.6f;
        // Marks beyond this many burst with fewer of their surrounding cuts, so a full field stays readable.
        const float FullFields = 2f;

        readonly SwordsmanSkillSet _set;
        readonly List<SlashMark> _marks = new List<SlashMark>();

        float _followUntil = float.NegativeInfinity;
        float _flowersOpenUntil = float.NegativeInfinity;
        float _closerUntil = float.NegativeInfinity;
        float _awakeningEndsAt;
        float _lastFlurryAt = float.NegativeInfinity;
        int _flurrySwing;
        GameObject _aura;
        bool _awakened;

        public SwordsmanSkillRunner(PlayerCharacter owner, SwordsmanSkillSet set) : base(owner, set)
        {
            _set = set;
            Adrenaline = new Adrenaline(set.Adrenaline);
        }

        public override Adrenaline Adrenaline { get; }

        public override bool HasSuperArmor => _awakened;

        /// <summary>Whether R leaves a flower: soon after C or V, or while flowers are already growing.</summary>
        bool FlowersOpen => Time.time <= _flowersOpenUntil || _marks.Count > 0;
        bool FollowOpen => Time.time <= _followUntil;
        /// <summary>The next C is the second half of the pair: marks are waiting, or the opener was just used.</summary>
        bool CloserNext => _marks.Count > 0 || Time.time <= _closerUntil;
        /// <summary>Also true while R still waits in the queue, so a fast C R C or V R V is not swallowed.</summary>
        bool HasMarks => _marks.Count > 0 || IsQueued(SkillButton.R);
        SkillEffects Effects => _awakened ? _set.AwakenedEffects : _set.NormalEffects;

        public override IEnumerable<SkillSlotView> Slots
        {
            get
            {
                SkillSlotView wire = Slot(SkillButton.Secondary, "RB", "와이어 칼 (맞히면 2초 안에 다시: 끌려가 와일드 플라워 터뜨리기)", CanReel);
                if (CanReel) wire.CooldownLeft = 0f;
                yield return wire;
                yield return Slot(SkillButton.Q, "Q", "올려 베기", FollowOpen);
                yield return Slot(SkillButton.E, "E", "돌진 베기", false);
                SkillSlotView flurry = Slot(SkillButton.R, "R", "다단 베기 (C·V 다음에 최대 4번: 와일드 플라워)", FlowersOpen && IsReady(SkillButton.R) && !_awakened && _marks.Count < _set.MaxFlowers);
                // While awakened the R cuts on the ground are the count, so no pips.
                flurry.Stacks = _awakened ? 0 : _marks.Count;
                yield return flurry;
                yield return Slot(SkillButton.Z, "Z", "내려찍기 (공중에서는 내리꽂기)", false);
                yield return Slot(SkillButton.X, "X", "검기 날리기", false);
                SkillSlotView finisher = Slot(SkillButton.C, "C", "마무리 일격 + 와일드 플라워", _marks.Count > 0);
                if (_marks.Count > 0) finisher.CooldownLeft = 0f; // Bursting does not wait for the cooldown.
                finisher.Burning = Adrenaline.IsFull;
                yield return finisher;
                SkillSlotView awakening = Slot(SkillButton.V, "V", "각성기 + 와일드 플라워", _awakened || (_marks.Count > 0 && IsReady(SkillButton.V)));
                awakening.TimeLeft = AwakeningLeft;
                awakening.Burning = Adrenaline.IsFull;
                yield return awakening;
                SkillSlotView moon = Slot(SkillButton.T, "T", "2차 각성기: 혈월참", false);
                moon.Burning = IsReady(SkillButton.T);
                yield return moon;
            }
        }

        public override TimedStateView? State => _awakened
            ? new TimedStateView { Name = "각성", TimeLeft = AwakeningLeft, Duration = _set.AwakeningDuration }
            : (TimedStateView?)null;

        float AwakeningLeft => _awakened ? Mathf.Max(0f, _awakeningEndsAt - Time.time) : 0f;

        public override void Reset()
        {
            base.Reset();
            _wire?.Recall();
            foreach (SlashMark mark in _marks)
                if (mark != null) mark.Remove();
            _marks.Clear();
            SetAwakened(false);
            Adrenaline.Clear();
            _followUntil = _flowersOpenUntil = _closerUntil = _lastFlurryAt = float.NegativeInfinity;
        }

        public override void ResetCooldowns()
        {
            base.ResetCooldowns();
            _lastFlurryAt = float.NegativeInfinity;
        }

        public override void OnHitLanded() => Adrenaline.OnHit();
        public override void OnMeleeHit(AttackStep step, int hits) => Adrenaline.OnBasicAttackHit();

        protected override void OnTick()
        {
            Adrenaline.Tick(Time.deltaTime);
            bool expired = _marks.RemoveAll(mark => mark == null) > 0;
            if (expired && _marks.Count == 0 && !_awakened) StartFlurryCooldown();

            if (_awakened && CanCancel && Time.time >= _awakeningEndsAt) EndAwakening();
        }

        protected override bool CanUse(SkillButton button)
        {
            switch (button)
            {
                // Thrown when ready; while it is stuck in an enemy, the same button pulls one along the wire.
                case SkillButton.Secondary: return _wire != null ? CanReel : IsReady(button);
                case SkillButton.C: return IsReady(button) || (HasMarks && !_awakened);
                case SkillButton.Q: return FollowOpen || IsReady(button);
                case SkillButton.R when !_awakened: 
                    // An opener waiting in the queue will make R ready, so keep presses that come after it.
                    return (IsReady(button) || IsQueued(SkillButton.C) || IsQueued(SkillButton.V)) && _marks.Count < _set.MaxFlowers;
                // While awakened V only bursts. It never extends the time, so the awakening always ends.
                case SkillButton.V: return _awakened ? HasMarks : IsReady(button);
                default: return IsReady(button);
            }
        }

        protected override void Use(SkillButton button)
        {
            switch (button)
            {
                case SkillButton.Secondary when _wire != null: Reel(); break;
                case SkillButton.Secondary: ThrowWire(); break;
                case SkillButton.Q when _awakened: AwakenedRising(); break;
                case SkillButton.Q when FollowOpen: FollowUp(); break;
                case SkillButton.Q: Rising(); break;
                case SkillButton.E: Rush(); break;
                case SkillButton.R when _awakened: AwakenedFlurry(); break;
                case SkillButton.R: Flurry(); break;
                case SkillButton.Z: Slam(); break;
                case SkillButton.X: Wave(); break;
                case SkillButton.C when _awakened: AwakenedFinisher(); break;
                case SkillButton.C when _marks.Count > 0: BloomingFinisher(); break;
                case SkillButton.C: Finisher(); break;
                case SkillButton.V when _awakened: AwakenedFinisher(); break;
                case SkillButton.V: Awaken(); break;
                case SkillButton.T: BloodMoon(); break;
            }
        }

        // ---- Right click ----

        WireBlade _wire;
        float _reelUntil;

        /// <summary>The blade is in an enemy and there is still time to be pulled to it.</summary>
        bool CanReel => _wire != null && _wire.Target != null && Time.time <= _reelUntil;

        /// <summary>The short sword flies from the hand on its wire towards the aim.</summary>
        void ThrowWire()
        {
            StartCooldown(SkillButton.Secondary, _set.WireCooldown);
            const float release = 0.1f, duration = 0.32f;
            Owner.Visual.Swing(HeldWeapon.Skill, Motions.Wave, release, duration, null, 0f);
            Play(new SkillAction(duration, release + 0.08f) { MoveScale = _set.FlurryMoveScale }.At(release, () =>
            {
                Transform hand = Owner.Visual.WeaponHand;
                Vector3 chest = Owner.transform.position + Vector3.up * ChestHeight;
                Vector3 direction = AimPoint - chest;
                if (Vector3.Dot(direction.normalized, Facing) < 0.2f) direction = Facing;
                WireBlade blade = null;
                blade = WireBlade.Throw(Owner.Class.SkillWeapon, _set.WireMaterial, hand, hand.position, direction.normalized,
                    _set.WireRange, _set.WireSpeed, _set.WireWindow, Owner.Health, Damage(_set.WireHit, 0f, null),
                    target => _reelUntil = Time.time + _set.WireWindow,
                    () =>
                    {
                        if (_wire == blade) _wire = null;
                        Owner.Visual.SkillThrown = _wire != null;
                    });
                _wire = blade;
                Owner.Visual.SkillThrown = true;
            }));
        }

        /// <summary>Pulled along the wire to the enemy, the opening cut of the wild flower comes out on arrival.</summary>
        void Reel()
        {
            if (!CanReel) return;
            Vector3 position = Owner.transform.position;
            Vector3 path = _wire.Target.transform.position - position;
            path.y = 0f;
            float distance = Mathf.Max(0f, path.magnitude - _set.ReelStop);
            Vector3 travel = path.sqrMagnitude > 0.01f ? path.normalized * distance : Vector3.zero;
            float duration = Mathf.Max(0.08f, distance / _set.ReelSpeed);
            _reelUntil = float.NegativeInfinity;
            _wire.Hold(duration + 0.1f); // Taut until one arrives.

            Owner.Visual.Swing(HeldWeapon.Main, Motions.Rush, duration, duration + 0.05f, null, 0f);
            Owner.Motor.StartDash(travel, duration, passThroughCharacters: true, steer: 0f);
            Vector3 chest = Vector3.up * ChestHeight;
            SpawnRushStreak(position + chest, position + travel + chest);
            Play(new SkillAction(duration + 0.02f, duration) { Invulnerable = true }.At(duration, () =>
            {
                _wire?.Recall();
                WireBloom();
            }));
        }

        /// <summary>On arrival a single wild flower opens under the enemy and goes off at once with the closing cut.</summary>
        void WireBloom()
        {
            Vector3 at = Owner.transform.position + Facing * _set.ReelStop;
            LeaveMark(_set.WildFlower, at, at, _set.MarkLifetime);
            const float duration = CloserHitTime + 0.45f;
            SwingFinisher(true, CloserHitTime, duration);
            Play(new SkillAction(duration, CloserHitTime + 0.3f).At(CloserHitTime, () =>
            {
                StrikeFinisher(true);
                BurstAll(1f, _set.FlowerInterval, stacked: true);
            }));
        }

        // ---- Q ----

        void Rising()
        {
            StartCooldown(SkillButton.Q, _set.RisingCooldown);
            SwingShort(Motions.Rising, 0.1f, 0.4f, 2.8f);
            Play(new SkillAction(0.4f, 0.2f).At(0.1f, () =>
            {
                if (Strike(_set.Rising) > 0) _followUntil = Time.time + _set.FollowWindow;
            }));
        }

        void FollowUp()
        {
            _followUntil = float.NegativeInfinity;
            Play(new SkillAction(0.25f, 0.2f));
            Owner.Motor.Launch(_set.Rising.LaunchHeight * 0.9f);
        }

        void AwakenedRising()
        {
            StartCooldown(SkillButton.Q, _set.AwakenedCooldown);
            SwingShort(Motions.Rising, 0.08f, _set.AwakenedActionTime, 3.2f);
            Play(new SkillAction(_set.AwakenedActionTime, _set.AwakenedActionTime).At(0.08f, () => Strike(_set.Rising, launch: false)));
        }

        // ---- E ----

        void Rush()
        {
            StartCooldown(SkillButton.E, Cooldown(_set.RushCooldown));
            SwingShort(Motions.Rush, _set.RushDuration * 0.5f, 0.35f, 2.4f);

            Vector3 start = Owner.transform.position;
            Owner.Motor.StartDash(Facing * _set.RushDistance, _set.RushDuration, passThroughCharacters: true, steer: _set.RushMoveScale);
            Play(new SkillAction(0.3f, 0.26f) { MoveScale = _set.RushMoveScale }.At(_set.RushDuration + 0.02f, () =>
            {
                Vector3 end = Owner.transform.position; // Shorter than planned if a wall was in the way.
                Vector3 chest = Vector3.up * ChestHeight;
                SpawnRushStreak(start + chest, end + chest);
                DealHit(_set.Rush, start + chest, end + chest, start, 0f);
            }));
        }

        // ---- R ----

        /// <summary>The opening C or V: R is ready at once and leaves flowers.</summary>
        void OpenFlowers()
        {
            _flowersOpenUntil = Time.time + _set.FlowerWindow;
            StartCooldown(SkillButton.R, 0f);
        }

        /// <summary>After an opener it can be repeated after a short wait until the flowers are full, and the full cooldown starts once they are gone.</summary>
        void Flurry()
        {
            _lastFlurryAt = Time.time;
            foreach (SlashMark mark in _marks)
                if (mark != null) mark.Refresh(_set.MarkLifetime);
            if (FlowersOpen)
            {
                StartCooldown(SkillButton.R, _set.FlowerCooldown);
                LeaveMark(_set.WildFlower, Owner.transform.position, Owner.transform.position, _set.MarkLifetime);
            }
            else
            {
                StartFlurryCooldown();
            }

            float interval = _set.FlurryDuration / _set.FlurryHits;
            var action = new SkillAction(_set.FlurryDuration + 0.1f, _set.FlurryDuration) { MoveScale = _set.FlurryMoveScale };
            for (int i = 0; i < _set.FlurryHits; i++)
            {
                // The last cut gets time to follow through.
                float swingTime = i == _set.FlurryHits - 1 ? 0.3f : interval;
                action.At(0.03f + i * interval, () => FlurryCut(swingTime));
            }
            Play(action);
        }

        void StartFlurryCooldown() =>
            StartCooldown(SkillButton.R, Mathf.Max(0f, _lastFlurryAt + _set.FlurryCooldown - Time.time));

        void AwakenedFlurry()
        {
            StartCooldown(SkillButton.R, _set.AwakenedCooldown);
            LeaveMark(_set.FlurryMark, Owner.transform.position, Owner.transform.position, AwakenedMarkLifetime);

            float time = _set.AwakenedActionTime;
            Play(new SkillAction(time, time) { MoveScale = _set.FlurryMoveScale }
                .At(0.02f, () => FlurryCut(time * 0.33f))
                .At(time * 0.35f, () => FlurryCut(time * 0.33f))
                .At(time * 0.7f, () => FlurryCut(time * 0.33f)));
        }

        void FlurryCut(float swingTime)
        {
            SwingShort(Motions.Flurry[_flurrySwing++ % Motions.Flurry.Length], 0.03f, swingTime, Random.Range(2.3f, 3f));
            Strike(_set.Flurry);
        }

        // ---- Z ----

        /// <summary>Both hands bring the sword down on the ground. Used in the air, it dives there first.</summary>
        void Slam()
        {
            StartCooldown(SkillButton.Z, Cooldown(_set.SlamCooldown));
            Vector3 start = Owner.transform.position;
            Vector3 forward = Facing * _set.SlamDistance;
            float height = start.y - AimQuery.GroundBelow(start + forward).y;

            float hitTime = _awakened ? 0.16f : 0.2f;
            bool dive = !Owner.Motor.IsGrounded && height > DiveHeight;
            if (dive)
            {
                hitTime = Mathf.Clamp(height / _set.SlamDiveSpeed, 0.14f, 0.45f);
                Owner.Motor.StartDash(forward + Vector3.down * height, hitTime);
            }
            else
            {
                Owner.Motor.Slide(forward);
            }

            float rest = _awakened ? 0.12f : 0.36f;
            SwingShort(Motions.Slam, hitTime, hitTime + rest, 3.2f);
            Play(new SkillAction(hitTime + rest, hitTime + Mathf.Min(rest, 0.2f)).At(hitTime, () =>
            {
                Vector3 position = Owner.transform.position;
                if (dive) SpawnRushStreak(start + Vector3.up * ChestHeight, position + Vector3.up * ChestHeight);
                Vector3 point = AimQuery.GroundBelow(position + Facing * _set.Slam.Reach);
                // Nothing to strike in front of a ledge.
                if (Mathf.Abs(point.y - position.y) > FieldStep) point = position;
                if (Effects.Slam != null)
                    Object.Instantiate(Effects.Slam, point, Quaternion.LookRotation(Facing)).transform.localScale = Vector3.one * _set.Slam.Radius;
                DealHit(_set.Slam, point, point + Vector3.up * ChestHeight, position, _set.Slam.LaunchHeight);
            }));
        }

        // ---- X ----

        void Wave()
        {
            StartCooldown(SkillButton.X, Cooldown(_set.WaveCooldown));
            float duration = _awakened ? _set.AwakenedActionTime : 0.38f;
            float hitTime = _awakened ? 0.08f : 0.12f;
            // Kept small, so the crescent that flies off grows out of it.
            SwingShort(Motions.Wave, hitTime, duration, 1.7f);
            Play(new SkillAction(duration, Mathf.Min(duration, hitTime + 0.14f)) { MoveScale = _set.FlurryMoveScale }.At(hitTime, LaunchWave));
        }

        void LaunchWave()
        {
            SkillHit hit = _set.Wave;
            Vector3 position = Owner.transform.position;
            Vector3 chest = position + Vector3.up * ChestHeight;
            Vector3 direction = (AimPoint - chest).normalized;
            // From the ground it skims along, even when the aim rests on the sand in front of an enemy.
            if (Owner.Motor.IsGrounded) direction.y = Mathf.Max(direction.y, 0f);
            if (Vector3.Dot(direction, Facing) < 0.2f) direction = Facing;
            direction.Normalize();

            SwingArc arc = Motions.Wave.Arc;
            float roll = arc.From >= arc.To ? arc.Roll : arc.Roll + 180f;
            SlashWave wave = Object.Instantiate(Effects.Wave, chest + direction * hit.Reach, Quaternion.LookRotation(direction) * Quaternion.Euler(0f, 0f, roll));
            wave.transform.localScale = Vector3.one * hit.Radius;
            wave.Fly(direction, _set.WaveRange, _set.WaveSpeed, hit.Radius, hit.Knockback, Damage(hit, 0f, null));
        }

        // ---- C ----

        void Finisher()
        {
            StartCooldown(SkillButton.C, _set.FinisherCooldown);
            bool closer = CloserNext;
            OpenFlowers();
            float hitTime = SwingFinisher(closer, closer ? CloserHitTime : FinisherHitTime, 0.5f);
            Play(new SkillAction(0.5f, hitTime + 0.06f).At(hitTime, () => StrikeFinisher(closer)));
        }

        /// <summary>The finisher and the flowers go off together, and the swordsman holds still until the last one opens.</summary>
        void BloomingFinisher()
        {
            StartCooldown(SkillButton.C, _set.FinisherCooldown);
            _flowersOpenUntil = float.NegativeInfinity; // The next round needs its own opener.
            StartFlurryCooldown();

            float lastFlower = CloserHitTime + (_marks.Count - 1) * _set.FlowerInterval;
            float duration = lastFlower + 0.45f;
            // Standing still while every flower opens: nothing may cut it short.
            Shield(duration);
            SwingFinisher(true, CloserHitTime, duration);
            Play(new SkillAction(duration, lastFlower + 0.3f).At(CloserHitTime, () =>
            {
                StrikeFinisher(true);
                BurstAll(1f, _set.FlowerInterval, stacked: true);
            }));
        }

        /// <summary>The opener sweeps level from left to right, the closer falls diagonally with both hands.</summary>
        float SwingFinisher(bool closer, float hitTime, float duration)
        {
            _closerUntil = closer ? float.NegativeInfinity : Time.time + _set.FlowerWindow;
            if (closer) Owner.Visual.Swing(HeldWeapon.Main, Motions.Closer, hitTime, duration, Effects.FinisherSlash, CloserSize);
            else Owner.Visual.Swing(HeldWeapon.Main, Motions.Opener, hitTime, duration, Effects.OpenerSlash, 3.8f);
            return hitTime;
        }

        /// <summary>The hit covers what the blade draws: wide for the opener, deep for the closer.</summary>
        void StrikeFinisher(bool closer)
        {
            SkillHit hit = _set.Finisher;
            Vector3 position = Owner.transform.position;
            Vector3 centre = position + Vector3.up * ChestHeight + Facing * (closer ? hit.Reach : hit.Reach + 0.6f);
            Vector3 reach = closer ? Facing * 1.1f : Quaternion.Euler(0f, 90f, 0f) * Facing * 1.8f;
            DealHit(hit, closer ? centre : centre - reach, centre + reach, position, hit.LaunchHeight, Effects.FinisherHit);
        }

        // ---- V ----

        /// <summary>Marks outlive the awakening, which bursts whatever is left when it ends.</summary>
        float AwakenedMarkLifetime => AwakeningLeft + 2f;

        float Cooldown(float normal) => _awakened ? Mathf.Min(normal, _set.AwakenedCooldown) : normal;

        void Awaken()
        {
            StartCooldown(SkillButton.V, _set.AwakeningCooldown);
            // The ultimate cannot be interrupted: untouchable through it and a moment after.
            Shield(0.75f);
            // Nothing but the smoke of AwakeningFlash is shown, so the swing and its hit stay bare.
            Owner.Visual.Swing(HeldWeapon.Main, Motions.Finisher, 0.16f, 0.45f, null, 0f);
            Play(new SkillAction(0.45f, 0.45f) { Invulnerable = true }.At(0.16f, () =>
            {
                SkillHit hit = _set.Finisher;
                Vector3 position = Owner.transform.position;
                Vector3 centre = position + Vector3.up * ChestHeight + Facing * hit.Reach;
                DamageInfo damage = Damage(hit, hit.LaunchHeight, null);
                damage.HitEffect = null;
                DamageSystem.DealInCapsule(centre, centre, hit.Radius, position, hit.Knockback, damage);

                Adrenaline.Hold();
                BurstAll(1f, _set.FlowerInterval, stacked: true);
                SetAwakened(true);
                _awakeningEndsAt = Time.time + _set.AwakeningDuration;
                foreach (SkillButton button in new[] { SkillButton.Q, SkillButton.E, SkillButton.R, SkillButton.Z, SkillButton.X, SkillButton.C })
                    StartCooldown(button, 0f);
            }));
        }

        /// <summary>The finisher of C and V during the awakening: sets off every open cut and keeps going.</summary>
        void AwakenedFinisher()
        {
            StartCooldown(SkillButton.C, _set.AwakenedCooldown);
            bool closer = CloserNext;
            float hitTime = SwingFinisher(closer, closer ? 0.15f : 0.1f, 0.42f);
            Play(new SkillAction(0.42f, hitTime + 0.12f).At(hitTime, () =>
            {
                StrikeFinisher(closer);
                BurstAll(1f, _set.BurstInterval, stacked: true);
            }));
        }

        // ---- T ----

        /// <summary>
        /// The second awakening. The world all but stops while a short cutscene plays; the swordsman cuts the red moon
        /// open and it bursts over everything around. Nothing can touch the swordsman until it is over.
        /// </summary>
        void BloodMoon()
        {
            BloodMoonSettings moon = _set.BloodMoon;
            StartCooldown(SkillButton.T, moon.Cooldown);
            Owner.Visual.EndPose();
            Play(new SkillAction(8f, 8f) { Invulnerable = true });
            BloodMoonCutscene.Run(Owner, moon, () =>
            {
                // Each rush of the film looks like the E skill.
                Owner.Visual.Swing(HeldWeapon.Skill, Motions.Rush, _set.RushDuration * 0.5f, 0.26f, null, 0f);
            }, (from, to) =>
            {
                Vector3 chest = Vector3.up * ChestHeight;
                DamageInfo damage = Damage(_set.Rush, 0f, _set.AwakenedEffects.FinisherHit);
                damage.Amount = Owner.Class.AttackPower * moon.Hit.Power * moon.RushShare * Adrenaline.Power;
                DamageSystem.DealInCapsule(from + chest, to + chest, 1.6f, from, _set.Rush.Knockback, damage);
            }, () =>
            {
                Owner.Visual.Swing(HeldWeapon.Main, Motions.Closer, 0.12f, 0.6f, _set.AwakenedEffects.FinisherSlash, 13f);
                GreatCut(moon);
            }, () =>
            {
                Vector3 position = Owner.transform.position;
                SkillHit hit = moon.Hit;
                DamageInfo damage = Damage(hit, hit.LaunchHeight, _set.AwakenedEffects.FinisherHit);
                damage.Amount *= Adrenaline.Power;
                // The flowers already opened along the rushes: none open again here.
                DamageSystem.DealInCapsule(position, position + Vector3.up * 6f, moon.Radius, position, hit.Knockback, damage);
            }, () =>
            {
                CancelAction();
                Shield(1f); // A moment to find one's feet after the film.
                Spent();
            });
        }

        /// <summary>
        /// After the red moon everything is spent: every skill starts its whole cooldown again (any longer one stays).
        /// Flowers still open and burst as they always do.
        /// </summary>
        void Spent()
        {
            Exhaust(SkillButton.Secondary, _set.WireCooldown);
            Exhaust(SkillButton.Q, _set.RisingCooldown);
            Exhaust(SkillButton.E, _set.RushCooldown);
            Exhaust(SkillButton.R, _set.FlurryCooldown);
            Exhaust(SkillButton.Z, _set.SlamCooldown);
            Exhaust(SkillButton.X, _set.WaveCooldown);
            Exhaust(SkillButton.C, _set.FinisherCooldown);
            Exhaust(SkillButton.V, _set.AwakeningCooldown);
            _lastFlurryAt = Time.time;
        }

        void Exhaust(SkillButton button, float seconds) => StartCooldown(button, Mathf.Max(seconds, CooldownLeft(button)));

        /// <summary>The blow of the cut the film ends on: hard, for everything in front that it sweeps across.</summary>
        void GreatCut(BloodMoonSettings moon)
        {
            Vector3 position = Owner.transform.position, forward = Owner.transform.forward;
            DamageInfo damage = Damage(moon.CutHit, moon.CutHit.LaunchHeight, _set.AwakenedEffects.FinisherHit);
            damage.Amount *= Adrenaline.Power;
            foreach (Health target in new List<Health>(Health.All))
            {
                if (target == null || target.IsDead || target.Team == Owner.Health.Team) continue;
                Vector3 to = target.transform.position - position;
                if (Mathf.Abs(to.y) > 4f) continue;
                to.y = 0f;
                // Half a circle in front, the way the cut sweeps from right to left, and a little behind the shoulders.
                if (to.magnitude > moon.CutReach + target.transform.lossyScale.x * 0.5f) continue;
                if (to.sqrMagnitude > 1f && Vector3.Angle(forward, to) > 100f) continue;
                DamageInfo hit = damage;
                hit.Knockback = (to.sqrMagnitude > 1e-3f ? to.normalized : forward) * moon.CutHit.Knockback;
                DamageSystem.Deal(target, hit);
            }
        }

        void EndAwakening()
        {
            SetAwakened(false);
            BurstAll(_set.AutoBurstScale, _set.BurstInterval, stacked: true);
            Adrenaline.Release();
        }

        void SetAwakened(bool awakened)
        {
            _awakened = awakened;
            Owner.OverrideBasicEffects(Effects.BasicSlash, Effects.BasicHit);
            if (_aura != null) Object.Destroy(_aura);
            if (!awakened) return;
            if (_set.AwakeningAura != null) _aura = Object.Instantiate(_set.AwakeningAura, Owner.transform, false);
            if (_set.AwakeningFlash != null) Object.Instantiate(_set.AwakeningFlash, Owner.transform.position, Quaternion.identity);
        }

        // ---- Looks ----

        SwordsmanMotions Motions => _set.Motions;

        void SwingShort(SwingMotion motion, float hitTime, float duration, float size) =>
            Owner.Visual.Swing(HeldWeapon.Skill, motion, hitTime, duration, Effects.Slash, size);

        void SpawnRushStreak(Vector3 start, Vector3 end)
        {
            Vector3 path = end - start;
            if (Effects.Streak == null || path.sqrMagnitude < 0.1f) return;
            GameObject streak = Object.Instantiate(Effects.Streak, (start + end) * 0.5f, Quaternion.LookRotation(path));
            streak.transform.localScale = new Vector3(1f, 1f, path.magnitude + 2f);
        }

        // ---- Shared ----

        SlashMark LeaveMark(SlashMarkSpec spec, Vector3 start, Vector3 end, float lifetime)
        {
            if (_marks.Count >= _set.MaxMarks) return null;
            SlashMark mark = Object.Instantiate(Effects.Mark);
            mark.Init(Owner.Health, Owner.Class.AttackPower, spec,
                AimQuery.GroundBelow(start), AimQuery.GroundBelow(end), lifetime, lifetime);
            // On a sailing ship it lies on the deck and goes with it.
            mark.Carry(Owner.Motor.Deck);
            _marks.Add(mark);
            return mark;
        }

        /// <param name="stacked">The marks lie on top of each other instead of being spread out.</param>
        void BurstAll(float powerScale, float interval, bool stacked)
        {
            powerScale *= Adrenaline.Power;
            for (int i = 0; i < _marks.Count; i++)
                if (_marks[i] != null)
                    _marks[i].Burst(i * interval, powerScale, stacked ? 1f + i * _set.FlowerGrowth : 1f, stacked && i > 0, Mathf.Min(1f, FullFields / _marks.Count));
            _marks.Clear(); // Bursting marks clean themselves up.
        }

        int Strike(SkillHit hit, GameObject hitEffect = null, bool launch = true)
        {
            Vector3 position = Owner.transform.position;
            Vector3 centre = position + Vector3.up * ChestHeight + Facing * hit.Reach;
            return DealHit(hit, centre, centre, position, launch ? hit.LaunchHeight : 0f, hitEffect);
        }

        int DealHit(SkillHit hit, Vector3 from, Vector3 to, Vector3 pushOrigin, float launchHeight, GameObject hitEffect = null) =>
            DamageSystem.DealInCapsule(from, to, hit.Radius, pushOrigin, hit.Knockback, Damage(hit, launchHeight, hitEffect));

        DamageInfo Damage(SkillHit hit, float launchHeight, GameObject hitEffect) => new DamageInfo
        {
            Attacker = Owner.Health,
            Amount = Owner.Class.AttackPower * hit.Power,
            Cut = Owner.Visual.CutDirection,
            LaunchHeight = launchHeight,
            Stun = hit.Stun,
            HitStop = hit.HitStop,
            HitEffect = hitEffect != null ? hitEffect : Effects.Hit,
        };
    }
}
