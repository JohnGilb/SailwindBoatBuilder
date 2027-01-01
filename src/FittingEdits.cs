using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Moving a helm or a pump about the deck. In the ship's frame.</summary>
    public static class FittingEdits
    {
        private const float Around = 0.1f; // what is this close to it is mounted on it

        public static FittingSpec SpecOf(ShipLayout layout, FittingInfo info) =>
            info.Added ? layout.Helms.FirstOrDefault(h => h.Name == info.Key) : layout.Fittings.FirstOrDefault(f => f.What == info.Key);

        public static string KeyOf(FittingSpec spec) => (spec as HelmSpec)?.Name ?? spec.What;

        /// <summary>Her own, and those that were added.</summary>
        public static List<FittingInfo> All(ShipLayout layout, IHull hull) => hull.Fittings().Concat(layout.Helms.Select(h => h.Info(layout))).ToList();

        /// <summary>Where it stands now, moved or not.</summary>
        public static Vector3 At(ShipLayout layout, FittingInfo info) => SpecOf(layout, info)?.At ?? info.Home;
        public static float Turn(ShipLayout layout, FittingInfo info) => SpecOf(layout, info)?.Turn ?? 0f;

        /// <summary>
        /// Moves and turns it. Winches and sheet points on it go along (the small dhow's main sheet is made fast to her helm).
        /// Back in its old place it is as it came again.
        /// </summary>
        public static void Place(ShipLayout layout, FittingInfo info, Vector3 at, float turn)
        {
            if (info.Added)
            {
                if (SpecOf(layout, info) is FittingSpec helm) // it may just have been taken off
                {
                    helm.At = at;
                    helm.Turn = Mathf.DeltaAngle(0f, turn);
                }
                return;
            }
            Vector3 was = At(layout, info);
            float wasTurn = Turn(layout, info);
            turn = Mathf.DeltaAngle(0f, turn);

            Vector3 AtHome(Vector3 point) => StayMath.Turned(new Vector3(0f, -wasTurn, 0f), point - was) + info.Home;
            bool IsOnIt(Vector3 point)
            {
                Vector3 off = AtHome(point) - info.Box.center, half = info.Box.extents;
                return Mathf.Abs(off.x) <= half.x + Around && Mathf.Abs(off.y) <= half.y + Around && Mathf.Abs(off.z) <= half.z + Around;
            }
            Vector3 Moved(Vector3 point) => at + StayMath.Turned(new Vector3(0f, turn - wasTurn, 0f), point - was);

            foreach (WinchSpec winch in layout.CarriedBy(info.Key, () => LayoutEdits.Winches(layout).Where(w => IsOnIt(w.Position))))
            {
                winch.Position = Moved(winch.Position);
                winch.Angles.y += turn - wasTurn; // turned about the ship's up, which comes last in these angles
            }
            foreach (PointSpec point in layout.CarriedBy(info.Key + " points", () => layout.Spars().SelectMany(s => s.Sails).Select(s => s.SheetPoint).Where(p => p != null && IsOnIt(p.At))))
                point.At = Moved(point.At);

            layout.Fittings.RemoveAll(f => f.What == info.Key);
            if ((at - info.Home).magnitude > 0.001f || Mathf.Abs(turn) > 0.01f)
                layout.Fittings.Add(new FittingSpec { What = info.Key, Home = info.Home, At = at, Turn = turn });
        }

        /// <summary>The deck nearest to its present height, at another place. Null if there is none.</summary>
        public static Vector3? OnDeck(IHull hull, Vector3 at, float x, float z)
        {
            List<float> floors = hull.Floors(x, z);
            return floors.Count == 0 ? (Vector3?)null : new Vector3(x, floors.OrderBy(y => Mathf.Abs(y - at.y)).First(), z);
        }

        /// <summary>
        /// The same for one that is dragged from here. A helm that was added keeps its height over the deck, as it may be fixed to a wall.
        /// </summary>
        public static Vector3? Along(IHull hull, FittingInfo info, Vector3 from, float x, float z)
        {
            Vector3? deck = OnDeck(hull, from, x, z);
            return deck != null && info.Added && OnDeck(hull, from, from.x, from.z) is Vector3 under ? deck + Vector3.up * (from.y - under.y) : deck;
        }

        /// <summary>From its foot to where one takes hold of it to drag it.</summary>
        public static Vector3 Grip(ShipLayout layout, FittingInfo info)
        {
            const float up = 1.7f;
            return SpecOf(layout, info) is HelmSpec helm ? helm.Facing(Vector3.up) * up * helm.Scale : Vector3.up * up;
        }

        /// <summary>Another fitting that it stands in, or null.</summary>
        public static FittingInfo InTheWay(ShipLayout layout, FittingSpec spec, FittingInfo info, IEnumerable<FittingInfo> all)
        {
            Vector2 Middle(FittingInfo of)
            {
                Vector3 at = SpecOf(layout, of) is HelmSpec helm ? helm.Point(of.Box.center) : At(layout, of) + StayMath.Turned(new Vector3(0f, Turn(layout, of), 0f), of.Box.center - of.Home);
                return new Vector2(at.x, at.z);
            }
            float Reach(FittingInfo of) => Mathf.Min(of.Box.extents.x, of.Box.extents.z) * ((SpecOf(layout, of) as HelmSpec)?.Scale ?? 1f);
            return all.FirstOrDefault(o => o.Key != info.Key && Mathf.Abs(At(layout, o).y - spec.At.y) < 1f
                && (Middle(o) - Middle(info)).magnitude < Reach(o) + Reach(info));
        }

        /// <summary>One steers from behind the wheel, looking over it. A pump can be worked from any side.</summary>
        public static bool RoomToStand(FittingSpec spec, FittingInfo info, IHull hull)
        {
            const float step = 0.6f, headroom = 1.6f;
            Vector3[] sides = info.Pump ? new[] { Vector3.back, Vector3.forward, Vector3.left, Vector3.right } : new[] { Vector3.back };
            return sides.SelectMany(s => new[] { s * 0.7f, s * 0.9f, s * 1.15f }).Any(away =>
            {
                Vector3 stand = spec.At + StayMath.Turned(new Vector3(0f, spec.Turn, 0f), away);
                List<float> floors = hull.Floors(stand.x, stand.z);
                return floors.Any(y => Mathf.Abs(y - spec.At.y) < step && !floors.Any(o => o > y + 0.5f && o < y + headroom));
            });
        }

        internal static bool Hits(FittingSpec spec, FittingInfo info, MastSpec mast, MastInfo stock)
        {
            float height = Mathf.Max(0.3f, info.Box.max.y - info.Home.y);
            // The mast's axis at a few heights, seen from the fitting as it stood at home.
            for (int i = 0; i <= 4; i++)
            {
                float y = spec.At.y + height * i / 4f;
                Vector3 axis = StayMath.Turned(mast.Lean, Vector3.up);
                float along = (y - mast.Foot.y) / Mathf.Max(0.1f, axis.y);
                if (along < 0f || along > stock.Length * mast.Scale)
                    continue;
                Vector3 at = StayMath.Turned(new Vector3(0f, -spec.Turn, 0f), mast.Foot + axis * along - spec.At) + info.Home;
                float radius = stock.Radius * mast.Scale;
                var gap = new Vector2(Mathf.Max(0f, Mathf.Abs(at.x - info.Box.center.x) - info.Box.extents.x), Mathf.Max(0f, Mathf.Abs(at.z - info.Box.center.z) - info.Box.extents.z));
                if (gap.magnitude < radius)
                    return true;
            }
            return false;
        }
    }
}
