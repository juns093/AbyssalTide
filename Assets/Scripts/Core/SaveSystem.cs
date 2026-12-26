using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AbyssalTide
{
    [Serializable]
    public sealed class SaveData
    {
        public int version = 1;
        public string savedAt;
        public float playTime;
        public PlayerSave player = new PlayerSave();
        public List<ShipSave> ships = new List<ShipSave>();
        public List<ContainerSave> containers = new List<ContainerSave>();
        /// <summary>Anything else a system wants kept, by name: cleared dungeons, a ship's hull.</summary>
        public List<NumberSave> numbers = new List<NumberSave>();

        public float Number(string key, float fallback)
        {
            foreach (NumberSave n in numbers)
                if (n.key == key) return n.value;
            return fallback;
        }

        public void SetNumber(string key, float value)
        {
            foreach (NumberSave n in numbers)
                if (n.key == key) { n.value = value; return; }
            numbers.Add(new NumberSave { key = key, value = value });
        }
    }

    [Serializable]
    public sealed class PlayerSave
    {
        public string className;
        public float health;
        /// <summary>The ship the player slept on, so they wake on it wherever it lies; empty when ashore.</summary>
        public string ship;
        public Vector3 position;
        public float yaw;
        public List<SlotSave> bag = new List<SlotSave>();
    }

    [Serializable]
    public sealed class ShipSave
    {
        public string name;
        public Vector3 position;
        public float heading;
        public bool anchored;
    }

    [Serializable]
    public sealed class ContainerSave
    {
        public string id;
        public List<SlotSave> slots = new List<SlotSave>();
    }

    [Serializable]
    public sealed class NumberSave
    {
        public string key;
        public float value;
    }

    /// <summary>
    /// The one save: written when the player sleeps, read when they continue from the title. Kept as JSON next to
    /// the player's other application data.
    /// </summary>
    public static class SaveSystem
    {
        /// <summary>A save is being put into the world; starting items and the like are not handed out.</summary>
        public static bool Loading { get; private set; }
        public static event Action<SaveData> Saving;
        public static event Action<SaveData> Loaded;

        static float s_playStarted;
        static float s_playedBefore;

        public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");
        public static bool HasSave => File.Exists(FilePath);

        public static void StartClock(float playedBefore)
        {
            s_playedBefore = playedBefore;
            s_playStarted = Time.unscaledTime;
        }

        public static float PlayTime => s_playedBefore + Time.unscaledTime - s_playStarted;

        public static void Save(PlayerCharacter player, Ship aboard)
        {
            var data = new SaveData
            {
                savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                playTime = PlayTime,
            };
            data.player.className = player.Class != null ? player.Class.name : "";
            data.player.health = player.Health.Current;
            data.player.yaw = player.transform.eulerAngles.y;
            if (aboard != null)
            {
                data.player.ship = aboard.name;
                data.player.position = aboard.transform.InverseTransformPoint(player.transform.position);
                data.player.yaw = Mathf.DeltaAngle(aboard.Heading, data.player.yaw);
            }
            else data.player.position = player.transform.position;
            if (player.TryGetComponent(out Inventory inventory)) data.player.bag = inventory.Bag.Save();

            foreach (Ship ship in Ship.All)
            {
                if (ship.IsPirate) continue;
                data.ships.Add(new ShipSave { name = ship.name, position = ship.transform.position, heading = ship.Heading, anchored = ship.AnchorDown });
            }
            foreach (StorageChest chest in StorageChest.All)
                data.containers.Add(new ContainerSave { id = chest.Id, slots = chest.Contents.Save() });
            Saving?.Invoke(data);
            try
            {
                File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogError("Could not save: " + e.Message);
            }
        }

        public static SaveData Read()
        {
            if (!HasSave) return null;
            try
            {
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
            }
            catch (Exception e)
            {
                Debug.LogError("Could not read the save: " + e.Message);
                return null;
            }
        }

        /// <summary>Puts a save into the world: ships where they lay, chests filled, the player where they slept.</summary>
        public static void Apply(SaveData data, PlayerCharacter player)
        {
            Loading = true;
            try
            {
                foreach (ShipSave saved in data.ships)
                {
                    Ship ship = Ship.Find(saved.name);
                    if (ship != null) ship.Restore(saved.position, saved.heading, saved.anchored);
                }
                foreach (ContainerSave saved in data.containers)
                {
                    StorageChest chest = StorageChest.Find(saved.id);
                    if (chest != null) chest.Contents.Load(saved.slots);
                }

                foreach (ClassDefinition c in player.TestClasses)
                    if (c != null && c.name == data.player.className) player.SetClass(c);
                if (player.TryGetComponent(out Inventory inventory)) inventory.Bag.Load(data.player.bag);

                Ship aboard = string.IsNullOrEmpty(data.player.ship) ? null : Ship.Find(data.player.ship);
                Vector3 at = aboard != null ? aboard.transform.TransformPoint(data.player.position) : data.player.position;
                Quaternion facing = Quaternion.Euler(0f, aboard != null ? aboard.Heading + data.player.yaw : data.player.yaw, 0f);
                // Slept aboard a ship that is no longer sailed: wake on the one that is, by its wheel.
                if (aboard == null && !string.IsNullOrEmpty(data.player.ship))
                    foreach (Ship ship in Ship.All)
                    {
                        if (ship.IsPirate) continue;
                        aboard = ship;
                        at = ship.HelmStand.position + ship.transform.forward * 3.5f + Vector3.up * 0.3f;
                        facing = Quaternion.Euler(0f, ship.Heading, 0f);
                        break;
                    }
                player.Motor.Teleport(at, facing, aboard);
                player.SetSpawn(at, facing, aboard);
                player.Health.SetCurrent(Mathf.Max(1f, data.player.health));
                Loaded?.Invoke(data);
                StartClock(data.playTime);
            }
            finally
            {
                Loading = false;
            }
        }
    }
}
