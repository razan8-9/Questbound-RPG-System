using System;
using System.Collections.Generic;

namespace Questbound.Core
{
    /// <summary>
    /// Branching dialogue runner. Trees are pure data (see GameData.Dialogues);
    /// this class filters choices by their conditions against live game state
    /// and applies choice effects (start/complete quest, give/take item, gold,
    /// flags) through the <see cref="RpgGame"/> facade. The UI only renders
    /// <see cref="CurrentNode"/> and <see cref="AvailableChoices"/>.
    /// </summary>
    public sealed class DialogueSystem
    {
        private readonly RpgGame _game;
        private IReadOnlyDictionary<string, DialogueNode> _tree;

        public string NpcId { get; private set; }
        public DialogueNode CurrentNode { get; private set; }
        public bool IsActive => CurrentNode != null;

        public event Action<DialogueNode> NodeChanged;
        public event Action DialogueEnded;

        public DialogueSystem(RpgGame game) { _game = game; }

        public DialogueNode Start(string npcId)
        {
            _tree = GameData.Dialogues[npcId];
            NpcId = npcId;
            CurrentNode = _tree[GameData.DialogueStartNode];
            NodeChanged?.Invoke(CurrentNode);
            return CurrentNode;
        }

        public IReadOnlyList<DialogueChoice> AvailableChoices
        {
            get
            {
                var available = new List<DialogueChoice>();
                if (CurrentNode == null) return available;
                foreach (DialogueChoice choice in CurrentNode.Choices)
                    if (ConditionHolds(choice.Condition)) available.Add(choice);
                return available;
            }
        }

        public bool ConditionHolds(DialogueCondition condition)
        {
            bool holds;
            switch (condition.Kind)
            {
                case DialogueConditionKind.Always: holds = true; break;
                case DialogueConditionKind.QuestStateIs:
                    holds = _game.Quests.StateOf(condition.TargetId) == condition.RequiredState; break;
                case DialogueConditionKind.FlagSet: holds = _game.HasFlag(condition.TargetId); break;
                case DialogueConditionKind.FlagNotSet: holds = !_game.HasFlag(condition.TargetId); break;
                case DialogueConditionKind.HasItem:
                    holds = _game.Inventory.CountOf(condition.TargetId) >= condition.Count; break;
                default: holds = false; break;
            }
            return holds && (condition.And == null || ConditionHolds(condition.And));
        }

        /// <summary>
        /// Picks an available choice by index, applies its effects in order and
        /// moves to the next node. Returns the new node, or null when the
        /// conversation ends.
        /// </summary>
        public DialogueNode Choose(int availableChoiceIndex)
        {
            IReadOnlyList<DialogueChoice> choices = AvailableChoices;
            if (availableChoiceIndex < 0 || availableChoiceIndex >= choices.Count)
                throw new ArgumentOutOfRangeException(nameof(availableChoiceIndex));
            DialogueChoice choice = choices[availableChoiceIndex];

            foreach (DialogueEffect effect in choice.Effects) ApplyEffect(effect);

            if (choice.NextNodeId == null)
            {
                CurrentNode = null;
                NpcId = null;
                DialogueEnded?.Invoke();
                return null;
            }
            CurrentNode = _tree[choice.NextNodeId];
            NodeChanged?.Invoke(CurrentNode);
            return CurrentNode;
        }

        /// <summary>Ends the conversation without choosing (e.g. player walks away).</summary>
        public void Close()
        {
            if (!IsActive) return;
            CurrentNode = null;
            NpcId = null;
            DialogueEnded?.Invoke();
        }

        private void ApplyEffect(DialogueEffect effect)
        {
            switch (effect.Kind)
            {
                case DialogueEffectKind.StartQuest: _game.AcceptQuest(effect.TargetId); break;
                case DialogueEffectKind.CompleteQuest: _game.TurnInQuest(effect.TargetId); break;
                case DialogueEffectKind.GiveItem: _game.GiveItem(effect.TargetId, effect.Count); break;
                case DialogueEffectKind.TakeItem: _game.Inventory.Remove(effect.TargetId, effect.Count); break;
                case DialogueEffectKind.GainGold: _game.GainGold(effect.Count); break;
                case DialogueEffectKind.SetFlag: _game.SetFlag(effect.TargetId); break;
            }
        }
    }
}
