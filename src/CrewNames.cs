using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Virtual Crew shows the player's names for our sails. It goes on knowing them by the names of their masts in the game, which
    /// never change, so renaming one doesn't lose its groups and orders. Crew before API 1.4 doesn't ask, and shows those.
    /// </summary>
    internal static class CrewNames
    {
        private static bool tried;

        /// <summary>Once is enough: Crew asks for each sail. Not at the start, as Crew may come after us.</summary>
        internal static void Offer()
        {
            if (tried)
                return;
            tried = true;
            try
            {
                MethodInfo add = AccessTools.TypeByName("SailwindVirtualCrew.Api.CrewSails")?.GetMethod("AddNames", new[] { typeof(string), typeof(Func<GameObject, string>) });
                add?.Invoke(null, new object[] { Plugin.Id.Substring(Plugin.Id.LastIndexOf('.') + 1) + ".names", (Func<GameObject, string>)(sail => Of(sail.GetComponent<Sail>())) });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ship Builder] Virtual Crew can't show the names of sails: " + e.GetBaseException().Message);
            }
        }

        /// <summary>Null if it isn't ours, or the player gave no name.</summary>
        internal static string Of(Sail sail)
        {
            var mast = sail ? sail.GetComponentInParent<BuiltMast>() : null;
            return mast && mast.BySail.TryGetValue(sail.gameObject, out BuiltMast.Lines lines) && lines.Spec != null
                ? ShipLayout.LabelOf(mast.Spec, lines.Spec, sail.sailName) : null;
        }
    }
}
