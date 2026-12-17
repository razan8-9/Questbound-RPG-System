using System;
using System.Collections.Generic;

namespace Questbound.Core
{
    public sealed class QuestProgress
    {
        public string QuestId { get; }
        public QuestState State { get; internal set; }
        public int[] ObjectiveCounts { get; }

        public QuestProgress(string questId, int objectiveCount)
        {
            QuestId = questId;
            State = QuestState.NotStarted;
            ObjectiveCounts = new int[objectiveCount];
        }
    }

    /// <summary>
    /// Quest state machine: NotStarted → Active → ReadyToTurnIn → Completed.
    /// Progress is reported as game events (item collected, enemy defeated,
    /// target interacted with); the system matches them against active quest
    /// objectives. Prerequisites gate acceptance. All transitions raise events
    /// so the quest tracker UI never polls.
    /// </summary>
    public sealed class QuestSystem
    {
        private readonly Dictionary<string, QuestProgress> _progress =
            new Dictionary<string, QuestProgress>();

        public event Action<string, QuestState> QuestStateChanged;
        public event Action<string, int, int, int> ObjectiveProgressed; // questId, objectiveIndex, current, required

        public QuestSystem()
        {
            foreach (QuestDefinition def in GameData.Quests.Values)
                _progress[def.Id] = new QuestProgress(def.Id, def.Objectives.Count);
        }

        public QuestProgress Get(string questId) => _progress[questId];
        public QuestState StateOf(string questId) => _progress[questId].State;
        public IEnumerable<QuestProgress> All => _progress.Values;

        public bool CanAccept(string questId)
        {
            QuestDefinition def = GameData.Quests[questId];
            if (StateOf(questId) != QuestState.NotStarted) return false;
            return def.PrerequisiteQuestId == null ||
                   StateOf(def.PrerequisiteQuestId) == QuestState.Completed;
        }

        public bool Accept(string questId, Func<string, int> inventoryCountOf)
        {
            if (!CanAccept(questId)) return false;
            QuestProgress progress = _progress[questId];
            progress.State = QuestState.Active;
            // Items already in the bag count toward collect objectives.
            QuestDefinition def = GameData.Quests[questId];
            for (int i = 0; i < def.Objectives.Count; i++)
            {
                ObjectiveDefinition objective = def.Objectives[i];
                if (objective.Kind == ObjectiveKind.Collect)
                    progress.ObjectiveCounts[i] =
                        Math.Min(objective.RequiredCount, inventoryCountOf(objective.TargetId));
            }
            QuestStateChanged?.Invoke(questId, progress.State);
            RefreshReadiness(questId);
            return true;
        }

        /// <summary>Reports a gameplay event; advances any matching active objectives.</summary>
        public void ReportEvent(ObjectiveKind kind, string targetId, int amount = 1)
        {
            foreach (QuestDefinition def in GameData.Quests.Values)
            {
                QuestProgress progress = _progress[def.Id];
                if (progress.State != QuestState.Active) continue;
                for (int i = 0; i < def.Objectives.Count; i++)
                {
                    ObjectiveDefinition objective = def.Objectives[i];
                    if (objective.Kind != kind || objective.TargetId != targetId) continue;
                    int before = progress.ObjectiveCounts[i];
                    progress.ObjectiveCounts[i] =
                        Math.Min(objective.RequiredCount, before + amount);
                    if (progress.ObjectiveCounts[i] != before)
                        ObjectiveProgressed?.Invoke(def.Id, i, progress.ObjectiveCounts[i], objective.RequiredCount);
                }
                RefreshReadiness(def.Id);
            }
        }

        /// <summary>
        /// Syncs a collect objective with the real inventory count, so using or
        /// dropping quest items can move a quest back out of ReadyToTurnIn.
        /// </summary>
        public void SyncCollectObjective(string itemId, int inventoryCount)
        {
            foreach (QuestDefinition def in GameData.Quests.Values)
            {
                QuestProgress progress = _progress[def.Id];
                if (progress.State != QuestState.Active && progress.State != QuestState.ReadyToTurnIn) continue;
                for (int i = 0; i < def.Objectives.Count; i++)
                {
                    ObjectiveDefinition objective = def.Objectives[i];
                    if (objective.Kind != ObjectiveKind.Collect || objective.TargetId != itemId) continue;
                    int synced = Math.Min(objective.RequiredCount, inventoryCount);
                    if (synced != progress.ObjectiveCounts[i])
                    {
                        progress.ObjectiveCounts[i] = synced;
                        ObjectiveProgressed?.Invoke(def.Id, i, synced, objective.RequiredCount);
                    }
                }
                RefreshReadiness(def.Id, allowDemotion: true);
            }
        }

        public bool IsReadyToTurnIn(string questId) => StateOf(questId) == QuestState.ReadyToTurnIn;

        /// <summary>Marks a ready quest Completed. Reward granting is the caller's job.</summary>
        public bool Complete(string questId)
        {
            if (!IsReadyToTurnIn(questId)) return false;
            _progress[questId].State = QuestState.Completed;
            QuestStateChanged?.Invoke(questId, QuestState.Completed);
            return true;
        }

        private void RefreshReadiness(string questId, bool allowDemotion = false)
        {
            QuestProgress progress = _progress[questId];
            if (progress.State != QuestState.Active && progress.State != QuestState.ReadyToTurnIn) return;
            QuestDefinition def = GameData.Quests[questId];
            bool allDone = true;
            for (int i = 0; i < def.Objectives.Count; i++)
                if (progress.ObjectiveCounts[i] < def.Objectives[i].RequiredCount) allDone = false;

            QuestState next = allDone ? QuestState.ReadyToTurnIn : QuestState.Active;
            if (next == progress.State) return;
            if (next == QuestState.Active && !allowDemotion) return;
            progress.State = next;
            QuestStateChanged?.Invoke(questId, next);
        }

        public void Restore(string questId, QuestState state, int[] objectiveCounts)
        {
            QuestProgress progress = _progress[questId];
            progress.State = state;
            for (int i = 0; i < progress.ObjectiveCounts.Length && i < objectiveCounts.Length; i++)
                progress.ObjectiveCounts[i] = objectiveCounts[i];
            QuestStateChanged?.Invoke(questId, state);
        }
    }
}
