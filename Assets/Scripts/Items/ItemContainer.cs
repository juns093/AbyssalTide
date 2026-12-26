using System;
using System.Collections.Generic;

namespace AbyssalTide
{
    [Serializable]
    public struct ItemStack
    {
        public ItemDefinition Item;
        public int Count;

        public bool IsEmpty => Item == null || Count <= 0;
    }

    [Serializable]
    public sealed class SlotSave
    {
        public int slot;
        public string item;
        public int count;
    }

    /// <summary>A fixed number of slots holding stacks: a bag, a chest.</summary>
    public sealed class ItemContainer
    {
        readonly ItemStack[] _slots;

        public ItemContainer(int size) => _slots = new ItemStack[size];

        public int Size => _slots.Length;
        public event Action Changed;

        public ItemStack this[int index] => _slots[index];

        public int Count(ItemDefinition item)
        {
            int total = 0;
            foreach (ItemStack stack in _slots)
                if (stack.Item == item) total += stack.Count;
            return total;
        }

        /// <summary>Puts as many as fit, topping up stacks first. Returns how many did not fit.</summary>
        public int Add(ItemDefinition item, int count)
        {
            if (item == null || count <= 0) return count;
            for (int i = 0; i < _slots.Length && count > 0; i++)
            {
                if (_slots[i].Item != item || _slots[i].Count >= item.maxStack) continue;
                int put = Math.Min(count, item.maxStack - _slots[i].Count);
                _slots[i].Count += put;
                count -= put;
            }
            for (int i = 0; i < _slots.Length && count > 0; i++)
            {
                if (!_slots[i].IsEmpty) continue;
                int put = Math.Min(count, item.maxStack);
                _slots[i] = new ItemStack { Item = item, Count = put };
                count -= put;
            }
            Changed?.Invoke();
            return count;
        }

        /// <summary>Takes away up to this many. Returns how many were there to take.</summary>
        public int Remove(ItemDefinition item, int count)
        {
            int taken = 0;
            for (int i = _slots.Length - 1; i >= 0 && taken < count; i--)
            {
                if (_slots[i].Item != item) continue;
                int take = Math.Min(count - taken, _slots[i].Count);
                _slots[i].Count -= take;
                taken += take;
                if (_slots[i].Count <= 0) _slots[i] = default;
            }
            if (taken > 0) Changed?.Invoke();
            return taken;
        }

        public void RemoveAt(int index, int count)
        {
            _slots[index].Count -= count;
            if (_slots[index].Count <= 0) _slots[index] = default;
            Changed?.Invoke();
        }

        /// <summary>Moves the whole stack in one slot over to another container, as much as fits.</summary>
        public void MoveTo(int index, ItemContainer other)
        {
            ItemStack stack = _slots[index];
            if (stack.IsEmpty) return;
            int left = other.Add(stack.Item, stack.Count);
            _slots[index].Count = left;
            if (left <= 0) _slots[index] = default;
            Changed?.Invoke();
        }

        /// <summary>Swaps two slots, or tops one stack up from the other when they hold the same thing.</summary>
        public void Swap(int a, int b)
        {
            if (a == b) return;
            if (!_slots[a].IsEmpty && _slots[a].Item == _slots[b].Item)
            {
                int put = Math.Min(_slots[a].Count, _slots[b].Item.maxStack - _slots[b].Count);
                _slots[b].Count += put;
                _slots[a].Count -= put;
                if (_slots[a].Count <= 0) _slots[a] = default;
            }
            else (_slots[a], _slots[b]) = (_slots[b], _slots[a]);
            Changed?.Invoke();
        }

        public void Clear()
        {
            for (int i = 0; i < _slots.Length; i++) _slots[i] = default;
            Changed?.Invoke();
        }

        public List<SlotSave> Save()
        {
            var saved = new List<SlotSave>();
            for (int i = 0; i < _slots.Length; i++)
                if (!_slots[i].IsEmpty) saved.Add(new SlotSave { slot = i, item = _slots[i].Item.id, count = _slots[i].Count });
            return saved;
        }

        public void Load(List<SlotSave> saved)
        {
            for (int i = 0; i < _slots.Length; i++) _slots[i] = default;
            if (saved != null)
                foreach (SlotSave slot in saved)
                {
                    ItemDefinition item = ItemDatabase.Find(slot.item);
                    if (item != null && slot.slot >= 0 && slot.slot < _slots.Length) _slots[slot.slot] = new ItemStack { Item = item, Count = slot.count };
                }
            Changed?.Invoke();
        }
    }
}
