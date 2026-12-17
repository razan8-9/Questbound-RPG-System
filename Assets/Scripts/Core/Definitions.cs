using System.Collections.Generic;

namespace Questbound.Core
{
    public enum ItemKind { Consumable, Weapon, Armor, QuestItem }
    public enum EquipSlot { None, Weapon, Armor }
    public enum ObjectiveKind { Collect, Defeat, Interact }
    public enum QuestState { NotStarted, Active, ReadyToTurnIn, Completed }

    /// <summary>
    /// Immutable item definition. All content is data: adding an item means
    /// adding one row to <see cref="GameData.Items"/>, not new code. In a
    /// larger project these rows would live in ScriptableObjects or JSON;
    /// keeping them as plain C# data keeps the core engine-free and testable.
    /// </summary>
    public sealed class ItemDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public ItemKind Kind { get; }
        public int MaxStack { get; }
        public int AttackBonus { get; }
        public int DefenseBonus { get; }
        public int HealAmount { get; }
        public string Description { get; }

        public ItemDefinition(string id, string name, ItemKind kind, int maxStack,
            int attackBonus = 0, int defenseBonus = 0, int healAmount = 0, string description = "")
        {
            Id = id; Name = name; Kind = kind; MaxStack = maxStack;
            AttackBonus = attackBonus; DefenseBonus = defenseBonus;
            HealAmount = healAmount; Description = description;
        }

        public EquipSlot Slot =>
            Kind == ItemKind.Weapon ? EquipSlot.Weapon :
            Kind == ItemKind.Armor ? EquipSlot.Armor : EquipSlot.None;
    }

    public sealed class ObjectiveDefinition
    {
        public ObjectiveKind Kind { get; }
        /// <summary>Item id (Collect), enemy kind (Defeat) or target id (Interact).</summary>
        public string TargetId { get; }
        public int RequiredCount { get; }
        public string Description { get; }

        public ObjectiveDefinition(ObjectiveKind kind, string targetId, int requiredCount, string description)
        {
            Kind = kind; TargetId = targetId; RequiredCount = requiredCount; Description = description;
        }
    }

    public sealed class ItemReward
    {
        public string ItemId { get; }
        public int Count { get; }
        public ItemReward(string itemId, int count) { ItemId = itemId; Count = count; }
    }

    public sealed class QuestDefinition
    {
        public string Id { get; }
        public string Title { get; }
        public string GiverId { get; }
        public string Summary { get; }
        /// <summary>Quest that must be Completed before this one can be accepted (null = none).</summary>
        public string PrerequisiteQuestId { get; }
        public IReadOnlyList<ObjectiveDefinition> Objectives { get; }
        public int RewardXp { get; }
        public int RewardGold { get; }
        public IReadOnlyList<ItemReward> RewardItems { get; }

        public QuestDefinition(string id, string title, string giverId, string summary,
            string prerequisiteQuestId, IReadOnlyList<ObjectiveDefinition> objectives,
            int rewardXp, int rewardGold, IReadOnlyList<ItemReward> rewardItems)
        {
            Id = id; Title = title; GiverId = giverId; Summary = summary;
            PrerequisiteQuestId = prerequisiteQuestId; Objectives = objectives;
            RewardXp = rewardXp; RewardGold = rewardGold; RewardItems = rewardItems;
        }
    }

    public enum DialogueEffectKind { StartQuest, CompleteQuest, GiveItem, TakeItem, GainGold, SetFlag }
    public enum DialogueConditionKind { Always, QuestStateIs, FlagSet, FlagNotSet, HasItem }

    public sealed class DialogueEffect
    {
        public DialogueEffectKind Kind { get; }
        public string TargetId { get; }
        public int Count { get; }
        public DialogueEffect(DialogueEffectKind kind, string targetId, int count = 1)
        { Kind = kind; TargetId = targetId; Count = count; }
    }

    public sealed class DialogueCondition
    {
        public DialogueConditionKind Kind { get; }
        public string TargetId { get; }
        public QuestState RequiredState { get; }
        public int Count { get; }
        /// <summary>Optional second condition that must also hold (logical AND).</summary>
        public DialogueCondition And { get; private set; }

        private DialogueCondition(DialogueConditionKind kind, string targetId, QuestState state, int count)
        { Kind = kind; TargetId = targetId; RequiredState = state; Count = count; }

        public static DialogueCondition Always() =>
            new DialogueCondition(DialogueConditionKind.Always, null, QuestState.NotStarted, 0);
        public static DialogueCondition QuestIs(string questId, QuestState state) =>
            new DialogueCondition(DialogueConditionKind.QuestStateIs, questId, state, 0);
        public static DialogueCondition FlagSet(string flag) =>
            new DialogueCondition(DialogueConditionKind.FlagSet, flag, QuestState.NotStarted, 0);
        public static DialogueCondition FlagNotSet(string flag) =>
            new DialogueCondition(DialogueConditionKind.FlagNotSet, flag, QuestState.NotStarted, 0);
        public static DialogueCondition HasItem(string itemId, int count) =>
            new DialogueCondition(DialogueConditionKind.HasItem, itemId, QuestState.NotStarted, count);
        public static DialogueCondition Both(DialogueCondition first, DialogueCondition second)
        {
            first.And = second;
            return first;
        }
    }

    public sealed class DialogueChoice
    {
        public string Text { get; }
        /// <summary>Next node id, or null to end the conversation.</summary>
        public string NextNodeId { get; }
        public DialogueCondition Condition { get; }
        public IReadOnlyList<DialogueEffect> Effects { get; }

        public DialogueChoice(string text, string nextNodeId,
            DialogueCondition condition = null, IReadOnlyList<DialogueEffect> effects = null)
        {
            Text = text; NextNodeId = nextNodeId;
            Condition = condition ?? DialogueCondition.Always();
            Effects = effects ?? new DialogueEffect[0];
        }
    }

    public sealed class DialogueNode
    {
        public string Id { get; }
        public string Speaker { get; }
        public string Text { get; }
        public IReadOnlyList<DialogueChoice> Choices { get; }

        public DialogueNode(string id, string speaker, string text, IReadOnlyList<DialogueChoice> choices)
        { Id = id; Speaker = speaker; Text = text; Choices = choices; }
    }

    /// <summary>Every item, quest and dialogue tree in the game, as data.</summary>
    public static class GameData
    {
        public static readonly IReadOnlyDictionary<string, ItemDefinition> Items =
            new Dictionary<string, ItemDefinition>
            {
                ["wooden_sword"] = new ItemDefinition("wooden_sword", "Wooden Sword", ItemKind.Weapon, 1, attackBonus: 2, description: "A practice sword. Better than fists."),
                ["iron_sword"] = new ItemDefinition("iron_sword", "Iron Sword", ItemKind.Weapon, 1, attackBonus: 6, description: "Mira's reward for dealing with the wolves."),
                ["oak_shield"] = new ItemDefinition("oak_shield", "Oak Shield", ItemKind.Armor, 1, defenseBonus: 3, description: "Sturdy oak, iron-rimmed."),
                ["health_potion"] = new ItemDefinition("health_potion", "Health Potion", ItemKind.Consumable, 10, healAmount: 35, description: "Restores 35 HP."),
                ["elixir"] = new ItemDefinition("elixir", "Elixir", ItemKind.Consumable, 5, healAmount: 100, description: "Restores 100 HP."),
                ["sunpetal"] = new ItemDefinition("sunpetal", "Sunpetal", ItemKind.QuestItem, 20, description: "A warm, golden flower Mira uses for poultices."),
                ["wolf_pelt"] = new ItemDefinition("wolf_pelt", "Wolf Pelt", ItemKind.QuestItem, 20, description: "Proof the road is safer now."),
                ["moonshard"] = new ItemDefinition("moonshard", "Moonshard", ItemKind.QuestItem, 20, description: "A cold, glowing fragment for the shrine."),
            };

        public static readonly IReadOnlyDictionary<string, QuestDefinition> Quests =
            new Dictionary<string, QuestDefinition>
            {
                ["petal_errand"] = new QuestDefinition(
                    "petal_errand", "Sunpetals for Mira", "mira",
                    "Collect 3 sunpetals from the meadow east of the village.",
                    null,
                    new[] { new ObjectiveDefinition(ObjectiveKind.Collect, "sunpetal", 3, "Collect sunpetals") },
                    rewardXp: 40, rewardGold: 25,
                    new[] { new ItemReward("health_potion", 2) }),
                ["wolf_problem"] = new QuestDefinition(
                    "wolf_problem", "The Wolf Problem", "mira",
                    "Wolves are harrying travellers on the north road. Defeat 3 of them.",
                    "petal_errand",
                    new[] { new ObjectiveDefinition(ObjectiveKind.Defeat, "wolf", 3, "Defeat wolves") },
                    rewardXp: 80, rewardGold: 60,
                    new[] { new ItemReward("iron_sword", 1) }),
                ["shrine_offering"] = new QuestDefinition(
                    "shrine_offering", "Offering at the Shrine", "mira",
                    "Bring 2 moonshards to the old shrine and make the offering.",
                    "wolf_problem",
                    new[]
                    {
                        new ObjectiveDefinition(ObjectiveKind.Collect, "moonshard", 2, "Collect moonshards"),
                        new ObjectiveDefinition(ObjectiveKind.Interact, "shrine", 1, "Make the offering at the shrine"),
                    },
                    rewardXp: 120, rewardGold: 100,
                    new[] { new ItemReward("oak_shield", 1), new ItemReward("elixir", 1) }),
            };

        /// <summary>Dialogue trees keyed by NPC id; each tree maps node id to node.</summary>
        public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, DialogueNode>> Dialogues =
            new Dictionary<string, IReadOnlyDictionary<string, DialogueNode>>
            {
                ["mira"] = BuildMiraDialogue(),
                ["bram"] = BuildBramDialogue(),
            };

        public const string DialogueStartNode = "greeting";

        private static DialogueChoice Choice(string text, string next,
            DialogueCondition condition = null, params DialogueEffect[] effects) =>
            new DialogueChoice(text, next, condition, effects);

        private static IReadOnlyDictionary<string, DialogueNode> BuildMiraDialogue()
        {
            var nodes = new Dictionary<string, DialogueNode>();
            void Add(string id, string text, params DialogueChoice[] choices) =>
                nodes[id] = new DialogueNode(id, "Mira", text, choices);

            Add("greeting", "Oh, good — a traveller with a sword. The village could use a hand, if you're willing.",
                Choice("I brought your sunpetals.", "petal_turnin",
                    DialogueCondition.QuestIs("petal_errand", QuestState.ReadyToTurnIn),
                    new DialogueEffect(DialogueEffectKind.CompleteQuest, "petal_errand")),
                Choice("The wolves are dealt with.", "wolf_turnin",
                    DialogueCondition.QuestIs("wolf_problem", QuestState.ReadyToTurnIn),
                    new DialogueEffect(DialogueEffectKind.CompleteQuest, "wolf_problem")),
                Choice("The offering is made.", "shrine_turnin",
                    DialogueCondition.QuestIs("shrine_offering", QuestState.ReadyToTurnIn),
                    new DialogueEffect(DialogueEffectKind.CompleteQuest, "shrine_offering")),
                Choice("What do you need?", "petal_offer",
                    DialogueCondition.QuestIs("petal_errand", QuestState.NotStarted)),
                Choice("About the sunpetals…", "petal_progress",
                    DialogueCondition.QuestIs("petal_errand", QuestState.Active)),
                Choice("Anything else I can do?", "wolf_offer",
                    DialogueCondition.Both(
                        DialogueCondition.QuestIs("wolf_problem", QuestState.NotStarted),
                        DialogueCondition.QuestIs("petal_errand", QuestState.Completed))),
                Choice("About the wolves…", "wolf_progress",
                    DialogueCondition.QuestIs("wolf_problem", QuestState.Active)),
                Choice("Is there more work?", "shrine_offer",
                    DialogueCondition.Both(
                        DialogueCondition.QuestIs("shrine_offering", QuestState.NotStarted),
                        DialogueCondition.QuestIs("wolf_problem", QuestState.Completed))),
                Choice("About the shrine…", "shrine_progress",
                    DialogueCondition.QuestIs("shrine_offering", QuestState.Active)),
                Choice("Thank you — the village feels safer already.", "all_done",
                    DialogueCondition.QuestIs("shrine_offering", QuestState.Completed)),
                Choice("Tell me about this village.", "lore"),
                Choice("Goodbye.", null));

            Add("petal_offer", "My poultice stock is empty. Sunpetals grow in the meadow east of here — bring me 3 and I'll make it worth your while.",
                Choice("I'll gather them.", null, null,
                    new DialogueEffect(DialogueEffectKind.StartQuest, "petal_errand")),
                Choice("Maybe later.", null));
            Add("petal_progress", "Sunpetals, remember? Golden flowers, east meadow. Three of them.",
                Choice("Right, on my way.", null));
            Add("petal_turnin", "Perfect, still warm from the sun. Take these potions — and my thanks.",
                Choice("Happy to help.", null));

            Add("wolf_offer", "Wolves have taken the north road. Defeat 3 of them and I'll give you my brother's iron sword.",
                Choice("Consider it done.", null, null,
                    new DialogueEffect(DialogueEffectKind.StartQuest, "wolf_problem")),
                Choice("Wolves? No thank you.", null));
            Add("wolf_progress", "The north road, past the pines. Mind their teeth — potions help.",
                Choice("On my way.", null));
            Add("wolf_turnin", "The road is ours again! Here — the iron sword, as promised. Equip it from your bag.",
                Choice("It will serve me well.", null));

            Add("shrine_offer", "One last thing. The old shrine south-east of here wants an offering: 2 moonshards, placed by hand. The shards glow near the stones.",
                Choice("I'll make the offering.", null, null,
                    new DialogueEffect(DialogueEffectKind.StartQuest, "shrine_offering")),
                Choice("That sounds… ritualistic.", "shrine_doubt"));
            Add("shrine_doubt", "It is. Old customs keep old villages standing. Will you do it?",
                Choice("Fine, I'll do it.", null, null,
                    new DialogueEffect(DialogueEffectKind.StartQuest, "shrine_offering")),
                Choice("Not today.", null));
            Add("shrine_progress", "Two moonshards, then touch the shrine stone itself to make the offering.",
                Choice("Understood.", null));
            Add("shrine_turnin", "The shrine glows again. Take this shield and elixir — you've earned both.",
                Choice("Thank you, Mira.", null));

            Add("lore", "Questbound village, three generations old. Bram keeps the stores, I keep everyone patched up, and the shrine keeps… whatever it keeps.",
                Choice("And the wolves?", "lore_wolves"),
                Choice("I should get going.", null));
            Add("lore_wolves", "New this winter. Hungry, bold, and far too close to the road.",
                Choice("I'll keep an eye out.", null));
            Add("all_done", "Rest here as long as you like. You've earned it.",
                Choice("Goodbye, Mira.", null));
            return nodes;
        }

        private static IReadOnlyDictionary<string, DialogueNode> BuildBramDialogue()
        {
            var nodes = new Dictionary<string, DialogueNode>();
            void Add(string id, string text, params DialogueChoice[] choices) =>
                nodes[id] = new DialogueNode(id, "Bram", text, choices);

            Add("greeting", "Bram, keeper of stores. Mind the crates — everything's counted twice.",
                Choice("Could you spare any supplies?", "supplies",
                    DialogueCondition.FlagNotSet("bram_supplies"),
                    new DialogueEffect(DialogueEffectKind.GiveItem, "health_potion", 2),
                    new DialogueEffect(DialogueEffectKind.SetFlag, "bram_supplies")),
                Choice("Thanks again for the potions.", "supplies_done",
                    DialogueCondition.FlagSet("bram_supplies")),
                Choice("What do you sell?", "shop"),
                Choice("Goodbye.", null));
            Add("supplies", "For Mira's helper? Take two potions, on the house. Don't tell the ledger.",
                Choice("You're a good man, Bram.", null));
            Add("supplies_done", "Use them well. The ledger and I have made our peace.",
                Choice("Goodbye.", null));
            Add("shop", "Grain, rope, lamp oil — nothing a sword-swinger needs. Mira pays in better currency anyway.",
                Choice("Fair enough.", null));
            return nodes;
        }
    }
}
