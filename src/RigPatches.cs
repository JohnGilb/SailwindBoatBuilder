using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    [HarmonyPatch(typeof(Mast), nameof(Mast.UpdateControllerAttachments))]
    internal static class JoinRopes
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(Mast __instance)
        {
            var built = __instance.GetComponent<BuiltMast>();
            if (built && built.Winches.Count > 0)
            {
                built.Forget();
                built.LayOutWinches(__instance);
            }
        }

        private static void Postfix(Mast __instance)
        {
            var built = __instance.GetComponent<BuiltMast>();
            var rig = built ? __instance.shipRigidbody.GetComponent<Rig>() : null;
            if (rig)
                rig.JoinAbove(built);
        }
    }

    /// <summary>Virtual Crew stows a staysail by taking it off its stay at sea. In a shipyard, a sail taken off is sold.</summary>
    [HarmonyPatch(typeof(Mast), nameof(Mast.DetachSailFromMast))]
    internal static class KeepLinesOfStowed
    {
        private static void Prefix(Mast __instance, GameObject sailObject, out BuiltMast.Lines __state)
        {
            var built = __instance.GetComponent<BuiltMast>();
            if (built && !built.Clearing && !GameState.currentShipyard && built.BySail.TryGetValue(sailObject, out __state) && __state.Spec != null)
                Rig.Note(sailObject.GetComponent<Sail>(), __state.Spec);
            else
                __state = null;
        }

        private static void Postfix(Mast __instance, GameObject sailObject, BuiltMast.Lines __state)
        {
            if (__state != null)
                __instance.GetComponent<BuiltMast>().Stow(sailObject, __state);
        }
    }

    /// <summary>And hangs it again as the game does when it loads a ship.</summary>
    [HarmonyPatch(typeof(Mast), nameof(Mast.LoadSail))]
    internal static class TakeBackStowed
    {
        private static void Postfix(Mast __instance)
        {
            var built = __instance.GetComponent<BuiltMast>();
            if (!built || built.Returned == null)
                return;
            BuiltMast.Lines lines = built.Returned;
            built.Returned = null;
            __instance.shipRigidbody.GetComponent<Rig>()?.Finish(__instance, lines);
        }
    }

    /// <summary>
    /// The game only lets a square turn with one below it on the same mast. On stock topmasts Shipyard Expansion goes on to the
    /// mast below, but it doesn't know what ours stand on. One with sheets of its own keeps to them.
    /// </summary>
    [HarmonyPatch(typeof(Mast), "TopsailCheckAndAttach")]
    internal static class TurnWithMastBelow
    {
        private static void Postfix(Mast __instance, GameObject squareSail, ref bool __result)
        {
            var built = __instance.GetComponent<BuiltMast>();
            var rig = built && !__result ? __instance.shipRigidbody.GetComponent<Rig>() : null;
            if (!rig || built.BySail.TryGetValue(squareSail, out BuiltMast.Lines lines) && (lines.Port || lines.Starboard))
                return;
            Sail below = rig.SquareBelow(built);
            if (!below)
                return;
            squareSail.AddComponent<SquareTopsailAngleMirror>().sailBelow = below.GetComponent<HingeJoint>();
            __result = true;
        }
    }

    /// <summary>
    /// Every square's own sheets first set it amidships each frame, and then it copies the one below. One that copies a square
    /// which hasn't done so yet would stay amidships, so ours go by the lowest, the only one with real sheets.
    /// </summary>
    [HarmonyPatch(typeof(SquareTopsailAngleMirror), "LateUpdate")]
    internal static class TurnWithTheLowest
    {
        private static void Postfix(SquareTopsailAngleMirror __instance, HingeJoint ___sail)
        {
            HingeJoint lowest = __instance.sailBelow;
            var next = lowest.GetComponent<SquareTopsailAngleMirror>();
            if (!next || !__instance.GetComponentInParent<BuiltMast>())
                return;
            for (; next && next.sailBelow; next = lowest.GetComponent<SquareTopsailAngleMirror>())
                lowest = next.sailBelow;
            ___sail.limits = lowest.limits;
        }
    }

    /// <summary>The game switches the active options back on whenever it refreshes them.</summary>
    [HarmonyPatch(typeof(BoatCustomParts), nameof(BoatCustomParts.RefreshParts))]
    internal static class KeepStockHidden
    {
        private static void Postfix(BoatCustomParts __instance)
        {
            var rig = __instance.GetComponent<Rig>();
            if (rig)
                rig.HideStock();
        }
    }

    /// <summary>So does a shipyard, each time its order changes.</summary>
    [HarmonyPatch(typeof(ShipyardPartsInstaller), nameof(ShipyardPartsInstaller.UpdateOrder))]
    internal static class KeepStockHiddenInYard
    {
        private static void Postfix(BoatCustomParts ___currentParts)
        {
            var rig = ___currentParts ? ___currentParts.GetComponent<Rig>() : null;
            if (rig)
                rig.HideStock();
        }
    }

    /// <summary>
    /// The yard refuses an order while a part that another one needs is switched off. It switches them on before it looks, but
    /// not what is in a rig that we hide as a whole.
    /// </summary>
    [HarmonyPatch(typeof(BoatCustomParts), nameof(BoatCustomParts.CanInstall))]
    internal static class CountHiddenRig
    {
        private static void Postfix(BoatCustomParts __instance, int partIndex, int optionIndex, ref bool __result)
        {
            var rig = __result ? null : __instance.GetComponent<Rig>();
            BoatPartOption part = rig ? __instance.availableParts[partIndex].partOptions[optionIndex] : null;
            __result = __result || part && part.requires.All(r => r.gameObject.activeInHierarchy || rig.HidesWhole(r))
                && !part.requiresDisabled.Any(r => r.gameObject.activeInHierarchy);
        }
    }

    [HarmonyPatch(typeof(SaveableBoatCustomization), nameof(SaveableBoatCustomization.GetData))]
    internal static class TakeRecord
    {
        /// <summary>
        /// Leaves our sails out of the game's own record, and attaches our layout instead. Their mast slots mean nothing
        /// without this mod, and one past the end of the list would stop the save from loading.
        /// </summary>
        [HarmonyPriority(Priority.First)]
        private static void Postfix(SaveableBoatCustomization __instance, SaveBoatCustomizationData __result)
        {
            var rig = __instance.GetComponent<Rig>();
            if (!rig)
                return;
            var ours = new HashSet<int>(rig.Masts.Select(m => m.orderIndex));
            __result.sails.RemoveAll(s => ours.Contains(s.mastIndex));
            Records.Attach(__result, rig.Snapshot());
        }
    }

    [HarmonyPatch(typeof(SaveableBoatCustomization), nameof(SaveableBoatCustomization.LoadData))]
    internal static class LoadRecord
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(SaveableBoatCustomization __instance)
        {
            var rig = __instance.GetComponent<Rig>();
            if (rig)
                rig.TakeDown();
        }

        /// <summary>First, so that Shipyard Expansion finds our sails when it gives them their angles and textures.</summary>
        [HarmonyPriority(Priority.First)]
        private static void Postfix(SaveableBoatCustomization __instance, SaveBoatCustomizationData data)
        {
            var ship = __instance.GetComponent<BoatRefs>();
            MovedWinches.Apply(ship); // her own winches, so before a rig hides them
            Records.Apply(ship, data);
        }
    }

    /// <summary>The game hands over what mods saved only after the ships are loaded, so read ours here, before them.</summary>
    [HarmonyPatch(typeof(SaveLoadManager), "LoadNeeds")]
    internal static class ReadSave
    {
        private static void Postfix(SaveContainer save)
        {
            Records.ReadSave(save);
            MovedWinches.ReadSave(save);
        }
    }

    [HarmonyPatch(typeof(SaveLoadManager), nameof(SaveLoadManager.SaveModData))]
    internal static class WriteSave
    {
        private static void Postfix()
        {
            Records.WriteSave();
            MovedWinches.WriteSave();
        }
    }

    [HarmonyPatch(typeof(BoatMass), nameof(BoatMass.UpdateMass))]
    internal static class WeighRig
    {
        private delegate float SailMass(BoatMass boat, Sail sail);

        private static readonly SailMass GetSailMass =
            AccessTools.MethodDelegate<SailMass>(AccessTools.Method(typeof(BoatMass), "GetSailMass"));

        private static void Postfix(BoatMass __instance, UnityEngine.Rigidbody ___body)
        {
            var rig = __instance.GetComponent<Rig>();
            if (rig)
                ___body.mass += rig.ExtraMass(sail => GetSailMass(__instance, sail));
        }
    }
}
