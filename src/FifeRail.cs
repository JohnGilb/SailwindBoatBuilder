using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>The fife rail of a mast: the one that its model came with, wherever the player has it. In the ship's metres.</summary>
    public class RailSpec
    {
        /// <summary>From the mast's foot, along it, to the middle of the bar.</summary>
        public float Up;
        /// <summary>From the mast's axis to the middle of the bar.</summary>
        public float Out;
        /// <summary>Taken off a mast that else keeps all that her builders gave it.</summary>
        public bool Off;

        private const float PriceOfOne = 150f, LabourOfOne = 100f;
        public const float Labour = LabourOfOne, Price = PriceOfOne;

        /// <summary>Where a deck's rail has its bar, if it has no posts to stand on.</summary>
        private const float HandHeight = 0.9f;

        /// <summary>The one on this mast, also if it is still where her builders had it. Null if there is none.</summary>
        public static RailSpec On(MastSpec mast, MastInfo stock)
        {
            if (stock?.Rail == null)
                return null;
            if (mast.Rail != null)
                return mast.Rail.Off ? null : mast.Rail;
            return mast.KeepFittings ? AsBuilt(mast, stock.Rail) : null;
        }

        /// <summary>As far up and out as on its own ship.</summary>
        public static RailSpec AsBuilt(MastSpec mast, RailInfo rail) => new RailSpec { Up = rail.Bar.center.y * mast.Scale, Out = rail.Out * mast.Scale };

        /// <summary>One to work from this deck: its posts stand on it.</summary>
        /// <param name="deck">In the ship's frame.</param>
        public static RailSpec For(MastSpec mast, RailInfo rail, float deck)
        {
            RailSpec made = AsBuilt(mast, rail);
            float foot = Mathf.Max(0f, deck - mast.Foot.y);
            made.Up = foot + (rail.Stands ? (rail.Bar.center.y - rail.Low) * mast.Scale : HandHeight);
            return made;
        }
    }

    /// <summary>A stock mast's fife rail: from the mast's foot, x to starboard, y up the mast and z forward, before scaling.</summary>
    public class RailInfo
    {
        /// <summary>The bar itself, without its posts.</summary>
        public Bounds Bar;
        /// <summary>The lower end of its posts, or of the brackets that hold it to the mast.</summary>
        public float Low;
        /// <summary>The stock winches on it, as they sit there, in the same frame.</summary>
        public List<WinchSpec> Places = new List<WinchSpec>();

        private const float Post = 0.6f;
        /// <summary>It has posts down to the deck. Else it is held by the mast.</summary>
        public bool Stands => Bar.center.y - Low > Post;
        public float Out => new Vector2(Bar.center.x, Bar.center.z).magnitude;
        /// <summary>From the mast to the rail.</summary>
        public Vector3 Way => Out < 0.001f ? Vector3.forward : new Vector3(Bar.center.x, 0f, Bar.center.z) / Out;
        /// <summary>The way the bar runs.</summary>
        public Vector3 Along => Bar.size.x >= Bar.size.z ? Vector3.right : Vector3.forward;
        public float HalfLength => Mathf.Max(Bar.extents.x, Bar.extents.z);

        /// <summary>A winch copied from one that stands on this rail.</summary>
        public bool Has(WinchSpec winch) => winch.Mast != null && Places.Any(p => p.Mast != null && p.Mast.Is(winch.Mast) && p.From == winch.From && p.Index == winch.Index);
    }

    /// <summary>Which pieces of a stock mast are its fife rail.</summary>
    public static class RailFinder
    {
        private const float Shortest = 0.6f, Longest = 3.2f, Widest = 0.35f, Thickest = 0.2f, Farthest = 1.3f, LowHalf = 0.5f;

        /// <summary>
        /// Many things near a mast are as long and as thin as a rail. It is one if its maker called it so, or if winches stand on it.
        /// </summary>
        /// <param name="pieces">As in DeckGear: in the mast's frame, which hangs down z from its top.</param>
        /// <param name="bar">The one that carries the winches.</param>
        /// <returns>The bar with its posts, its pins and what holds it to the mast. Empty if it has none.</returns>
        public static HashSet<int> Find(IList<DeckGear.Piece> pieces, IEnumerable<Vector3> winches, float length, float radius, out int bar)
        {
            const float above = 0.3f, aside = 0.1f;
            List<int> low = Enumerable.Range(0, pieces.Count).Where(i => pieces[i].Box.max.z < -length * LowHalf && DeckGear.IsAside(pieces[i].Box, radius)
                && Middle(pieces[i].Box).magnitude < Farthest + radius && Long(pieces[i].Box) <= Longest).ToList();
            List<Vector3> all = winches.ToList();
            int On(int i)
            {
                Bounds box = pieces[i].Box;
                box.Expand(aside * 2f);
                box.max += Vector3.forward * (above - aside);
                return all.Count(w => Enumerable.Range(0, 3).All(k => w[k] > box.min[k] && w[k] < box.max[k]));
            }
            bool IsBar(Bounds box) => Long(box) >= Shortest && Mathf.Min(box.size.x, box.size.y) <= Widest && box.size.z <= Thickest;
            var found = low.Select(i => new { Index = i, Named = DeckGear.IsNamed(pieces[i]), Bar = IsBar(pieces[i].Box), Winches = On(i) })
                .Where(p => p.Named && Long(pieces[p.Index].Box) >= Shortest || p.Bar && p.Winches > 0)
                .OrderByDescending(p => p.Bar).ThenByDescending(p => p.Winches).ThenByDescending(p => pieces[p.Index].Box.max.z).FirstOrDefault();
            bar = found?.Index ?? -1;
            if (found == null)
                return new HashSet<int>();
            Bounds rail = pieces[bar].Box;
            return new HashSet<int>(low.Where(i => i == found.Index || Belongs(rail, pieces[i].Box)));
        }

        /// <summary>Under it, on it or through it, or joined to it. Nothing that goes on far past its ends.</summary>
        internal static bool Belongs(Bounds rail, Bounds other)
        {
            const float beside = 0.08f, past = 0.3f, inward = 0.8f, under = 1.2f, over = 0.45f, touching = 0.03f, bolt = 0.04f;
            if (Mathf.Max(Long(other), other.size.z) < bolt)
                return false; // of a band round the mast
            bool across = rail.size.y >= rail.size.x; // a bar across the ship; brackets go from it to the mast
            float x = across ? inward : past, y = across ? past : inward;
            if (other.min.x < rail.min.x - x || other.max.x > rail.max.x + x || other.min.y < rail.min.y - y || other.max.y > rail.max.y + y)
                return false;
            Bounds near = rail;
            near.Expand(touching * 2f);
            if (near.Intersects(other))
                return true;
            Vector3 at = other.center;
            return at.x > rail.min.x - beside && at.x < rail.max.x + beside && at.y > rail.min.y - beside && at.y < rail.max.y + beside
                   && other.min.z > rail.min.z - under && other.max.z < rail.max.z + over;
        }

        private static Vector2 Middle(Bounds box) => new Vector2(box.center.x, box.center.y);

        private static float Long(Bounds box) => Mathf.Max(box.size.x, box.size.y);
    }

    /// <summary>Between the ship's frame and that of a stock mast's rail, for the rail as it stands on one of our masts.</summary>
    public class RailFrame
    {
        private readonly MastSpec mast;
        public readonly RailInfo Rail;
        private readonly Vector3 shift, turn;

        /// <summary>Null if that mast has no rail.</summary>
        public static RailFrame Of(MastSpec mast, MastInfo stock) => RailSpec.On(mast, stock) is RailSpec spec ? new RailFrame(mast, stock.Rail, spec) : null;

        private RailFrame(MastSpec mast, RailInfo rail, RailSpec spec)
        {
            // What is asked of it must not change when the mast does.
            this.mast = new MastSpec { Foot = mast.Foot, Lean = mast.Lean, Scale = mast.Scale };
            Rail = rail;
            turn = Vector3.up * mast.Turn;
            shift = Shift(rail, spec, mast.Scale);
        }

        /// <summary>From where the scaled model has it to where it goes, in metres, before the mast is turned.</summary>
        public static Vector3 Shift(RailInfo rail, RailSpec spec, float scale) =>
            rail.Way * (spec.Out - rail.Out * scale) + Vector3.up * (spec.Up - rail.Bar.center.y * scale);

        public Vector3 ToShip(Vector3 at) => mast.Foot + WayToShip(at * mast.Scale + shift);

        private Vector3 WayToShip(Vector3 way) => StayMath.Turned(mast.Lean, StayMath.Turned(turn, way));

        private Vector3 WayBack(Vector3 way) => StayMath.TurnedBack(turn, StayMath.TurnedBack(mast.Lean, way));

        public Vector3 FromShip(Vector3 point) => (WayBack(point - mast.Foot) - shift) / mast.Scale;

        /// <summary>Of a winch: which way it faces, and how it is turned about that.</summary>
        public Vector3 AnglesToShip(Vector3 angles) => Angles(WayToShip(StayMath.Turned(angles, Vector3.forward)), WayToShip(StayMath.Turned(angles, Vector3.right)));

        public Vector3 AnglesFromShip(Vector3 angles) => Angles(WayBack(StayMath.Turned(angles, Vector3.forward)), WayBack(StayMath.Turned(angles, Vector3.right)));

        internal static Vector3 Angles(Vector3 forward, Vector3 right)
        {
            Vector3 angles = LayoutEdits.Facing(forward);
            angles.z = Mathf.Atan2(Vector3.Dot(right, StayMath.Turned(angles, Vector3.up)), Vector3.Dot(right, StayMath.Turned(angles, Vector3.right))) * Mathf.Rad2Deg;
            return angles;
        }

        /// <summary>How far along the bar from its middle, in metres.</summary>
        public float Along(Vector3 point) => Vector3.Dot(FromShip(point) - Rail.Bar.center, Rail.Along) * mast.Scale;

        /// <summary>Most of a winch's way along it, from the middle.</summary>
        public float Most => Mathf.Max(0f, Rail.HalfLength * mast.Scale - Edge);

        private const float Edge = 0.04f;

        /// <summary>Something here stands on it.</summary>
        public bool Holds(Vector3 point)
        {
            const float aside = 0.12f, above = 0.3f, below = 0.1f;
            Vector3 off = (FromShip(point) - Rail.Bar.center) * mast.Scale, half = Rail.Bar.extents * mast.Scale;
            return Mathf.Abs(off.x) < half.x + aside && Mathf.Abs(off.z) < half.z + aside && off.y < half.y + above && off.y > -half.y - below;
        }

        /// <summary>How far along a line of sight the bar begins, or what stands on it. False if it isn't there.</summary>
        public bool Meets(Vector3 from, Vector3 way, out float ahead)
        {
            const float aside = 0.05f, above = 0.15f;
            Vector3 start = FromShip(from), along = FromShip(from + way) - start;
            Vector3 low = Rail.Bar.min - Vector3.one * aside / mast.Scale, high = Rail.Bar.max + new Vector3(aside, above, aside) / mast.Scale;
            ahead = 0f;
            float far = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                if (Mathf.Abs(along[i]) < 0.00001f)
                {
                    if (start[i] < low[i] || start[i] > high[i])
                        return false;
                    continue;
                }
                float one = (low[i] - start[i]) / along[i], other = (high[i] - start[i]) / along[i];
                ahead = Mathf.Max(ahead, Mathf.Min(one, other));
                far = Mathf.Min(far, Mathf.Max(one, other));
            }
            return ahead <= far;
        }

        /// <summary>This far along it, as the winches of its own ship stand there.</summary>
        /// <param name="own">The kind of winch that its own ship has on it. Else it stays the kind it is.</param>
        /// <param name="above">On top of the bar, this far above it, and not where the winches of its own ship are. In metres.</param>
        public WinchSpec Winch(WinchSpec model, float along, bool own, float? above = null)
        {
            along = Mathf.Clamp(along, -Most, Most) / mast.Scale;
            float Of(WinchSpec place) => Vector3.Dot(place.Position - Rail.Bar.center, Rail.Along);
            WinchSpec like = Rail.Places.OrderBy(p => Mathf.Abs(Of(p) - along)).FirstOrDefault();
            if (like == null || above != null)
                return model.At(ToShip(new Vector3(Rail.Bar.center.x, Rail.Bar.max.y, Rail.Bar.center.z) + Rail.Along * along) + WayToShip(Vector3.up) * (above ?? WinchSpots.Gap),
                    AnglesToShip(LayoutEdits.Facing(Vector3.up)));
            return (own ? like : model).At(ToShip(like.Position + Rail.Along * (along - Of(like))), AnglesToShip(like.Angles));
        }

        /// <summary>Where the winches of its own ship stand, and as far on the other side of its middle. Along it, in metres.</summary>
        public IEnumerable<float> Marks()
        {
            List<float> own = Rail.Places.Select(p => Vector3.Dot(p.Position - Rail.Bar.center, Rail.Along) * mast.Scale).ToList();
            return own.Concat(own.Select(m => -m).Where(m => own.All(o => Mathf.Abs(o - m) >= WinchPlacer.Room)));
        }
    }

    public static class RailEdits
    {
        /// <summary>The mast whose rail a winch stands on, or null.</summary>
        public static MastSpec Under(ShipLayout layout, IRigCatalog catalog, Vector3 point) =>
            layout.Masts.FirstOrDefault(m => RailFrame.Of(m, catalog.Mast(m.Template))?.Holds(point) == true);

        /// <summary>A kind of winch that belongs on a fife rail.</summary>
        public static bool IsForRails(IRigCatalog catalog, WinchSpec winch) => winch?.Mast != null && catalog.Mast(winch.Mast)?.Rail?.Has(winch) == true;

        /// <summary>A winch this far along a rail. One of a kind that her builders didn't have there stands on the bar.</summary>
        /// <param name="own">It becomes the winch that belongs there. Else it stays the one it is.</param>
        public static WinchSpec On(RailFrame rail, IRigCatalog catalog, WinchSpec model, float along, bool own) =>
            rail.Winch(model, along, own, own || model.Mast == null || WinchKinds.Of(rail.Rail, catalog) == catalog.KindOf(model) ? (float?)null : catalog.Depth(model));

        /// <summary>The nearest free place round a mast for a winch that stood on its rail, as high up as it was. Null if there is none.</summary>
        public static WinchSpec BackToMast(ShipLayout layout, MastSpec mast, IRigCatalog catalog, WinchSpec model, Vector3 was)
        {
            Vector3 at = StayMath.OnMast(mast, was) * mast.Scale;
            return Enumerable.Range(0, 8).Select(step => WinchSeat.On(mast, catalog, model, step * 45f, at.y)).OrderBy(w => (w.Position - was).magnitude)
                .FirstOrDefault(w => LayoutEdits.Winches(layout).All(o => (o.Position - w.Position).magnitude >= WinchPlacer.Room));
        }

        /// <summary>Moves a mast's rail, with what stands on it. Null takes it off, and the winches with it.</summary>
        /// <returns>The lines that lost their winches, and the winches.</returns>
        public static List<KeyValuePair<Need, WinchSpec>> Set(ShipLayout layout, MastSpec mast, IRigCatalog catalog, RailSpec next)
        {
            var bare = new List<KeyValuePair<Need, WinchSpec>>();
            MastInfo stock = catalog.Mast(mast.Template);
            RailFrame before = RailFrame.Of(mast, stock);
            List<WinchSpec> winches = before == null ? new List<WinchSpec>()
                : layout.CarriedBy(mast.Name + " rail", () => LayoutEdits.Winches(layout).Where(w => before.Holds(w.Position))).ToList();
            List<PointSpec> pulleys = before == null ? new List<PointSpec>()
                : layout.CarriedBy(mast.Name + " pulleys on rail", () => layout.Spars().SelectMany(s => s.Sails.Concat(s.Stowed)).Select(s => s.SheetPoint)
                    .Where(p => p != null && p.Placed && before.Holds(p.At))).ToList();
            mast.Rail = next ?? (mast.KeepFittings ? new RailSpec { Off = true } : null);
            RailFrame after = RailFrame.Of(mast, stock);
            if (after != null && before != null)
            {
                foreach (WinchSpec winch in winches)
                    Ride(winch, before, after);
                foreach (PointSpec pulley in pulleys)
                    pulley.At = after.ToShip(before.FromShip(pulley.At));
                return bare;
            }
            if (after != null)
                return bare;
            foreach (SparSpec spar in layout.Spars())
                foreach (SailSpec sail in spar.Sails.Concat(spar.Stowed))
                foreach (WinchSpec.List line in new[] { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard })
                    if (sail.Winch(line) is WinchSpec winch && winches.Contains(winch))
                    {
                        sail.SetWinch(line, null);
                        bare.Add(new KeyValuePair<Need, WinchSpec>(new Need { Spar = spar, Sail = sail, Line = line }, winch));
                    }
            return bare;
        }

        internal static void Ride(WinchSpec winch, RailFrame before, RailFrame after)
        {
            winch.Position = after.ToShip(before.FromShip(winch.Position));
            winch.Angles = after.AnglesToShip(before.AnglesFromShip(winch.Angles));
        }
    }
}
