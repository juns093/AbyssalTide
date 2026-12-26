using UnityEngine;

namespace AbyssalTide
{
    public enum ItemUse { None, Heal }

    /// <summary>Which tab of the bag it is listed under.</summary>
    public enum ItemKind { Other, Consumable, Material }

    /// <summary>How rare it is: the colour round its slot and of its name.</summary>
    public enum ItemGrade { Common, Uncommon, Rare, Unique, Legendary }

    /// <summary>One kind of thing that can be carried: gold, planks, cannonballs and the like.</summary>
    [CreateAssetMenu(menuName = "Abyssal Tide/Item")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Tooltip("Never changes once saves exist: saves name items by it.")]
        public string id;
        public string displayName;
        public Sprite icon;
        [Min(1)] public int maxStack = 99;
        public ItemUse use;
        [Tooltip("Health restored when used.")]
        public float amount;
        public ItemKind kind;
        public ItemGrade grade;
        [TextArea] public string description;
    }
}
