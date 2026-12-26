using UnityEngine;

namespace AbyssalTide
{
    /// <summary>
    /// Things left behind: what a pirate stole, or a barrel from a sunk ship. F takes all of it into the bag. On the
    /// sea it floats and bobs.
    /// </summary>
    public sealed class LootBag : Interactable
    {
        public ItemContainer Contents { get; } = new ItemContainer(12);
        bool _floats;
        float _phase;

        public override PromptKind Prompt => PromptKind.Loot;

        /// <summary>A bag or barrel made at a place, from a model; it floats when it is put in the sea.</summary>
        public static LootBag Drop(Vector3 at, GameObject model, float scale, bool floats)
        {
            var go = new GameObject("Loot");
            go.transform.position = at;
            if (model != null)
            {
                GameObject look = Instantiate(model, go.transform);
                look.transform.localPosition = Vector3.zero;
                look.transform.localScale *= scale;
                foreach (Collider part in look.GetComponentsInChildren<Collider>()) Destroy(part);
            }
            var bag = go.AddComponent<LootBag>();
            bag._floats = floats;
            bag._phase = Random.value * 10f;
            bag.reach = floats ? 2.6f : 1.8f;
            return bag;
        }

        public override bool CanUse(PlayerCharacter player) => player.GetComponent<Inventory>() != null;

        public override void Use(PlayerCharacter player)
        {
            ItemContainer bag = player.GetComponent<Inventory>().Bag;
            for (int i = 0; i < Contents.Size; i++)
                if (!Contents[i].IsEmpty) Contents.MoveTo(i, bag);
            SeaFx.Sound("Pickup", transform.position, 0.8f, 20f);
            bool empty = true;
            for (int i = 0; i < Contents.Size; i++) empty &= Contents[i].IsEmpty;
            if (empty) Destroy(gameObject);
        }

        void Update()
        {
            if (!_floats || OceanWaves.Active == null) return;
            Vector3 at = transform.position;
            float surface = OceanWaves.Active.HeightAt(new Vector2(at.x, at.z));
            transform.position = new Vector3(at.x, Mathf.Lerp(at.y, surface - 0.35f, 1f - Mathf.Exp(-3f * Time.deltaTime)), at.z);
            float t = Time.time + _phase;
            transform.rotation = Quaternion.Euler(Mathf.Sin(t * 0.9f) * 8f, t * 6f, Mathf.Cos(t * 0.7f) * 8f);
        }
    }
}
