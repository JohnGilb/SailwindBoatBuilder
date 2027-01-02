using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Marks a mast we made, and keeps which winch works which line. The game hands winches out by a sail's place on the
    /// mast, so a sail added below another would take over its winches. We keep them by sail, and lay out the mast's
    /// winch lists to match before the game reads them.
    /// </summary>
    public class BuiltMast : MonoBehaviour
    {
        public class Lines
        {
            public SailSpec Spec;
            public GPButtonRopeWinch Halyard, Middle, Port, Starboard;
            public Transform HalyardPoint, HalyardPoint2, SheetPoint;
        }

        public SparSpec Spec;
        /// <summary>Sails whose mod is gone. They can't be hung, but stay in the layout until it is back.</summary>
        public readonly List<SailSpec> Missing = new List<SailSpec>();
        public float Mass;
        /// <summary>Where a halyard passes it, unless the sail says otherwise. From the top, in its own frame.</summary>
        public Vector3 HalyardPoint;
        /// <summary>Of a bowsprit: what people walk into there. Its sails hang before it and touch it.</summary>
        public Transform OwnPart;
        public readonly List<GPButtonRopeWinch> Winches = new List<GPButtonRopeWinch>();
        public readonly Dictionary<GameObject, Lines> BySail = new Dictionary<GameObject, Lines>();

        /// <summary>The lines of sails that were taken off at sea, by what they are in the layout.</summary>
        public readonly List<Lines> Stowed = new List<Lines>();

        /// <summary>It is being taken down, with its sails.</summary>
        public bool Clearing;

        /// <summary>A sail another mod hung just now, until it has been finished.</summary>
        public Lines Returned;

        /// <summary>The lines of the sail being added now; the game joins its ropes before we are given the sail.</summary>
        public Lines Pending;

        public void LayOutWinches(Mast mast)
        {
            mast.UpdateSailOrder();
            int count = mast.sails.Count;
            var halyard = new GPButtonRopeWinch[count];
            var middle = new GPButtonRopeWinch[count];
            var port = new GPButtonRopeWinch[count];
            var starboard = new GPButtonRopeWinch[count];
            var points = new Transform[count];
            var points2 = new Transform[count];
            var sheets = new Transform[count];

            // The lowest square takes the sheets, whichever square they were made for: in a shipyard squares can trade places.
            Lines sheeted = null;
            bool squareBelow = false;

            var laid = new Lines[count];
            for (int i = 0; i < count; i++)
            {
                GameObject sail = mast.sails[i];
                if (!BySail.TryGetValue(sail, out Lines lines))
                {
                    lines = Pending ?? HungByOthers(sail.GetComponent<Sail>());
                    if (lines == null)
                    {
                        Debug.LogWarning("[Ship Builder] " + sail.name + " on " + name + " has no winches of its own");
                        lines = new Lines { HalyardPoint = BySail.Values.Select(l => l.HalyardPoint).FirstOrDefault() ?? transform };
                    }
                    Pending = null;
                    BySail[sail] = lines;
                }
                if (sheeted == null && sail.GetComponent<Sail>().squareSail && lines.Port)
                    sheeted = lines;
                laid[i] = lines;
            }
            for (int i = 0; i < count; i++)
            {
                Lines lines = laid[i];
                GameObject sail = mast.sails[i];
                halyard[i] = lines.Halyard;
                middle[i] = lines.Middle;
                points[i] = lines.HalyardPoint;
                points2[i] = lines.HalyardPoint2;
                sheets[i] = lines.SheetPoint;

                bool square = sail.GetComponent<Sail>().squareSail;
                if (square && squareBelow)
                    continue; // turns with the square below, and has no sheets
                Lines turning = square && sheeted != null ? sheeted : lines;
                if (turning.Port) port[i] = turning.Port;
                if (turning.Starboard) starboard[i] = turning.Starboard;
                if (square)
                {
                    // The game reads a square's sheets from the first slot, wherever it hangs; other mods from its own.
                    // Lowland Craft joins them there, which on a mast with a gaff below would be the gaff's halyard winch.
                    if (turning.Port) port[0] = turning.Port;
                    if (turning.Starboard) starboard[0] = turning.Starboard;
                }
                squareBelow |= square;
            }

            // The game calls every slot without looking for empty ones. A winch may be listed twice: ropes are taken off
            // all of them first, then joined.
            GPButtonRopeWinch filler = Winches[0];
            for (int i = 0; i < count; i++)
            {
                if (!halyard[i]) halyard[i] = filler;
                if (!middle[i]) middle[i] = filler;
                if (!port[i]) port[i] = filler;
                if (!starboard[i]) starboard[i] = filler;
            }

            // The rest follow, so that a winch without a line is let go of and hidden.
            mast.reefWinch = halyard.Concat(Winches.Except(halyard)).ToArray();
            mast.midAngleWinch = middle;
            mast.leftAngleWinch = port;
            mast.rightAngleWinch = starboard;
            mast.mastReefAtt = points;
            mast.mastReefAttExtension = points2;
            mast.midRopeAtt = sheets;
        }

        /// <summary>
        /// Its lines, if another mod is hanging a sail at sea: those it had before it was stowed, or else none. It is in the
        /// layout in either case, or the next save would leave it out. Null in a shipyard, where sails are ours to add.
        /// </summary>
        private Lines HungByOthers(Sail sail)
        {
            if (GameState.currentShipyard)
                return null;
            SailSpec spec = Spec.Unstow(sail.prefabIndex, sail.GetCurrentInstallHeight());
            Lines lines = spec == null ? null : Stowed.FirstOrDefault(l => l.Spec == spec);
            if (lines != null)
                Stowed.Remove(lines);
            else
            {
                Debug.LogWarning("[Ship Builder] " + sail.name + " on " + name + " has no winches of its own; the yard's Ship Builder can give it some");
                if (spec == null)
                    Spec.Sails.Add(spec = new SailSpec { Prefab = sail.prefabIndex, Measured = true });
                lines = new Lines { Spec = spec, HalyardPoint = BySail.Values.Select(l => l.HalyardPoint).FirstOrDefault(p => p) ?? transform };
            }
            return Returned = lines;
        }

        /// <summary>After a sail was taken off at sea: keeps its lines for when it returns.</summary>
        public void Stow(GameObject sail, Lines lines)
        {
            BySail.Remove(sail);
            Spec.Sails.Remove(lines.Spec);
            Spec.Stowed.Add(lines.Spec);
            Stowed.Add(lines);
        }

        public void Forget()
        {
            foreach (GameObject gone in BySail.Keys.Where(s => !s).ToList())
                BySail.Remove(gone);
        }
    }
}
