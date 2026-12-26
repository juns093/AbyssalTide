using System.Collections.Generic;
using UnityEngine;

namespace AbyssalTide
{
    /// <summary>Every item there is, so a save can turn names back into items. Lives in Resources as "Items".</summary>
    [CreateAssetMenu(menuName = "Abyssal Tide/Item Database")]
    public sealed class ItemDatabase : ScriptableObject
    {
        [SerializeField] ItemDefinition[] items = new ItemDefinition[0];

        static ItemDatabase s_loaded;
        Dictionary<string, ItemDefinition> _byId;

        public static ItemDatabase Instance
        {
            get
            {
                if (s_loaded == null) s_loaded = Resources.Load<ItemDatabase>("Items");
                return s_loaded;
            }
        }

        public IReadOnlyList<ItemDefinition> Items => items;

        public static ItemDefinition Find(string id)
        {
            ItemDatabase db = Instance;
            if (db == null || string.IsNullOrEmpty(id)) return null;
            if (db._byId == null)
            {
                db._byId = new Dictionary<string, ItemDefinition>();
                foreach (ItemDefinition item in db.items)
                    if (item != null) db._byId[item.id] = item;
            }
            db._byId.TryGetValue(id, out ItemDefinition found);
            return found;
        }

        // The items the game itself hands out, by id.
        public static ItemDefinition Gold => Find("gold");
        public static ItemDefinition Plank => Find("plank");
        public static ItemDefinition Cannonball => Find("cannonball");
        public static ItemDefinition Bandage => Find("bandage");
    }
}
