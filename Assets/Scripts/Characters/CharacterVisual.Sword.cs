using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// What a sword class does with its sword outside of fights: puts it away when the fight is over, draws it when
    /// one starts, and shows off with it when left standing.
    /// </summary>
    public sealed partial class CharacterVisual
    {
        // The sword goes back into its sheath after this long without fighting.
        const float SheatheAfter = 6f, SheatheTime = 1.1f;
        // How much faster it goes in when the hands are needed for something else.
        const float HurriedSheathe = 2.4f;
        // Standing still and doing nothing this long starts a trick.
        const float TrickAfter = 10f;
        // Short, since the first attack waits for it, but long enough to pass the sword between the hands.
        const float DrawTime = 0.5f;
        // How far along the sheath the hand pulls the sword before swinging it round.
        const float DrawPullOut = 0.3f;
        // When the blade is in, or out, as a share of sheathing or drawing.
        const float SheathedShare = 0.68f, DrawnShare = 0.3f;
        // When the left hand takes the sword, as a share of sheathing.
        const float HandOver = 0.25f;
        // When the right hand takes the drawn sword back, as a share of drawing.
        const float DrawHandOver = 0.68f;

        const float TossTime = 2f, TossRelease = 0.42f, TossCatch = 1.3f, TossHeight = 1.7f, TossTurns = 2f;
        const float TwirlTime = 1.9f, TwirlTurns = 3f;
        // Middle of the blade along the sword, before its scale: thrown swords turn about it.
        const float BladeMiddle = 0.42f;

        // The empty sword hand hangs at the side once the sword is away.
        static readonly HandPose EmptyHand = new HandPose(new Vector3(0.25f, 0.88f, 0.05f), new Vector3(80f, 0f, 90f));
        static readonly HandPose EmptyHandRun = new HandPose(new Vector3(0.27f, 0.93f, -0.08f), new Vector3(70f, 0f, 90f));
        // Sheaths hang across the lower back with the hilts at the left. Positions in the character's space.
        static readonly Vector3 SheathMouth = new Vector3(-0.25f, 1.17f, -0.17f);
        static readonly Vector3 SheathAlong = new Vector3(0.97f, -0.24f, -0.04f);

        enum SwordMove { None, Sheathe, Draw, Toss, Twirl, Peek }

        SwordMove _move;
        float _moveTime, _lastFight, _lastActive;
        // A slow draw for a show: how long the hand rests on the hilt before pulling, and how fast it then pulls.
        float _drawHold, _drawPull = 1f;
        // Out of the right hand: thrown up, or passed to the left to be put away.
        bool _sheathed, _inAir, _inLeft, _handsNeeded;
        HandPose _moveFrom;
        // How the sword sits in the hand, so it goes back exactly after being thrown or spun.
        Vector3 _gripPosition;
        Quaternion _gripRotation = Quaternion.identity;
        Vector3 _tossFrom;
        Quaternion _tossTurnFrom;

        /// <summary>The sword is on its way out of the sheath. Attacks wait for it.</summary>
        public bool IsDrawing => _move == SwordMove.Draw;

        bool CanSheathe => _scabbard != null && _skillWeapon != null && !_class.Ranged.Enabled;

        /// <summary>A sword class with its sword out: it runs faster and leaner towards the fight.</summary>
        public bool InFight => CanSheathe && !_sheathed;
        bool Tricking => _move == SwordMove.Toss || _move == SwordMove.Twirl || _move == SwordMove.Peek;

        /// <summary>Nothing is in the hands, so they can take hold of something.</summary>
        public bool HandsFree => CanSheathe ? _sheathed : !_class.Ranged.Enabled || _gunsAway;

        /// <summary>
        /// The hands are wanted for something else, such as a ship's wheel. Weapons are put away at once and stay
        /// there, and nothing is done with them until the hands are given back.
        /// </summary>
        public void NeedHands(bool needed)
        {
            if (_handsNeeded == needed) return;
            _handsNeeded = needed;
            _lastFight = _lastActive = Time.time;
            if (needed) StopMotion();
            PutGunsAway(needed);
        }

        void ResetSword()
        {
            _move = SwordMove.None;
            _sheathed = _inAir = _inLeft = false;
            _lastFight = _lastActive = Time.time;
            if (_mainWeapon == null) return;
            _gripPosition = _mainWeapon.transform.localPosition;
            _gripRotation = _mainWeapon.transform.localRotation;
        }

        /// <summary>
        /// Something to do with a fight happened: a swing, a skill, a hit taken. A put-away sword is drawn, and the
        /// time until it goes back in starts over.
        /// </summary>
        /// <param name="instant">The fight move starts right now, so the sword is simply in the hand.</param>
        public void NoteFight(bool instant = false)
        {
            _lastFight = _lastActive = Time.time;
            if (!CanSheathe || _handsNeeded) return;
            if (Tricking) EndTrick();
            // Putting it away stops; if the blade was not in yet, it never left the hand.
            if (_move == SwordMove.Sheathe) EndMove();
            if (_move == SwordMove.Draw)
            {
                if (!instant) return; // Already coming out.
                EndMove();
            }
            if (!_sheathed) return;
            if (instant) ShowDrawn();
            else StartMove(SwordMove.Draw);
        }

        /// <summary>
        /// For a show: the sword goes into its sheath at once, the hand goes to the hilt and rests there for
        /// <paramref name="hold"/> seconds, then the sword is pulled out, at <paramref name="pull"/> times the usual speed.
        /// </summary>
        public void DrawSlowly(float hold, float pull = 1f)
        {
            if (!CanSheathe || _mainWeapon == null) return;
            if (Tricking) EndTrick();
            StopMotion();
            if (_move != SwordMove.None) EndMove();
            if (_held != HeldWeapon.Main) Hold(HeldWeapon.Main);
            _sheathed = true;
            PutSwordBack();
            Show(HeldWeapon.None);
            StartMove(SwordMove.Draw);
            _drawHold = Mathf.Max(0f, hold);
            _drawPull = Mathf.Max(0.1f, pull);
            _lastFight = _lastActive = Time.time;
        }

        /// <summary>The player moved or did something. A trick stops at once and the idle time starts over.</summary>
        public void NoteActive()
        {
            _lastActive = Time.time;
            if (Tricking) EndTrick();
        }

        void ShowDrawn()
        {
            _sheathed = false;
            Show(_held);
        }

        void StartMove(SwordMove move)
        {
            _move = move;
            _moveTime = 0f;
            _moveFrom = new HandPose(rightHand.localPosition, rightHand.localEulerAngles);
        }

        /// <returns>True while one of these moves has the sword hand.</returns>
        bool TickSword(float dt)
        {
            if (!CanSheathe) return false;
            if (_handsNeeded)
            {
                if (Tricking) EndTrick();
                else if (_move == SwordMove.Draw) EndMove();
            }
            if (_move == SwordMove.None && !_swinging && !_gesturing)
            {
                if (!_handsNeeded && _sheathed && Time.time - _lastActive >= TrickAfter) StartTrick();
                else if (!_sheathed && (_handsNeeded || Time.time - _lastFight >= SheatheAfter))
                {
                    if (_held != HeldWeapon.Main) Hold(HeldWeapon.Main);
                    StartMove(SwordMove.Sheathe);
                }
            }

            _moveTime += _handsNeeded ? dt * HurriedSheathe : dt;
            switch (_move)
            {
                case SwordMove.Sheathe: TickSheathe(dt); break;
                case SwordMove.Draw: TickDraw(dt); break;
                case SwordMove.Toss: TickToss(dt); break;
                case SwordMove.Twirl: TickTwirl(dt); break;
                case SwordMove.Peek: TickPeek(dt); break;
                default: return false;
            }
            if (_move != SwordMove.Sheathe && _move != SwordMove.Draw && _move != SwordMove.Peek) MoveToRest(leftHand, _class.LeftHandRest, dt);
            return true;
        }

        /// <summary>Turns the hand so the blade points along a line, its flat side facing <paramref name="flat"/>.</summary>
        HandPose Blade(Vector3 position, Vector3 along, Vector3 flat) =>
            new HandPose(position, (Quaternion.LookRotation(along, flat) * Quaternion.Inverse(_gripRotation)).eulerAngles);

        HandPose Ready => HandPose.Lerp(_class.RightHandRest, _class.RightHandRun, rig.RunAmount);
        HandPose Hilt => SheathGrip(0f);
        // Just past the mouth of the sheath, with the blade still lined up with it.
        HandPose BesideHilt => SheathGrip(DrawPullOut);

        /// <summary>
        /// The left hand round the grip of the put-away sword, exactly as it would hold it, eased
        /// <paramref name="pull"/> metres out along the sheath. Follows the sheath as the hips move.
        /// </summary>
        HandPose SheathGrip(float pull)
        {
            if (_scabbard == null || _scabbard.MainHilt == null)
                return Blade(SheathMouth - SheathAlong.normalized * pull, SheathAlong, Vector3.forward);
            Transform home = _scabbard.MainHilt;
            Quaternion hand = home.rotation * Quaternion.Inverse(_gripRotation);
            Vector3 at = home.position - home.forward * pull;
            Vector3 handAt = at - hand * Vector3.Scale(rig.LeftSocket.lossyScale, _gripPosition);
            Transform space = leftHand.parent;
            return new HandPose(space.InverseTransformPoint(handAt), (Quaternion.Inverse(space.rotation) * hand).eulerAngles);
        }

        // Held up in front of the chest, where the sword passes between the hands.
        HandPose Offer => Blade(new Vector3(0f, 1.18f, 0.34f), new Vector3(0.1f, 1f, 0.2f), Vector3.right);
        // Left hand at the hip with the blade pointing back, on the way between the front and the sheath.
        HandPose Behind => Blade(new Vector3(-0.42f, 1.12f, 0.02f), new Vector3(0.2f, -0.15f, -1f), Vector3.right);

        static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, t));

        /// <summary>The chest turns a little after the sword as it goes behind, and leans in.</summary>
        void TurnAfterSword(float behind, float turn = 22f)
        {
            rig.Twist = -turn * behind;
            rig.Bend = 6f * behind;
        }

        /// <summary>
        /// The right hand holds the sword up in front and the left hand takes it, swings it back past the left hip
        /// and slides it into the sheath, all on its own side, so no arm crosses the body. Then both hands drop.
        /// </summary>
        void TickSheathe(float dt)
        {
            float t = Mathf.Clamp01(_moveTime / SheatheTime);

            HandPose right = t < HandOver
                ? HandPose.Lerp(_moveFrom, Offer, Ease(0f, HandOver, t))
                : HandPose.Lerp(Offer, EmptyHand, Ease(HandOver, HandOver + 0.25f, t));
            MoveToRest(rightHand, right, dt, 30f);

            HandPose left;
            if (t < 0.1f) left = _class.LeftHandRest;
            else if (t < HandOver) left = HandPose.Lerp(_class.LeftHandRest, Offer, Ease(0.1f, HandOver, t));
            else if (t < 0.5f) left = HandPose.Lerp(Offer, Behind, Ease(HandOver, 0.5f, t));
            else if (t < 0.58f) left = HandPose.Lerp(Behind, BesideHilt, Ease(0.5f, 0.58f, t));
            else if (t < SheathedShare) left = HandPose.Lerp(BesideHilt, Hilt, Mathf.InverseLerp(0.58f, SheathedShare, t));
            else if (t < 0.78f) left = Hilt; // The hand rests on the hilt for a moment.
            else left = HandPose.Lerp(Hilt, _class.LeftHandRest, Ease(0.78f, 1f, t));
            MoveToRest(leftHand, left, dt, 30f);

            if (!_inLeft && !_sheathed && t >= HandOver) TakeInLeftHand();
            if (!_sheathed && t >= SheathedShare)
            {
                _sheathed = true;
                PutSwordBack();
                Show(HeldWeapon.None);
            }
            TurnAfterSword(Mathf.Sin(Mathf.Clamp01((t - HandOver) / 0.6f) * Mathf.PI), 12f);
            // The left hand goes exactly where it is put, gripping, only while it has the sword.
            rig.LeftHandBusy = t >= 0.1f && t < 0.78f || _class.LeftHandWeapon != null;
            if (t >= 1f) EndMove();
        }

        /// <summary>Into the left hand, held the way the right hand held it.</summary>
        void TakeInLeftHand()
        {
            _inLeft = true;
            _mainWeapon.transform.SetParent(rig.LeftSocket, false);
            _mainWeapon.transform.SetLocalPositionAndRotation(_gripPosition, _gripRotation);
        }

        /// <summary>
        /// Sheathing backwards: the left hand pulls the sword out along the sheath on its own side, swings it round
        /// the hip to the front and gives it to the right hand, which takes it into the ready stance.
        /// </summary>
        void TickDraw(float dt)
        {
            float t = Mathf.Clamp01(_moveTime / DrawTime);
            if (_drawHold > 0f)
            {
                // Reaches the hilt as usual, grips it and waits, then pulls.
                float reach = DrawTime * DrawnShare;
                t = _moveTime < reach ? _moveTime / DrawTime
                    : _moveTime < reach + _drawHold ? DrawnShare * 0.98f
                    : Mathf.Clamp01(DrawnShare * 0.98f + (_moveTime - reach - _drawHold) * _drawPull / DrawTime);
            }

            HandPose left;
            // On the real hilt where the put-away sword lies, so the hand closes round it and pulls it out along the sheath.
            HandPose grip = Hilt, pulled = BesideHilt;
            float rate = 40f;
            if (t < DrawnShare) left = HandPose.Lerp(_class.LeftHandRest, grip, Ease(0f, DrawnShare, t));
            else if (t < 0.4f)
            {
                left = HandPose.Lerp(grip, pulled, Mathf.InverseLerp(DrawnShare, 0.4f, t));
                rate = 80f;
            }
            else if (t < 0.5f) left = HandPose.Lerp(pulled, Behind, Ease(0.4f, 0.5f, t));
            else if (t < DrawHandOver) left = HandPose.Lerp(Behind, Offer, Ease(0.5f, DrawHandOver, t));
            else left = HandPose.Lerp(Offer, _class.LeftHandRest, Ease(DrawHandOver, 1f, t));
            // Resting on the hilt it sits there firmly instead of trailing behind the swaying hips.
            if (_drawHold > 0f && t >= DrawnShare * 0.9f && t < 0.4f) rate = 80f;
            MoveToRest(leftHand, left, dt, rate);

            HandPose right = t < DrawHandOver
                ? HandPose.Lerp(_moveFrom, Offer, Ease(0.35f, DrawHandOver, t))
                : HandPose.Lerp(Offer, Ready, Ease(DrawHandOver, 1f, t));
            MoveToRest(rightHand, right, dt, 40f);

            if (_sheathed && t >= DrawnShare)
            {
                TakeInLeftHand();
                ShowDrawn();
            }
            if (_inLeft && t >= DrawHandOver) PutSwordBack();
            TurnAfterSword(Mathf.Sin(Mathf.Clamp01(t / DrawHandOver) * Mathf.PI), 12f);
            // The left hand goes exactly where it is put, gripping, until it hands the sword over.
            rig.LeftHandBusy = t < DrawHandOver || _class.LeftHandWeapon != null;
            if (t >= 1f) EndMove();
        }

        void EndMove()
        {
            _drawHold = 0f;
            _drawPull = 1f;
            PutSwordBack();
            _move = SwordMove.None;
            rig.Twist = rig.Bend = rig.Nod = 0f;
        }

        // ---- Dying ----

        // The sword slips from the hand once the body is down, and comes to lie flat on the ground beside it.
        const float DropAfter = 0.9f, DropTime = 0.3f;
        float _deadFor;
        bool _dropped;
        Vector3 _dropFrom, _dropTo;
        Quaternion _dropTurnFrom, _dropTurnTo;

        void TickDeadSword(float dt)
        {
            _deadFor += dt;
            if (_mainWeapon == null || !_mainWeapon.activeSelf || _class.Ranged.Enabled) return;
            Transform sword = _mainWeapon.transform;
            if (!_dropped)
            {
                if (_deadFor < DropAfter) return;
                _dropped = _inAir = true;
                sword.SetParent(transform, true);
                _dropFrom = sword.position;
                _dropTurnFrom = sword.rotation;
                Vector3 along = Vector3.ProjectOnPlane(sword.forward, Vector3.up);
                if (along.sqrMagnitude < 0.0001f) along = transform.right;
                _dropTurnTo = Quaternion.LookRotation(along.normalized, Vector3.up);
                _dropTo = new Vector3(_dropFrom.x, transform.position.y + 0.03f, _dropFrom.z);
            }
            float s = Mathf.Clamp01((_deadFor - DropAfter) / DropTime);
            float fall = s * s; // Gathering speed as it drops.
            sword.SetPositionAndRotation(Vector3.Lerp(_dropFrom, _dropTo, fall), Quaternion.Slerp(_dropTurnFrom, _dropTurnTo, fall));
        }

        // ---- Tricks ----

        /// <summary>
        /// Standing about with the sword put away: it is eased a hand's width out of the sheath so the blade catches
        /// the light, and pushed home again. The toss and the twirl are kept for later but not used for now.
        /// </summary>
        void StartTrick()
        {
            _held = HeldWeapon.Main; // Only shown once the left hand has it.
            StartMove(SwordMove.Peek);
        }

        void EndTrick()
        {
            if (_move == SwordMove.Peek) EndPeek();
            PutSwordBack();
            if (_mainWeapon != null) _mainWeapon.transform.SetLocalPositionAndRotation(_gripPosition, _gripRotation);
            EndMove();
            _lastActive = Time.time;
        }

        /// <summary>
        /// Flicks the sword straight up, end over end, and catches it by the grip on the way down, giving a little
        /// under its weight.
        /// </summary>
        void TickToss(float dt)
        {
            float t = _moveTime;
            HandPose low = Blade(new Vector3(0.3f, 1.0f, 0.32f), Vector3.up, Vector3.right);
            HandPose high = Blade(new Vector3(0.28f, 1.45f, 0.28f), Vector3.up, Vector3.right);
            HandPose open = Blade(new Vector3(0.3f, 1.32f, 0.3f), Vector3.up, Vector3.right); // Waiting for the catch.
            HandPose give = Blade(new Vector3(0.3f, 1.12f, 0.3f), Vector3.up, Vector3.right);

            HandPose pose;
            if (t < 0.3f) pose = HandPose.Lerp(_moveFrom, low, Ease(0f, 0.3f, t));
            else if (t < TossRelease) pose = HandPose.Lerp(low, high, Ease(0.3f, TossRelease, t));
            else if (t < TossCatch) pose = HandPose.Lerp(high, open, Ease(TossRelease, TossRelease + 0.3f, t));
            else if (t < TossCatch + 0.15f) pose = HandPose.Lerp(open, give, Ease(TossCatch, TossCatch + 0.15f, t));
            else pose = HandPose.Lerp(give, Ready, Ease(TossCatch + 0.15f, TossTime, t));
            MoveToRest(rightHand, pose, dt, 40f);

            if (!_inAir && t >= TossRelease && t < TossCatch) Throw();
            if (_inAir)
            {
                if (t >= TossCatch) PutSwordBack();
                else Fly((t - TossRelease) / (TossCatch - TossRelease), TossTurns, TossHeight);
            }
            if (t >= TossTime) EndTrick();
        }

        void Throw()
        {
            _inAir = true;
            Transform sword = _mainWeapon.transform;
            sword.SetParent(rightHand.parent, true);
            _tossFrom = sword.localPosition;
            _tossTurnFrom = sword.localRotation;
        }

        /// <summary>Up and down again, turning about the middle of the blade, to land as the hand holds it.</summary>
        void Fly(float s, float turns, float height)
        {
            Transform sword = _mainWeapon.transform;
            // Where the open hand would hold it now, so the catch lands without a jump.
            Transform space = sword.parent, socket = rig.RightSocket;
            Vector3 to = space.InverseTransformPoint(socket.TransformPoint(_gripPosition));
            Quaternion turnTo = Quaternion.Inverse(space.rotation) * socket.rotation * _gripRotation;

            Quaternion turn = Quaternion.AngleAxis(360f * turns * Mathf.SmoothStep(0f, 1f, s), Vector3.right)
                * Quaternion.Slerp(_tossTurnFrom, turnTo, s);
            Vector3 middle = Vector3.Scale(sword.localScale, Vector3.forward * BladeMiddle);
            Vector3 centre = Vector3.Lerp(_tossFrom + _tossTurnFrom * middle, to + turnTo * middle, s)
                + Vector3.up * (4f * height * s * (1f - s));
            sword.SetLocalPositionAndRotation(centre - turn * middle, turn);
        }

        /// <summary>Back in the hand, exactly as it was held.</summary>
        void PutSwordBack()
        {
            if (_class != null) rig.LeftHandBusy = _class.LeftHandWeapon != null;
            if (!_inAir && !_inLeft || _mainWeapon == null) return;
            _inAir = _inLeft = false;
            _mainWeapon.transform.SetParent(rig.RightSocket, false);
            _mainWeapon.transform.SetLocalPositionAndRotation(_gripPosition, _gripRotation);
        }

        /// <summary>
        /// Holds the sword out to the side and spins it like a wheel in the fingers, then stops it dead, pointing
        /// down, before taking it back up.
        /// </summary>
        void TickTwirl(float dt)
        {
            float t = _moveTime;
            HandPose side = Blade(new Vector3(0.36f, 1.08f, 0.32f), Vector3.forward, Vector3.right);
            HandPose stop = Blade(new Vector3(0.38f, 0.96f, 0.24f), new Vector3(0.15f, -0.75f, 0.65f), Vector3.right);

            HandPose pose;
            if (t < 0.3f) pose = HandPose.Lerp(_moveFrom, side, Ease(0f, 0.3f, t));
            else if (t < 1.35f) pose = side;
            else if (t < 1.5f) pose = HandPose.Lerp(side, stop, Ease(1.35f, 1.5f, t));
            else if (t < 1.65f) pose = stop;
            else pose = HandPose.Lerp(stop, Ready, Ease(1.65f, TwirlTime, t));
            MoveToRest(rightHand, pose, dt, t < 1.5f ? 30f : 50f);

            // Spins up, then slows to a stop, a whole number of turns so the grip ends where it began.
            float spin = 360f * TwirlTurns * Ease(0.3f, 1.35f, t);
            _mainWeapon.transform.localRotation = _gripRotation * Quaternion.AngleAxis(spin, Vector3.up);
            if (t >= TwirlTime) EndTrick();
        }
    }
}
