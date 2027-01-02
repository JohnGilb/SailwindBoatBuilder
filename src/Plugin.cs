using System;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;

namespace ShipBuilder
{
    /// <summary>Installs the hooks and the editor. Ships are only changed from the editor, or if their save says so.</summary>
    [BepInDependency("com.johngilb.blackbox", BepInDependency.DependencyFlags.SoftDependency)] // for problem reports
    [BepInPlugin(Id, "Ship Builder", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Id = "com.zorkinian.shipbuilder";
        public const string Version = "0.5.0";

        private const int Tries = 3;

        private void Awake()
        {
            RigReport.Install(gameObject, Config); // first, to report it if the rest fails
            try
            {
                Install(Id);
            }
            catch (Exception e)
            {
                // Half of the hooks would be worse than none: they keep our rigs out of the game's own save.
                new Harmony(Id).UnpatchSelf();
                Logger.LogError("Ship Builder is off, as it couldn't hook into the game. Restarting may help. " + e);
                RigReport.Note("off, as it couldn't hook into the game: " + e);
                return;
            }
            ConfigEntry<bool> shrouds = Config.Bind("Rules", "Require shrouds", true,
                "Masts more than 8 m high need shrouds to hold them up before the shipyard's order can be confirmed. Ships already built aren't affected.");
            ShroudEdits.Required = () => shrouds.Value;
            ConfigEntry<bool> bill = Config.Bind("Rules", "Charge for building", false,
                "On, everything you build is on the shipyard's bill (masts, stays, sails, crow's nests, moved fittings), at prices worked out from "
                + "the game's own, and you get half back for what you take off. Off, all of that is free, and you get nothing back.");
            Bill.Charged = () => bill.Value;
            gameObject.AddComponent<EditorWindow>();
            WinchHammer.Install(gameObject, Config);
            DebugKeys.Install(gameObject, Config);
        }

        /// <summary>
        /// Harmony was once seen to fail on a hook that had worked in every start before, so each gets a few tries.
        /// </summary>
        public static Harmony Install(string id)
        {
            var harmony = new Harmony(id);
            foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(Plugin).Assembly).Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0))
                for (int attempt = 1; ; attempt++)
                    try
                    {
                        harmony.CreateClassProcessor(type).Patch();
                        break;
                    }
                    catch (Exception e) when (attempt < Tries)
                    {
                        UnityEngine.Debug.LogWarning($"[Ship Builder] {type.Name} failed to install, trying again: {e.GetBaseException().Message}");
                    }
            return harmony;
        }
    }
}
