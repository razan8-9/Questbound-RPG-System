using System;
using System.Collections.Generic;

namespace Questbound.Core
{
    /// <summary>
    /// Composition root for the pure-logic RPG systems. The Unity layer (and
    /// the web demo's JavaScript port) talks only to this facade: gameplay
    /// verbs in (collect, defeat, interact, use, equip), events out
    /// (quest/inventory/stats/log). No polling anywhere — the HUD subscribes.
    /// </summary>
    public sealed class RpgGame
    {
        public const int SaveVersion = 1;
        public const int WolfXpReward = 12;
        public const int WolfGoldReward = 6;

        public CharacterStats Stats { get; private set; }
        public Inventory Inventory { get; private set; }
        public QuestSystem Quests { get; private set; }
        public DialogueSystem Dialogue { get; private set; }
        public int Gold { get; private set; }

        private readonly HashSet<string> _flags = new HashSet<string>();
        private readonly HashSet<string> _collectedNodes = new HashSet<string>();

        public IReadOnlyCollection<string> Flags => _flags;
        public IReadOnlyCollection<string> CollectedNodes => _collectedNodes;

        /// <summary>Player world position, persisted in the save (set by the view layer).</summary>
        public double PlayerX { get; set; }
        public double PlayerY { get; set; }

        public event Action<string> Log;
        public event Action StatsChanged;
        public event Action<int> LevelUp;

        public RpgGame()
        {
            Stats = new CharacterStats();
            Inventory = new Inventory();
            Quests = new QuestSystem();
            Dialogue = new DialogueSystem(this);
            Gold = 10;
            Inventory.Add("wooden_sword", 1);
            Inventory.Equip("wooden_sword");
            Inventory.Add("health_potion", 2);
            WireInventorySync();
        }

        private void WireInventorySync()
        {
            // Keep collect objectives honest if quest items leave the bag.
            Inventory.Changed += () =>
            {
                foreach (ItemDefinition def in GameData.Items.Values)
                    if (def.Kind == ItemKind.QuestItem)
                        Quests.SyncCollectObjective(def.Id, Inventory.CountOf(def.Id));
            };
        }

        public int AttackPower => Stats.Attack(Inventory.EquipmentAttackBonus);
        public int DefensePower => Stats.Defense(Inventory.EquipmentDefenseBonus);

        // ---- flags / world nodes -------------------------------------------------

        public bool HasFlag(string flag) => _flags.Contains(flag);
        public void SetFlag(string flag) => _flags.Add(flag);
        public bool IsNodeCollected(string nodeId) => _collectedNodes.Contains(nodeId);

        // ---- quests --------------------------------------------------------------

        public bool AcceptQuest(string questId)
        {
            if (!Quests.Accept(questId, Inventory.CountOf)) return false;
            Log?.Invoke("Quest accepted: " + GameData.Quests[questId].Title);
            return true;
        }

        /// <summary>
        /// Turns in a ReadyToTurnIn quest: consumes collect-objective items,
        /// then grants XP, gold and item rewards. Fails cleanly (quest stays
        /// ready) if the bag cannot hold the rewards.
        /// </summary>
        public bool TurnInQuest(string questId)
        {
            if (!Quests.IsReadyToTurnIn(questId)) return false;
            QuestDefinition def = GameData.Quests[questId];

            // Simulate: consuming quest items frees slots before rewards land.
            var simulation = new Inventory(Inventory.Capacity);
            simulation.Restore(Inventory.Stacks, EquippedSnapshot());
            foreach (ObjectiveDefinition objective in def.Objectives)
                if (objective.Kind == ObjectiveKind.Collect)
                    simulation.Remove(objective.TargetId, objective.RequiredCount);
            foreach (ItemReward reward in def.RewardItems)
                if (simulation.Add(reward.ItemId, reward.Count) < reward.Count)
                {
                    Log?.Invoke("Your bag is full — make room for the reward first.");
                    return false;
                }

            // Complete first: removing quest items would otherwise sync the
            // collect objective down and demote the quest out of ReadyToTurnIn.
            Quests.Complete(questId);
            foreach (ObjectiveDefinition objective in def.Objectives)
                if (objective.Kind == ObjectiveKind.Collect)
                    Inventory.Remove(objective.TargetId, objective.RequiredCount);
            GainGold(def.RewardGold);
            foreach (ItemReward reward in def.RewardItems)
            {
                Inventory.Add(reward.ItemId, reward.Count);
                Log?.Invoke("Received " + GameData.Items[reward.ItemId].Name + " x" + reward.Count);
            }
            Log?.Invoke("Quest complete: " + def.Title + " (+" + def.RewardXp + " XP, +" + def.RewardGold + " gold)");
            GainXp(def.RewardXp);
            return true;
        }

        // ---- gameplay verbs --------------------------------------------------------

        /// <summary>Picks up a world item node (petal, moonshard…). Node ids persist in the save.</summary>
        public bool CollectFromNode(string nodeId, string itemId, int count = 1)
        {
            if (_collectedNodes.Contains(nodeId)) return false;
            if (Inventory.Add(itemId, count) < count)
            {
                Log?.Invoke("Your bag is full.");
                return false;
            }
            _collectedNodes.Add(nodeId);
            Log?.Invoke("Collected " + GameData.Items[itemId].Name + (count > 1 ? " x" + count : ""));
            // No ReportEvent here: the inventory-change sync already updated
            // collect objectives from the real bag count (single source of truth).
            return true;
        }

        public int GiveItem(string itemId, int count)
        {
            int added = Inventory.Add(itemId, count);
            if (added > 0)
                Log?.Invoke("Received " + GameData.Items[itemId].Name + " x" + added);
            // Collect objectives update via the inventory-change sync.
            return added;
        }

        /// <summary>Enemy defeated: XP, gold, loot and quest progress in one place.</summary>
        public void DefeatEnemy(string enemyKind)
        {
            if (enemyKind == "wolf")
            {
                GainGold(WolfGoldReward);
                if (Inventory.Add("wolf_pelt", 1) > 0) Log?.Invoke("Looted Wolf Pelt");
                Log?.Invoke("Wolf defeated (+" + WolfXpReward + " XP, +" + WolfGoldReward + " gold)");
                GainXp(WolfXpReward);
            }
            Quests.ReportEvent(ObjectiveKind.Defeat, enemyKind, 1);
        }

        public void InteractWith(string targetId)
        {
            Quests.ReportEvent(ObjectiveKind.Interact, targetId, 1);
            if (targetId == "shrine") Log?.Invoke("The shrine stone hums softly.");
        }

        // ---- items / stats -----------------------------------------------------------

        /// <summary>Uses a consumable. Refuses to waste a potion at full health.</summary>
        public bool UseItem(string itemId)
        {
            ItemDefinition def = GameData.Items[itemId];
            if (def.Kind != ItemKind.Consumable || Inventory.CountOf(itemId) < 1) return false;
            if (Stats.Hp >= Stats.MaxHp)
            {
                Log?.Invoke("Already at full health.");
                return false;
            }
            Inventory.Remove(itemId, 1);
            int healed = Stats.Heal(def.HealAmount);
            Log?.Invoke("Used " + def.Name + " (+" + healed + " HP)");
            StatsChanged?.Invoke();
            return true;
        }

        public bool EquipItem(string itemId)
        {
            if (!Inventory.Equip(itemId)) return false;
            Log?.Invoke("Equipped " + GameData.Items[itemId].Name);
            StatsChanged?.Invoke();
            return true;
        }

        public bool UnequipSlot(EquipSlot slot)
        {
            if (!Inventory.Unequip(slot)) return false;
            StatsChanged?.Invoke();
            return true;
        }

        /// <summary>Enemy hits the player. Returns damage dealt after defense.</summary>
        public int TakeHit(int rawAttack)
        {
            int dealt = Stats.TakeDamage(rawAttack, Inventory.EquipmentDefenseBonus);
            StatsChanged?.Invoke();
            if (Stats.IsDead) Log?.Invoke("You have fallen…");
            return dealt;
        }

        public void GainGold(int amount)
        {
            Gold = Math.Max(0, Gold + amount);
            StatsChanged?.Invoke();
        }

        public bool SpendGold(int amount)
        {
            if (amount < 0 || Gold < amount) return false;
            Gold -= amount;
            StatsChanged?.Invoke();
            return true;
        }

        public void GainXp(int amount)
        {
            int gained = Stats.GainXp(amount);
            StatsChanged?.Invoke();
            if (gained > 0)
            {
                Log?.Invoke("Level up! You are now level " + Stats.Level + ".");
                LevelUp?.Invoke(Stats.Level);
            }
        }

        // ---- save / load ---------------------------------------------------------------

        private Dictionary<EquipSlot, string> EquippedSnapshot()
        {
            var snapshot = new Dictionary<EquipSlot, string>();
            foreach (EquipSlot slot in new[] { EquipSlot.Weapon, EquipSlot.Armor })
            {
                string id = Inventory.EquippedIn(slot);
                if (id != null) snapshot[slot] = id;
            }
            return snapshot;
        }

        /// <summary>
        /// Serializes the full game state to JSON. Field order is fixed, so
        /// Save → Load → Save produces the identical string (tested).
        /// </summary>
        public string SaveToJson()
        {
            var root = new JsonObject();
            root.Set("version", new JsonNumber(SaveVersion));
            root.Set("gold", new JsonNumber(Gold));
            root.Set("xp", new JsonNumber(Stats.Xp));
            root.Set("hp", new JsonNumber(Stats.Hp));
            root.Set("playerX", new JsonNumber(Math.Round(PlayerX, 3)));
            root.Set("playerY", new JsonNumber(Math.Round(PlayerY, 3)));

            var stacks = new JsonArray();
            foreach (ItemStack stack in Inventory.Stacks)
                stacks.Add(new JsonObject()
                    .Set("item", new JsonString(stack.ItemId))
                    .Set("count", new JsonNumber(stack.Count)));
            root.Set("inventory", stacks);

            var equipped = new JsonObject();
            equipped.Set("weapon", EquippedJson(EquipSlot.Weapon));
            equipped.Set("armor", EquippedJson(EquipSlot.Armor));
            root.Set("equipped", equipped);

            var quests = new JsonArray();
            foreach (string questId in SortedQuestIds())
            {
                QuestProgress progress = Quests.Get(questId);
                var counts = new JsonArray();
                foreach (int count in progress.ObjectiveCounts) counts.Add(new JsonNumber(count));
                quests.Add(new JsonObject()
                    .Set("id", new JsonString(questId))
                    .Set("state", new JsonString(progress.State.ToString()))
                    .Set("progress", counts));
            }
            root.Set("quests", quests);
            root.Set("flags", SortedStringArray(_flags));
            root.Set("collectedNodes", SortedStringArray(_collectedNodes));
            return root.Serialize();
        }

        private JsonValue EquippedJson(EquipSlot slot)
        {
            string id = Inventory.EquippedIn(slot);
            return id == null ? (JsonValue)JsonNull.Instance : new JsonString(id);
        }

        private static List<string> SortedQuestIds()
        {
            var ids = new List<string>(GameData.Quests.Keys);
            ids.Sort(StringComparer.Ordinal);
            return ids;
        }

        private static JsonArray SortedStringArray(IEnumerable<string> values)
        {
            var sorted = new List<string>(values);
            sorted.Sort(StringComparer.Ordinal);
            var array = new JsonArray();
            foreach (string value in sorted) array.Add(new JsonString(value));
            return array;
        }

        /// <summary>
        /// Restores a save produced by <see cref="SaveToJson"/>. Unknown item /
        /// quest ids are ignored so older saves survive content changes.
        /// Throws FormatException on malformed JSON or a newer save version.
        /// </summary>
        public void LoadFromJson(string json)
        {
            if (!(JsonParser.Parse(json) is JsonObject root))
                throw new FormatException("Save data is not a JSON object");
            int version = root.GetInt("version", 0);
            if (version > SaveVersion)
                throw new FormatException("Save version " + version + " is newer than supported " + SaveVersion);

            Gold = Math.Max(0, root.GetInt("gold", 0));
            Stats.Restore(root.GetInt("xp", 0), root.GetInt("hp", CharacterStats.BaseMaxHp));
            PlayerX = root.GetDouble("playerX", 0);
            PlayerY = root.GetDouble("playerY", 0);

            var stacks = new List<ItemStack>();
            foreach (JsonValue entry in root.GetArray("inventory").Items)
            {
                if (!(entry is JsonObject stackObj)) continue;
                string itemId = stackObj.GetString("item");
                int count = stackObj.GetInt("count", 0);
                if (itemId != null && GameData.Items.ContainsKey(itemId) && count > 0)
                    stacks.Add(new ItemStack(itemId, Math.Min(count, GameData.Items[itemId].MaxStack)));
            }
            var equipped = new Dictionary<EquipSlot, string>();
            JsonObject equippedObj = root.GetObject("equipped");
            AddEquipped(equipped, EquipSlot.Weapon, equippedObj.GetString("weapon"));
            AddEquipped(equipped, EquipSlot.Armor, equippedObj.GetString("armor"));
            Inventory.Restore(stacks, equipped);

            foreach (JsonValue entry in root.GetArray("quests").Items)
            {
                if (!(entry is JsonObject questObj)) continue;
                string questId = questObj.GetString("id");
                if (questId == null || !GameData.Quests.ContainsKey(questId)) continue;
                if (!Enum.TryParse(questObj.GetString("state", "NotStarted"), out QuestState state))
                    state = QuestState.NotStarted;
                var counts = new List<int>();
                foreach (JsonValue count in questObj.GetArray("progress").Items)
                    counts.Add(count is JsonNumber n ? (int)n.Value : 0);
                Quests.Restore(questId, state, counts.ToArray());
            }

            _flags.Clear();
            foreach (JsonValue flag in root.GetArray("flags").Items)
                if (flag is JsonString s) _flags.Add(s.Value);
            _collectedNodes.Clear();
            foreach (JsonValue node in root.GetArray("collectedNodes").Items)
                if (node is JsonString s) _collectedNodes.Add(s.Value);

            StatsChanged?.Invoke();
            Log?.Invoke("Game loaded.");
        }

        private static void AddEquipped(Dictionary<EquipSlot, string> equipped, EquipSlot slot, string itemId)
        {
            if (itemId != null && GameData.Items.TryGetValue(itemId, out ItemDefinition def) && def.Slot == slot)
                equipped[slot] = itemId;
        }
    }
}
