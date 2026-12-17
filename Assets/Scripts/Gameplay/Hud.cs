using System;
using System.Collections.Generic;
using Questbound.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Questbound.Gameplay
{
    /// <summary>
    /// Code-built uGUI HUD. It is purely event-driven: <see cref="Bind"/>
    /// subscribes to the core systems' events (stats, inventory, quests,
    /// dialogue, log) and each handler re-renders only its own panel.
    /// Nothing here polls game state per frame.
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        public Action OnSave;
        public Action OnLoad;
        public Action OnNewGame;
        public Action<string> OnUseItem;
        public Action<string> OnEquipItem;
        public Action<EquipSlot> OnUnequipSlot;
        public Action<int> OnDialogueChoice;

        private RpgGame _game;
        private Font _font;
        private Text _statsText;
        private Image _hpFill;
        private Text _questText;
        private Text _logText;
        private Text _promptText;
        private Transform _inventoryPanel;
        private GameObject _dialoguePanel;
        private Text _dialogueSpeaker;
        private Text _dialogueText;
        private Transform _dialogueChoices;
        private readonly List<string> _logLines = new List<string>();

        private void Awake()
        {
            _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvasObject = new GameObject("Canvas");
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            canvasObject.AddComponent<GraphicRaycaster>();
            Transform root = canvasObject.transform;

            // Stats, top-left, with an HP bar.
            Panel(root, new Vector2(0, 1), new Vector2(16, -16), new Vector2(330, 118));
            _statsText = MakeText(root, "", 20, TextAnchor.UpperLeft);
            Place(_statsText.rectTransform, new Vector2(0, 1), new Vector2(28, -24), new Vector2(310, 78));
            var hpBack = Panel(root, new Vector2(0, 1), new Vector2(28, -106), new Vector2(300, 16),
                new Color(0.25f, 0.1f, 0.1f, 0.9f));
            _hpFill = Panel(hpBack.transform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(300, 16),
                new Color(0.75f, 0.22f, 0.22f, 1f)).GetComponent<Image>();
            _hpFill.rectTransform.pivot = new Vector2(0, 0.5f);

            // Quest tracker, top-right.
            Panel(root, new Vector2(1, 1), new Vector2(-16, -16), new Vector2(350, 170));
            _questText = MakeText(root, "", 19, TextAnchor.UpperLeft);
            Place(_questText.rectTransform, new Vector2(1, 1), new Vector2(-28, -24), new Vector2(330, 156));

            // Save / load / new game, top-centre.
            MakeButton(root, "Save", new Vector2(0.5f, 1), new Vector2(-170, -16), new Vector2(100, 44),
                () => OnSave?.Invoke());
            MakeButton(root, "Load", new Vector2(0.5f, 1), new Vector2(-60, -16), new Vector2(100, 44),
                () => OnLoad?.Invoke());
            MakeButton(root, "New Game", new Vector2(0.5f, 1), new Vector2(50, -16), new Vector2(130, 44),
                () => OnNewGame?.Invoke());

            // Inventory panel, right side; buttons rebuilt on Inventory.Changed.
            Panel(root, new Vector2(1, 0), new Vector2(-16, 16), new Vector2(350, 300));
            Text bagTitle = MakeText(root, "Bag  (click to use / equip)", 19, TextAnchor.UpperLeft);
            Place(bagTitle.rectTransform, new Vector2(1, 0), new Vector2(-28, 282), new Vector2(330, 28));
            var inventoryObject = new GameObject("InventoryButtons");
            inventoryObject.transform.SetParent(root, false);
            _inventoryPanel = inventoryObject.transform;
            Place(inventoryObject.AddComponent<RectTransform>(), new Vector2(1, 0),
                new Vector2(-16, 16), new Vector2(350, 300));

            // Event log, bottom-left.
            _logText = MakeText(root, "", 18, TextAnchor.LowerLeft);
            Place(_logText.rectTransform, new Vector2(0, 0), new Vector2(20, 16), new Vector2(520, 130));

            // Context prompt ("E: Talk to Mira").
            _promptText = MakeText(root, "", 24, TextAnchor.MiddleCenter);
            Place(_promptText.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 150), new Vector2(600, 36));

            // Dialogue panel, bottom-centre.
            _dialoguePanel = Panel(root, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(760, 240),
                new Color(0.07f, 0.08f, 0.14f, 0.95f));
            _dialogueSpeaker = MakeText(_dialoguePanel.transform, "", 24, TextAnchor.UpperLeft);
            Place(_dialogueSpeaker.rectTransform, new Vector2(0, 1), new Vector2(24, -14), new Vector2(700, 32));
            _dialogueText = MakeText(_dialoguePanel.transform, "", 21, TextAnchor.UpperLeft);
            Place(_dialogueText.rectTransform, new Vector2(0, 1), new Vector2(24, -50), new Vector2(712, 66));
            var choicesObject = new GameObject("Choices");
            choicesObject.transform.SetParent(_dialoguePanel.transform, false);
            _dialogueChoices = choicesObject.transform;
            Place(choicesObject.AddComponent<RectTransform>(), new Vector2(0, 0),
                new Vector2(0, 0), new Vector2(760, 240));
            _dialoguePanel.SetActive(false);
        }

        /// <summary>Subscribes to a game's events, unsubscribing from any previous one.</summary>
        public void Bind(RpgGame game)
        {
            if (_game != null)
            {
                _game.StatsChanged -= RefreshStats;
                _game.Inventory.Changed -= RefreshInventory;
                _game.Quests.QuestStateChanged -= OnQuestChanged;
                _game.Quests.ObjectiveProgressed -= OnObjectiveProgressed;
                _game.Dialogue.NodeChanged -= ShowDialogueNode;
                _game.Dialogue.DialogueEnded -= HideDialogue;
                _game.Log -= AppendLog;
            }
            _game = game;
            _game.StatsChanged += RefreshStats;
            _game.Inventory.Changed += RefreshInventory;
            _game.Quests.QuestStateChanged += OnQuestChanged;
            _game.Quests.ObjectiveProgressed += OnObjectiveProgressed;
            _game.Dialogue.NodeChanged += ShowDialogueNode;
            _game.Dialogue.DialogueEnded += HideDialogue;
            _game.Log += AppendLog;
            _logLines.Clear();
            _logText.text = "";
            RefreshStats();
            RefreshInventory();
            RefreshQuests();
            HideDialogue();
        }

        public void SetPrompt(string prompt) => _promptText.text = prompt ?? "";

        private void OnQuestChanged(string questId, QuestState state) => RefreshQuests();
        private void OnObjectiveProgressed(string questId, int index, int current, int required) =>
            RefreshQuests();

        private void RefreshStats()
        {
            CharacterStats stats = _game.Stats;
            _statsText.text =
                "Level " + stats.Level + "    XP " + stats.XpIntoLevel + "/" + stats.XpForNextLevel + "\n" +
                "HP " + stats.Hp + "/" + stats.MaxHp + "    Gold " + _game.Gold + "\n" +
                "Attack " + _game.AttackPower + "    Defense " + _game.DefensePower;
            _hpFill.rectTransform.sizeDelta =
                new Vector2(300f * stats.Hp / Mathf.Max(1, stats.MaxHp), 16f);
        }

        private void RefreshQuests()
        {
            var lines = new List<string> { "<b>Quests</b>" };
            bool any = false;
            foreach (QuestDefinition def in GameData.Quests.Values)
            {
                QuestProgress progress = _game.Quests.Get(def.Id);
                if (progress.State == QuestState.NotStarted) continue;
                any = true;
                string marker = progress.State == QuestState.Completed ? "✓" :
                                progress.State == QuestState.ReadyToTurnIn ? "!" : "•";
                lines.Add(marker + " " + def.Title);
                if (progress.State == QuestState.Active || progress.State == QuestState.ReadyToTurnIn)
                    for (int i = 0; i < def.Objectives.Count; i++)
                        lines.Add("    " + def.Objectives[i].Description + ": " +
                                  progress.ObjectiveCounts[i] + "/" + def.Objectives[i].RequiredCount);
                if (progress.State == QuestState.ReadyToTurnIn)
                    lines.Add("    Return to Mira.");
            }
            if (!any) lines.Add("Talk to Mira to get started.");
            _questText.text = string.Join("\n", lines);
        }

        private void RefreshInventory()
        {
            foreach (Transform child in _inventoryPanel) Destroy(child.gameObject);
            int row = 0;
            foreach (EquipSlot slot in new[] { EquipSlot.Weapon, EquipSlot.Armor })
            {
                string equippedId = _game.Inventory.EquippedIn(slot);
                if (equippedId == null) continue;
                EquipSlot capturedSlot = slot;
                MakeButton(_inventoryPanel,
                    "★ " + GameData.Items[equippedId].Name + "  (unequip)",
                    new Vector2(0.5f, 1), new Vector2(0, -44 - row * 46), new Vector2(322, 40),
                    () => OnUnequipSlot?.Invoke(capturedSlot));
                row++;
            }
            foreach (ItemStack stack in _game.Inventory.Stacks)
            {
                ItemDefinition def = GameData.Items[stack.ItemId];
                string itemId = stack.ItemId;
                string verb = def.Kind == ItemKind.Consumable ? "use" :
                              def.Slot != EquipSlot.None ? "equip" : "";
                string label = def.Name + " x" + stack.Count + (verb == "" ? "" : "  (" + verb + ")");
                MakeButton(_inventoryPanel, label,
                    new Vector2(0.5f, 1), new Vector2(0, -44 - row * 46), new Vector2(322, 40),
                    () =>
                    {
                        if (def.Kind == ItemKind.Consumable) OnUseItem?.Invoke(itemId);
                        else if (def.Slot != EquipSlot.None) OnEquipItem?.Invoke(itemId);
                    });
                row++;
            }
            if (row == 0)
            {
                Text empty = MakeText(_inventoryPanel, "(empty)", 18, TextAnchor.MiddleCenter);
                Place(empty.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(322, 40));
            }
            RefreshStats(); // equipment bonuses feed the stats panel
        }

        private void ShowDialogueNode(DialogueNode node)
        {
            _dialoguePanel.SetActive(true);
            _dialogueSpeaker.text = node.Speaker;
            _dialogueText.text = node.Text;
            foreach (Transform child in _dialogueChoices) Destroy(child.gameObject);
            IReadOnlyList<DialogueChoice> choices = _game.Dialogue.AvailableChoices;
            for (int i = 0; i < choices.Count; i++)
            {
                int index = i;
                MakeButton(_dialogueChoices, (i + 1) + ". " + choices[i].Text,
                    new Vector2(0, 0), new Vector2(24, 12 + (choices.Count - 1 - i) * 44),
                    new Vector2(712, 38), () => OnDialogueChoice?.Invoke(index));
            }
        }

        private void HideDialogue() => _dialoguePanel.SetActive(false);

        private void AppendLog(string message)
        {
            _logLines.Add(message);
            while (_logLines.Count > 6) _logLines.RemoveAt(0);
            _logText.text = string.Join("\n", _logLines);
        }

        // ---- small uGUI construction helpers -------------------------------------

        private GameObject Panel(Transform parent, Vector2 anchor, Vector2 offset, Vector2 size,
            Color? color = null)
        {
            var panel = new GameObject("Panel");
            panel.transform.SetParent(parent, false);
            var image = panel.AddComponent<Image>();
            image.color = color ?? new Color(0.07f, 0.08f, 0.14f, 0.82f);
            Place(panel.GetComponent<RectTransform>(), anchor, offset, size);
            return panel;
        }

        private Text MakeText(Transform parent, string content, int fontSize, TextAnchor anchor)
        {
            var textObject = new GameObject("Text");
            textObject.transform.SetParent(parent, false);
            var text = textObject.AddComponent<Text>();
            text.font = _font;
            text.fontSize = fontSize;
            text.alignment = anchor;
            text.color = Color.white;
            text.text = content;
            text.supportRichText = true;
            return text;
        }

        private Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 offset,
            Vector2 size, Action onClick)
        {
            var buttonObject = new GameObject("Button");
            buttonObject.transform.SetParent(parent, false);
            var image = buttonObject.AddComponent<Image>();
            image.color = new Color(0.16f, 0.2f, 0.34f, 0.95f);
            var button = buttonObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => onClick());
            Place(buttonObject.GetComponent<RectTransform>(), anchor, offset, size);

            Text text = MakeText(buttonObject.transform, label, 18, TextAnchor.MiddleLeft);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(12, 0);
            rect.offsetMax = new Vector2(-8, 0);
            return button;
        }

        /// <summary>Anchors a rect at a corner/edge; offset is measured inward from that anchor.</summary>
        private static void Place(RectTransform rect, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(
                anchor.x < 0.5f ? 0f : anchor.x > 0.5f ? 1f : 0.5f,
                anchor.y < 0.5f ? 0f : anchor.y > 0.5f ? 1f : 0.5f);
            rect.anchoredPosition = offset;
            rect.sizeDelta = size;
        }
    }
}
