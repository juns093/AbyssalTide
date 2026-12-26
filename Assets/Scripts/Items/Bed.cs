using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// A hammock or a bed: F sleeps a while. The screen goes dark, wounds heal, one wakes here after dying, and the game
    /// is saved. The only place it is saved.
    /// </summary>
    public sealed class Bed : Interactable
    {
        [Tooltip("Where one stands on waking; this object when empty.")]
        [SerializeField] Transform wake;

        public override PromptKind Prompt => PromptKind.Bed;

        public override bool CanUse(PlayerCharacter player) => !player.Health.IsDead && !SleepCurtain.IsSleeping;

        public override void Use(PlayerCharacter player)
        {
            Transform at = wake != null ? wake : transform;
            SleepCurtain.Sleep(player, at, GetComponentInParent<Ship>());
        }
    }
}
