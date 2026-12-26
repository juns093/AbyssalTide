using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace AbyssalTide
{
    /// <summary>
    /// Load, mark, detonate. The flash and perfect dodges load special rounds, special rounds and bombs leave marks
    /// in the chosen element, and the headshot sets every mark on its target off at once.
    /// Basic shots carry the element too and charge whoever they hit; the next skill hit sets the charge off.
    /// Hits build adrenaline, which speeds up basic shots. Every shot is hitscan: only flashes and hits are drawn.
    /// The flash is not a key of its own here: it grows out of the dash every class has.
    /// </summary>
    public sealed class GunnerSkillRunner : SkillRunner
    {
        const float ChestHeight = 1.2f;

        static readonly Gesture Downwards = new Gesture
        {
            Right = new HandPose(new Vector3(0.24f, 1.12f, 0.52f), new Vector3(42f, -4f, 0f)),
            Left = new HandPose(new Vector3(-0.24f, 1.12f, 0.52f), new Vector3(42f, 4f, 0f)),
            Crouch = 0.2f, Bend = 16f,
        };
        static readonly Gesture Signal = new Gesture
        {
            Right = new HandPose(new Vector3(0.2f, 1.9f, 0.12f), new Vector3(-85f, 0f, 0f)),
            Left = new HandPose(new Vector3(-0.36f, 0.95f, 0.12f), new Vector3(40f, 0f, 0f)),
            Crouch = 0.35f, Bend = -8f,
        };

        enum Awakening { None, Ground, Air, Waiting }

        readonly GunnerSkillSet _set;
        readonly List<Health> _targets = new List<Health>();
        readonly List<Health> _chain = new List<Health>();

        int _element, _rounds, _gun, _turn;
        Awakening _awakening;
        float _focusUntil = float.NegativeInfinity, _blindUntil = float.NegativeInfinity;
        bool _focused;
        GameObject _weakPoints;
        float _awakeningEndsAt;
        bool _bombardAsked;
        GameObject _aura;

        public GunnerSkillRunner(PlayerCharacter owner, GunnerSkillSet set) : base(owner, set)
        {
            _set = set;
            Adrenaline = new Adrenaline(set.Adrenaline);
            DressBasicShots();
        }

        public override Adrenaline Adrenaline { get; }

        ElementSpec Element => _set.Elements[_element];
        Vector3 Chest => Owner.transform.position + Vector3.up * ChestHeight;
        bool InBarrage => _awakening == Awakening.Ground || _awakening == Awakening.Air;

        public override bool HasSuperArmor => InBarrage;
        bool Focused => _focused && Time.time < _focusUntil;
        float FocusLeft => Focused ? _focusUntil - Time.time : 0f;
        float BlindLeft => Mathf.Max(0f, _blindUntil - Time.time);
        public override float MoveBoost => Focused ? _set.Focus.Speed : 1f;
        public override bool BlocksDash => InBarrage || base.BlocksDash;

        public override IEnumerable<SkillSlotView> Slots
        {
            get
            {
                SkillSlotView swap = Slot(SkillButton.Secondary, "RB", "속성 교체", false);
                swap.Icon = Element.Icon;
                yield return swap;
                yield return Slot(SkillButton.Q, "Q", "속성폭탄", false);
                SkillSlotView blast = Slot(SkillButton.E, "E", "일격 (공중에서는 내려쏘기)", _rounds >= _set.MaxRounds && IsReady(SkillButton.E));
                blast.Stacks = _rounds;
                yield return blast;
                yield return Slot(SkillButton.R, "R", "공중 사격", false);
                yield return Slot(SkillButton.C, "C", "헤드샷 (표식 폭발)", _awakening == Awakening.Air || _awakening == Awakening.Waiting);
                SkillSlotView awakening = Slot(SkillButton.V, "V", "각성기 (끝날 때 C: 폭격)", _awakening != Awakening.None);
                awakening.TimeLeft = AwakeningLeft;
                yield return awakening;
                SkillSlotView potion = Slot(SkillButton.T, "T", "2차 각성기: 매의 눈 (약점이 보이고 피해 2.5배, 끝나면 왼눈이 흐려짐)", Focused);
                potion.TimeLeft = FocusLeft;
                potion.Burning = IsReady(SkillButton.T) && !Focused;
                yield return potion;
            }
        }

        public override TimedStateView? State
        {
            get
            {
                if (_awakening != Awakening.None)
                    return new TimedStateView
                    {
                        Name = _awakening == Awakening.Ground ? "각성" : "C 폭격",
                        TimeLeft = AwakeningLeft,
                        Duration = _set.GroundTime + _set.AirTime + _set.BombardWindow,
                    };
                if (Focused) return new TimedStateView { Name = "매의 눈", TimeLeft = FocusLeft, Duration = _set.Focus.Time };
                if (BlindLeft > 0f) return new TimedStateView { Name = "흐린 왼눈", TimeLeft = BlindLeft, Duration = _set.Focus.BlindTime };
                return null;
            }
        }

        float AwakeningLeft => _awakening != Awakening.None ? Mathf.Max(0f, _awakeningEndsAt - Time.time) : 0f;

        public override void Reset()
        {
            base.Reset();
            _rounds = 0;
            Adrenaline.Clear();
            if (_awakening == Awakening.Air) Owner.Motor.EndHover();
            EndAwakening();
            EndFocus(false);
            _blindUntil = float.NegativeInfinity;
            EyeView.Clear();
        }

        protected override void OnTick()
        {
            if (_awakening == Awakening.Waiting && Time.time >= _awakeningEndsAt) Bombard(_set.AutoBombardScale);
            if (_focused && Time.time >= _focusUntil) EndFocus(true);
            Adrenaline.Tick(Time.deltaTime);
            Owner.SetAttackSpeed(Adrenaline.Power * (Focused ? 1.3f : 1f));
        }

        public override void OnHitLanded() => Adrenaline.OnHit();

        /// <summary>The passive: every basic shot charges its target with the chosen element.</summary>
        public override void OnShotHit(Health target)
        {
            Adrenaline.OnBasicAttackHit();
            ElementSpec element = Element;
            ElementCharge.Add(target, _element, element.Charge != null ? element.Charge : element.Mark, _set.MaxCharge, _set.ChargeLifetime);
        }

        protected override void OnPressed(SkillButton button)
        {
            // Swapping never interrupts anything, so it does not wait in line like a skill.
            if (button == SkillButton.Secondary) SwapElement();
            // Asking early counts: the shells fall as soon as the barrage is over.
            else if (button == SkillButton.C && _awakening == Awakening.Air) _bombardAsked = true;
        }

        protected override bool CanUse(SkillButton button)
        {
            switch (button)
            {
                case SkillButton.Secondary: return false;
                case SkillButton.T: return IsReady(button) && !_focused && _awakening == Awakening.None;
                case SkillButton.C when InBarrage: return false;
                case SkillButton.C when _awakening == Awakening.Waiting: return true;
                case SkillButton.V: return _awakening == Awakening.None && IsReady(button);
                default: return IsReady(button);
            }
        }

        protected override void Use(SkillButton button)
        {
            switch (button)
            {
                case SkillButton.Q: ThrowBomb(); break;
                case SkillButton.E: PowerShot(); break;
                case SkillButton.R: AerialFire(); break;
                case SkillButton.C when _awakening == Awakening.Waiting: CallBombard(); break;
                case SkillButton.C: Headshot(); break;
                case SkillButton.V: Awaken(); break;
                case SkillButton.T: Drink(); break;
            }
        }

        // ---- Special rounds ----

        void Load(int rounds) => _rounds = Mathf.Min(_rounds + rounds, _set.MaxRounds);

        public override void OnPerfectDodge()
        {
            if (_rounds >= _set.MaxRounds) return; // One dodge can slip through several attacks.
            Load(_set.MaxRounds);
            Spawn(_set.PerfectDodgeEffect, Chest);
        }

        /// <summary>
        /// The new element lights up on both guns and goes along with them. It used to fire a muzzle flash, which
        /// pointed the world's way instead of the gun's and stayed hanging in the air where the swap happened.
        /// </summary>
        void SwapElement()
        {
            _element = (_element + 1) % _set.Elements.Length;
            DressBasicShots();
            GameObject glow = Element.Swap != null ? Element.Swap : _set.SwapEffect;
            // Carried by the guns themselves: on the body it hung where the guns had been once they moved or flipped.
            Owner.Visual.MuzzleFlash(glow, left: true);
            Owner.Visual.MuzzleFlash(glow, left: false);
        }

        /// <summary>Basic shots flash and hit in the chosen element.</summary>
        void DressBasicShots() => Owner.OverrideShotEffects(Element.Muzzle, Element.Hit);

        // ---- Q ----

        void ThrowBomb()
        {
            StartCooldown(SkillButton.Q, _set.BombCooldown);
            Owner.Visual.Throw(_set.ThrowMotion, 0.12f, 0.34f);
            Play(new SkillAction(0.34f, 0.2f) { MoveScale = 0.6f }.At(0.12f, () =>
            {
                ElementSpec element = Element; // Swapping in mid-flight does not change a thrown bomb.
                Vector3 from = Chest + Facing * 0.5f + Vector3.up * 0.25f;
                var bomb = Object.Instantiate(element.BombShell, from, Quaternion.LookRotation(Facing)).GetComponent<ElementBomb>();
                bomb.Throw(Owner.transform, BombTarget(), _set.BombSpeed, point => Explode(element, point));
            }));
        }

        Vector3 BombTarget()
        {
            Vector3 aim = AimPoint - Chest;
            Health target = AimQuery.FindInCone(Owner.Health, Chest, aim.normalized, _set.BombRange, _set.BombAimAngle);
            if (target != null) return target.transform.position + Vector3.up * 0.9f;
            return aim.magnitude <= _set.BombRange ? AimPoint : AimQuery.GroundBelow(Chest + aim.normalized * _set.BombRange);
        }

        void Explode(ElementSpec element, Vector3 point)
        {
            Spawn(element.Explosion, point);
            SkillHit hit = element.Bomb;
            foreach (Health target in Around(point, hit.Radius))
            {
                Vector3 toCentre = point - target.transform.position;
                toCentre.y = 0f;
                if (!Deal(target, hit, hit.Power, -toCentre, element.Hit)) continue;

                if (element.PullsIn) Pull(target, toCentre);
                AddMarks(target, element, _set.BombMarks);
                StatusShell.Attach(element.Status, target, hit.Stun);
                if (element.Shocks > 0)
                {
                    var shock = new SkillHit { Stun = 0.4f, HitStop = 0f };
                    ShockOverTime.Begin(target, element.Shocks, element.ShockInterval,
                        () => Deal(target, shock, element.ShockPower, Vector3.zero, element.Hit));
                }
            }
        }

        /// <summary>Leaves a little room, so the enemies end up around the middle and not inside each other.</summary>
        static void Pull(Health target, Vector3 toCentre)
        {
            if (!target.TryGetComponent(out CharacterMotor motor)) return;
            float weight = target.TryGetComponent(out HitReaction reaction) && reaction.IsHeavy ? 0.25f : 1f;
            motor.Slide(toCentre.normalized * (Mathf.Max(0f, toCentre.magnitude - 0.5f) * weight));
        }

        // ---- Shift ----

        /// <summary>
        /// Shift is only a dodge now: the gunner slips away, untouchable for as long as the dash itself lasts, and fires
        /// nothing. Slipping through an attack still loads every special round.
        /// </summary>
        public override void OnDash() { }

        // ---- E ----

        /// <summary>One huge shot. On the ground it blows everyone ahead away, in mid-air it comes down like a shell.</summary>
        void PowerShot()
        {
            const float windup = 0.14f;
            StartCooldown(SkillButton.E, _set.BlastCooldown);
            float height = Owner.transform.position.y - AimQuery.GroundBelow(Owner.transform.position + Vector3.up * 0.5f).y;
            if (!Owner.Motor.IsGrounded && height > 0.4f)
            {
                AcrobaticShot();
                return;
            }

            Owner.Visual.Pose(Aimed(0.3f), 0.5f);
            Play(new SkillAction(0.5f, 0.34f) { MoveScale = 0.3f }.At(windup, FireAhead));
        }

        /// <summary>
        /// Jumps again and flips over backwards. Upside down at the top, both arms reach past the head at the
        /// spot picked when it began, and the shot goes off there.
        /// </summary>
        void AcrobaticShot()
        {
            float time = _set.FlipTime;
            Vector3 point = DownBlastPoint();
            Owner.Motor.Launch(_set.FlipHeight);
            Owner.Motor.Slide(-Facing * _set.FlipDistance);
            Owner.Visual.Flip(time);
            Owner.Visual.Pose(_ => AimedWhileFlipping(point), time);
            Play(new SkillAction(time, time * 0.8f) { MoveScale = 0.2f }.At(time * 0.5f, () => FireDown(point)));
        }

        /// <summary>
        /// Both arms stretched straight past the head, as in a real back flip, so upside down they point at the
        /// ground. They only lean a little towards the point, never round the body after it.
        /// </summary>
        Gesture AimedWhileFlipping(Vector3 point)
        {
            const float maxLean = 30f;
            Vector3 shoulder = new Vector3(0f, 1.42f, 0f);
            Vector3 overhead = new Vector3(0f, 1f, -0.25f).normalized;
            Quaternion body = Quaternion.Euler(0f, Owner.transform.eulerAngles.y, 0f) * Quaternion.Euler(-Owner.Visual.FlipAngle, 0f, 0f);
            Vector3 worldShoulder = Owner.transform.position + body * shoulder;
            Vector3 towards = Quaternion.Inverse(body) * (point - worldShoulder).normalized;
            // Only once the body faces the ground do the guns look for the point.
            float seek = Mathf.InverseLerp(90f, 160f, Owner.Visual.FlipAngle) * Mathf.InverseLerp(300f, 220f, Owner.Visual.FlipAngle);
            Vector3 aim = Vector3.RotateTowards(overhead, towards, maxLean * Mathf.Deg2Rad * seek, 0f);
            Vector3 euler = Quaternion.LookRotation(aim, Vector3.Cross(aim, Vector3.right)).eulerAngles;
            Vector3 hands = shoulder + aim * 0.5f;
            return new Gesture
            {
                Right = new HandPose(hands + Vector3.right * 0.17f, euler),
                Left = new HandPose(hands + Vector3.left * 0.17f, euler),
                Crouch = 0.45f, Bend = -12f,
            };
        }

        void FireAhead()
        {
            Vector3 direction = (AimPoint - Chest).normalized;
            BothMuzzles(1.5f);
            Owner.Motor.Slide(-Facing * 0.9f);

            AimQuery.FindAllInCone(Owner.Health, Chest, direction, _set.BlastRange, _set.BlastAngle, _targets);
            // Hits can change the list, so strike a copy.
            StrikeAll(new List<Health>(_targets), _set.Blast, target => Body(target) - Chest);
        }

        void FireDown(Vector3 point)
        {
            BothMuzzles(1.5f);
            Spawn(_set.DownBlastExplosion, point);
            StrikeAll(Around(point + Vector3.up * 0.5f, _set.DownBlast.Radius), _set.DownBlast, target => target.transform.position - point);
        }

        /// <summary>The loaded rounds go into the shot, unless it hits nobody.</summary>
        void StrikeAll(List<Health> targets, SkillHit hit, System.Func<Health, Vector3> push)
        {
            float power = hit.Power + _rounds * _set.BlastRoundPower;
            int marks = Mathf.Max(1, _rounds); // The first one takes all marks of the rounds.
            foreach (Health target in targets)
            {
                if (!Deal(target, hit, power, push(target), _set.HeadshotHit)) continue;
                AddMarks(target, Element, marks);
                marks = 1;
                _rounds = 0;
            }
        }

        /// <summary>Both guns flash at once. Shots are hitscan: nothing flies, only the muzzles and the hits show.</summary>
        void BothMuzzles(float scale)
        {
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                Owner.Visual.MuzzleFlash(Element.Muzzle, left, scale);
                Owner.Visual.Recoil(left);
            }
        }

        /// <summary>Under an enemy near the crosshair, or where the crosshair meets the ground.</summary>
        Vector3 DownBlastPoint()
        {
            Vector3 aim = AimPoint - Chest;
            Health target = AimQuery.FindInCone(Owner.Health, Chest, aim.normalized, _set.DownBlastRange, 28f);
            Vector3 point = target != null ? target.transform.position
                : aim.magnitude <= _set.DownBlastRange ? AimPoint
                : Chest + Flat(aim) * (_set.DownBlastRange * 0.5f);
            return AimQuery.GroundBelow(point + Vector3.up * 0.5f);
        }

        // ---- V, on the ground ----

        /// <summary>Shots for show: the ones that hit are aimed separately.</summary>
        void SprayAhead()
        {
            float spread = _set.AwakeningAngle * 0.5f;
            Vector3 direction = Quaternion.Euler(0f, Random.Range(-spread, spread), 0f) * (AimPoint - Chest).normalized;
            Health struck = null;
            Flash(NextGun(), EndOfShot(direction, _set.AwakeningRange, ref struck));
        }

        // ---- R ----

        void AerialFire()
        {
            StartCooldown(SkillButton.R, _set.AerialCooldown);
            Owner.Motor.Launch(_set.AerialHeight);
            Owner.Motor.Slide(-Facing * _set.AerialDistance);
            Owner.Visual.Pose(Downwards, 0.75f);

            var action = new SkillAction(0.72f, 0.62f) { MoveScale = 0.35f };
            for (int i = 0; i < _set.AerialShots; i++)
                action.At(0.16f + i * 0.4f / _set.AerialShots, () =>
                {
                    if (!ShootSpecial(_set.SpecialRound, _set.AerialRange, 75f)) ShootGround(6f, 2f);
                });
            Play(action);
        }

        // ---- C ----

        void Headshot()
        {
            StartCooldown(SkillButton.C, _set.HeadshotCooldown);
            Owner.Visual.Pose(Aimed(0.12f), 0.55f);
            Play(new SkillAction(0.55f, 0.38f) { MoveScale = 0.15f }.At(0.22f, () =>
            {
                Vector3 direction = (AimPoint - Chest).normalized;
                Vector3 end;
                Health target = HeadshotTarget(direction);
                if (target != null)
                {
                    end = target.transform.position + Vector3.up * (1.5f * target.transform.lossyScale.y);
                    direction = (end - Chest).normalized;
                }
                else end = EndOfShot(direction, _set.HeadshotRange, ref target);

                BothMuzzles(1.4f);
                if (target == null) return;

                int marks = target.TryGetComponent(out ElementMarks held) ? held.Take() : 0;
                Vector3 place = target.transform.position + Vector3.up;
                Deal(target, _set.Headshot, _set.Headshot.Power, direction, _set.HeadshotHit);
                if (marks > 0) BurstMarks(place, marks);
            }));
        }

        /// <summary>The enemy closest to the crosshair. Marked ones count as a little closer.</summary>
        Health HeadshotTarget(Vector3 direction)
        {
            AimQuery.FindAllInCone(Owner.Health, Chest, direction, _set.HeadshotRange, _set.HeadshotAngle + _set.MarkedBonusAngle, _targets);
            Health best = null;
            float bestAngle = _set.HeadshotAngle;
            foreach (Health target in _targets)
            {
                float angle = Vector3.Angle(direction, target.transform.position + Vector3.up - Chest);
                if (ElementMarks.CountOn(target) > 0) angle -= _set.MarkedBonusAngle;
                if (angle > bestAngle) continue;
                bestAngle = angle;
                best = target;
            }
            return best;
        }

        void BurstMarks(Vector3 centre, int marks)
        {
            GameObject effect = Spawn(_set.MarkBurstEffect, centre);
            if (effect != null) effect.transform.localScale *= Mathf.Lerp(0.65f, 1.25f, (marks - 1f) / Mathf.Max(1, _set.MaxMarks - 1));
            SkillHit hit = _set.MarkBurst;
            foreach (Health near in Around(centre, hit.Radius))
                Deal(near, hit, hit.Power * marks, near.transform.position - centre, null);
        }

        // ---- V ----

        void Awaken()
        {
            StartCooldown(SkillButton.V, _set.AwakeningCooldown);
            _awakening = Awakening.Ground;
            _awakeningEndsAt = Time.time + _set.GroundTime + _set.AirTime + _set.BombardWindow;
            _bombardAsked = false;
            Adrenaline.Hold();
            Spawn(_set.AwakeningFlash, Owner.transform.position);
            if (_set.AwakeningAura != null) _aura = Object.Instantiate(_set.AwakeningAura, Owner.transform, false);

            // On the ground the guns fire from the normal stance, so they follow the crosshair all the time.
            Owner.Visual.EndPose();

            float end = _set.GroundTime + _set.AirTime;
            var action = new SkillAction(end, end) { MoveScale = _set.AwakeningMoveScale };
            for (float t = 0.1f; t < _set.GroundTime - 0.05f; t += _set.AwakeningShotInterval) action.At(t, GroundShot);
            action.At(_set.GroundTime, () =>
            {
                _awakening = Awakening.Air;
                Owner.Motor.Launch(_set.AirHeight);
                Owner.Motor.Hover(_set.AirTime);
                Owner.Visual.Pose(Downwards, _set.AirTime);
            });
            for (float t = _set.GroundTime + 0.2f; t < end - 0.06f; t += _set.AwakeningShotInterval) action.At(t, AirShot);
            action.At(end - 0.01f, () =>
            {
                _awakening = Awakening.Waiting;
                // Hit stop can stretch the barrage, so the time to press C starts here.
                _awakeningEndsAt = Time.time + _set.BombardWindow;
                if (_bombardAsked) CallBombard();
            });
            Play(action);
        }

        void GroundShot()
        {
            SprayAhead();
            ShootSpecial(_set.AwakeningShot, _set.AwakeningRange, _set.AwakeningAngle);
        }

        void AirShot()
        {
            if (!ShootSpecial(_set.AwakeningShot, _set.AwakeningRange + 2f, 180f)) ShootGround(4f, 4f);
        }

        void CallBombard()
        {
            Owner.Visual.Pose(Signal, 0.4f);
            Play(new SkillAction(0.4f, 0.3f) { Invulnerable = true, MoveScale = 0.3f });
            Bombard(1f);
        }

        /// <summary>
        /// The finale lands on every enemy that carries a mark, wherever it is, in the chosen element: fire drops a
        /// shell, electricity calls lightning down, ice freezes them solid and shatters them.
        /// </summary>
        void Bombard(float scale)
        {
            EndAwakening();
            ElementSpec element = Element;
            int turn = 0;
            Quaternion facing = Quaternion.LookRotation(Facing);
            foreach (ElementMarks marked in ElementMarks.All)
            {
                if (marked.Count == 0 || marked.Health.IsDead) continue;
                Health victim = marked.Health;
                float blast = _set.Bombard.Power * scale;
                float power = blast + _set.BombardMarkPower * marked.Take() * scale;
                float delay = turn++ * _set.BombardInterval;
                if (element.Kind == GunElement.Ice) Shatter(victim, element, turn - 1, power);
                else if (element.Kind == GunElement.Electric && _set.FinaleTimer != null) Thunder(victim, element, delay, power, blast);
                else Shell(victim, delay, power, blast);
            }
        }

        void Shell(Health victim, float delay, float power, float blast) =>
            Object.Instantiate(_set.Shell).Drop(victim.transform, Quaternion.LookRotation(Facing), delay, point =>
            {
                Spawn(_set.BombardExplosion, point);
                foreach (Health target in Around(point + Vector3.up, _set.Bombard.Radius))
                    Deal(target, _set.Bombard, target == victim ? power : blast, target.transform.position - point, null);
            });

        /// <summary>A bolt from the sky onto the enemy, which blasts everyone around it.</summary>
        void Thunder(Health victim, ElementSpec element, float delay, float power, float blast) =>
            Object.Instantiate(_set.FinaleTimer).Drop(victim.transform, Quaternion.LookRotation(Facing), delay, point =>
            {
                Spawn(element.FinaleBolt, point);
                Spawn(element.FinaleEffect != null ? element.FinaleEffect : element.Explosion, point);
                foreach (Health target in Around(point + Vector3.up, _set.Bombard.Radius))
                    Deal(target, _set.Bombard, target == victim ? power : blast, target.transform.position - point, element.Hit);
            });

        /// <summary>
        /// The enemy freezes solid at once, then breaks apart like ice and dies. One after another, so the
        /// shattering runs through the crowd.
        /// </summary>
        void Shatter(Health victim, ElementSpec element, int turn, float power)
        {
            float wait = _set.ShatterDelay + turn * _set.ShatterInterval;
            // A raid's master is not frozen or killed outright: it only takes the blow.
            if (victim.TryGetComponent(out MeleeEnemy master) && master.IsBoss)
            {
                if (_set.FinaleTimer == null) return;
                Object.Instantiate(_set.FinaleTimer).Drop(victim.transform, Quaternion.LookRotation(Facing), wait, _ =>
                {
                    if (victim == null || victim.IsDead) return;
                    Spawn(element.FinaleEffect, victim.transform.position + Vector3.up * (victim.transform.lossyScale.y * 1.1f));
                    Deal(victim, _set.Bombard, power, victim.transform.position - Owner.transform.position, element.Hit);
                });
                return;
            }
            StatusShell.Attach(element.Status, victim, wait + 0.2f);
            Bonus(victim, 0.01f, wait + 0.3f, null);
            if (_set.FinaleTimer == null) return;
            Object.Instantiate(_set.FinaleTimer).Drop(victim.transform, Quaternion.LookRotation(Facing), wait, _ =>
            {
                if (victim == null || victim.IsDead) return;
                Spawn(element.FinaleEffect, victim.transform.position + Vector3.up * (victim.transform.lossyScale.y * 1.1f));
                DamageSystem.Deal(victim, new DamageInfo
                {
                    Attacker = Owner.Health,
                    Amount = victim.Current + 1f,
                    HitStop = 0.06f,
                    Shake = 0.35f,
                });
            });
        }

        void EndAwakening()
        {
            if (_awakening != Awakening.None) Adrenaline.Release();
            _awakening = Awakening.None;
            _bombardAsked = false;
            if (_aura != null) Object.Destroy(_aura);
        }

        // ---- T: the eye potion ----

        /// <summary>The left hand brings a little bottle up to the mouth, the head tips back, the gun hangs low.</summary>
        static readonly Gesture DrinkPose = new Gesture
        {
            Right = new HandPose(new Vector3(0.3f, 1.0f, 0.22f), new Vector3(65f, 0f, 0f)),
            Left = new HandPose(new Vector3(-0.05f, 1.6f, 0.17f), new Vector3(-75f, 35f, 0f)),
            Crouch = 0.1f, Bend = -14f,
        };

        void Drink()
        {
            FocusSettings focus = _set.Focus;
            StartCooldown(SkillButton.T, focus.Cooldown);
            Owner.Visual.Pose(DrinkPose, focus.DrinkTime);
            Play(new SkillAction(focus.DrinkTime, focus.DrinkTime) { Invulnerable = true, MoveScale = 0f }
                .At(focus.DrinkTime * 0.75f, BeginFocus));
        }

        /// <summary>The eyes open wide: weak points show, every hit lands far harder, the legs are quick and what flies crawls.</summary>
        void BeginFocus()
        {
            FocusSettings focus = _set.Focus;
            _focused = true;
            _focusUntil = Time.time + focus.Time;
            _blindUntil = float.NegativeInfinity;
            Owner.Health.OutgoingScale = focus.Damage;
            BulletTime.Begin(focus.Time, focus.BulletTime);
            EyeView.Focus(focus.Time);
            Spawn(_set.AwakeningFlash, Owner.transform.position);
            if (_weakPoints != null) Object.Destroy(_weakPoints);
            _weakPoints = WeakPoints.Show(Owner.Health, focus.WeakPointRange);
        }

        /// <summary>The potion wears off; unless it was called off, the left eye pays for it.</summary>
        void EndFocus(bool blind)
        {
            if (!_focused) return;
            _focused = false;
            Owner.Health.OutgoingScale = 1f;
            BulletTime.End();
            if (_weakPoints != null) Object.Destroy(_weakPoints);
            _weakPoints = null;
            if (!blind)
            {
                EyeView.Clear();
                return;
            }
            _blindUntil = Time.time + _set.Focus.BlindTime;
            EyeView.Blind(_set.Focus.BlindTime);
        }

        // ---- Shooting ----

        /// <summary>Both guns together at eye height, following the crosshair up and down.</summary>
        Gesture Aimed(float crouch)
        {
            Vector3 aim = AimPoint - Chest;
            float pitch = Mathf.Clamp(-Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg, -45f, 45f);
            return new Gesture
            {
                Right = new HandPose(new Vector3(0.095f, 1.42f - pitch * 0.005f, 0.5f), new Vector3(pitch, 0f, 0f)),
                Left = new HandPose(new Vector3(-0.095f, 1.42f - pitch * 0.005f, 0.5f), new Vector3(pitch, 0f, 0f)),
                Crouch = crouch,
            };
        }

        bool NextGun() => _gun++ % 2 != 0;

        /// <summary>A round of the chosen element. Enemies in reach take turns, so a crowd is marked evenly.</summary>
        /// <returns>False when there was nobody to shoot at.</returns>
        bool ShootSpecial(SkillHit hit, float range, float angle)
        {
            AimQuery.FindAllInCone(Owner.Health, Chest, Facing, range, angle, _targets);
            if (_targets.Count == 0) return false;

            ElementSpec element = Element;
            Health target = _targets[_turn++ % _targets.Count];
            Flash(NextGun(), Body(target));
            if (Deal(target, hit, hit.Power, Body(target) - Chest, element.Hit)) AddMarks(target, element, 1);
            return true;
        }

        void ShootGround(float ahead, float spread)
        {
            Vector2 offset = Random.insideUnitCircle * spread;
            Vector3 point = AimQuery.GroundBelow(Owner.transform.position + Facing * ahead + new Vector3(offset.x, 0f, offset.y));
            Flash(NextGun(), point);
            Spawn(Element.Hit, point);
        }

        static Vector3 Body(Health target) => target.transform.position + Vector3.up * 1.1f;

        /// <summary>Where a straight shot stops. Fills in the target it runs into when none was chosen.</summary>
        Vector3 EndOfShot(Vector3 direction, float range, ref Health target)
        {
            if (target != null) return Body(target);
            if (!AimQuery.Raycast(new Ray(Chest, direction), range, Owner.transform, out RaycastHit hit)) return Chest + direction * range;
            target = hit.collider.GetComponentInParent<Health>();
            return hit.point;
        }

        /// <summary>A muzzle flash on that gun, which points at <paramref name="end"/>. Shots are hitscan, so no bullet flies.</summary>
        void Flash(bool left, Vector3 end)
        {
            Owner.Visual.MuzzleFlash(Element.Muzzle, left);
            Owner.Visual.Recoil(left);
        }

        // ---- Shared ----

        static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.normalized;
        }

        static GameObject Spawn(GameObject effect, Vector3 position) => Spawn(effect, position, Quaternion.identity);

        static GameObject Spawn(GameObject effect, Vector3 position, Quaternion rotation) =>
            effect != null ? Object.Instantiate(effect, position, rotation) : null;

        void AddMarks(Health target, ElementSpec element, int amount) =>
            ElementMarks.Add(target, element.Mark, amount, _set.MaxMarks, _set.MarkLifetime);

        /// <summary>Living enemies whose body reaches into a ball. A copy, because hits can change the list.</summary>
        List<Health> Around(Vector3 centre, float radius)
        {
            const float bodyHeight = 2f, bodyRadius = 0.4f;
            var found = new List<Health>();
            foreach (Health other in Health.All)
            {
                if (other.Team == Owner.Health.Team || other.IsDead) continue;
                Vector3 offset = other.transform.position - centre;
                // Distance to the nearest height of the body, not to the feet.
                offset.y = Mathf.Max(offset.y, 0f, -offset.y - bodyHeight);
                if (offset.magnitude <= radius + bodyRadius) found.Add(other);
            }
            return found;
        }

        /// <summary>Every skill hit goes through here, so every skill sets the passive charge off.</summary>
        bool Deal(Health target, SkillHit hit, float power, Vector3 direction, GameObject hitEffect)
        {
            bool landed = DamageSystem.Deal(target, new DamageInfo
            {
                Attacker = Owner.Health,
                Amount = Owner.Class.AttackPower * power,
                Knockback = Flat(direction) * hit.Knockback,
                LaunchHeight = hit.LaunchHeight,
                Stun = hit.Stun,
                Light = hit.Stun <= 0f,
                HitStop = hit.HitStop,
                HitEffect = hitEffect,
            });
            if (landed) SetOffCharge(target);
            return landed;
        }

        // ---- Passive ----

        /// <summary>
        /// The charge bursts for extra damage, more for every stack. Fire also burns those next to it,
        /// ice freezes the enemy, electricity jumps to the nearest others.
        /// </summary>
        void SetOffCharge(Health target)
        {
            if (target.IsDead || !target.TryGetComponent(out ElementCharge charge) || charge.Stacks == 0) return;
            ElementSpec element = _set.Elements[charge.Element];
            int stacks = charge.Take();
            float amount = Owner.Class.AttackPower * _set.ChargePower * stacks;
            Vector3 centre = Body(target);
            GameObject burst = Spawn(element.ChargeBurst != null ? element.ChargeBurst : element.Hit, centre);
            if (burst != null) burst.transform.localScale *= Mathf.Lerp(0.8f, 1.3f, (stacks - 1f) / Mathf.Max(1, _set.MaxCharge - 1));

            switch (element.Kind)
            {
                case GunElement.Fire:
                    Bonus(target, amount, 0f, null);
                    foreach (Health near in Around(centre, _set.ChargeSplashRadius))
                        if (near != target) Bonus(near, amount * 0.5f, 0f, element.Hit);
                    break;
                case GunElement.Ice:
                    Bonus(target, amount, _set.ChargeFreeze, null);
                    StatusShell.Attach(element.Status, target, _set.ChargeFreeze);
                    break;
                case GunElement.Electric:
                    Bonus(target, amount, 0f, null);
                    AimQuery.FindAllInCone(Owner.Health, centre, Vector3.forward, _set.ChargeChainRange, 180f, _chain);
                    _chain.Remove(target);
                    _chain.Sort((a, b) => (a.transform.position - centre).sqrMagnitude.CompareTo((b.transform.position - centre).sqrMagnitude));
                    for (int i = 0; i < Mathf.Min(_set.ChargeChains, _chain.Count); i++)
                    {
                        Bonus(_chain[i], amount * 0.5f, 0.3f, element.Hit);
                        Spawn(element.ChargeBurst, Body(_chain[i]));
                    }
                    break;
            }
        }

        /// <summary>Extra damage of a burst. Straight to the damage system, so it never sets another charge off.</summary>
        void Bonus(Health target, float amount, float stun, GameObject hitEffect) =>
            DamageSystem.Deal(target, new DamageInfo
            {
                Attacker = Owner.Health,
                Amount = amount,
                Stun = stun,
                Light = stun <= 0f,
                HitStop = 0.04f,
                HitEffect = hitEffect,
            });
    }
}
