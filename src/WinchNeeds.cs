using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>A line of a sail that has to come to a winch.</summary>
    public class Need
    {
        public SparSpec Spar;
        public SailSpec Sail;
        public WinchSpec.List Line;

        public WinchSpec Winch => Sail.Winch(Line);
        public bool Met => Winch != null;
    }

    public static class WinchNeeds
    {
        private static readonly WinchSpec.List[] AllLines =
            { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard };

        /// <summary>
        /// The lines of all sails on a mast or stay. Only the lowest square has sheets: those above it turn with it, also on
        /// a topmast. Sails that aren't in the game are left out.
        /// </summary>
        public static List<Need> Of(SparSpec spar, IRigCatalog catalog, ShipLayout layout = null)
        {
            SailSpec lowest = Follows(spar, catalog, layout) ? null : LowestSquare(spar, catalog);
            return (from sail in spar.Sails
                let info = catalog.Sail(sail.Prefab)
                where info != null
                from line in AllLines
                where info.Has(line) && (line == WinchSpec.List.Halyard || !info.Square || sail == lowest)
                select new Need { Spar = spar, Sail = sail, Line = line }).ToList();
        }

        /// <summary>Its squares turn with those on the mast below.</summary>
        private static bool Follows(SparSpec spar, IRigCatalog catalog, ShipLayout layout) =>
            layout != null && spar is MastSpec mast && LayoutEdits.SquaresBelow(layout, mast, catalog) != null;

        public static SailSpec LowestSquare(SparSpec spar, IRigCatalog catalog) =>
            spar.Sails.Where(s => catalog.Sail(s.Prefab)?.Square == true).OrderBy(s => s.Height).FirstOrDefault();

        /// <summary>
        /// What each mast has to find winches for: its own sails, and those on the stays that belong to it. In the order of
        /// the layout; masts that need nothing are there too. Bowsprits come last, on their own.
        /// </summary>
        public static List<KeyValuePair<SparSpec, List<Need>>> ByMast(ShipLayout layout, IRigCatalog catalog)
        {
            var all = layout.Masts.Select(m => new KeyValuePair<SparSpec, List<Need>>(m, Of(m, catalog, layout))).ToList();
            foreach (StaySpec stay in layout.Stays)
            {
                MastSpec mast = MastOf(layout, stay, catalog);
                if (mast != null)
                    all.First(m => m.Key == mast).Value.AddRange(Of(stay, catalog));
            }
            all.AddRange(layout.Bowsprits.Select(b => new KeyValuePair<SparSpec, List<Need>>(b, Of(b, catalog))));
            return all;
        }

        /// <summary>The mast its upper end is fixed to, or else the one nearest to its middle.</summary>
        public static MastSpec MastOf(ShipLayout layout, StaySpec stay, IRigCatalog catalog)
        {
            if (!StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower))
                return null;
            foreach (Anchor end in new[] { stay.From, stay.To })
            {
                MastSpec on = layout.Masts.FirstOrDefault(m => m.Name == end.On);
                if (on != null && (upper - (on.Foot + StayMath.Turned(on.Lean, end.At * on.Scale))).magnitude < 0.001f)
                    return on;
            }
            Vector3 middle = (upper + lower) / 2f;
            return layout.Masts.OrderBy(m => StayMath.DistanceToMast(m, catalog.Mast(m.Template)?.Length ?? 0f, middle)).FirstOrDefault();
        }

        /// <summary>
        /// After squares were added, taken off or moved: the sheet winches go to the square that is the lowest now. Those on
        /// a topmast above other squares lose theirs, except on a stock rig, which stays as the game had it.
        /// </summary>
        public static void Settle(SparSpec spar, IRigCatalog catalog, ShipLayout layout = null)
        {
            if (layout?.FromStock == false && Follows(spar, catalog, layout))
                foreach (SailSpec square in spar.Sails.Where(s => catalog.Sail(s.Prefab)?.Square == true))
                    square.Port = square.Starboard = null;
            SailSpec lowest = LowestSquare(spar, catalog);
            if (lowest == null || lowest.Port != null || lowest.Starboard != null)
                return;
            SailSpec holder = spar.Sails.FirstOrDefault(s => catalog.Sail(s.Prefab)?.Square == true && (s.Port != null || s.Starboard != null));
            if (holder == null)
                return;
            lowest.Port = holder.Port;
            lowest.Starboard = holder.Starboard;
            holder.Port = holder.Starboard = null;
        }
    }
}
