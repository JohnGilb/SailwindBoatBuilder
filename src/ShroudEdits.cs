using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Shrouds: which masts need them, and where their ropes end. Their feet are looked for when the rig changes and kept in the
    /// layout, as there is nothing to find them with while a save is being loaded.
    /// </summary>
    public static class ShroudEdits
    {
        /// <summary>The Captain's choice, in the config: whether a mast must have them.</summary>
        public static Func<bool> Required = () => true;

        private const float HighestWithout = 8f; // above the deck
        public const int MostRopes = 5;
        private const float FurthestOut = 9f;
        private const float Inboard = 0.08f; // from the edge of the rail
        private const float LowestRail = 1f, HighestRail = 1.8f; // below and above the deck at the mast
        private const float NarrowestFoot = 0.35f;
        private const float WidestApart = 1.5f;
        /// <summary>How far the Captain may put them from the rail, and from the mast.</summary>
        public const float FurthestIn = 6f, FurthestBeyond = 1.5f, Lowest = 4f, MostUp = 3f, FurthestFore = 6f, FurthestAft = 10f;

        // ---- The rule ----

        /// <summary>A mast has some, or is let off: as it came, short, a topmast, or one that has none in the base game.</summary>
        public static bool Lacks(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            MastInfo stock = catalog.Mast(mast.Template);
            if (mast.KeepFittings || mast.Shrouds != null || stock == null || LayoutEdits.Below(layout, mast, catalog) != null)
                return false;
            if (!stock.Shrouds && mast.Scale <= stock.Scale + 0.001f)
                return false;
            // Built before there was this rule, and left alone since.
            if (hull.AsSheCame(mast.Name) is MastSpec came && came.Shrouds == null && !came.KeepFittings && (came.Foot - mast.Foot).magnitude < 0.01f
                && Vector3.Distance(came.Lean, mast.Lean) < 0.1f && Mathf.Abs(came.Scale - mast.Scale) < 0.001f)
                return false;
            return mast.Foot.y + StayMath.Turned(mast.Lean, Vector3.up * stock.Length * mast.Scale).y - Deck(layout, mast, catalog, hull) > HighestWithout;
        }

        // ---- Fitting ----

        /// <summary>New ones, sized for the mast. Null if there is nowhere to make them fast.</summary>
        public static ShroudSpec For(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            MastInfo stock = catalog.Mast(mast.Template);
            if (stock == null)
                return null;
            float length = stock.Length * mast.Scale;
            var spec = new ShroudSpec
            {
                Ropes = length < 20f ? 2 : 3,
                Down = Mathf.Min(0.3f, length * 0.05f),
                Aft = Mathf.Round(Mathf.Clamp(length * 0.03f, 0.2f, 0.8f) * 20f) / 20f,
                Apart = Mathf.Round(Mathf.Clamp(length * 0.045f, 0.3f, 1f) * 20f) / 20f,
                Radius = Mathf.Clamp(length * 0.0015f, 0.015f, 0.035f),
                Ratlines = mast.Nest != null // or nobody gets up there
            };
            // Of a mast that leans, they go by where it passes the deck, and the last one pulls against its rake.
            Vector3 head = Top(mast, spec, catalog), way = head - mast.Foot;
            float deck = Deck(layout, mast, catalog, hull), passes = mast.Foot.z + way.z * Mathf.Clamp01((deck - mast.Foot.y) / Mathf.Max(1f, way.y));
            spec.Aft += Mathf.Round((mast.Foot.z - passes) * 20f) / 20f;
            float raked = passes - head.z, reached = mast.Foot.z - passes;
            if (raked > 0f)
                spec.Apart = Mathf.Round(Mathf.Clamp((raked - (spec.Aft - reached)) / (spec.Ropes - 1), spec.Apart, WidestApart) * 20f) / 20f;
            return Settle(layout, mast, spec, catalog, hull) ? spec : null;
        }

        /// <summary>Finds the feet of a mast's shrouds again. False if there is nowhere for any of them.</summary>
        public static bool Settle(ShipLayout layout, MastSpec mast, ShroudSpec spec, IRigCatalog catalog, IHull hull)
        {
            Vector3 masthead = Top(mast, spec, catalog);
            float lowest = Deck(layout, mast, catalog, hull);
            var rails = new[] { lowest }.Concat(Above(hull, mast.Foot, lowest)).Select(deck => new { Port = Side(-1f, deck), Starboard = Side(1f, deck) }).ToList();
            List<float> wide = rails.Select(r => r.Port.Count > 0 && r.Starboard.Count > 0 ? r.Starboard.Max(f => f.x) : 0f).ToList();
            // Through an open hatch one sees down into the hold, where there is no rail, or only the edge of the hatch. Then it
            // is the highest deck that goes out as far as any: those between have only ledges on the outside of the hull.
            const float farther = 1f;
            float widest = wide.Max();
            int best = wide[0] > 0f && wide[0] > widest - farther ? 0 : wide.FindLastIndex(w => w > widest - farther);
            // A mast on the keel has the inside of the hull beside it, and ropes to that would go through the deck.
            bool Open(int i) => wide[i] > 0f && rails[i].Port.Concat(rails[i].Starboard).All(f => !IsCovered(hull, f, masthead));
            if (!Open(best))
            {
                int open = Enumerable.Range(0, rails.Count).LastOrDefault(i => wide[i] > widest - farther && Open(i));
                best = Open(open) ? open : best;
            }
            // Only now to where the Captain wants them, or moving them could change which rail they are measured from.
            spec.Port = Moved(rails[best].Port, -1f);
            spec.Starboard = Moved(rails[best].Starboard, 1f);
            return wide[best] > 0f && spec.Port.Count > 0 && spec.Starboard.Count > 0;

            List<Vector3> Side(float side, float deck)
            {
                var feet = new List<Vector3>();
                for (int i = 0; i < spec.Ropes; i++)
                    if (Rail(hull, side, mast.Foot.z - spec.Aft - i * spec.Apart, deck) is Vector3 foot && foot.y < masthead.y - 1f)
                        feet.Add(foot);
                return feet;
            }

            List<Vector3> Moved(List<Vector3> rail, float side) => rail
                .Select(r => new Vector3(side * Mathf.Max(NarrowestFoot, Mathf.Abs(r.x) + spec.Out), r.y + spec.Up, r.z))
                .Where(f => f.y < masthead.y - 1f).ToList();
        }

        /// <summary>
        /// The same shrouds, with the foremost foot where the Captain points, and the others following the rail as far from it.
        /// Null if there is no rail abreast of that place, or it is too far off.
        /// </summary>
        public static ShroudSpec At(ShipLayout layout, MastSpec mast, Vector3 point, IRigCatalog catalog, IHull hull)
        {
            ShroudSpec was = mast.Shrouds ?? For(layout, mast, catalog, hull);
            float aft = mast.Foot.z - point.z;
            if (was == null || aft < -FurthestFore || aft > FurthestAft || Mathf.Abs(point.x) < NarrowestFoot)
                return null;
            var spec = new ShroudSpec { Ropes = was.Ropes, Down = was.Down, Aft = aft, Apart = was.Apart, Radius = was.Radius, Ratlines = was.Ratlines };
            if (!Settle(layout, mast, spec, catalog, hull))
                return null;
            List<Vector3> feet = point.x < 0f ? spec.Port : spec.Starboard;
            if (Mathf.Abs(feet[0].z - point.z) > 0.01f)
                return null;
            spec.Out = Mathf.Abs(point.x) - Mathf.Abs(feet[0].x);
            spec.Up = point.y - feet[0].y;
            return spec.Out >= -FurthestIn && spec.Out <= FurthestBeyond && spec.Up >= -Lowest && spec.Up <= MostUp
                && Settle(layout, mast, spec, catalog, hull) ? spec : null;
        }

        /// <summary>The rope from there to the masthead goes through a deck or a roof.</summary>
        private static bool IsCovered(IHull hull, Vector3 foot, Vector3 masthead)
        {
            const float clear = 0.4f, step = 0.5f, farthest = 6f;
            Vector3 way = (masthead - foot).normalized;
            for (float at = clear; at < farthest; at += step)
            {
                Vector3 low = foot + way * at, high = low + way * step;
                if (hull.Bare(low.x, low.z).Any(y => y >= low.y && y < high.y))
                    return true;
            }
            return false;
        }

        /// <summary>The decks over this one, from the lowest up.</summary>
        private static IEnumerable<float> Above(IHull hull, Vector3 foot, float deck)
        {
            const float headroom = 1.5f, beside = 0.6f;
            float last = deck;
            foreach (float y in hull.Bare(foot.x - beside, foot.z).Concat(hull.Bare(foot.x + beside, foot.z)).OrderBy(y => y).ToList())
                if (y > last + headroom)
                    yield return last = y;
        }

        /// <summary>After any change: feet follow their masts, and with fit, masts that need shrouds get them.</summary>
        public static void Follow(ShipLayout layout, IRigCatalog catalog, IHull hull, bool fit)
        {
            foreach (MastSpec mast in layout.Masts)
            {
                if (mast.KeepFittings)
                    mast.Shrouds = null; // her builders' are still there
                else if (mast.Shrouds != null)
                    Settle(layout, mast, mast.Shrouds, catalog, hull);
                else if (fit && Required() && Lacks(layout, mast, catalog, hull))
                    mast.Shrouds = For(layout, mast, catalog, hull);
            }
        }

        /// <summary>Where the ropes begin, on the mast. In the ship's frame.</summary>
        public static Vector3 Top(MastSpec mast, ShroudSpec spec, IRigCatalog catalog) =>
            mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * Mathf.Max(0.5f, (catalog.Mast(mast.Template)?.Length ?? 0f) * mast.Scale - spec.Down));

        /// <summary>The deck the mast stands on, or the lowest of the masts below it.</summary>
        private static float Deck(ShipLayout layout, MastSpec mast, IRigCatalog catalog, IHull hull)
        {
            for (int i = 0; i < 5 && LayoutEdits.Below(layout, mast, catalog) is MastSpec below; i++)
                mast = below;
            return WinchPlacer.Deck(hull, mast.Foot);
        }

        /// <summary>The top of the rail, or the edge of the deck where there is none.</summary>
        private static Vector3? Rail(IHull hull, float side, float z, float deck)
        {
            float? At(float x)
            {
                List<float> there = hull.Bare(side * x, z).Where(y => y > deck - LowestRail && y < deck + HighestRail).ToList();
                return there.Count == 0 ? (float?)null : there.Max();
            }
            float inside = 0f;
            // From the outside in, as there may be gaps in the deck.
            for (float x = FurthestOut; x > 0f && inside == 0f; x -= 0.25f)
                if (At(x) != null)
                    inside = x;
            if (inside == 0f)
                return null;
            float outside = inside + 0.25f;
            for (int i = 0; i < 3; i++)
            {
                float middle = (inside + outside) / 2f;
                if (At(middle) != null) inside = middle; else outside = middle;
            }
            if (inside < NarrowestFoot)
                return null;
            float foot = Mathf.Max(0f, inside - Inboard);
            return new Vector3(side * foot, At(foot) ?? At(inside).Value, z);
        }
    }

    /// <summary>
    /// Which of the game's own masts have shrouds. Many belong to the hull or to an option, so it can't be seen from the mast.
    /// From a survey of all of them in game 1.0.7.
    /// </summary>
    public static class StockShrouds
    {
        private static readonly HashSet<string> Without = new HashSet<string>
        {
            "20/mast_0_extension", "20/mast_1_extension", "30/mast_main_0_topmast", "30/mast_main_1_topmast", "40/mast_mizzen"
        };

        public static bool Has(int ship, string mast) => !Without.Contains(ship + "/" + mast);
    }
}
