using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Ties layouts to the game's own customization records. The game takes a record when a ship enters a shipyard, and
    /// loads it again to undo an order; it takes others while the order changes. Each keeps the layout of its moment.
    /// </summary>
    public static class Records
    {
        private const string Key = "com.zorkinian.shipbuilder.ship.";

        private static readonly ConditionalWeakTable<SaveBoatCustomizationData, string> Layouts =
            new ConditionalWeakTable<SaveBoatCustomizationData, string>();

        // From the save being loaded, by ship, until each ship is loaded.
        private static readonly Dictionary<int, string> Saved = new Dictionary<int, string>();

        // Layouts we couldn't read, to be written back as they were.
        private static readonly Dictionary<int, string> Unread = new Dictionary<int, string>();

        public static void Attach(SaveBoatCustomizationData data, string layout)
        {
            Detach(data);
            Layouts.Add(data, layout);
        }

        public static void Detach(SaveBoatCustomizationData data) => Layouts.Remove(data);

        public static void ReadSave(SaveContainer save)
        {
            Saved.Clear();
            Unread.Clear();
            if (save.modData == null)
                return;
            foreach (KeyValuePair<string, string> entry in save.modData)
                if (entry.Key.StartsWith(Key, StringComparison.Ordinal) && int.TryParse(entry.Key.Substring(Key.Length), out int ship))
                    Saved[ship] = entry.Value;
        }

        public static void WriteSave()
        {
            if (GameState.modData == null)
                GameState.modData = new Dictionary<string, string>();
            foreach (string old in GameState.modData.Keys.Where(k => k.StartsWith(Key, StringComparison.Ordinal)).ToList())
                GameState.modData.Remove(old);
            foreach (KeyValuePair<int, string> layout in Saved.Concat(Unread))
                GameState.modData[Key + layout.Key] = layout.Value;
            foreach (Rig rig in Resources.FindObjectsOfTypeAll<Rig>().Where(r => !IsCopy(r)))
                try
                {
                    GameState.modData[Key + rig.GetComponent<SaveableObject>().sceneIndex] = rig.Snapshot();
                }
                catch (Exception e) // or the game would never save again until it is restarted
                {
                    Debug.LogError($"[Ship Builder] {rig.name}: can't save her rig: {e}");
                    RigReport.Note(rig.name + ": rig not saved: " + e.Message);
                }
        }

        /// <summary>Whether it is on a copy that a mod made of a ship. The copy of a rig has no layout.</summary>
        private static bool IsCopy(Component rig)
        {
            if (rig is Rig built && built.Layout == null)
                return true;
            SaveableObject real = MastRef.Registered(rig.GetComponent<SaveableObject>().sceneIndex);
            return real && real.gameObject != rig.gameObject;
        }

        /// <summary>The layout a record has, or null.</summary>
        public static ShipLayout LayoutOf(SaveBoatCustomizationData data) =>
            data != null && Layouts.TryGetValue(data, out string json) ? ShipLayout.FromJson(json) : null;

        /// <summary>After the game has loaded a record: put on the rig that belongs to it, if any.</summary>
        public static void Apply(BoatRefs ship, SaveBoatCustomizationData data)
        {
            int index = ship.GetComponent<SaveableObject>().sceneIndex;
            if (!Layouts.TryGetValue(data, out string json) && !Saved.TryGetValue(index, out json))
                return;
            bool loading = Saved.ContainsKey(index);
            if (loading && IsCopy(ship))
                return; // it is for the ship herself
            Saved.Remove(index);
            ShipLayout layout;
            try
            {
                layout = ShipLayout.FromJson(json);
                LayoutUpgrade.Apply(ship, layout);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Ship Builder] {ship.name}: can't read her layout, keeping it as it is: {e.Message}");
                Unread[index] = json;
                RigReport.Note(ship.name + ": unreadable layout kept: " + e.Message);
                return;
            }
            try
            {
                Rig.Build(ship, layout);
                RigReport.Note(ship.name + ": rig put on from a record");
            }
            catch (Exception e) when (loading) // the ships after her must still load
            {
                Debug.LogError($"[Ship Builder] {ship.name}: her rig failed, keeping her layout as it is: {e}");
                Unread[index] = json;
                RigReport.Note(ship.name + ": rig failed: " + e.Message);
                // With half a rig the next save would keep only that half. She gets her bare stock masts until it can be read again.
                Detach(data);
                ship.GetComponent<SaveableBoatCustomization>().LoadData(data);
            }
        }
    }

    /// <summary>
    /// Shipyard Expansion keeps each sail's angle and texture by mast slot, in its own text in the save. When a sail
    /// goes to a mast of ours, its entry has to go along.
    /// </summary>
    internal static class ExpansionData
    {
        public static void Move(BoatRefs ship, int from, int to)
        {
            string key = "SEboatSails." + ship.GetComponent<SaveableObject>().sceneIndex;
            if (GameState.modData == null || !GameState.modData.TryGetValue(key, out string text))
                return;
            // "5(sail]sail])7(sail])|version"
            int end = text.LastIndexOf('|');
            if (end < 0)
                return;
            IEnumerable<string> masts = text.Substring(0, end).Split(new[] { ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(m => !m.StartsWith(to + "(", StringComparison.Ordinal))
                .Select(m => m.StartsWith(from + "(", StringComparison.Ordinal) ? to + m.Substring(m.IndexOf('(')) : m);
            GameState.modData[key] = string.Concat(masts.Select(m => m + ")").ToArray()) + text.Substring(end);
        }
    }
}
