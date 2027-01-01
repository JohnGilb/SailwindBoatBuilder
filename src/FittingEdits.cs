using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Moving a helm, a pump, cargo racks or a cover about the ship. In her frame.</summary>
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
                if (!info.IsWorked)
                    return false; // a cover hangs over half the deck, and racks reach along the whole hold: what is between them isn't on them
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
            {
                point.At = Moved(point.At);
                point.Angles.y += turn - wasTurn;
            }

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
        /// A cover keeps its height, as it hangs over the deck. Null off the ship.
        /// </summary>
        public static Vector3? Along(IHull hull, FittingInfo info, Vector3 from, float x, float z)
        {
            if (info.Cover)
                return hull.Floors(x, z).Count == 0 ? (Vector3?)null : new Vector3(x, from.y, z);
            Vector3? deck = OnDeck(hull, from, x, z);
            return deck != null && info.Added && OnDeck(hull, from, from.x, from.z) is Vector3 under ? deck + Vector3.up * (from.y - under.y) : deck;
        }

        /// <summary>From its foot to where one takes hold of it to drag it.</summary>
        public static Vector3 Grip(ShipLayout layout, FittingInfo info)
        {
            const float up = 1.7f;
            return SpecOf(layout, info) is HelmSpec helm ? helm.Facing(Vector3.up) * up * helm.Scale : Vector3.up * up;
        }

        // ---- Covers ----

        /// <summary>How high above the deck the lower edge of a cover may be.</summary>
        private const float HighestCover = 2.5f;

        public static bool HangsTooHigh(FittingInfo info, IHull hull, Vector3 at, float turn) => !(Under(info, hull, at, turn) is float floor) || at.y - floor > HighestCover;

        /// <summary>
        /// As high above what is below it here as it was where it came. Null if there is nothing below.
        /// Where the ship is as high here as there, it gets the height it came at: its edges may hang lower than the coaming or rail they go round.
        /// </summary>
        public static float? CoverHeight(FittingInfo info, IHull hull, Vector3 at, float turn)
        {
            const float alike = 0.1f;
            if (!(Under(info, hull, at, turn) is float floor))
                return null;
            if (at.y >= info.Home.y && Under(info, hull, new Vector3(info.Home.x, at.y, info.Home.z), 0f) is float there && Mathf.Abs(floor - there) <= alike)
                return info.Home.y;
            return floor + Mathf.Clamp(info.Home.y - (Under(info, hull, info.Home, 0f) ?? info.Home.y), 0f, HighestCover);
        }

        /// <summary>The floor below most of it: of the highest ones below its middle and the middles of its edges, the one in the middle. One edge may hang over a cabin.</summary>
        private static float? Under(FittingInfo info, IHull hull, Vector3 at, float turn)
        {
            const float sunk = 0.3f, inside = 0.9f;
            float x = info.Box.extents.x * inside, z = info.Box.extents.z * inside;
            List<float> floors = new[] { Vector3.zero, new Vector3(x, 0f, 0f), new Vector3(-x, 0f, 0f), new Vector3(0f, 0f, z), new Vector3(0f, 0f, -z) }
                .Select(edge => at + StayMath.Turned(new Vector3(0f, turn, 0f), edge))
                .Select(p => hull.Floors(p.x, p.z).Where(y => y < at.y + sunk).ToList()).Where(f => f.Count > 0).Select(f => f.Max()).OrderBy(y => y).ToList();
            return floors.Count == 0 ? (float?)null : floors[floors.Count / 2];
        }

        // ---- Racks ----

        /// <summary>The boxes around what hangs together in a mesh: the boards and legs of racks.</summary>
        public static Bounds[] Pieces(IList<Vector3> points, IList<int> triangles)
        {
            const float same = 0.001f;
            // A corner is in the mesh once for each side that meets there.
            var corners = new Dictionary<Vector3, int>();
            int[] corner = points.Select(p =>
            {
                var place = new Vector3(Mathf.Round(p.x / same), Mathf.Round(p.y / same), Mathf.Round(p.z / same));
                if (!corners.TryGetValue(place, out int number))
                    corners[place] = number = corners.Count;
                return number;
            }).ToArray();
            int[] joined = Enumerable.Range(0, corners.Count).ToArray();
            int First(int of)
            {
                while (joined[of] != of)
                    of = joined[of] = joined[joined[of]];
                return of;
            }
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                joined[First(corner[triangles[i]])] = First(corner[triangles[i + 1]]);
                joined[First(corner[triangles[i + 1]])] = First(corner[triangles[i + 2]]);
            }
            var boxes = new Dictionary<int, Bounds>();
            foreach (int point in triangles)
            {
                int piece = First(corner[point]);
                Bounds box = boxes.TryGetValue(piece, out Bounds found) ? found : new Bounds(points[point], Vector3.zero);
                box.Encapsulate(points[point]);
                boxes[piece] = box;
            }
            return boxes.Values.ToArray();
        }

        /// <summary>A leg of racks that stood on something at home has nothing below it here: they reach out through the side or the end of the hold.</summary>
        public static bool ReachesOut(FittingSpec spec, FittingInfo info, IHull hull)
        {
            const float foot = 0.3f, near = 0.5f; // the bottom of a hold isn't level
            bool Stands(Vector3 at, float deck) => hull.Floors(at.x, at.z).Any(y => Mathf.Abs(y - deck) < near);
            return info.Racks && info.Pieces.Where(p => p.min.y < info.Home.y + foot).Select(p => new Vector3(p.center.x, info.Home.y, p.center.z))
                .Any(leg => Stands(leg, info.Home.y) && !Stands(spec.At + StayMath.Turned(new Vector3(0f, spec.Turn, 0f), leg - info.Home), spec.At.y));
        }

        /// <summary>The box around a part of an added helm as it leans and at its size, where only its place and turn are still to come. For Meet.</summary>
        private static Bounds Upright(HelmSpec helm, Bounds box)
        {
            Vector3 Still(float x, float y, float z) =>
                StayMath.Turned(new Vector3(0f, -helm.Turn, 0f), helm.Point(box.center + Vector3.Scale(box.extents, new Vector3(x, y, z))) - helm.At) + helm.Home;
            var around = new Bounds(Still(-1f, -1f, -1f), Vector3.zero);
            for (int corner = 1; corner < 8; corner++)
                around.Encapsulate(Still((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1));
            return around;
        }

        /// <summary>Two boxes, each turned with the fitting it belongs to, are partly in the same place.</summary>
        private static bool Meet(ShipLayout layout, FittingInfo one, Bounds box, FittingInfo other, Bounds otherBox)
        {
            Vector3 at = At(layout, one), otherAt = At(layout, other);
            if (box.max.y - one.Home.y + at.y <= otherBox.min.y - other.Home.y + otherAt.y || otherBox.max.y - other.Home.y + otherAt.y <= box.min.y - one.Home.y + at.y)
                return false;
            float turn = Turn(layout, one), otherTurn = Turn(layout, other);
            Vector3[] Corners(Bounds of, Vector3 home, Vector3 stands, float turned) => new[] { new Vector3(-1f, 0f, -1f), new Vector3(1f, 0f, -1f), new Vector3(1f, 0f, 1f), new Vector3(-1f, 0f, 1f) }
                .Select(c => stands + StayMath.Turned(new Vector3(0f, turned, 0f), of.center + Vector3.Scale(c, of.extents) - home)).ToArray();
            Vector3[] a = Corners(box, one.Home, at, turn), b = Corners(otherBox, other.Home, otherAt, otherTurn);
            // Apart if they are so along any of their sides.
            return new[] { turn, turn + 90f, otherTurn, otherTurn + 90f }.Select(t => StayMath.Turned(new Vector3(0f, t, 0f), Vector3.forward)).All(way =>
                a.Max(c => Vector3.Dot(c, way)) > b.Min(c => Vector3.Dot(c, way)) && b.Max(c => Vector3.Dot(c, way)) > a.Min(c => Vector3.Dot(c, way)));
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
            if (info.Cover)
                return null;
            // A pump goes down through the deck it stands on. Below that it is only a pipe, and racks may be there.
            Bounds[] Solid(FittingInfo of)
            {
                if (of.Racks)
                    return of.Pieces;
                Bounds box = of.Box;
                box.SetMinMax(new Vector3(box.min.x, Mathf.Clamp(of.Home.y, box.min.y, box.max.y), box.min.z), box.max);
                return new[] { SpecOf(layout, of) is HelmSpec added ? Upright(added, box) : box };
            }
            all = all.Where(o => o.Key != info.Key && !o.Cover).ToList();
            return all.FirstOrDefault(o => (o.Racks || info.Racks) && Solid(info).Any(mine => Solid(o).Any(its => Meet(layout, info, mine, o, its))))
                ?? all.FirstOrDefault(o => !o.Racks && !info.Racks && Mathf.Abs(At(layout, o).y - spec.At.y) < 1f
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

        internal static bool Hits(FittingSpec spec, FittingInfo info, MastSpec mast, MastInfo stock) =>
            info.Racks ? info.Pieces.Any(p => Hits(spec, info, p, p.min.y - info.Home.y, p.size.y, mast, stock))
                : !info.Cover && Hits(spec, info, info.Box, 0f, Mathf.Max(0.3f, info.Box.max.y - info.Home.y), mast, stock);

        /// <param name="bottom">Of the box, above the foot of the fitting.</param>
        private static bool Hits(FittingSpec spec, FittingInfo info, Bounds box, float bottom, float height, MastSpec mast, MastInfo stock)
        {
            // The mast's axis at a few heights, seen from the fitting as it stood at home.
            for (int i = 0; i <= 4; i++)
            {
                float y = spec.At.y + bottom + height * i / 4f;
                Vector3 axis = StayMath.Turned(mast.Lean, Vector3.up);
                float along = (y - mast.Foot.y) / Mathf.Max(0.1f, axis.y);
                if (along < 0f || along > stock.Length * mast.Scale)
                    continue;
                Vector3 at = StayMath.Turned(new Vector3(0f, -spec.Turn, 0f), mast.Foot + axis * along - spec.At) + info.Home;
                float radius = stock.Radius * mast.Scale;
                var gap = new Vector2(Mathf.Max(0f, Mathf.Abs(at.x - box.center.x) - box.extents.x), Mathf.Max(0f, Mathf.Abs(at.z - box.center.z) - box.extents.z));
                if (gap.magnitude < radius)
                    return true;
            }
            return false;
        }
    }
}
