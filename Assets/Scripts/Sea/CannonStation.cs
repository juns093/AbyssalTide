using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// One gun on the player's ship, worked by hand. F takes it: one stands behind it, the mouse turns and raises it
    /// while a line shows where the ball will fly, and a click fires it. F again, or walking off, lets go.
    /// Each shot costs a ball from the bag and the gun reloads on its own.
    /// </summary>
    public sealed class CannonStation : Interactable
    {
        ShipCannons _guns;
        ShipCannons.Gun _gun;

        public override PromptKind Prompt => PromptKind.Cannon;

        /// <summary>The gun the player is aiming now, or null.</summary>
        public static CannonStation InUse { get; private set; }

        public bool Ready => _gun != null && Time.time >= _gun.ReadyAt;
        public float ReloadLeft => _gun != null ? Mathf.Max(0f, _gun.ReadyAt - Time.time) : 0f;
        public float Elevation => _gun != null ? _gun.Elevation : 0f;

        /// <summary>Heading straight out over the gun's side, which aiming turns away from.</summary>
        public float OutwardYaw => _gun != null && transform.parent != null ? transform.parent.eulerAngles.y + _gun.Side * 90f : transform.eulerAngles.y;

        public void Set(ShipCannons guns, ShipCannons.Gun gun)
        {
            _guns = guns;
            _gun = gun;
            reach = 1.7f;
        }

        public override bool CanUse(PlayerCharacter player)
        {
            if (_guns == null || player.Motor.IsSwimming) return false;
            // The wheel and the anchor come first when they are in reach too.
            var ship = _guns.GetComponent<Ship>();
            Vector3 feet = player.transform.position;
            // Not from the hold below, through the deck, and not from up the rigging either.
            if (Mathf.Abs(feet.y - transform.position.y) > 1.3f) return false;
            foreach (ShipHold hold in ShipHold.All)
                if (hold.Contains(feet)) return false;
            return ship == null || (!ship.CanReachHelm(feet) && !ship.CanReachAnchor(feet));
        }

        /// <summary>Without aiming: fires straight out, raised as far as the view looks up. The input reader takes the gun instead.</summary>
        public override void Use(PlayerCharacter player)
        {
            Camera view = Camera.main;
            float look = view != null ? Mathf.Asin(Mathf.Clamp(view.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            _guns.FireOne(_gun, Mathf.Clamp(look + 6f, 0f, 22f), player.Health, player.GetComponent<Inventory>());
        }

        /// <summary>Puts the player behind the gun, looking out along it.</summary>
        public void Man(PlayerCharacter player)
        {
            InUse = this;
            Ship ship = _guns.GetComponent<Ship>();
            Quaternion facing = Quaternion.Euler(0f, OutwardYaw, 0f);
            Vector3 behind = transform.position - facing * Vector3.forward * 1.25f + Vector3.up * 0.05f;
            player.Motor.Teleport(behind, facing, ship);
        }

        public void Aim(float yaw, float elevation) => _guns.Aim(_gun, yaw, elevation);

        public void Release()
        {
            if (InUse == this) InUse = null;
            if (_guns != null && _gun != null) _guns.Unaim(_gun);
        }

        /// <returns>False while it reloads or the bag has no ball.</returns>
        public bool Fire(PlayerCharacter player) =>
            _guns.FireOne(_gun, _gun.Elevation, player.Health, player.GetComponent<Inventory>());

        public bool Muzzle(out Vector3 from, out Vector3 velocity) => _guns.Muzzle(_gun, out from, out velocity);
    }
}
