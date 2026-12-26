using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>A chest that keeps things: the big sea chest in a ship's hold. F opens it next to the bag.</summary>
    public sealed class StorageChest : Interactable
    {
        static readonly List<StorageChest> s_chests = new List<StorageChest>();

        [Tooltip("Names the chest in the save. Never change it once saves exist.")]
        [SerializeField] string id;
        [SerializeField, Min(1)] int slots = 48;

        ItemContainer _contents;

        public static IReadOnlyList<StorageChest> All => s_chests;
        public string Id => id;
        public ItemContainer Contents => _contents ??= new ItemContainer(slots);
        public override PromptKind Prompt => PromptKind.Chest;
        /// <summary>A pirate is carrying things off from it.</summary>
        public bool BeingLooted { get; set; }

        public void Setup(string chestId, int size)
        {
            id = chestId;
            slots = size;
            _contents = null;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            s_chests.Add(this);
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            s_chests.Remove(this);
        }

        public static StorageChest Find(string chestId)
        {
            foreach (StorageChest chest in s_chests)
                if (chest.id == chestId) return chest;
            return null;
        }

        public override void Use(PlayerCharacter player)
        {
            InventoryScreen screen = InventoryScreen.Instance;
            if (screen != null) screen.Open(this);
        }
    }
}
