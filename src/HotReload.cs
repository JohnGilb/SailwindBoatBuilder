#if DEBUG
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Takes over from an older build in a running game. Build with another BuildName, load the file, and call TakeOver with
    /// the assembly that is in charge. Rigs are rebuilt, and an open shipyard order can still be cancelled or undone.
    /// </summary>
    public static class HotReload
    {
        public static string TakeOver(Assembly old)
        {
            Type Of(string name) => old.GetType("ShipBuilder." + name, true);
            object Read(Type type, object from, string field) => AccessTools.Field(type, field).GetValue(from);

            Type oldRig = Of("Rig"), oldRecords = Of("Records"), oldWindow = Of("EditorWindow"), oldSession = Of("EditSession");
            var window = (MonoBehaviour)Resources.FindObjectsOfTypeAll(oldWindow).First();
            GameObject host = window.gameObject;
            BaseUnityPlugin plugin = host.GetComponents<BaseUnityPlugin>().First(p => p.Info.Metadata.GUID == Plugin.Id);

            // Everything is read, and tried, before anything is changed.
            var rigs = Resources.FindObjectsOfTypeAll(oldRig).Cast<MonoBehaviour>().Select(r => new
            {
                Old = r, Ship = r.GetComponent<BoatRefs>(), Layout = ShipLayout.FromJson((string)oldRig.GetMethod("Snapshot").Invoke(r, null)),
                Stock = (SaveBoatCustomizationData)Read(oldRig, r, "stock")
            }).ToList();
            object[] find = { null, null };
            object layouts = Read(oldRecords, null, "Layouts");
            var attached = new Dictionary<SaveBoatCustomizationData, string>();
            foreach (Shipyard yard in Resources.FindObjectsOfTypeAll<Shipyard>())
            {
                find[0] = Read(typeof(Shipyard), yard, "originalData");
                if (find[0] != null && (bool)layouts.GetType().GetMethod("TryGetValue").Invoke(layouts, find))
                    attached[(SaveBoatCustomizationData)find[0]] = (string)find[1];
            }
            object session = AccessTools.Property(oldWindow, "Session").GetValue(window, null);
            bool open = (bool)Read(oldWindow, window, "Open") && session != null;
            Stack<string> undo = null, redo = null;
            bool fit = true;
            if (open)
            {
                undo = (Stack<string>)Read(oldSession, session, "undo");
                redo = (Stack<string>)Read(oldSession, session, "redo");
                fit = (bool)Read(oldSession, session, "FitWinches");
            }

            Harmony.UnpatchID(Plugin.Id);
            foreach (Component part in host.GetComponents<Component>().Where(c => c != plugin && c.GetType().Assembly == old).ToList())
                UnityEngine.Object.DestroyImmediate(part);
            foreach (string name in new[] { "Saved", "Unread" })
                foreach (DictionaryEntry entry in (IDictionary)Read(oldRecords, null, name))
                    ((IDictionary)Read(typeof(Records), null, name))[entry.Key] = entry.Value;
            foreach (KeyValuePair<SaveBoatCustomizationData, string> record in attached)
                Records.Attach(record.Key, record.Value);
            Plugin.Install(Plugin.Id);
            foreach (var rig in rigs)
            {
                MethodInfo down = AccessTools.Method(oldRig, "TakeDown");
                down.Invoke(rig.Old, down.GetParameters().Select(p => p.DefaultValue).ToArray());
                Rig.Build(rig.Ship, rig.Layout);
                rig.Ship.GetComponent<Rig>().Stock = rig.Stock;
            }
            var editor = host.AddComponent<EditorWindow>();
            WinchHammer.Install(host, plugin.Config); // winches moved on stock rigs are forgotten, but stay there until a load
            DebugKeys.Install(host, plugin.Config);
            RigReport.Install(host, plugin.Config);
            if (open)
            {
                var resumed = new EditSession(GameState.currentShipyard);
                resumed.Resume(undo, redo, fit);
                editor.Resume(resumed);
            }
            return $"{typeof(HotReload).Assembly.GetName().Name} took over: {rigs.Count} rigs, {attached.Count} orders, editor {(open ? "open" : "closed")}";
        }
    }
}
#endif
