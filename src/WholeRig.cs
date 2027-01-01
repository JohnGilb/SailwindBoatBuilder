using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The Swan mod's ships have rigs that are each one part: all masts, yards and stays drawn together, and the game's own masts
    /// in them with nothing to see. Those can only be hidden as a whole. They go by the names that mod gives them: that the masts
    /// have no model doesn't tell, as More Sailwind Sails puts an invisible one on her stays.
    /// </summary>
    public static class WholeRig
    {
        /// <summary>The topmost objects of such rigs, fitted or not. A ship with a choice of them has them in the yard's menu, and some are made later than others.</summary>
        public static List<Transform> Of(BoatRefs ship) => ship.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>())
            .Select(Top).Where(t => t).Distinct().ToList();

        private static Transform Top(Mast mast)
        {
            Transform top = null;
            for (Transform at = mast.transform.parent; at && !at.GetComponent<BoatRefs>(); at = at.parent)
                if (at.name.StartsWith("PEG_rig")) // the yard's option for it, or itself if there is no other to choose
                    top = at;
            return top;
        }

        public static bool Holds(IEnumerable<Transform> rigs, Mast mast) => rigs.Any(r => r && mast.transform.IsChildOf(r));

        /// <summary>
        /// All that is in them. To hide that and not the rig itself keeps its mod at peace: the Swan's sets up her masts anew
        /// whenever a rig is switched on, and the game does that at every change of the yard's order.
        /// </summary>
        public static IEnumerable<GameObject> Contents(BoatRefs ship, List<Transform> rigs)
        {
            Transform[] tops = rigs.Where(r => r).ToArray();
            Transform[] walked = tops.Select(r => WalkedOf(ship, r)).Where(w => w).ToArray();
            return tops.Concat(walked).SelectMany(t => t.Cast<Transform>())
                // What several rigs have in common lies beside them, and is switched along with them: spars, shrouds, the bowsprit.
                .Concat(tops.Concat(walked).Select(t => t.parent).Distinct().SelectMany(p => p.Cast<Transform>()).Where(IsShared))
                .Select(t => t.gameObject);
        }

        private static bool IsShared(Transform part) => part.name.StartsWith("PEG_body_rig_") || part.name.StartsWith("PEG_pp_rig_");

        private static Transform WalkedOf(BoatRefs ship, Transform rig)
        {
            var option = rig.GetComponent<BoatPartOption>();
            if (option && option.walkColObject)
                return option.walkColObject.transform;
            return ship.walkCol ? ship.walkCol.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == rig.name + "_walk") : null;
        }
    }
}
