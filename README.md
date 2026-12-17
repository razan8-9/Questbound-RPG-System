# ⚔️ Questbound — RPG Systems

A **data-driven RPG systems** project in **Unity (C#)**: quests, inventory,
branching dialogue, character stats/XP and JSON save/load — the architecture
work behind most RPGs, built as a small playable village. Talk to Mira, run
her errands, fight wolves on the north road, and make an offering at the
shrine. A playable web demo ports the exact same core rules.

![Questbound web demo preview](preview/web-demo-preview.svg)

*Web demo preview — rendered from the web demo's own simulation, not a Unity
screenshot. A real Unity screenshot/GIF can replace it after the first playtest.*

## Play the web demo

Open [`web/index.html`](web/index.html) in any browser — no build step, no
dependencies. It implements the full loop: talk to NPCs, accept quests,
collect/fight/interact objectives, use and equip items, turn quests in for
rewards, level up, and save/load the whole game state as JSON in
`localStorage` (same schema the Unity version writes).

## Run the Unity project

1. Open the project folder in **Unity 2022.3 LTS** (developed against 2022.3.40f1).
2. Create a new empty scene (or open any scene) and press **Play**.
   The game bootstraps itself from code — village, NPCs, wolves, camera,
   lights and HUD are all built at runtime, so there are no prefabs or scene
   setup to break.
3. Run the tests via **Window → General → Test Runner → EditMode → Run All**.

## How to play

- **WASD / arrows** move · **E** talk / collect / interact · **Space** attack ·
  **Q** drink a health potion · **1–9** pick a dialogue choice · **Esc** close dialogue.
  (Web demo also supports click-to-walk / talk / fight.)
- Mira (west) has three quests in a chain: gather **3 sunpetals** from the
  eastern meadow, defeat **3 wolves** on the north road, then bring
  **2 moonshards** to the shrine and make the offering.
- Bram (east) might spare some supplies if you ask nicely.
- Rewards include potions, an **iron sword** and an **oak shield** — equip
  them from the bag panel. Wolves bite; potions and level-ups heal.
- **Save / Load** buttons persist the full state (stats, bag, equipment,
  quest progress, flags, collected pickups, position) as JSON.

## What this demonstrates

- **Data-driven design** — items, quests and dialogue trees are plain data
  (`GameData`); systems interpret them. Adding a quest or an NPC conversation
  means adding data rows, not new code paths.
- **Quest state machine** — `NotStarted → Active → ReadyToTurnIn → Completed`,
  with prerequisites, collect/defeat/interact objectives, progress events,
  and collect objectives synced to the real inventory (lose the quest items,
  lose the ready-to-turn-in state).
- **Inventory with invariants** — stacking with per-item max stack, slot
  capacity, all-or-nothing removal, equipment slots with swap-back, and
  consumables that refuse to be wasted at full health.
- **Branching dialogue** — choices gated by conditions (quest state, flags,
  items) with effects that start/complete quests, give items and set flags,
  so conversations drive gameplay instead of just displaying text.
- **Persistence** — full-state JSON save/load with a version field, tolerant
  loading (unknown ids ignored), and a byte-stable round-trip
  (save → load → save produces the identical string).
- **Event-driven UI** — the HUD subscribes to core events
  (stats/inventory/quest/dialogue/log) and re-renders only the affected
  panel. No per-frame polling.
- **Testable architecture** — all rules live in a pure C# core with
  `noEngineReferences`; the Unity layer only owns presentation.

## Architecture

```
Assets/
  Scripts/
    Core/       Pure C# (noEngineReferences): item/quest/dialogue definitions,
                quest state machine, inventory, stats/XP, dialogue runner,
                JSON writer/parser, RpgGame facade + save/load.
    Gameplay/   Unity layer: code-built village/NPCs/wolves, player input
                and combat, event-driven uGUI HUD, PlayerPrefs save slot.
  Tests/
    EditMode/   NUnit tests: quest transitions & prerequisites, inventory
                stacking/equip/use, dialogue branching effects, level curve,
                save/load round-trip equality.
web/
  index.html    Single-file playable demo porting the same core rules.
preview/
  web-demo-preview.svg   Committed preview (PNG/GIF renders kept locally).
```

Design choices worth noting:

- **One facade, verbs in / events out** — gameplay code calls
  `CollectFromNode`, `DefeatEnemy`, `InteractWith`, `UseItem`, `EquipItem`;
  the core emits events. The view never reaches into system internals.
- **Collect objectives have a single source of truth** — they sync from the
  actual bag count on every inventory change, so they can't drift from
  reality (and can't double-count).
- **Turn-in is transactional** — rewards are simulated against a copy of the
  bag first (after quest items are consumed); if they don't fit, the quest
  stays ready instead of eating the reward.
- **Hand-rolled JSON in the core** — `JsonUtility` is engine code and
  `System.Text.Json` isn't in Unity 2022.3, so the core ships a small
  writer/parser with deterministic field order. That determinism is what
  makes the round-trip testable byte-for-byte, and lets the web demo share
  the save schema.
- **No fragile scene YAML** — everything visual is constructed in code from
  primitives and runtime materials, so the repo clones and plays anywhere.

## Verification

- Web demo core logic is exercised headlessly (Node): quest state
  transitions, objective progress, inventory stacking/equip/use, dialogue
  branching effects, save/load round-trip equality, and a full simulated
  playthrough of all three quests through dialogue choices.
- Core C# logic has EditMode NUnit tests mirroring those checks.
- The Unity scene itself should be playtested on first open in the editor,
  and a real screenshot can replace the preview above.

## What I learned / next steps

- Keeping rules engine-free paid off twice: the same logic is unit-tested in
  EditMode and ported to the web demo, and the two implementations keep each
  other honest.
- Data-driven content makes balance and quest flow changes cheap, but it
  needs validation — a typo'd item id in a quest reward should fail loudly
  in a test, not silently at runtime.
- Next steps: ScriptableObject authoring for designers, a shop using the
  existing gold/economy hooks, quest markers and a minimap, multiple save
  slots, and sound/particles for combat feedback.

## License

MIT — see [LICENSE](LICENSE).
