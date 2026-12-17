using System;
using System.Collections.Generic;

namespace Questbound.Core
{
    public sealed class ItemStack
    {
        public string ItemId { get; }
        public int Count { get; internal set; }
        public ItemStack(string itemId, int count) { ItemId = itemId; Count = count; }
    }

    /// <summary>
    /// Slot-based inventory with stacking and equipment.
    /// Invariants: a stack never exceeds its definition's MaxStack, the number
    /// of stacks never exceeds Capacity, counts never go negative, and at most
    /// one item is equipped per slot. Equipped items leave the bag; unequipping
    /// needs a free slot. Every mutation raises <see cref="Changed"/> so UI can
    /// refresh from events instead of polling.
    /// </summary>
    public sealed class Inventory
    {
        private readonly List<ItemStack> _stacks = new List<ItemStack>();
        private readonly Dictionary<EquipSlot, string> _equipped = new Dictionary<EquipSlot, string>();

        public int Capacity { get; }
        public IReadOnlyList<ItemStack> Stacks => _stacks;
        public event Action Changed;

        public Inventory(int capacity = 12) { Capacity = capacity; }

        public string EquippedIn(EquipSlot slot) =>
            _equipped.TryGetValue(slot, out string id) ? id : null;

        public int CountOf(string itemId)
        {
            int total = 0;
            foreach (ItemStack stack in _stacks)
                if (stack.ItemId == itemId) total += stack.Count;
            return total;
        }

        public int EquipmentAttackBonus => Bonus(def => def.AttackBonus);
        public int EquipmentDefenseBonus => Bonus(def => def.DefenseBonus);

        private int Bonus(Func<ItemDefinition, int> pick)
        {
            int total = 0;
            foreach (KeyValuePair<EquipSlot, string> pair in _equipped)
                total += pick(GameData.Items[pair.Value]);
            return total;
        }

        /// <summary>How many of an item could still be added (stack room + free slots).</summary>
        public int RoomFor(string itemId)
        {
            ItemDefinition def = GameData.Items[itemId];
            int room = 0;
            foreach (ItemStack stack in _stacks)
                if (stack.ItemId == itemId) room += def.MaxStack - stack.Count;
            room += (Capacity - _stacks.Count) * def.MaxStack;
            return Math.Max(0, room);
        }

        /// <summary>Adds up to count items; returns how many were actually added.</summary>
        public int Add(string itemId, int count)
        {
            if (count <= 0) return 0;
            ItemDefinition def = GameData.Items[itemId];
            int remaining = count;

            foreach (ItemStack stack in _stacks)
            {
                if (remaining == 0) break;
                if (stack.ItemId != itemId) continue;
                int moved = Math.Min(def.MaxStack - stack.Count, remaining);
                stack.Count += moved;
                remaining -= moved;
            }
            while (remaining > 0 && _stacks.Count < Capacity)
            {
                int moved = Math.Min(def.MaxStack, remaining);
                _stacks.Add(new ItemStack(itemId, moved));
                remaining -= moved;
            }

            int added = count - remaining;
            if (added > 0) Changed?.Invoke();
            return added;
        }

        /// <summary>Removes exactly count items, or nothing if there aren't enough.</summary>
        public bool Remove(string itemId, int count)
        {
            if (count <= 0 || CountOf(itemId) < count) return false;
            int remaining = count;
            for (int i = _stacks.Count - 1; i >= 0 && remaining > 0; i--)
            {
                if (_stacks[i].ItemId != itemId) continue;
                int taken = Math.Min(_stacks[i].Count, remaining);
                _stacks[i].Count -= taken;
                remaining -= taken;
                if (_stacks[i].Count == 0) _stacks.RemoveAt(i);
            }
            Changed?.Invoke();
            return true;
        }

        /// <summary>Equips one item from the bag, swapping any current item back into it.</summary>
        public bool Equip(string itemId)
        {
            ItemDefinition def = GameData.Items[itemId];
            if (def.Slot == EquipSlot.None || CountOf(itemId) < 1) return false;

            string current = EquippedIn(def.Slot);
            if (current == itemId) return false;
            // Removing the new item first frees its slot for the swapped-out one.
            Remove(itemId, 1);
            if (current != null && Add(current, 1) < 1)
            {
                Add(itemId, 1); // roll back: no room for the swap
                return false;
            }
            _equipped[def.Slot] = itemId;
            Changed?.Invoke();
            return true;
        }

        public bool Unequip(EquipSlot slot)
        {
            string current = EquippedIn(slot);
            if (current == null || RoomFor(current) < 1) return false;
            _equipped.Remove(slot);
            Add(current, 1);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Restores exact stacks/equipment from a save. Caller validates ids.</summary>
        public void Restore(IEnumerable<ItemStack> stacks, IDictionary<EquipSlot, string> equipped)
        {
            _stacks.Clear();
            foreach (ItemStack stack in stacks) _stacks.Add(new ItemStack(stack.ItemId, stack.Count));
            _equipped.Clear();
            foreach (KeyValuePair<EquipSlot, string> pair in equipped) _equipped[pair.Key] = pair.Value;
            Changed?.Invoke();
        }
    }
}
