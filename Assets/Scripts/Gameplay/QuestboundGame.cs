using System.Collections.Generic;
using Questbound.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Questbound.Gameplay
{
    /// <summary>
    /// Game controller and composition root. Bootstraps itself from an empty
    /// scene (no prefabs or scene setup), builds the village in code, and
    /// translates input into core-system verbs: talk, collect, attack,
    /// interact, save/load. All rules live in Questbound.Core; this class
    /// only owns presentation state (positions, wolf hit points, timers).
    ///
    /// Controls: WASD/arrows move · E talk / collect / interact ·
    /// Space or F attack · Q drink a potion · Esc close dialogue.
    /// </summary>
    public sealed class QuestboundGame : MonoBehaviour
    {
        private const string SaveKey = "questbound-save-v1";
        private const float PlayerSpeed = 5.2f;
        private const float InteractRange = 2.4f;
        private const float AttackRange = 2.6f;
        private const int WolfMaxHp = 26;
        private const int WolfAttack = 7;

        private sealed class Wolf
        {
            public GameObject View;
            public Vector3 Spawn;
            public int Hp;
            public float BiteCooldown;
            public float RespawnTimer;
            public float WanderTimer;
            public Vector3 WanderTarget;
            public bool Alive => Hp > 0;
        }

        private sealed class Pickup
        {
            public string NodeId;
            public string ItemId;
            public GameObject View;
        }

        private RpgGame _game;
        private Hud _hud;
        private Camera _camera;
        private GameObject _player;
        private readonly List<Wolf> _wolves = new List<Wolf>();
        private readonly List<Pickup> _pickups = new List<Pickup>();
        private float _attackCooldown;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindObjectOfType<QuestboundGame>() != null) return;
            var root = new GameObject("Questbound");
            root.AddComponent<QuestboundGame>();
        }

        private void Awake()
        {
            if (FindObjectOfType<EventSystem>() == null)
            {
                var eventSystem = new GameObject("EventSystem");
                eventSystem.transform.SetParent(transform, false);
                eventSystem.AddComponent<EventSystem>();
                eventSystem.AddComponent<StandaloneInputModule>();
            }

            _camera = WorldBuilder.BuildCameraAndLights(transform);
            WorldBuilder.BuildVillage(transform);
            WorldBuilder.BuildCharacter(transform, "Mira", WorldBuilder.MiraPosition,
                new Color(0.55f, 0.3f, 0.65f), new Color(0.95f, 0.8f, 0.65f));
            WorldBuilder.BuildCharacter(transform, "Bram", WorldBuilder.BramPosition,
                new Color(0.45f, 0.35f, 0.2f), new Color(0.9f, 0.72f, 0.55f));
            _player = WorldBuilder.BuildCharacter(transform, "You", WorldBuilder.PlayerStart,
                new Color(0.2f, 0.45f, 0.8f), new Color(0.95f, 0.8f, 0.65f));

            for (int i = 0; i < WorldBuilder.PetalPositions.Length; i++)
                _pickups.Add(new Pickup
                {
                    NodeId = "petal_" + i, ItemId = "sunpetal",
                    View = WorldBuilder.BuildPickup(transform, "Sunpetal", WorldBuilder.PetalPositions[i], false),
                });
            for (int i = 0; i < WorldBuilder.MoonshardPositions.Length; i++)
                _pickups.Add(new Pickup
                {
                    NodeId = "moonshard_" + i, ItemId = "moonshard",
                    View = WorldBuilder.BuildPickup(transform, "Moonshard", WorldBuilder.MoonshardPositions[i], true),
                });
            foreach (Vector3 spawn in WorldBuilder.WolfSpawnPositions)
                _wolves.Add(new Wolf
                {
                    View = WorldBuilder.BuildWolf(transform, spawn),
                    Spawn = spawn, Hp = WolfMaxHp, WanderTarget = spawn,
                });

            var hudObject = new GameObject("Hud");
            hudObject.transform.SetParent(transform, false);
            _hud = hudObject.AddComponent<Hud>();
            _hud.OnSave = SaveGame;
            _hud.OnLoad = LoadGame;
            _hud.OnNewGame = NewGame;
            _hud.OnUseItem = itemId => _game.UseItem(itemId);
            _hud.OnEquipItem = itemId => _game.EquipItem(itemId);
            _hud.OnUnequipSlot = slot => _game.UnequipSlot(slot);
            _hud.OnDialogueChoice = index =>
            {
                if (_game.Dialogue.IsActive) _game.Dialogue.Choose(index);
                SyncPickupVisibility();
            };

            NewGame();
        }

        private void NewGame()
        {
            _game = new RpgGame { PlayerX = WorldBuilder.PlayerStart.x, PlayerY = WorldBuilder.PlayerStart.z };
            _player.transform.position = WorldBuilder.PlayerStart;
            foreach (Wolf wolf in _wolves)
            {
                wolf.Hp = WolfMaxHp;
                wolf.RespawnTimer = 0f;
                wolf.View.transform.position = wolf.Spawn;
                wolf.View.SetActive(true);
            }
            _hud.Bind(_game);
            SyncPickupVisibility();
        }

        private void SaveGame()
        {
            _game.PlayerX = _player.transform.position.x;
            _game.PlayerY = _player.transform.position.z;
            PlayerPrefs.SetString(SaveKey, _game.SaveToJson());
            PlayerPrefs.Save();
        }

        private void LoadGame()
        {
            if (!PlayerPrefs.HasKey(SaveKey)) return;
            try
            {
                _game.LoadFromJson(PlayerPrefs.GetString(SaveKey));
                _player.transform.position = new Vector3(
                    (float)_game.PlayerX, 0f, (float)_game.PlayerY);
                SyncPickupVisibility();
            }
            catch (System.FormatException)
            {
                // Corrupt or newer-version save: keep playing the current game.
            }
        }

        private void SyncPickupVisibility()
        {
            foreach (Pickup pickup in _pickups)
                pickup.View.SetActive(!_game.IsNodeCollected(pickup.NodeId));
        }

        private void Update()
        {
            _attackCooldown -= Time.deltaTime;
            UpdateCamera();
            UpdateWolves();

            if (_game.Dialogue.IsActive)
            {
                _hud.SetPrompt("");
                if (Input.GetKeyDown(KeyCode.Escape)) _game.Dialogue.Close();
                for (int i = 0; i < 9; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i) &&
                        i < _game.Dialogue.AvailableChoices.Count)
                    {
                        _game.Dialogue.Choose(i);
                        SyncPickupVisibility();
                        break;
                    }
                return;
            }

            UpdateMovement();
            UpdatePromptAndInteract();

            if ((Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.F)) && _attackCooldown <= 0f)
                AttackNearestWolf();
            if (Input.GetKeyDown(KeyCode.Q)) _game.UseItem("health_potion");
        }

        private void UpdateMovement()
        {
            var input = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
            if (input.sqrMagnitude < 0.01f) return;
            input.Normalize();
            Vector3 next = _player.transform.position + input * (PlayerSpeed * Time.deltaTime);
            float limit = WorldBuilder.WorldHalfExtent;
            next.x = Mathf.Clamp(next.x, -limit, limit);
            next.z = Mathf.Clamp(next.z, -limit, limit);
            next.y = 0f;
            _player.transform.position = next;
            _player.transform.rotation = Quaternion.LookRotation(input);
        }

        private void UpdateCamera()
        {
            Vector3 target = _player.transform.position;
            _camera.transform.position = target + new Vector3(0f, 16f, -11f);
            _camera.transform.LookAt(target + Vector3.up * 0.5f);
            // Keep name labels facing the camera.
            foreach (TextMesh label in GetComponentsInChildren<TextMesh>())
                label.transform.rotation = _camera.transform.rotation;
        }

        private string NearestInteractable(out System.Action action)
        {
            Vector3 player = _player.transform.position;
            action = null;
            string prompt = null;
            float best = InteractRange;

            void Consider(Vector3 position, string text, System.Action interact)
            {
                float distance = Vector3.Distance(player, position);
                if (distance < best) { best = distance; prompt = text; action = interact; }
            }

            Consider(WorldBuilder.MiraPosition, "E: Talk to Mira",
                () => _game.Dialogue.Start("mira"));
            Consider(WorldBuilder.BramPosition, "E: Talk to Bram",
                () => _game.Dialogue.Start("bram"));
            Consider(WorldBuilder.ShrinePosition, "E: Touch the shrine",
                () => _game.InteractWith("shrine"));
            foreach (Pickup pickup in _pickups)
            {
                if (_game.IsNodeCollected(pickup.NodeId)) continue;
                Pickup captured = pickup;
                Consider(pickup.View.transform.position,
                    "E: Collect " + GameData.Items[pickup.ItemId].Name,
                    () =>
                    {
                        if (_game.CollectFromNode(captured.NodeId, captured.ItemId))
                            captured.View.SetActive(false);
                    });
            }
            return prompt;
        }

        private void UpdatePromptAndInteract()
        {
            string prompt = NearestInteractable(out System.Action action);
            _hud.SetPrompt(prompt ?? "WASD move · E interact · Space attack · Q potion");
            if (action != null && Input.GetKeyDown(KeyCode.E)) action();
        }

        private void AttackNearestWolf()
        {
            Wolf nearest = null;
            float best = AttackRange;
            foreach (Wolf wolf in _wolves)
            {
                if (!wolf.Alive) continue;
                float distance = Vector3.Distance(_player.transform.position, wolf.View.transform.position);
                if (distance < best) { best = distance; nearest = wolf; }
            }
            if (nearest == null) return;
            _attackCooldown = 0.45f;
            _player.transform.LookAt(new Vector3(
                nearest.View.transform.position.x, 0f, nearest.View.transform.position.z));
            nearest.Hp -= _game.AttackPower;
            if (nearest.Hp <= 0)
            {
                nearest.View.SetActive(false);
                nearest.RespawnTimer = 15f;
                _game.DefeatEnemy("wolf");
            }
        }

        private void UpdateWolves()
        {
            Vector3 player = _player.transform.position;
            foreach (Wolf wolf in _wolves)
            {
                if (!wolf.Alive)
                {
                    wolf.RespawnTimer -= Time.deltaTime;
                    if (wolf.RespawnTimer <= 0f)
                    {
                        wolf.Hp = WolfMaxHp;
                        wolf.View.transform.position = wolf.Spawn;
                        wolf.View.SetActive(true);
                    }
                    continue;
                }

                wolf.BiteCooldown -= Time.deltaTime;
                Vector3 position = wolf.View.transform.position;
                float distanceToPlayer = Vector3.Distance(position, player);
                Vector3 target;
                float speed;
                if (distanceToPlayer < 6f && !_game.Dialogue.IsActive)
                {
                    target = player;
                    speed = 2.6f;
                }
                else
                {
                    wolf.WanderTimer -= Time.deltaTime;
                    if (wolf.WanderTimer <= 0f)
                    {
                        wolf.WanderTimer = Random.Range(2f, 4f);
                        wolf.WanderTarget = wolf.Spawn + new Vector3(
                            Random.Range(-3f, 3f), 0f, Random.Range(-3f, 3f));
                    }
                    target = wolf.WanderTarget;
                    speed = 1.1f;
                }

                Vector3 toTarget = target - position;
                toTarget.y = 0f;
                if (toTarget.magnitude > 0.9f)
                {
                    Vector3 step = toTarget.normalized * (speed * Time.deltaTime);
                    wolf.View.transform.position = position + step;
                    wolf.View.transform.rotation = Quaternion.LookRotation(toTarget.normalized);
                }

                if (distanceToPlayer < 1.3f && wolf.BiteCooldown <= 0f && !_game.Dialogue.IsActive)
                {
                    wolf.BiteCooldown = 1.1f;
                    _game.TakeHit(WolfAttack);
                    if (_game.Stats.IsDead)
                    {
                        _player.transform.position = WorldBuilder.PlayerStart;
                        _game.Stats.Heal(_game.Stats.MaxHp / 2);
                    }
                }
            }
        }
    }
}
