using UnityEngine;

namespace AbyssalTide
{
    /// <summary>The mouth of a cave on an island. F goes in.</summary>
    public sealed class DungeonEntrance : Interactable
    {
        static readonly System.Collections.Generic.List<DungeonEntrance> s_entrances = new System.Collections.Generic.List<DungeonEntrance>();

        [SerializeField] int dungeon;

        public DungeonInfo Info => DungeonCatalog.Get(dungeon);
        public override PromptKind Prompt => PromptKind.Cave;
        public override Vector3 Point => transform.position + transform.forward * 1.2f;
        /// <summary>Where one comes back out: a few steps in front of the mouth, facing away from it.</summary>
        public Vector3 Outside => transform.position + transform.forward * 3.5f + Vector3.up * 0.3f;

        public static DungeonEntrance Find(int index)
        {
            foreach (DungeonEntrance entrance in s_entrances)
                if (entrance.dungeon == index) return entrance;
            return null;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            s_entrances.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            s_entrances.Remove(this);
        }

        public override bool CanUse(PlayerCharacter player) => DungeonRunner.Instance != null && !DungeonRunner.Instance.IsTravelling;

        public override void Use(PlayerCharacter player) => DungeonRunner.Instance.Enter(this, player);
    }
}
