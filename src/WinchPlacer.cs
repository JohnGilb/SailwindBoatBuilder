using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// "Place the rest for me": a winch for every line that has none. Halyards go in a ring around their mast, at the height of
    /// someone standing on deck. Sheets go where the ship's builders put sheet winches, near the sail, both sides alike.
    /// Winches that are there already are left alone.
    /// </summary>
    public static class WinchPlacer
    {
        private const float ChestHeight = 1.1f, Headroom = 1.7f;

        /// <summary>Two winches closer than this look like one.</summary>
        internal const float Room = 0.14f;

        /// <summary>Between winches on deck, so that each can be got at.</summary>
        private const float DeckRoom = 0.3f;

        // Aft first, then the sides; the quarters only when those are taken, as a thin mast has no room for all eight.
        private static readonly int[] Steps = { 4, 2, 6, 0, 3, 5, 1, 7 };

        /// <returns>How many of them are still without a winch.</returns>
        /// <param name="which">Only these; all if null.</param>
        public static int PlaceRest(ShipLayout layout, IRigCatalog catalog, IHull hull, System.Func<Need, bool> which = null)
        {
            int left = 0;
            foreach (KeyValuePair<SparSpec, List<Need>> spar in WinchNeeds.ByMast(layout, catalog))
                foreach (Need need in spar.Value.Where(n => !n.Met && (which == null || which(n))))
                {
                    if (need.Met) // placed with its partner
                        continue;
                    var sprit = spar.Key as SpritSpec;
                    if (sprit != null && PlaceAsBuilt(layout, need, sprit, catalog, hull))
                        continue;
                    // The nearest mast has to do for a bowsprit whose own places are taken.
                    MastSpec mast = spar.Key as MastSpec ?? layout.Masts.OrderBy(m => Mathf.Abs(m.Foot.z - sprit.At.z)).FirstOrDefault();
                    float z = sprit?.At.z ?? mast.Foot.z;
                    if (need.Line == WinchSpec.List.Halyard)
                        need.Sail.Halyard = mast == null ? null : Ring(layout, mast, catalog, hull);
                    else if (need.Line == WinchSpec.List.Middle)
                        need.Sail.Middle = OnDeck(layout, WinchSpec.List.Middle, new Vector3(0f, 0f, z - 6f), hull);
                    else
                        PlacePair(layout, need, z, catalog, hull);
                    if (!need.Met)
                        left++;
                }
            return left;
        }

        /// <summary>Where the bowsprit's own winches are, if there is still something there to hold them.</summary>
        private static bool PlaceAsBuilt(ShipLayout layout, Need need, SpritSpec sprit, IRigCatalog catalog, IHull hull)
        {
            bool sheet = need.Line == WinchSpec.List.Port || need.Line == WinchSpec.List.Starboard;
            WinchSpec winch = Free(need.Line);
            if (winch == null || !sheet)
            {
                if (winch != null)
                    need.Sail.SetWinch(need.Line, winch);
                return winch != null;
            }
            WinchSpec.List across = need.Line == WinchSpec.List.Port ? WinchSpec.List.Starboard : WinchSpec.List.Port;
            WinchSpec other = need.Sail.Winch(across) ?? Free(across);
            if (other == null)
                return false;
            need.Sail.SetWinch(need.Line, winch);
            need.Sail.SetWinch(across, other);
            return true;

            WinchSpec Free(WinchSpec.List line) => hull.WinchesOf(sprit.Template, line).FirstOrDefault(w => IsFree(layout, w.Position, Room)
                && (hull.HoldsWinch(w.Position) || layout.Masts.Any(m => catalog.Mast(m.Template) is MastInfo stock && LayoutEdits.IsOn(m, stock, w.Position))));
        }

        private static WinchSpec Ring(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            mast = OnDeck(layout, mast, catalog, hull);
            WinchSpec model = hull.Winches(WinchSpec.List.Halyard).FirstOrDefault();
            if (model == null || catalog.Mast(mast.Template) == null)
                return null;
            float deck = WorkDeck(hull, mast.Foot);
            for (int row = 0; row < 4; row++)
                foreach (int step in Steps)
                {
                    WinchSpec winch = WinchSeat.On(mast, catalog, model, step * 45f, deck - mast.Foot.y + ChestHeight + row * 0.35f);
                    if (IsFree(layout, winch.Position, Room))
                        return winch;
                }
            return null;
        }

        /// <summary>A topmast's halyards are worked from the mast it stands on, down on deck.</summary>
        private static MastSpec OnDeck(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            while (!LayoutRules.StandsOnShip(mast, hull, catalog)
                   && LayoutEdits.Below(layout, mast, catalog) is MastSpec below)
                mast = below;
            return mast;
        }

        /// <summary>
        /// Where a person stands to work a winch on a mast: beside it, as beams often hold the mast itself. The mast's foot
        /// may be down on the keel, and roofs may lie above.
        /// </summary>
        public static float Deck(IHull hull, Vector3 foot)
        {
            List<float> decks = Beside.Select(b => Standing(Wide(hull, foot.x + b.x, foot.z + b.y), foot.y))
                .Where(y => y != null).Select(y => y.Value).ToList();
            return decks.Count > 0 ? decks.Min() : foot.y;
        }

        /// <summary>
        /// The deck where halyards are worked at a mast that goes through several, as it may be stepped in a cabin or in the hold: the
        /// one that fits the nearest halyard of her builders'.
        /// </summary>
        public static float WorkDeck(IHull hull, Vector3 foot)
        {
            float lowest = Deck(hull, foot);
            List<WinchSpec> hers = hull.Winches(WinchSpec.List.Halyard);
            if (hers.Count == 0)
                return lowest;
            float worked = hers.OrderBy(w => new Vector2(w.Position.x - foot.x, w.Position.z - foot.z).sqrMagnitude).First().Position.y - ChestHeight;
            return Beside.Select(b => Wide(hull, foot.x + b.x, foot.z + b.y)).SelectMany(Decks).Where(y => y > lowest).Concat(new[] { lowest })
                .OrderBy(y => Mathf.Abs(y - worked)).First();
        }

        private static readonly Vector2[] Beside = { new Vector2(0f, -0.6f), new Vector2(0.6f, 0f), new Vector2(-0.6f, 0f), new Vector2(0f, 0.6f) };

        /// <summary>The surfaces with room to stand up on them.</summary>
        private static IEnumerable<float> Decks(List<float> surfaces) => surfaces.Where(y => !surfaces.Any(o => o > y && o - y <= Headroom));

        /// <summary>
        /// The highest deck at a place: the main deck, or the roof or poop over it. That of most places around, so that an open hatch,
        /// a step or a chest beside it doesn't count. Null if she has none there.
        /// </summary>
        public static float? TopDeck(IHull hull, Vector3 foot)
        {
            var around = new[] { Vector2.zero, new Vector2(0f, -0.6f), new Vector2(0.6f, 0f), new Vector2(-0.6f, 0f), new Vector2(0f, 0.6f) };
            List<float> tops = around.Select(b => Wide(hull.Bare, foot.x + b.x, foot.z + b.y)).Where(d => d.Count > 0).Select(d => d.Max()).OrderBy(y => y).ToList();
            return tops.Count == 0 ? (float?)null : tops[tops.Count / 2];
        }

        /// <summary>Down through the decks to her bottom, as far as the rules let a mast go. Null if there is nothing there.</summary>
        public static float? Bottom(IHull hull, Vector3 foot)
        {
            List<float> floors = hull.Floors(foot.x, foot.z).Where(y => y >= hull.DeepestFoot - LayoutRules.FootReach).ToList();
            return floors.Count == 0 ? (float?)null : floors.Min();
        }

        /// <summary>The surfaces that go on to a side. A keelson doesn't.</summary>
        private static List<float> Wide(IHull hull, float x, float z) => Wide(hull.Surfaces, x, z);

        private static List<float> Wide(System.Func<float, float, List<float>> surfaces, float x, float z)
        {
            const float aside = 0.3f, step = 0.3f;
            List<float> sides = surfaces(x - aside, z).Concat(surfaces(x + aside, z)).ToList();
            return surfaces(x, z).Where(y => sides.Any(s => Mathf.Abs(s - y) < step)).ToList();
        }

        /// <summary>The lowest surface with room to stand up.</summary>
        private static float? Standing(List<float> surfaces, float foot)
        {
            List<float> sorted = surfaces.Where(y => y > foot - 0.3f).OrderBy(y => y).ToList();
            for (int i = 0; i < sorted.Count; i++)
                if (i == sorted.Count - 1 || sorted[i + 1] - sorted[i] > Headroom)
                    return sorted[i];
            return null;
        }

        private static void PlacePair(ShipLayout layout, Need need, float z, IRigCatalog catalog, IHull hull)
        {
            SailSpec sail = need.Sail;
            WinchSpec there = sail.Port ?? sail.Starboard;
            if (there == null)
            {
                float behind = catalog.Sail(sail.Prefab).Staysail ? 3f : 5f;
                there = OnDeck(layout, WinchSpec.List.Starboard, new Vector3(2f, 0f, z - behind), hull);
                if (there == null)
                    return;
                if (there.Position.x > 0f) sail.Starboard = there; else sail.Port = there;
            }
            WinchSpec partner = there.Mirror();
            if (sail.Port == null) sail.Port = partner; else sail.Starboard = partner;
        }

        /// <summary>
        /// The nearest free place where the ship has such a winch. When all are taken, beside one of them, along the ship. Without
        /// any, as when hers were on a rig that is gone, a sheet in the middle goes on deck.
        /// </summary>
        private static WinchSpec OnDeck(ShipLayout layout, WinchSpec.List line, Vector3 wanted, IHull hull)
        {
            bool sides = line != WinchSpec.List.Middle;
            List<WinchSpec> spots = hull.Winches(line).Where(w => !sides || Mathf.Abs(w.Position.x) > 0.3f)
                .OrderBy(w => Mathf.Abs(w.Position.z - wanted.z)).ToList();
            WinchSpec loose = null;
            foreach (float shift in new[] { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f })
                foreach (WinchSpec spot in spots)
                {
                    WinchSpec winch = spot.At(spot.Position + Vector3.forward * shift, spot.Angles);
                    if (!IsFree(layout, winch.Position, DeckRoom) || sides && !IsFree(layout, winch.Mirror().Position, DeckRoom))
                        continue;
                    if (hull.HoldsWinch(winch.Position) && (!sides || hull.HoldsWinch(winch.Mirror().Position)))
                        return winch;
                    loose = loose ?? winch;
                }
            return (sides ? null : OnTheMiddle(layout, line, wanted.z, hull)) ?? loose;
        }

        private static WinchSpec OnTheMiddle(ShipLayout layout, WinchSpec.List line, float z, IHull hull)
        {
            const float step = 0.5f, fromMast = 0.5f;
            WinchSpec model = new[] { line, WinchSpec.List.Halyard, WinchSpec.List.Starboard }.SelectMany(hull.Winches).FirstOrDefault();
            if (model == null)
                return null;
            for (int i = 0; i < 50; i++)
            {
                float at = z + (i % 2 == 0 ? i / 2 : -(i + 1) / 2) * step;
                List<float> surfaces = hull.Surfaces(0f, at);
                if (surfaces.Count == 0 || layout.Masts.Any(m => Mathf.Abs(m.Foot.z - at) < fromMast))
                    continue;
                WinchSpec winch = model.At(new Vector3(0f, surfaces.Max() + WinchSpots.Gap, at), LayoutEdits.Facing(Vector3.up, model.Angles));
                if (IsFree(layout, winch.Position, DeckRoom) && hull.HoldsWinch(winch.Position) && WinchSpots.InReach(hull, winch.Position))
                    return winch;
            }
            return null;
        }

        private static bool IsFree(ShipLayout layout, Vector3 position, float room) =>
            LayoutEdits.Winches(layout).All(w => (w.Position - position).magnitude >= room);
    }
}
