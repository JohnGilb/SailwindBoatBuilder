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
        private const float Room = 0.14f;

        /// <summary>Between winches on deck, so that each can be got at.</summary>
        private const float DeckRoom = 0.3f;

        // Aft first, then the sides; the quarters only when those are taken, as a thin mast has no room for all eight.
        private static readonly int[] Steps = { 4, 2, 6, 0, 3, 5, 1, 7 };

        /// <returns>How many lines are still without a winch.</returns>
        public static int PlaceRest(ShipLayout layout, IRigCatalog catalog, IHull hull)
        {
            int left = 0;
            foreach (KeyValuePair<MastSpec, List<Need>> mast in WinchNeeds.ByMast(layout, catalog))
                foreach (Need need in mast.Value.Where(n => !n.Met))
                {
                    if (need.Met) // placed with its partner
                        continue;
                    if (need.Line == WinchSpec.List.Halyard)
                        need.Sail.Halyard = Ring(layout, mast.Key, catalog, hull);
                    else if (need.Line == WinchSpec.List.Middle)
                        need.Sail.Middle = OnDeck(layout, WinchSpec.List.Middle, new Vector3(0f, 0f, mast.Key.Foot.z - 6f), hull);
                    else
                        PlacePair(layout, need, mast.Key, catalog, hull);
                    if (!need.Met)
                        left++;
                }
            return left;
        }

        private static WinchSpec Ring(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            mast = OnDeck(layout, mast, catalog, hull);
            WinchSpec model = hull.Winches(WinchSpec.List.Halyard).FirstOrDefault();
            MastInfo stock = catalog.Mast(mast.Template);
            if (model == null || stock == null)
                return null;
            float deck = Deck(hull, mast.Foot);
            for (int row = 0; row < 4; row++)
                foreach (int step in Steps)
                {
                    WinchSpec winch = model.OnMast(mast, stock.Radius * mast.Scale, step, deck - mast.Foot.y + ChestHeight + row * 0.35f);
                    if (IsFree(layout, winch.Position, Room))
                        return winch;
                }
            return null;
        }

        /// <summary>A topmast's halyards are worked from the mast it stands on, down on deck.</summary>
        private static MastSpec OnDeck(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            while (!hull.Surfaces(mast.Foot.x, mast.Foot.z).Any(y => Mathf.Abs(y - mast.Foot.y) <= LayoutRules.FootReach)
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
            var beside = new[] { new Vector2(0f, -0.6f), new Vector2(0.6f, 0f), new Vector2(-0.6f, 0f), new Vector2(0f, 0.6f) };
            List<float> decks = beside.Select(b => Standing(hull.Surfaces(foot.x + b.x, foot.z + b.y), foot.y))
                .Where(y => y != null).Select(y => y.Value).ToList();
            return decks.Count > 0 ? decks.Min() : foot.y;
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

        private static void PlacePair(ShipLayout layout, Need need, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            SailSpec sail = need.Sail;
            WinchSpec there = sail.Port ?? sail.Starboard;
            if (there == null)
            {
                float behind = catalog.Sail(sail.Prefab).Staysail ? 3f : 5f;
                there = OnDeck(layout, WinchSpec.List.Starboard, new Vector3(2f, 0f, mast.Foot.z - behind), hull);
                if (there == null)
                    return;
                if (there.Position.x > 0f) sail.Starboard = there; else sail.Port = there;
            }
            WinchSpec partner = there.Mirror();
            if (sail.Port == null) sail.Port = partner; else sail.Starboard = partner;
        }

        /// <summary>
        /// The nearest free place where the ship has such a winch. When all are taken, beside one of them, along the ship.
        /// </summary>
        private static WinchSpec OnDeck(ShipLayout layout, WinchSpec.List line, Vector3 wanted, IHull hull)
        {
            bool sides = line != WinchSpec.List.Middle;
            List<WinchSpec> spots = hull.Winches(line).Where(w => !sides || Mathf.Abs(w.Position.x) > 0.3f)
                .OrderBy(w => Mathf.Abs(w.Position.z - wanted.z)).ToList();
            foreach (float shift in new[] { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f })
                foreach (WinchSpec spot in spots)
                {
                    WinchSpec winch = spot.At(spot.Position + Vector3.forward * shift, spot.Angles);
                    if (IsFree(layout, winch.Position, DeckRoom) && (!sides || IsFree(layout, winch.Mirror().Position, DeckRoom)))
                        return winch;
                }
            return null;
        }

        private static bool IsFree(ShipLayout layout, Vector3 position, float room) =>
            LayoutEdits.Winches(layout).All(w => (w.Position - position).magnitude >= room);
    }
}
