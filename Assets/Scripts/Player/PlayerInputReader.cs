using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AbyssalTide
{
    /// <summary>Reads mouse and keyboard and writes the intent of the locally controlled character.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class PlayerInputReader : MonoBehaviour
    {
        const float MaxAimDistance = 100f;
        const float LookDelayAfterLock = 0.1f;

        [SerializeField] PlayerCharacter character;
        [SerializeField] Camera aimCamera;
        [SerializeField] MapScreen mapScreen;
        [SerializeField] HoldPassage passage;
        [SerializeField] AnchorWork anchorWork;
        [Tooltip("Share of the walking speed left while reading the map.")]
        [SerializeField] float readingPace = 0.5f;
        [Tooltip("Degrees per pixel of mouse movement.")]
        [SerializeField] float lookSensitivity = 0.1f;
        [SerializeField] float minPitch = -50f;
        [SerializeField] float maxPitch = 65f;

        readonly InputActionMap _map = new InputActionMap("Player");
        readonly Dictionary<SkillButton, InputAction> _skills = new Dictionary<SkillButton, InputAction>();
        InputAction _move, _look, _attack, _jump, _dash, _sink, _openMap, _interact;
        bool _readingMap, _inMenu;
        // The pointer is to be taken once Esc is let go: taken while Esc is down, the editor frees it again at once
        // and will not give it back until the game view is clicked.
        bool _lockPending;
        float _ignoreLookUntil, _carriedYaw;
        Interactable _holding;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; } = 10f;
        /// <summary>At the wheel: degrees the view is turned away from the bow.</summary>
        public float HelmLook { get; private set; }
        /// <summary>How far the guns are raised, from how high the view looks while at the wheel.</summary>
        public float CannonElevation => Mathf.Clamp(8f - Pitch * 0.45f, 0f, 22f);
        public bool AtHelm => Ship.Active != null && Ship.Active.Helmsman == character;
        /// <summary>Doing something that has its own keys: the map, the wheel, the anchor, a hatch, a repair.</summary>
        public bool Busy => mapScreen.IsUp || AtHelm || (anchorWork != null && anchorWork.IsWorking) || passage.IsPassing || _holding != null || Manning != null;
        /// <summary>The ship's gun being aimed by hand, or null.</summary>
        public CannonStation Manning { get; private set; }
        CannonSight _sight;

        /// <summary>Mouse movement turned into degrees, with the player's sensitivity and up-down choice.</summary>
        Vector2 ReadLook()
        {
            Vector2 look = _look.ReadValue<Vector2>() * (lookSensitivity * GameSettings.Sensitivity);
            if (GameSettings.InvertY) look.y = -look.y;
            return look;
        }

        void Awake()
        {
            // Ships work out which one is the player's from where the player is.
            Ship.Watcher = character.transform;
            _move = _map.AddAction("Move", InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            _look = _map.AddAction("Look", InputActionType.Value, "<Mouse>/delta");
            _attack = _map.AddAction("Attack", InputActionType.Button, "<Mouse>/leftButton");
            _jump = _map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space");
            _dash = _map.AddAction("Dash", InputActionType.Button, "<Keyboard>/leftShift");
            _sink = _map.AddAction("Dive", InputActionType.Button, "<Keyboard>/leftCtrl");
            _openMap = _map.AddAction("Map", InputActionType.Button, "<Keyboard>/m");
            _interact = _map.AddAction("Interact", InputActionType.Button, "<Keyboard>/f");
            AddSkill(SkillButton.Secondary, "<Mouse>/rightButton");
            AddSkill(SkillButton.Q, "<Keyboard>/q");
            AddSkill(SkillButton.E, "<Keyboard>/e");
            AddSkill(SkillButton.R, "<Keyboard>/r");
            AddSkill(SkillButton.Z, "<Keyboard>/z");
            AddSkill(SkillButton.X, "<Keyboard>/x");
            AddSkill(SkillButton.C, "<Keyboard>/c");
            AddSkill(SkillButton.V, "<Keyboard>/v");
            AddSkill(SkillButton.T, "<Keyboard>/t");
            Yaw = character.transform.eulerAngles.y;
        }

        void AddSkill(SkillButton button, string binding) =>
            _skills.Add(button, _map.AddAction("Skill" + button, InputActionType.Button, binding));

        void OnEnable()
        {
            _map.Enable();
            SetCursorLocked(true);
        }

        void OnDisable()
        {
            _map.Disable();
            SetCursorLocked(false);
        }

        void OnDestroy() => _map.Dispose();

        void Update()
        {
            // Menus have the pointer; the game stands still under them.
            if (GameFlow.MenuOpen || SleepCurtain.IsSleeping)
            {
                if (!_inMenu)
                {
                    _inMenu = true;
                    SetCursorLocked(false);
                    ReleaseHold();
                }
                StandStill();
                if (AtHelm) Ship.Active.Steer(0f, 0f);
                return;
            }
            if (_inMenu)
            {
                _inMenu = false;
                SetCursorLocked(!mapScreen.IsOpen);
                _readingMap = mapScreen.IsOpen;
            }
            if (_lockPending && !EscapeDown && Application.isFocused && !mapScreen.IsOpen) SetCursorLocked(true);
            if (passage.IsPassing)
            {
                StandStill();
                return;
            }
            Keyboard keyboard = Keyboard.current;
            bool escape = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
            if (_openMap.WasPressedThisFrame() || (escape && mapScreen.IsOpen)) mapScreen.Toggle();

            // The map may also close by itself, so the cursor follows its state instead of the key.
            if (_readingMap != mapScreen.IsOpen)
            {
                _readingMap = mapScreen.IsOpen;
                SetCursorLocked(!_readingMap);
            }
            // Standing on a turning ship one keeps looking at the same part of it.
            Yaw += character.Motor.CarriedYaw - _carriedYaw;
            _carriedYaw = character.Motor.CarriedYaw;
            Ship ship = Ship.Active;
            if (_holding != null)
            {
                if (_interact.IsPressed() && !character.Health.IsDead && _holding.Hold(character, Time.deltaTime))
                {
                    StandStill();
                    return;
                }
                ReleaseHold();
            }
            else if (_interact.WasPressedThisFrame() && !mapScreen.IsUp) Interact(ship);
            if (passage.IsPassing)
            {
                StandStill();
                return;
            }
            if (AtHelm)
            {
                ReadHelm(ship, !mapScreen.IsUp);
                return;
            }
            if (Manning != null)
            {
                ReadCannon();
                return;
            }
            if (anchorWork != null && anchorWork.IsWorking)
            {
                if (!mapScreen.IsUp && Cursor.lockState != CursorLockMode.Locked && Application.isFocused) SetCursorLocked(true);
                ReadAnchor();
                return;
            }
            if (mapScreen.IsUp)
            {
                ReadMap();
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                // Back in the game the pointer hides again at once (the editor frees it on Esc after our own lock).
                if (Application.isFocused) SetCursorLocked(true);
                character.Intent.Move = Vector2.zero;
                character.Intent.AttackHeld = false;
                return;
            }

            if (Time.unscaledTime >= _ignoreLookUntil)
            {
                Vector2 look = ReadLook();
                Yaw += look.x;
                Pitch = Mathf.Clamp(Pitch - look.y, minPitch, maxPitch);
            }

            character.Intent = new CharacterIntent
            {
                Move = _move.ReadValue<Vector2>(),
                AimYaw = Yaw,
                AimPoint = FindAimPoint(),
                AttackHeld = _attack.IsPressed(),
                AttackPressed = _attack.WasPressedThisFrame(),
                JumpPressed = _jump.WasPressedThisFrame(),
                DashPressed = _dash.WasPressedThisFrame(),
                SkillPressed = ReadSkill(),
                Dive = (_jump.IsPressed() ? 1f : 0f) - (_sink.IsPressed() ? 1f : 0f),
            };
            // No fighting in the hold: it is a quiet room below deck.
            if (passage.Inside != null)
            {
                character.Intent.AttackHeld = character.Intent.AttackPressed = false;
                character.Intent.SkillPressed = SkillButton.None;
            }

            if (keyboard == null) return;
            if (keyboard.digit1Key.wasPressedThisFrame) SwitchClass(0);
            if (keyboard.digit2Key.wasPressedThisFrame) SwitchClass(1);
        }

        /// <summary>At the anchor: F is kept down while the cable is hauled; letting go of it stops. The mouse looks around.</summary>
        void ReadAnchor()
        {
            if (!mapScreen.IsUp && Cursor.lockState == CursorLockMode.Locked && Time.unscaledTime >= _ignoreLookUntil)
            {
                Vector2 look = ReadLook();
                Yaw += look.x;
                Pitch = Mathf.Clamp(Pitch - look.y, minPitch, maxPitch);
            }
            anchorWork.Hold(_interact.IsPressed());
            character.Intent = new CharacterIntent { AimYaw = Yaw, AimPoint = character.Intent.AimPoint };
        }

        /// <summary>The mouse belongs to the map now. One can still walk; jumping, dashing or a skill puts the map away.</summary>
        void ReadMap()
        {
            character.Intent = new CharacterIntent
            {
                Move = _move.ReadValue<Vector2>() * readingPace,
                AimYaw = Yaw,
                AimPoint = character.Intent.AimPoint,
                DashPressed = _dash.WasPressedThisFrame(),
            };
            // The right button erases the mark, so it is no skill here.
            SkillButton skill = ReadSkill();
            if (_jump.WasPressedThisFrame() || _dash.WasPressedThisFrame() || (skill != SkillButton.None && skill != SkillButton.Secondary))
                mapScreen.Close();
        }

        void StandStill()
        {
            Yaw += character.Motor.CarriedYaw - _carriedYaw;
            _carriedYaw = character.Motor.CarriedYaw;
            character.Intent = new CharacterIntent { AimYaw = Yaw, AimPoint = character.Intent.AimPoint };
        }

        /// <summary>Turns the view, such as after coming through a hatch.</summary>
        public void Face(float yaw, float pitch)
        {
            Yaw = yaw;
            Pitch = pitch;
            _carriedYaw = character.Motor.CarriedYaw;
            character.Intent.AimYaw = yaw;
        }

        void ReleaseHold()
        {
            if (_holding == null) return;
            _holding.Release(character);
            _holding = null;
        }

        /// <summary>
        /// F: leaves the wheel, goes below or on deck, opens a chest, sleeps, patches a hole, works the anchor or takes
        /// the wheel, whatever one stands at.
        /// </summary>
        void Interact(Ship ship)
        {
            if (AtHelm)
            {
                ship.LeaveHelm();
                Yaw = ship.Heading + HelmLook;
                return;
            }
            if (Manning != null)
            {
                StopManning();
                return;
            }
            if (character.Health.IsDead) return;
            if (passage.InReach != null)
            {
                mapScreen.Close();
                passage.Use(passage.InReach);
                return;
            }
            Interactable near = Interactable.Nearest(character);
            if (near is CannonStation gun)
            {
                mapScreen.Close();
                StartManning(gun);
                return;
            }
            if (near != null)
            {
                mapScreen.Close();
                if (near.IsHeld) _holding = near;
                near.Use(character);
                return;
            }
            if (ship != null) UseShip(ship);
        }

        /// <summary>F at the anchor or the wheel.</summary>
        void UseShip(Ship ship)
        {
            if (passage.Inside != null) return;
            // The anchor is worked by holding F, not by a press.
            else if (ship.CanReachAnchor(character.transform.position))
            {
                if (anchorWork != null) anchorWork.Begin(ship);
                else ship.ToggleAnchor();
            }
            else if (ship.CanReachHelm(character.transform.position))
            {
                mapScreen.Close();
                ship.TakeHelm(character);
                HelmLook = 0f;
                Pitch = 22f;
            }
        }

        /// <summary>
        /// At the wheel the keys sail the ship: W and S set and furl the sails, A and D turn the wheel. The anchor is
        /// worked at the anchor itself. The mouse looks around; with the map out it belongs to the map.
        /// </summary>
        void ReadHelm(Ship ship, bool look)
        {
            if (look && Cursor.lockState == CursorLockMode.Locked && Time.unscaledTime >= _ignoreLookUntil)
            {
                Vector2 turn = ReadLook();
                HelmLook = Mathf.Clamp(HelmLook + turn.x, -150f, 150f);
                Pitch = Mathf.Clamp(Pitch - turn.y, minPitch, maxPitch);
            }
            if (look && Cursor.lockState != CursorLockMode.Locked && Application.isFocused) SetCursorLocked(true);

            Vector2 move = _move.ReadValue<Vector2>();
            ship.Steer(move.x, move.y);

            // A click fires the guns on the side the view looks out over, raised as far as the view is.
            if (look && Cursor.lockState == CursorLockMode.Locked && _attack.WasPressedThisFrame() && Mathf.Abs(HelmLook) > 25f)
            {
                var guns = ship.GetComponent<ShipCannons>();
                if (guns != null) guns.Broadside(HelmLook > 0f ? 1 : -1, CannonElevation, character.Health, character.Health.Team, character.GetComponent<Inventory>());
            }

            Yaw = ship.Heading + HelmLook;
            character.Intent = new CharacterIntent { AimYaw = Yaw, AimPoint = character.Intent.AimPoint };
        }

        /// <summary>Takes a gun: behind it, looking out along it.</summary>
        void StartManning(CannonStation gun)
        {
            Manning = gun;
            gun.Man(character);
            Yaw = gun.OutwardYaw;
            Pitch = 4f;
            _carriedYaw = character.Motor.CarriedYaw;
            if (_sight == null) _sight = CannonSight.Create(transform);
        }

        void StopManning()
        {
            if (Manning != null) Manning.Release();
            Manning = null;
            if (_sight != null) _sight.Hide();
        }

        /// <summary>
        /// At a gun the mouse turns and raises it, within what its carriage allows, and a click fires it. Walking,
        /// jumping or dashing lets go of it, as does F.
        /// </summary>
        void ReadCannon()
        {
            CannonStation gun = Manning;
            if (gun == null || !gun.isActiveAndEnabled || character.Health.IsDead || character.Motor.IsSwimming
                || _move.ReadValue<Vector2>().sqrMagnitude > 0.25f || _jump.WasPressedThisFrame() || _dash.WasPressedThisFrame())
            {
                StopManning();
                return;
            }
            bool looking = Cursor.lockState == CursorLockMode.Locked;
            if (!looking && Application.isFocused) SetCursorLocked(true);
            if (looking && Time.unscaledTime >= _ignoreLookUntil)
            {
                Vector2 look = ReadLook();
                Yaw += look.x;
                Pitch = Mathf.Clamp(Pitch - look.y, minPitch, maxPitch);
            }
            // The view turns no further than the gun does.
            float turn = Mathf.Clamp(Mathf.DeltaAngle(gun.OutwardYaw, Yaw), -ShipCannons.MaxTraverse, ShipCannons.MaxTraverse);
            Yaw = gun.OutwardYaw + turn;
            // Looking up raises the barrel; level is a few degrees above the line of sight, as the ball drops.
            gun.Aim(turn, 4f - Pitch * 0.8f);

            if (looking && _attack.WasPressedThisFrame()) gun.Fire(character);
            if (gun.Muzzle(out Vector3 from, out Vector3 velocity))
                _sight.Show(from, velocity, gun.transform.parent, gun.Ready);

            character.Intent = new CharacterIntent { AimYaw = Yaw, AimPoint = character.Intent.AimPoint };
        }

        SkillButton ReadSkill()
        {
            foreach (KeyValuePair<SkillButton, InputAction> skill in _skills)
                if (skill.Value.WasPressedThisFrame()) return skill.Key;
            return SkillButton.None;
        }

        Vector3 FindAimPoint()
        {
            Transform view = aimCamera.transform;
            var ray = new Ray(view.position, view.forward);
            // Ignore whatever sits between the camera and the character.
            float depth = Mathf.Max(0f, Vector3.Dot(character.transform.position - view.position, view.forward));
            return AimQuery.Raycast(ray, MaxAimDistance, character.transform, out RaycastHit hit, depth)
                ? hit.point
                : ray.GetPoint(MaxAimDistance);
        }

        void SwitchClass(int index)
        {
            if (!character.Health.IsDead && index < character.TestClasses.Count)
            {
                mapScreen.Close();
                character.SetClass(character.TestClasses[index]);
            }
        }

        static bool EscapeDown => Keyboard.current != null && (Keyboard.current.escapeKey.isPressed || Keyboard.current.escapeKey.wasPressedThisFrame);

        void SetCursorLocked(bool locked)
        {
            if (locked && EscapeDown)
            {
                // Hidden now, taken as soon as Esc is up.
                _lockPending = true;
                Cursor.visible = false;
                return;
            }
            _lockPending = false;
            // Locking warps the cursor to the centre, which arrives as one huge mouse movement.
            if (locked) _ignoreLookUntil = Time.unscaledTime + LookDelayAfterLock;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
