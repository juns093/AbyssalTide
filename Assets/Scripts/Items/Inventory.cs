using UnityEngine;

namespace AbyssalTide
{
    /// <summary>What the player carries. A new game starts with a few planks to patch the hull and shot for the guns.</summary>
    public sealed class Inventory : MonoBehaviour
    {
        public const int BagSize = 40;

        public ItemContainer Bag { get; } = new ItemContainer(BagSize);

        void Start()
        {
            if (!SaveSystem.Loading) GiveStartingItems();
        }

        public void GiveStartingItems()
        {
            Bag.Clear();
            Bag.Add(ItemDatabase.Gold, 50);
            Bag.Add(ItemDatabase.Plank, 12);
            Bag.Add(ItemDatabase.Cannonball, 40);
            Bag.Add(ItemDatabase.Bandage, 3);
        }

        /// <summary>Uses the stack in one slot, if it is something that can be used.</summary>
        public bool Use(int slot, PlayerCharacter user)
        {
            ItemStack stack = Bag[slot];
            if (stack.IsEmpty) return false;
            switch (stack.Item.use)
            {
                case ItemUse.Heal:
                    if (user.Health.IsDead || user.Health.Current >= user.Health.Max) return false;
                    user.Health.Heal(stack.Item.amount);
                    Bag.RemoveAt(slot, 1);
                    return true;
                default:
                    return false;
            }
        }
    }
}
