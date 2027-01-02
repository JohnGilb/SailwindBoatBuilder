using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>A ship can only be finished once her rig is legal.</summary>
    [HarmonyPatch(typeof(Shipyard), nameof(Shipyard.ConfirmOrder))]
    internal static class HoldIllegalShips
    {
        /// <summary>The game says no by itself for several reasons, and marks the fee as paid when it doesn't.</summary>
        private static void Finalizer(Exception __exception, bool __state, ref bool ___shipyardFeeAlreadyCharged)
        {
            if (___shipyardFeeAlreadyCharged && __exception == null)
                EditorWindow.AtWork?.Confirmed();
            else
                ___shipyardFeeAlreadyCharged |= __state;
        }

        private static bool Prefix(Shipyard __instance, ref bool ___shipyardFeeAlreadyCharged, out bool __state)
        {
            __state = ___shipyardFeeAlreadyCharged;
            ___shipyardFeeAlreadyCharged = false;
            return IsLegal(__instance);
        }

        private static bool IsLegal(Shipyard __instance)
        {
            BoatRefs ship = __instance.GetCurrentBoat().GetComponent<BoatRefs>();
            var rig = ship.GetComponent<Rig>();
            if (!rig)
                return true;
            List<Problem> errors = EditSession.Check(ShipLayout.FromJson(rig.Snapshot()), new GameCatalog(), new Hull(ship)).Where(p => p.Error).ToList();
            RigReport.Note(errors.Count == 0 ? "confirmed" : "Confirm held back: " + errors[0]);
            if (errors.Count == 0)
                return true;
            NotificationUi.instance.ShowNotification("Her rig isn't finished:\n" + errors[0].Whole + (errors.Count > 1 ? $"\nand {errors.Count - 1} more" : ""));
            return false;
        }
    }

    /// <summary>The yard's own menu can hang sails on stock masts only: on ours they would have no winches, and be gone after the visit.</summary>
    [HarmonyPatch(typeof(Shipyard), nameof(Shipyard.AddNewSail))]
    internal static class SailsFromOurWindow
    {
        private static bool Prefix(Shipyard __instance)
        {
            Mast mast = __instance.sailInstaller.GetCurrentMast();
            if (!mast || !mast.GetComponent<BuiltMast>())
                return true;
            NotificationUi.instance.ShowNotification("Add sails to this rig\nin the Ship Builder window.");
            return false;
        }
    }

    /// <summary>
    /// A sail that hangs as it came may go on touching what it touched, but not masts, stays or sails that are new or have been
    /// moved. The yard itself never looks at sails that nobody changed, so it takes a ship whose sails touch. Ours are all new to it.
    /// </summary>
    [HarmonyPatch(typeof(ShipyardSailColChecker), "OnTriggerEnter")]
    internal static class ExcuseStockSails
    {
        private static bool Prefix(ShipyardSailColChecker __instance, Collider other, Sail ___sail)
        {
            if (!___sail)
                return true;
            if (other.isTrigger)
                return !(HangsAsItCame(___sail) && HangsAsItCame(SailOf(other)));
            if (!__instance.checking)
                return true;
            var mast = ___sail.GetComponentInParent<BuiltMast>();
            if (mast && mast.OwnPart && other.transform.IsChildOf(mast.OwnPart))
                return false;
            // Swing limits, at other angles, are taken as they are.
            if (__instance.currentAngle != 0)
                return true;
            if (!mast || mast.Spec is StaySpec || mast.Spec is MastSpec spec && !spec.KeepFittings || !mast.BySail.TryGetValue(___sail.gameObject, out BuiltMast.Lines lines) || lines.Spec?.AsCame != true)
                return true;
            return mast.GetComponentInParent<BoatRefs>().GetComponent<Rig>().Masts.Any(m => other.transform.IsChildOf(m.walkColMast)
                && HasMoved(m.GetComponent<BuiltMast>().Spec));
        }

        /// <summary>The sail a trigger looks for collisions for. The trigger may be a part of its checker. Null for any other.</summary>
        private static Sail SailOf(Collider trigger)
        {
            ShipyardSailColChecker checker = trigger.GetComponentsInParent<ShipyardSailColChecker>(true).FirstOrDefault();
            return checker ? KeepTouchingSails.SailOf(checker) : null;
        }

        /// <summary>The sail is as the stock rig had it, and so is what it hangs on.</summary>
        private static bool HangsAsItCame(Sail sail)
        {
            BuiltMast on = sail ? sail.GetComponentInParent<BuiltMast>() : null;
            return on && !HasMoved(on.Spec) && on.BySail.TryGetValue(sail.gameObject, out BuiltMast.Lines lines) && lines.Spec?.AsCame == true;
        }

        private static bool HasMoved(SparSpec spar) => spar is MastSpec mast ? !mast.KeepFittings : spar is StaySpec stay && !stay.AsCame;
    }

    /// <summary>The yard goes by the band the stock mast had. On ours sails may hang to its foot, and LayoutRules see to that.</summary>
    [HarmonyPatch(typeof(ShipyardSailInstaller), "MastNotTallEnough")]
    internal static class LetSailsHangLow
    {
        private static void Postfix(Mast mast, ref bool __result) => __result = __result && !mast.GetComponent<BuiltMast>();
    }

    /// <summary>The yard only says that a sail is obstructed. We keep by what.</summary>
    [HarmonyPatch(typeof(ShipyardSailColChecker), "ShowObstructionOutline")]
    internal static class NameObstructions
    {
        private static readonly ConditionalWeakTable<ShipyardSailColChecker, HashSet<GameObject>> Hits =
            new ConditionalWeakTable<ShipyardSailColChecker, HashSet<GameObject>>();

        /// <summary>The game's own outline needs the ship the player is on. We also check sails after loading, when there may be none.</summary>
        private static bool Prefix() => GameState.currentShipyard && GameState.currentBoat;

        private static void Postfix(ShipyardSailColChecker __instance, GameObject obstructingObject) => Add(__instance, obstructingObject);

        internal static void Add(ShipyardSailColChecker checker, GameObject hit)
        {
            HashSet<GameObject> hits = Hits.GetOrCreateValue(checker);
            if (checker.collisionsWithOther + checker.collisionsWithSails <= 1) // a new check
                hits.Clear();
            hits.Add(hit);
        }

        /// <summary>Sails, and objects of the copy of the ship that people walk on.</summary>
        public static IEnumerable<GameObject> HitBy(ShipyardSailColChecker checker) =>
            Hits.TryGetValue(checker, out HashSet<GameObject> hits) ? hits : Enumerable.Empty<GameObject>();

        /// <summary>Names of the masts it hits. Null among them stands for the hull and what is built on it.</summary>
        public static List<string> Of(ShipyardSailColChecker checker, IEnumerable<Mast> masts)
        {
            List<string> names = HitBy(checker).Where(h => h && !h.GetComponent<Sail>())
                .Select(h => masts.FirstOrDefault(m => h.transform.IsChildOf(m.walkColMast))).Select(m => m ? m.name : null).Distinct().ToList();
            return names.Count > 0 ? names : new List<string> { null };
        }
    }

    /// <summary>Of two sails that touch, the yard doesn't say which.</summary>
    [HarmonyPatch(typeof(ShipyardSailColChecker), "OnTriggerEnter")]
    internal static class KeepTouchingSails
    {
        internal static readonly AccessTools.FieldRef<ShipyardSailColChecker, Sail> SailOf = AccessTools.FieldRefAccess<ShipyardSailColChecker, Sail>("sail");

        private static void Prefix(ShipyardSailColChecker __instance, out int __state) => __state = __instance.collisionsWithSails;

        private static void Postfix(ShipyardSailColChecker __instance, Collider other, int __state)
        {
            if (__instance.collisionsWithSails <= __state)
                return;
            var touched = other.GetComponentsInParent<ShipyardSailColChecker>(true).FirstOrDefault();
            if (touched && SailOf(touched))
                NameObstructions.Add(__instance, SailOf(touched).gameObject);
        }
    }

    /// <summary>
    /// The yard's text about the selected sail (its area and how far it can swing, and its weight with NANDTweaks) for the one
    /// selected in our window. The yard takes it for its own only while it writes: its keys and buttons would change the sail
    /// without our layout knowing.
    /// </summary>
    [HarmonyPatch(typeof(ShipyardUI), nameof(ShipyardUI.UpdateDescriptionText))]
    internal static class YardSailText
    {
        private static readonly AccessTools.FieldRef<ShipyardSailInstaller, Sail> Selected = AccessTools.FieldRefAccess<ShipyardSailInstaller, Sail>("selectedSail");

        private static Sail shown;
        private static float next;

        /// <summary>Null for none. Call it all the time: the swing is measured some time after a change.</summary>
        internal static void Show(Sail sail)
        {
            if (ReferenceEquals(sail, shown) && (!sail || Time.unscaledTime < next))
                return;
            shown = sail;
            next = Time.unscaledTime + 0.5f;
            if (GameState.currentShipyard && ShipyardUI.instance)
                ShipyardUI.instance.UpdateDescriptionText();
        }

        internal class Swapped
        {
            public ShipyardSailInstaller Yard;
            public Sail Own;
        }

        [HarmonyPriority(Priority.First)]
        private static void Prefix(out Swapped __state)
        {
            __state = null;
            ShipyardSailInstaller yard = shown && GameState.currentShipyard ? GameState.currentShipyard.sailInstaller : null;
            if (!yard)
                return;
            __state = new Swapped { Yard = yard, Own = Selected(yard) };
            Selected(yard) = shown;
        }

        /// <summary>After what other mods add to the text.</summary>
        private static void Finalizer(Swapped __state)
        {
            if (__state != null)
                Selected(__state.Yard) = __state.Own;
        }
    }

    // The mouse belongs to our window while it is on it.

    [HarmonyPatch(typeof(MouseButtonPointer), "DoRaycast")]
    internal static class KeepYardButtonsQuiet
    {
        private static bool Prefix(ref GoPointerButton ___pointedAtButton)
        {
            if (!EditorWindow.HasMouse)
                return true;
            ___pointedAtButton = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(ShipyardCameraRotator), "Update")]
    internal static class KeepCameraStill
    {
        /// <summary>Letting go of the button must still get through, or the camera would never stop turning.</summary>
        private static bool Prefix() => !(EditorWindow.HasMouse && Input.GetMouseButtonDown(0));
    }
}
