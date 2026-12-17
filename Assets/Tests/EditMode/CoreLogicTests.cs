using System;
using System.Collections.Generic;
using NUnit.Framework;
using Questbound.Core;

namespace Questbound.Tests
{
    /// <summary>
    /// EditMode tests for the pure-logic core. They mirror the headless
    /// checks run against the web demo's JavaScript port of the same rules.
    /// </summary>
    public class CoreLogicTests
    {
        private static RpgGame GameWithPetalsCollected()
        {
            var game = new RpgGame();
            Assert.IsTrue(game.AcceptQuest("petal_errand"));
            game.CollectFromNode("petal_0", "sunpetal");
            game.CollectFromNode("petal_1", "sunpetal");
            game.CollectFromNode("petal_2", "sunpetal");
            return game;
        }

        // ---- quests ---------------------------------------------------------------

        [Test]
        public void Quest_FullStateMachine_PetalErrand()
        {
            var game = new RpgGame();
            Assert.AreEqual(QuestState.NotStarted, game.Quests.StateOf("petal_errand"));
            Assert.IsTrue(game.AcceptQuest("petal_errand"));
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("petal_errand"));
            Assert.IsFalse(game.AcceptQuest("petal_errand"), "cannot accept twice");
            Assert.IsFalse(game.TurnInQuest("petal_errand"), "not ready yet");

            game.CollectFromNode("petal_0", "sunpetal");
            game.CollectFromNode("petal_1", "sunpetal");
            Assert.AreEqual(2, game.Quests.Get("petal_errand").ObjectiveCounts[0]);
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("petal_errand"));

            game.CollectFromNode("petal_2", "sunpetal");
            Assert.AreEqual(QuestState.ReadyToTurnIn, game.Quests.StateOf("petal_errand"));

            int potionsBefore = game.Inventory.CountOf("health_potion");
            Assert.IsTrue(game.TurnInQuest("petal_errand"));
            Assert.AreEqual(QuestState.Completed, game.Quests.StateOf("petal_errand"));
            Assert.AreEqual(0, game.Inventory.CountOf("sunpetal"), "quest items consumed");
            Assert.AreEqual(potionsBefore + 2, game.Inventory.CountOf("health_potion"));
            Assert.AreEqual(40, game.Stats.Xp);
            Assert.AreEqual(35, game.Gold); // 10 starting + 25 reward
        }

        [Test]
        public void Quest_PrerequisitesGateAcceptance()
        {
            var game = new RpgGame();
            Assert.IsFalse(game.Quests.CanAccept("wolf_problem"));
            Assert.IsFalse(game.AcceptQuest("wolf_problem"));
            Assert.IsFalse(game.AcceptQuest("shrine_offering"));

            game = GameWithPetalsCollected();
            Assert.IsTrue(game.TurnInQuest("petal_errand"));
            Assert.IsTrue(game.Quests.CanAccept("wolf_problem"));
            Assert.IsFalse(game.Quests.CanAccept("shrine_offering"), "still gated by wolves");
        }

        [Test]
        public void Quest_CollectObjectiveCountsItemsAlreadyInBag()
        {
            var game = new RpgGame();
            game.CollectFromNode("petal_0", "sunpetal");
            game.CollectFromNode("petal_1", "sunpetal");
            Assert.IsTrue(game.AcceptQuest("petal_errand"));
            Assert.AreEqual(2, game.Quests.Get("petal_errand").ObjectiveCounts[0]);
            game.CollectFromNode("petal_2", "sunpetal");
            Assert.AreEqual(QuestState.ReadyToTurnIn, game.Quests.StateOf("petal_errand"));
        }

        [Test]
        public void Quest_LosingQuestItemsDemotesReadyToTurnIn()
        {
            RpgGame game = GameWithPetalsCollected();
            Assert.AreEqual(QuestState.ReadyToTurnIn, game.Quests.StateOf("petal_errand"));
            Assert.IsTrue(game.Inventory.Remove("sunpetal", 1));
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("petal_errand"));
            Assert.AreEqual(2, game.Quests.Get("petal_errand").ObjectiveCounts[0]);
        }

        [Test]
        public void Quest_DefeatAndInteractObjectives()
        {
            RpgGame game = GameWithPetalsCollected();
            game.TurnInQuest("petal_errand");
            Assert.IsTrue(game.AcceptQuest("wolf_problem"));
            game.DefeatEnemy("wolf");
            game.DefeatEnemy("wolf");
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("wolf_problem"));
            game.DefeatEnemy("wolf");
            Assert.AreEqual(QuestState.ReadyToTurnIn, game.Quests.StateOf("wolf_problem"));
            Assert.AreEqual(3, game.Inventory.CountOf("wolf_pelt"), "loot collected");
            Assert.IsTrue(game.TurnInQuest("wolf_problem"));
            Assert.AreEqual(1, game.Inventory.CountOf("iron_sword"));

            Assert.IsTrue(game.AcceptQuest("shrine_offering"));
            game.CollectFromNode("moonshard_0", "moonshard");
            game.CollectFromNode("moonshard_1", "moonshard");
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("shrine_offering"),
                "shrine interaction still outstanding");
            game.InteractWith("shrine");
            Assert.AreEqual(QuestState.ReadyToTurnIn, game.Quests.StateOf("shrine_offering"));
            Assert.IsTrue(game.TurnInQuest("shrine_offering"));
            Assert.AreEqual(1, game.Inventory.CountOf("oak_shield"));
            Assert.AreEqual(1, game.Inventory.CountOf("elixir"));
        }

        [Test]
        public void Quest_EventsFireOnTransitionsAndProgress()
        {
            var game = new RpgGame();
            var states = new List<QuestState>();
            var progress = new List<int>();
            game.Quests.QuestStateChanged += (id, state) => { if (id == "petal_errand") states.Add(state); };
            game.Quests.ObjectiveProgressed += (id, index, current, required) => progress.Add(current);

            game.AcceptQuest("petal_errand");
            game.CollectFromNode("petal_0", "sunpetal");
            game.CollectFromNode("petal_1", "sunpetal");
            game.CollectFromNode("petal_2", "sunpetal");
            game.TurnInQuest("petal_errand");

            Assert.AreEqual(
                new[] { QuestState.Active, QuestState.ReadyToTurnIn, QuestState.Completed }, states);
            Assert.AreEqual(new[] { 1, 2, 3 }, progress);
        }

        // ---- inventory ---------------------------------------------------------------

        [Test]
        public void Inventory_StacksUpToMaxStackThenUsesNewSlot()
        {
            var inventory = new Inventory(capacity: 3);
            Assert.AreEqual(12, inventory.Add("health_potion", 12)); // max stack 10
            Assert.AreEqual(2, inventory.Stacks.Count);
            Assert.AreEqual(10, inventory.Stacks[0].Count);
            Assert.AreEqual(2, inventory.Stacks[1].Count);
            Assert.AreEqual(12, inventory.CountOf("health_potion"));
        }

        [Test]
        public void Inventory_CapacityLimitsAddsAndReportsPartial()
        {
            var inventory = new Inventory(capacity: 1);
            Assert.AreEqual(10, inventory.Add("health_potion", 15), "one slot holds one stack");
            Assert.AreEqual(0, inventory.Add("sunpetal", 1), "no free slot");
            Assert.AreEqual(0, inventory.RoomFor("sunpetal"));
        }

        [Test]
        public void Inventory_RemoveIsAllOrNothing()
        {
            var inventory = new Inventory();
            inventory.Add("sunpetal", 2);
            Assert.IsFalse(inventory.Remove("sunpetal", 3));
            Assert.AreEqual(2, inventory.CountOf("sunpetal"), "nothing removed on failure");
            Assert.IsTrue(inventory.Remove("sunpetal", 2));
            Assert.AreEqual(0, inventory.Stacks.Count, "empty stack removed");
        }

        [Test]
        public void Inventory_EquipSwapAndUnequip()
        {
            var game = new RpgGame();
            Assert.AreEqual("wooden_sword", game.Inventory.EquippedIn(EquipSlot.Weapon));
            Assert.AreEqual(7, game.AttackPower); // 5 base + 2 wooden sword

            game.GiveItem("iron_sword", 1);
            Assert.IsTrue(game.EquipItem("iron_sword"));
            Assert.AreEqual("iron_sword", game.Inventory.EquippedIn(EquipSlot.Weapon));
            Assert.AreEqual(1, game.Inventory.CountOf("wooden_sword"), "old weapon back in bag");
            Assert.AreEqual(11, game.AttackPower); // 5 + 6

            Assert.IsFalse(game.EquipItem("health_potion"), "consumables cannot equip");
            Assert.IsTrue(game.UnequipSlot(EquipSlot.Weapon));
            Assert.IsNull(game.Inventory.EquippedIn(EquipSlot.Weapon));
            Assert.AreEqual(5, game.AttackPower);
        }

        [Test]
        public void Inventory_UseConsumableHealsAndIsNotWastedAtFullHealth()
        {
            var game = new RpgGame();
            Assert.IsFalse(game.UseItem("health_potion"), "full health: refuse");
            Assert.AreEqual(2, game.Inventory.CountOf("health_potion"));

            game.TakeHit(50); // 50 - 1 defense = 49 damage
            Assert.AreEqual(11, game.Stats.Hp);
            Assert.IsTrue(game.UseItem("health_potion"));
            Assert.AreEqual(46, game.Stats.Hp); // +35
            Assert.AreEqual(1, game.Inventory.CountOf("health_potion"));
            Assert.IsFalse(game.UseItem("sunpetal"), "quest items are not consumable");
        }

        // ---- stats ----------------------------------------------------------------------

        [Test]
        public void Stats_LevelCurveAndLevelUpHeal()
        {
            Assert.AreEqual(0, CharacterStats.XpForLevel(1));
            Assert.AreEqual(50, CharacterStats.XpForLevel(2));
            Assert.AreEqual(150, CharacterStats.XpForLevel(3));
            Assert.AreEqual(300, CharacterStats.XpForLevel(4));

            var stats = new CharacterStats();
            stats.TakeDamage(30, 0);
            Assert.AreEqual(1, stats.GainXp(50), "one level gained");
            Assert.AreEqual(2, stats.Level);
            Assert.AreEqual(stats.MaxHp, stats.Hp, "level up fully heals");
            Assert.AreEqual(72, stats.MaxHp);
            Assert.AreEqual(2, stats.GainXp(250), "multi-level jump");
            Assert.AreEqual(4, stats.Level);
        }

        [Test]
        public void Stats_DamageHasMinimumOfOneAfterDefense()
        {
            var stats = new CharacterStats();
            Assert.AreEqual(1, stats.TakeDamage(1, equipmentDefenseBonus: 100));
            Assert.AreEqual(59, stats.Hp);
        }

        // ---- dialogue ---------------------------------------------------------------------

        [Test]
        public void Dialogue_BranchingChoicesDriveQuests()
        {
            var game = new RpgGame();
            DialogueNode node = game.Dialogue.Start("mira");
            Assert.AreEqual("greeting", node.Id);
            // Wolf/shrine offers are hidden until prerequisites complete.
            foreach (DialogueChoice choice in game.Dialogue.AvailableChoices)
                Assert.AreNotEqual("wolf_offer", choice.NextNodeId);

            ChooseText(game, "What do you need?");
            Assert.AreEqual("petal_offer", game.Dialogue.CurrentNode.Id);
            ChooseText(game, "I'll gather them.");
            Assert.IsFalse(game.Dialogue.IsActive, "choice with no next node ends dialogue");
            Assert.AreEqual(QuestState.Active, game.Quests.StateOf("petal_errand"));
        }

        [Test]
        public void Dialogue_TurnInChoiceAppearsOnlyWhenReady()
        {
            RpgGame game = GameWithPetalsCollected();
            game.Dialogue.Start("mira");
            ChooseText(game, "I brought your sunpetals.");
            Assert.AreEqual("petal_turnin", game.Dialogue.CurrentNode.Id);
            Assert.AreEqual(QuestState.Completed, game.Quests.StateOf("petal_errand"));
            Assert.AreEqual(2, game.Inventory.CountOf("health_potion") - 2, "reward granted");
        }

        [Test]
        public void Dialogue_LoreBranchAndFlagGatedSupplies()
        {
            var game = new RpgGame();
            game.Dialogue.Start("mira");
            ChooseText(game, "Tell me about this village.");
            Assert.AreEqual("lore", game.Dialogue.CurrentNode.Id);
            ChooseText(game, "And the wolves?");
            Assert.AreEqual("lore_wolves", game.Dialogue.CurrentNode.Id);
            ChooseText(game, "I'll keep an eye out.");
            Assert.IsFalse(game.Dialogue.IsActive);

            int potions = game.Inventory.CountOf("health_potion");
            game.Dialogue.Start("bram");
            ChooseText(game, "Could you spare any supplies?");
            Assert.AreEqual(potions + 2, game.Inventory.CountOf("health_potion"));
            ChooseText(game, "You're a good man, Bram.");
            game.Dialogue.Start("bram");
            foreach (DialogueChoice choice in game.Dialogue.AvailableChoices)
                Assert.AreNotEqual("supplies", choice.NextNodeId, "one-time gift stays given");
        }

        private static void ChooseText(RpgGame game, string text)
        {
            IReadOnlyList<DialogueChoice> choices = game.Dialogue.AvailableChoices;
            for (int i = 0; i < choices.Count; i++)
                if (choices[i].Text == text) { game.Dialogue.Choose(i); return; }
            Assert.Fail("Choice not available: " + text);
        }

        // ---- save / load --------------------------------------------------------------------

        [Test]
        public void SaveLoad_RoundTripIsByteForByteStable()
        {
            RpgGame game = GameWithPetalsCollected();
            game.TurnInQuest("petal_errand");
            game.AcceptQuest("wolf_problem");
            game.DefeatEnemy("wolf");
            game.TakeHit(20);
            game.SetFlag("bram_supplies");
            game.PlayerX = 3.25;
            game.PlayerY = -4.5;

            string saved = game.SaveToJson();
            var restored = new RpgGame();
            restored.LoadFromJson(saved);

            Assert.AreEqual(saved, restored.SaveToJson(), "save → load → save is identical");
            Assert.AreEqual(game.Gold, restored.Gold);
            Assert.AreEqual(game.Stats.Xp, restored.Stats.Xp);
            Assert.AreEqual(game.Stats.Hp, restored.Stats.Hp);
            Assert.AreEqual(QuestState.Completed, restored.Quests.StateOf("petal_errand"));
            Assert.AreEqual(QuestState.Active, restored.Quests.StateOf("wolf_problem"));
            Assert.AreEqual(1, restored.Quests.Get("wolf_problem").ObjectiveCounts[0]);
            Assert.AreEqual("wooden_sword", restored.Inventory.EquippedIn(EquipSlot.Weapon));
            Assert.IsTrue(restored.HasFlag("bram_supplies"));
            Assert.IsTrue(restored.IsNodeCollected("petal_0"));
            Assert.AreEqual(3.25, restored.PlayerX, 0.001);
        }

        [Test]
        public void SaveLoad_RejectsMalformedAndFutureSaves()
        {
            var game = new RpgGame();
            Assert.Throws<FormatException>(() => game.LoadFromJson("{not json"));
            Assert.Throws<FormatException>(() => game.LoadFromJson("{\"version\":99}"));
        }

        [Test]
        public void Json_ParserHandlesEscapesAndNesting()
        {
            JsonValue parsed = JsonParser.Parse(
                "{\"a\":[1,2.5,true,null,\"x\\n\\\"y\\\"\"],\"b\":{\"c\":\"\\u0041\"}}");
            var root = (JsonObject)parsed;
            Assert.AreEqual(5, root.GetArray("a").Items.Count);
            Assert.AreEqual("A", root.GetObject("b").GetString("c"));
            Assert.AreEqual("{\"a\":[1,2.5,true,null,\"x\\n\\\"y\\\"\"] ,\"b\":{\"c\":\"A\"}}"
                .Replace(" ", ""), root.Serialize());
        }
    }
}
