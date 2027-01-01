using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>How a topmast stands on the mast below it on the ship both are from. In metres, along and across that mast.</summary>
    public class Joint
    {
        public MastRef On;
        /// <summary>From the origin of the lower mast down to the foot of the topmast.</summary>
        public float Overlap;
        /// <summary>From the lower mast's axis to the topmast's foot: x to starboard, z forward.</summary>
        public Vector3 Side;
    }

    /// <summary>
    /// Ships may have three masts on top of each other (the Cagafuego), which overlap by more the larger they are. Which belongs on
    /// which shows in where they stand.
    /// </summary>
    internal static class StockJoints
    {
        private static readonly Dictionary<Mast, List<Mast>> Ships = new Dictionary<Mast, List<Mast>>();

        private static List<Mast> Beside(Mast mast)
        {
            if (!Ships.TryGetValue(mast, out List<Mast> all) || all.Any(m => !m))
                Ships[mast] = all = mast.GetComponentsInParent<BoatRefs>(true)[0].GetComponentsInChildren<Mast>(true)
                    .Where(m => Rig.IsUpright(m) && !m.GetComponent<BuiltMast>() && SparShape.Model(m.gameObject)).ToList();
            return all;
        }

        /// <summary>The joint with this mast, or with the one it fits best. Null if there is none: it stands on deck.</summary>
        public static Joint Of(Mast upper, Mast lower = null)
        {
            Joint best = null;
            float least = float.MaxValue;
            foreach (Mast other in Beside(upper).Where(m => m != upper && (!lower || m == lower)))
                if (Between(upper, other, out float off) is Joint joint && off < least)
                {
                    least = off;
                    best = joint;
                }
            return best;
        }

        /// <summary>The masts of the same ship that were made to stand on this one.</summary>
        public static List<Mast> MadeFor(Mast lower)
        {
            var on = new MastRef(lower);
            return Beside(lower).Where(m => m != lower && Of(m)?.On.Is(on) == true).ToList();
        }

        private static Joint Between(Mast upper, Mast lower, out float off)
        {
            const float deepest = 6f, highest = 1.1f, widest = 1.2f, rise = 2f;
            Transform at = lower.transform;
            Quaternion toShip = Quaternion.Inverse(at.GetComponentsInParent<BoatRefs>(true)[0].transform.rotation);
            Vector3 up = toShip * at.forward, upperUp = toShip * upper.transform.forward;
            float lean = Vector3.Angle(up, upperUp);
            Vector3 foot = toShip * (upper.transform.position - at.position) - upperUp * Rig.MastLength(upper) * upper.transform.lossyScale.z;
            float along = Vector3.Dot(foot, up), length = Rig.MastLength(lower) * at.lossyScale.z;
            Vector3 side = Quaternion.Inverse(toShip * at.rotation * Quaternion.Inverse(Rig.Upright)) * (foot - up * along);
            off = side.magnitude + lean / 5f;
            return along > highest || along < -deepest || side.magnitude > widest || lean > 8f || along < rise - length ? null
                : new Joint { On = new MastRef(lower), Overlap = -along, Side = side };
        }
    }
}
