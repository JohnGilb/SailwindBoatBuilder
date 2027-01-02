using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>The changes a Captain makes to a layout, with everything that has to come along.</summary>
    public static class LayoutEdits
    {
        /// <summary>
        /// Where the mouse takes a grip along the deck. Seen from low down it only goes fore and aft or across, whichever one
        /// sees from the side. All in the ship's frame. Null if the mouse points away from it.
        /// </summary>
        public static Vector3? Slide(Vector3 grip, Vector3 eye, Vector3 way)
        {
            const float low = 0.2f;
            Vector3 view = (grip - eye).normalized;
            Vector3 across = Mathf.Abs(view.y) > low ? Vector3.up : Mathf.Abs(view.x) > Mathf.Abs(view.z) ? Vector3.right : Vector3.forward;
            float along = Vector3.Dot(way, across);
            float distance = Mathf.Abs(along) < 0.02f ? -1f : Vector3.Dot(grip - eye, across) / along;
            if (distance <= 0f)
                return null;
            Vector3 at = eye + way * distance;
            return new Vector3(at.x, grip.y, at.z);
        }

        public const float SmallestMast = 0.5f, LargestMast = 1.5f, MostLean = 30f;
        public const float SmallestSail = 0.2f, LargestSail = 3f; // the game's own

        /// <summary>How far outside a mast's surface a winch still counts as fixed to it.</summary>
        private const float WinchReach = 0.35f;

        internal const float Gap = 0.05f; // between sails; the game counts touching as overlapping

        // ---- Masts ----

        public static MastSpec AddMast(ShipLayout layout, MastRef template, Vector3 foot)
        {
            string name = "built " + template.Name;
            for (int i = 2; layout.Spars().Any(s => s.Name == name); i++)
                name = "built " + template.Name + " " + i;
            var mast = new MastSpec { Name = name, Template = template, Foot = foot };
            layout.Masts.Add(mast);
            return mast;
        }

        /// <summary>
        /// Moves, leans, turns or scales a mast. The winches on it go along, whichever sails they work, and so do the points
        /// where halyards pass it. Its sails keep their size and their place along it. The masts that stand on it go along, too.
        /// </summary>
        /// <param name="hull">For the pulleys on deck, which follow the mast. If null they stay.</param>
        public static void Place(ShipLayout layout, MastSpec mast, IRigCatalog catalog, Vector3 foot, Vector3 lean, float turn, float scale, IHull hull = null)
        {
            var was = new MastSpec { Foot = mast.Foot, Lean = mast.Lean, Scale = mast.Scale };
            List<MastSpec> chain = layout.CarriedBy(mast.Name + " above", () => Above(layout, mast, catalog)).Where(layout.Masts.Contains).ToList();
            Dictionary<MastSpec, MastSpec> stood = chain.ToDictionary(m => m, m => new MastSpec { Foot = m.Foot, Lean = m.Lean });
            var moved = new HashSet<object>(); // where masts overlap a winch may count as on both
            PlaceOne(layout, mast, catalog, foot, lean, turn, scale, moved);
            if (hull != null)
                PulleySpots.Follow(layout, mast, was.Foot, catalog, hull);
            foreach (MastSpec above in chain)
            {
                // Apart as their sides are, and as far up the lower one as before.
                Vector3 at = StayMath.OnMast(was, stood[above].Foot) * scale;
                Vector3 leans = stood[above].Lean;
                if ((leans - was.Lean).sqrMagnitude < 0.0001f)
                    leans = lean;
                else if (lean != was.Lean)
                    leans = (Quaternion.Euler(lean) * Quaternion.Inverse(Quaternion.Euler(was.Lean)) * Quaternion.Euler(leans)).eulerAngles;
                PlaceOne(layout, above, catalog, foot + StayMath.Turned(lean, at), leans, above.Turn, above.Scale, moved);
                if (hull != null)
                    PulleySpots.Follow(layout, above, stood[above].Foot, catalog, hull);
            }
        }

        /// <summary>All masts that stand on this one, and on those, from the lowest up.</summary>
        public static List<MastSpec> Above(ShipLayout layout, MastSpec mast, IRigCatalog catalog)
        {
            var chain = new List<MastSpec> { mast };
            foreach (MastSpec other in layout.Masts.OrderBy(m => m.Foot.y))
                if (other != mast && chain.Contains(Below(layout, other, catalog)))
                    chain.Add(other);
            chain.Remove(mast);
            return chain;
        }

        private static void PlaceOne(ShipLayout layout, MastSpec mast, IRigCatalog catalog, Vector3 foot, Vector3 lean, float turn, float scale, HashSet<object> moved)
        {
            MastInfo stock = catalog.Mast(mast.Template);
            var before = new MastSpec { Template = mast.Template, Foot = mast.Foot, Lean = mast.Lean, Turn = mast.Turn, Scale = mast.Scale, KeepFittings = mast.KeepFittings, Rail = mast.Rail };
            RailFrame rail = RailFrame.Of(before, stock), railNow = null;
            List<WinchSpec> fixedToIt = stock == null ? new List<WinchSpec>()
                : layout.CarriedBy(mast.Name, () => Winches(layout).Where(w => IsOn(before, stock, w.Position))).Where(w => !moved.Contains(w)).ToList();
            moved.UnionWith(fixedToIt.Cast<object>());
            List<PointSpec> pulleys = stock == null ? new List<PointSpec>()
                : layout.CarriedBy(mast.Name + " pulleys on it", () => layout.Spars().SelectMany(s => s.Sails.Concat(s.Stowed)).Select(s => s.SheetPoint)
                    .Where(p => p != null && IsOn(before, stock, p.At))).Where(p => !moved.Contains(p)).ToList();
            moved.UnionWith(pulleys.Cast<object>());

            mast.Nest = NestSpec.On(mast, layout, catalog); // the game's own is shaped for its place too
            mast.Foot = foot;
            mast.Lean = lean;
            mast.Turn = turn;
            mast.Scale = scale;
            // Shrouds and deck blocks only fit the place they were made for.
            mast.KeepFittings = false;

            float grown = scale / before.Scale;
            mast.Rail = RailSpec.On(before, stock) is RailSpec was ? new RailSpec { Up = was.Up * grown, Out = was.Out * grown } : null;
            railNow = RailFrame.Of(mast, stock);
            if (mast.Nest != null && Mathf.Abs(grown - 1f) > 0.001f)
            {
                mast.Nest.Size = Mathf.Clamp(mast.Nest.Size * grown, NestSpec.Smallest, NestSpec.Largest);
                mast.Nest.Down *= grown;
            }
            foreach (WinchSpec winch in fixedToIt)
                Ride(winch);
            foreach (PointSpec pulley in pulleys)
            {
                WinchSpec held = PulleySpots.AsWinch(pulley);
                Ride(held);
                PointSpec now = PulleySpots.At(held);
                pulley.At = now.At;
                pulley.Angles = now.Angles;
                // The builders' own block is part of the mast, and goes with it.
                pulley.Placed |= !mast.Sails.Any(s => s.SheetPoint == pulley);
            }
            foreach (SailSpec sail in mast.Sails)
            {
                Carry(sail.HalyardPoint, grown, turn - before.Turn);
                Carry(sail.HalyardPoint2, grown, turn - before.Turn);
                sail.Height *= grown;
            }

            void Ride(WinchSpec winch)
            {
                if (rail != null && railNow != null && rail.Holds(winch.Position))
                {
                    RailEdits.Ride(winch, rail, railNow);
                    return;
                }
                // Out from the mast by the same gap, however thick it is now. Its model turns, but winches stay put on it.
                Vector3 at = StayMath.OnMast(before, winch.Position) * before.Scale;
                var side = new Vector3(at.x, 0f, at.z);
                float around = Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg;
                float thicker = WinchSeat.Timber(mast, catalog, around, at.y) - WinchSeat.Timber(before, catalog, around, at.y);
                Vector3 outward = side.normalized * (side.magnitude + thicker);
                winch.Position = foot + StayMath.Turned(lean, new Vector3(outward.x, at.y, outward.z));
                Vector3 faces = StayMath.TurnedBack(before.Lean, StayMath.Turned(winch.Angles, Vector3.forward));
                winch.Angles = Facing(StayMath.Turned(lean, faces), winch.Angles);
            }
        }

        /// <summary>A foot moved along the ship, kept as far above or below the deck as it was.</summary>
        public static Vector3 FollowDeck(IHull hull, Vector3 foot, float x, float z)
        {
            float? from = Nearest(hull.Surfaces(foot.x, foot.z), foot.y), to = Nearest(hull.Surfaces(x, z), foot.y);
            return new Vector3(x, from == null || to == null ? foot.y : foot.y + to.Value - from.Value, z);
        }

        private static float? Nearest(List<float> surfaces, float y) =>
            surfaces.Count == 0 ? (float?)null : surfaces.OrderBy(s => Mathf.Abs(s - y)).First();

        /// <summary>Where a new mast goes: on the centreline, on deck, as far from the others and from the ends of the ship as can be.</summary>
        public static Vector3 FreeSpot(ShipLayout layout, IHull hull, float stern, float bow)
        {
            const float step = 0.25f, broad = 0.7f; // to each side: the bow itself is no place for a mast
            List<float> places = Enumerable.Range(0, Mathf.FloorToInt((bow - stern) / step) + 1).Select(i => stern + i * step).ToList();
            List<float> deck = places.Where(z => new[] { 0f, broad, -broad }.All(x => hull.Surfaces(x, z).Count > 0)).ToList();
            if (deck.Count == 0)
                deck = places.Where(z => hull.Surfaces(0f, z).Count > 0).ToList();
            const float elbowRoom = 1.2f; // around a helm
            List<float> clear = deck.Where(z => FittingEdits.All(layout, hull).Where(f => f.IsWorked).All(f => Mathf.Abs(z - FittingEdits.At(layout, f).z) > f.Box.extents.z + elbowRoom)).ToList();
            float best = (stern + bow) / 2f;
            if (deck.Count > 0)
                best = (clear.Count > 0 ? clear : deck).OrderByDescending(z => layout.Masts.Select(m => Mathf.Abs(m.Foot.z - z)).Concat(new[] { z - deck[0], deck[deck.Count - 1] - z }).Min()).First();
            List<float> under = hull.Surfaces(0f, best);
            var foot = new Vector3(0f, under.Count > 0 ? under.Min() : 0f, best);
            foot.y = WinchPlacer.Deck(hull, foot);
            return foot;
        }

        /// <summary>
        /// For a mast that turns out to be longer than was thought: its top stays where it is, and so does what is made fast to it.
        /// </summary>
        /// <param name="longer">Before scaling.</param>
        public static void Lengthen(ShipLayout layout, MastSpec mast, float longer)
        {
            mast.Foot -= StayMath.Turned(mast.Lean, Vector3.up * longer * mast.Scale);
            foreach (Anchor end in layout.Stays.SelectMany(s => new[] { s.From, s.To }).Where(a => a != null && a.On == mast.Name))
                end.At += Vector3.up * longer;
        }

        private static void Carry(PointSpec point, float grown, float turned)
        {
            if (point != null)
                point.At = StayMath.Turned(new Vector3(0f, 0f, turned), point.At) * grown;
        }

        /// <summary>
        /// Stands a mast on top of another, at the same lean: a topmast. If it is one on its own ship, it overlaps the lower mast as
        /// it does there, and stands as far off its side.
        /// </summary>
        public static void Stack(ShipLayout layout, MastSpec mast, MastSpec below, IRigCatalog catalog, float overlap = 1f)
        {
            float length = catalog.Mast(below.Template).Length * below.Scale;
            // Beside the lower mast's head, where they overlap: in front of it, as topmasts stand.
            float ahead = catalog.Mast(below.Template).Radius * below.Scale + catalog.Mast(mast.Template).Radius * mast.Scale;
            var at = new Vector3(0f, length - overlap, ahead);
            Joint made = catalog.JointOf(mast.Template, below.Template), joint = made ?? catalog.JointOf(mast.Template);
            if (joint != null && catalog.Mast(joint.On) is MastInfo on)
            {
                MastInfo upper = catalog.Mast(mast.Template), lower = catalog.Mast(below.Template);
                float grown = mast.Scale / upper.Scale;
                Vector3 side = joint.Side * grown, way = side.magnitude > 0.05f ? side.normalized : Vector3.forward;
                side += way * (lower.Radius * below.Scale - on.Radius * on.Scale * grown);
                // Some masts have a pole above their top that the topmast is fast to. Another may have none.
                float top = made != null ? 0f : lower.Above * below.Scale - on.Above * on.Scale * grown;
                at = new Vector3(side.x, length + top - joint.Overlap * grown, side.z);
            }
            Vector3 foot = below.Foot + StayMath.Turned(below.Lean, at);
            Place(layout, mast, catalog, foot, below.Lean, mast.Turn, mast.Scale);
        }

        // ---- Stays ----

        public static StaySpec AddStay(ShipLayout layout, Anchor from, Anchor to)
        {
            string name = "built stay";
            for (int i = 2; layout.Spars().Any(s => s.Name == name); i++)
                name = "built stay " + i;
            var stay = new StaySpec { Name = name, From = from, To = to };
            layout.Stays.Add(stay);
            return stay;
        }

        /// <summary>
        /// After stays were moved, or masts they hold on to. Sails that no longer reach up that far slide down, and with
        /// refit, a halyard on the mast that held the stay lets go when another mast holds it now.
        /// </summary>
        public static void FollowStays(ShipLayout before, ShipLayout layout, IRigCatalog catalog, bool refit)
        {
            foreach (StaySpec stay in layout.Stays)
            {
                if (!StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower))
                    continue;
                StaySpec old = before.Stays.FirstOrDefault(s => s.Name == stay.Name);
                if (old == null || !StayMath.Ends(before, old, out Vector3 oldUpper, out Vector3 oldLower)
                    || (upper - oldUpper).magnitude > 0.01f || (lower - oldLower).magnitude > 0.01f)
                    stay.AsCame = false;
                float length = (upper - lower).magnitude, band = Band(layout, stay, catalog, out _);
                foreach (SailSpec sail in stay.Sails.Where(s => s.Height > length))
                    Hang(sail, band);
                MastSpec held = old == null ? null : WinchNeeds.MastOf(before, old, catalog);
                if (!refit || held == null || WinchNeeds.MastOf(layout, stay, catalog)?.Name == held.Name || !(catalog.Mast(held.Template) is MastInfo stock))
                    continue;
                foreach (SailSpec sail in stay.Sails.Where(s => s.Halyard != null && IsOn(held, stock, s.Halyard.Position)))
                    sail.Halyard = null;
            }
        }

        /// <summary>Takes a mast or stay off, with its sails and their winches. The stays made fast to a mast go with it.</summary>
        public static void Remove(ShipLayout layout, SparSpec spar)
        {
            if (spar is MastSpec mast)
            {
                layout.Masts.Remove(mast);
                layout.Stays.RemoveAll(s => s.From.On == mast.Name || s.To.On == mast.Name);
            }
            else if (spar is StaySpec stay)
                layout.Stays.Remove(stay);
        }

        public static IEnumerable<WinchSpec> Winches(ShipLayout layout) => layout.Spars().SelectMany(s => s.Sails.Concat(s.Stowed))
            .SelectMany(s => new[] { s.Halyard, s.Middle, s.Port, s.Starboard }).Where(w => w != null);

        /// <summary>On the mast itself, or on its fife rail.</summary>
        public static bool IsOn(MastSpec mast, MastInfo stock, Vector3 point) =>
            StayMath.DistanceToMast(mast, stock.Length, point) < stock.Radius * mast.Scale + WinchReach || RailFrame.Of(mast, stock)?.Holds(point) == true;

        /// <summary>The mast this one stands on, high above the deck, or null.</summary>
        public static MastSpec Below(ShipLayout layout, MastSpec mast, IRigCatalog catalog) =>
            layout.Masts.Where(m => m.Foot.y < mast.Foot.y - TopmastRise).OrderByDescending(m => m.Foot.y)
                .FirstOrDefault(m => Holds(m, mast, catalog));

        /// <summary>The foot of the upper mast is beside the lower one.</summary>
        public static bool Holds(MastSpec lower, MastSpec upper, IRigCatalog catalog) => catalog.Mast(lower.Template) is MastInfo stock
            && StayMath.DistanceToMast(lower, stock.Length, upper.Foot) < stock.Radius * lower.Scale + WinchReach
                + Mathf.Min(TopmastReach, (catalog.Mast(upper.Template)?.Radius ?? 0f) * upper.Scale);

        private const float TopmastRise = 2f;
        /// <summary>A thick one's axis is farther from the mast it is fast to than a winch would be. The widest caps don't count.</summary>
        private const float TopmastReach = 0.4f;

        /// <summary>The nearest mast below this one that carries a square sail, or null.</summary>
        public static MastSpec SquaresBelow(ShipLayout layout, MastSpec mast, IRigCatalog catalog)
        {
            do
                mast = Below(layout, mast, catalog);
            while (mast != null && WinchNeeds.LowestSquare(mast, catalog) == null);
            return mast;
        }

        // ---- Sails ----

        /// <summary>The height sails may use on a mast or stay, in metres, and how far below it they may hang.</summary>
        public static float Band(ShipLayout layout, SparSpec spar, IRigCatalog catalog, out float reach)
        {
            reach = 0f;
            if (spar is StaySpec stay)
                return StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower)
                    ? Mathf.Max(0f, (upper - lower).magnitude - StayMath.Fittings) : 0f;
            MastInfo stock = catalog.Mast(spar.Template);
            if (spar is SpritSpec sprit)
            {
                reach = stock == null ? 0f : stock.Below * sprit.Scale;
                return stock == null ? 0f : stock.Band * sprit.Scale;
            }
            float scale = ((MastSpec)spar).Scale;
            reach = stock == null ? 0f : stock.Reach * scale;
            return stock == null ? 0f : stock.Band * scale;
        }

        /// <summary>
        /// Hangs a sail where there is room: a square as high as it goes, any other as low as the game's own yard would, above
        /// those already there. One too tall for the mast is made smaller. If the mast is full it hangs at the top, over the
        /// others, for the Captain to sort out.
        /// </summary>
        public static SailSpec AddSail(ShipLayout layout, SparSpec spar, int prefab, int color, IRigCatalog catalog)
        {
            SailInfo info = catalog.Sail(prefab);
            float band = Band(layout, spar, catalog, out float reach);
            var sail = new SailSpec { Prefab = prefab, Color = color };
            // It comes in the size the stock mast would take. The Captain may well make it larger.
            float below = info.Low && !(spar is StaySpec) ? (catalog.Mast(spar.Template)?.Below ?? 0f) * ((spar as MastSpec)?.Scale ?? ((SpritSpec)spar).Scale) : 0f;
            float room = band + below;
            if (info.Height * info.Scale > room)
                sail.ScaleY = sail.ScaleZ = Mathf.Max(SmallestSail, Mathf.Floor(room / info.Height * 20f) / 20f);
            else
                sail.ScaleY = sail.ScaleZ = info.Scale;
            sail.Height = band;

            float height = info.Height * sail.ScaleY, lowest = height - reach;
            float highest = spar is MastSpec mast ? band - Clear(layout, mast, height, catalog) : band;
            if (highest < lowest)
                highest = band;
            IEnumerable<float> tops = new[] { highest, band }.Distinct().Concat(spar.Sails.Select(o => Bottom(o, catalog) - Gap)).OrderByDescending(t => t <= highest).ThenByDescending(t => t);
            if (!info.Square)
                tops = new[] { height - below }.Concat(spar.Sails.Select(o => o.Height + Gap + height)).Where(t => t <= highest).OrderBy(t => t).Concat(tops);
            foreach (float top in tops.ToList())
            {
                sail.Height = top;
                if (top <= band && top >= lowest && !spar.Sails.Any(o => LayoutRules.Overlap(sail, o, catalog)))
                {
                    spar.Sails.Add(sail);
                    return sail;
                }
            }
            sail.Height = band;
            spar.Sails.Add(sail);
            return sail;
        }

        /// <summary>How far below the masthead a sail starts, to hang clear of the foot of the topmast and of the crow's nest.</summary>
        private static float Clear(ShipLayout layout, MastSpec mast, float height, IRigCatalog catalog)
        {
            const float gap = 0.3f, nestHeight = 1.3f;
            float length = (catalog.Mast(mast.Template)?.Length ?? 0f) * mast.Scale, down = 0f;
            foreach (MastSpec topmast in layout.Masts.Where(m => m != mast && Below(layout, m, catalog) == mast))
                down = Mathf.Max(down, length - StayMath.OnMast(mast, topmast.Foot).y * mast.Scale + gap);
            NestSpec nest = mast.Nest;
            if (nest != null && down + height > nest.Down - nestHeight * nest.Size) // else it fits in above
                down = Mathf.Max(down, nest.Down + gap);
            return down;
        }

        internal static float Bottom(SailSpec sail, IRigCatalog catalog) =>
            sail.Height - (catalog.Sail(sail.Prefab)?.Height ?? 0f) * sail.ScaleY;

        /// <summary>The heights the top of this sail may have.</summary>
        public static void HeightRange(ShipLayout layout, SparSpec spar, SailSpec sail, IRigCatalog catalog, out float least, out float most)
        {
            SailInfo info = catalog.Sail(sail.Prefab);
            most = Band(layout, spar, catalog, out float reach);
            least = info == null ? 0f : Mathf.Min(most, info.Height * sail.ScaleY - reach);
        }

        /// <summary>Hoists a sail higher or lower.</summary>
        public static void Hang(SailSpec sail, float height)
        {
            sail.Height = height;
            sail.AsCame = false;
        }

        /// <summary>Changes a sail's size. Only squares have a width of their own, which the game keeps near their length.</summary>
        public static void Resize(ShipLayout layout, SparSpec spar, SailSpec sail, float size, float width, IRigCatalog catalog)
        {
            sail.ScaleY = Mathf.Clamp(size, SmallestSail, LargestSail);
            sail.ScaleZ = catalog.Sail(sail.Prefab)?.Square == true ? Mathf.Clamp(width, sail.ScaleY - 0.2f, sail.ScaleY + 0.6f) : sail.ScaleY;
            HeightRange(layout, spar, sail, catalog, out float low, out float high);
            Hang(sail, Mathf.Clamp(sail.Height, low, high));
        }

        // ---- Directions ----

        /// <summary>
        /// Angles of something whose z axis points this way, with its y axis up, or forward if it points straight up.
        /// </summary>
        public static Vector3 Facing(Vector3 outward)
        {
            outward = outward.normalized;
            float level = new Vector2(outward.x, outward.z).magnitude;
            if (level < 0.01f)
                return new Vector3(outward.y > 0f ? -90f : 90f, outward.y > 0f ? 180f : 0f, 0f);
            return new Vector3(-Mathf.Asin(Mathf.Clamp(outward.y, -1f, 1f)) * Mathf.Rad2Deg, Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg, 0f);
        }

        /// <summary>The same, turned about its z axis so that its x axis stays as close as can be to where it was.</summary>
        public static Vector3 Facing(Vector3 outward, Vector3 was)
        {
            Vector3 angles = Facing(outward), right = StayMath.Turned(was, Vector3.right);
            float along = Vector3.Dot(right, StayMath.Turned(angles, Vector3.right)), up = Vector3.Dot(right, StayMath.Turned(angles, Vector3.up));
            if (along * along + up * up > 0.01f)
                angles.z = Mathf.Atan2(up, along) * Mathf.Rad2Deg;
            return angles;
        }
    }
}
