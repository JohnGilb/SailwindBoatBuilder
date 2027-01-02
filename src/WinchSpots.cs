using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Where a winch goes when the Captain points somewhere. In the ship's frame.</summary>
    public static class WinchSpots
    {
        /// <summary>From what a winch is mounted on to its origin, as on the stock ships.</summary>
        public const float Gap = 0.06f;

        private const float MastReach = 0.1f, MarkReach = 0.25f, Centre = 0.2f, SameHeight = 0.15f;

        /// <param name="way">Where the mouse points, from there. Length 1.</param>
        /// <param name="hull">The point of the ship under the mouse, or null, and which way the ship faces there.</param>
        /// <param name="spots">Where her builders put such winches.</param>
        /// <param name="model">The winch to put there. It keeps its turn as far as that goes.</param>
        /// <param name="moving">Winches that will leave their places, so they aren't in the way.</param>
        /// <param name="ownKind">On which fife rails it becomes the winch that belongs there. Null: on none, it stays the one it is.</param>
        /// <returns>Null if there is nothing to mount it on.</returns>
        public static WinchSpec Pick(ShipLayout layout, IRigCatalog catalog, Vector3 from, Vector3 way, Vector3? hull, Vector3 normal,
            IEnumerable<WinchSpec> spots, WinchSpec model, WinchSpec.List line, ICollection<WinchSpec> moving, bool snap, System.Func<RailFrame, bool> ownKind = null)
        {
            float nearest = float.MaxValue;
            WinchSpec picked = null;
            List<WinchSpec> others = LayoutEdits.Winches(layout).Where(w => !moving.Contains(w)).ToList();
            if (hull != null)
            {
                nearest = Vector3.Dot(hull.Value - from, way);
                Vector3 at = hull.Value, outward = snap ? Straight(normal) : normal.normalized;
                if (snap && line != WinchSpec.List.Port && line != WinchSpec.List.Starboard && outward.y > 0.99f && Mathf.Abs(at.x) < Centre)
                    at.x = 0f;
                picked = model.At(at + outward * Gap, LayoutEdits.Facing(outward, model.Angles));
            }
            if (snap)
            {
                WinchSpec spot = spots.Where(s =>
                {
                    float ahead = Vector3.Dot(s.Position - from, way);
                    return ahead > 0f && ahead < nearest + MarkReach && (s.Position - (from + way * ahead)).magnitude < MarkReach
                           && others.All(w => (w.Position - s.Position).magnitude >= WinchPlacer.Room);
                }).OrderBy(s => Vector3.Cross(s.Position - from, way).magnitude).FirstOrDefault();
                if (spot != null)
                {
                    picked = model.At(spot.Position, spot.Angles);
                    nearest = Vector3.Dot(spot.Position - from, way);
                }
            }
            foreach (MastSpec mast in layout.Masts)
            {
                MastInfo stock = catalog.Mast(mast.Template);
                if (stock == null || !StayEnds.Along(mast, stock.Length * mast.Scale, from, way, out float up, out float ahead, out float beside))
                    continue;
                if (beside > stock.Radius * mast.Scale * MastTimber.Swell + MastReach)
                    continue;
                // The side of the mast that one sees there.
                Vector3 axis = StayMath.Turned(mast.Lean, Vector3.up), off = from + way * ahead - (mast.Foot + axis * up);
                Vector3 towards = -(way - axis * Vector3.Dot(way, axis)).normalized;
                Vector3 facing = StayMath.TurnedBack(mast.Lean, towards);
                float radius = WinchSeat.Timber(mast, catalog, Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg, up);
                if (beside > radius + MastReach || ahead - radius > nearest)
                    continue;
                nearest = ahead - radius;
                Vector3 side = StayMath.TurnedBack(mast.Lean, off + towards * Mathf.Sqrt(Mathf.Max(0f, radius * radius - beside * beside)));
                float around = Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg;
                if (snap)
                {
                    around = Mathf.Round(around / 45f) * 45f;
                    float[] heights = others.Where(w => MastUnder(layout, catalog, w) == mast).Select(w => StayMath.OnMast(mast, w.Position).y * mast.Scale)
                        .Where(h => Mathf.Abs(h - up) < SameHeight).OrderBy(h => Mathf.Abs(h - up)).Take(1).ToArray();
                    if (heights.Length > 0)
                        up = heights[0];
                }
                picked = WinchSeat.On(mast, catalog, model, around, up, 0f, true);
            }
            foreach (MastSpec mast in layout.Masts)
            {
                const float touching = 0.1f; // its own shape may count as the ship, and begins there too
                RailFrame rail = RailFrame.Of(mast, catalog.Mast(mast.Template));
                if (rail == null || !rail.Meets(from, way, out float ahead) || ahead > nearest + touching)
                    continue;
                nearest = Mathf.Min(nearest, ahead);
                float along = rail.Along(from + way * ahead);
                if (snap)
                    along = rail.Marks().Where(m => Mathf.Abs(m - along) < MarkReach && others.All(w => (w.Position - rail.Winch(model, m, false).Position).magnitude >= WinchPlacer.Room))
                        .OrderBy(m => Mathf.Abs(m - along)).Select(m => (float?)m).FirstOrDefault() ?? along;
                picked = RailEdits.On(rail, catalog, model, along, ownKind != null && ownKind(rail));
            }
            return picked;
        }

        /// <summary>Decks are cambered and walls lean a little. Winches look better straight.</summary>
        private static Vector3 Straight(Vector3 normal)
        {
            const float nearly = 15f;
            normal = normal.normalized;
            if (normal.y > Mathf.Cos(nearly * Mathf.Deg2Rad))
                return Vector3.up;
            if (Mathf.Abs(normal.y) > Mathf.Sin(nearly * Mathf.Deg2Rad))
                return normal;
            float yaw = Mathf.Atan2(normal.x, normal.z) * Mathf.Rad2Deg, step = Mathf.Round(yaw / 45f) * 45f;
            if (Mathf.Abs(yaw - step) < nearly)
                yaw = step;
            return new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));
        }

        /// <summary>The mast a winch is mounted on, or null. One on deck close to a mast isn't.</summary>
        public static MastSpec MastUnder(ShipLayout layout, IRigCatalog catalog, WinchSpec winch) => layout.Masts.FirstOrDefault(m =>
        {
            if (!(catalog.Mast(m.Template) is MastInfo stock) || !LayoutEdits.IsOn(m, stock, winch.Position))
                return false;
            Vector3 at = StayMath.OnMast(m, winch.Position), faces = StayMath.TurnedBack(m.Lean, StayMath.Turned(winch.Angles, Vector3.forward));
            return Vector3.Dot(new Vector3(at.x, 0f, at.z).normalized, faces) > 0.7f;
        });

        /// <summary>Which way round its mast a winch is, in degrees clockwise from the bow, and how far up.</summary>
        public static void Around(MastSpec mast, WinchSpec winch, out float degrees, out float up)
        {
            Vector3 at = StayMath.OnMast(mast, winch.Position);
            degrees = Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg;
            up = at.y * mast.Scale;
        }

        /// <summary>Gives a line its winch. With pair, the sheet on the other side gets one opposite.</summary>
        public static void Put(SailSpec sail, WinchSpec.List line, WinchSpec winch, bool pair, ShipLayout layout = null, IRigCatalog catalog = null)
        {
            foreach (KeyValuePair<WinchSpec.List, WinchSpec> each in Pair(sail, line, winch, pair, layout, catalog))
                sail.SetWinch(each.Key, each.Value);
        }

        /// <summary>What Put gives to which line, without doing it.</summary>
        public static List<KeyValuePair<WinchSpec.List, WinchSpec>> Pair(SailSpec sail, WinchSpec.List line, WinchSpec winch, bool pair, ShipLayout layout = null, IRigCatalog catalog = null)
        {
            var given = new List<KeyValuePair<WinchSpec.List, WinchSpec>> { new KeyValuePair<WinchSpec.List, WinchSpec>(line, winch) };
            if (!pair || line != WinchSpec.List.Port && line != WinchSpec.List.Starboard)
                return given;
            WinchSpec.List other = line == WinchSpec.List.Port ? WinchSpec.List.Starboard : WinchSpec.List.Port;
            WinchSpec opposite = winch.Mirror(), has = sail.Winch(other);
            if (catalog != null && RailEdits.Under(layout, catalog, winch.Position) != null)
            {
                // Both are on the rail, if it goes on that far. Else the other stays where it is: there is nothing opposite.
                if (RailEdits.Under(layout, catalog, opposite.Position) != null && (opposite.Position - winch.Position).magnitude >= WinchPlacer.Room)
                    given.Add(new KeyValuePair<WinchSpec.List, WinchSpec>(other, opposite));
                return given;
            }
            if (catalog != null && has != null && (RailEdits.IsForRails(catalog, has) || catalog.KindOf(has) != catalog.KindOf(winch)))
                has = null; // it comes down from a rail too, or becomes the other kind with this one
            given.Add(new KeyValuePair<WinchSpec.List, WinchSpec>(other, (has ?? winch).At(opposite.Position, opposite.Angles)));
            return given;
        }

        /// <summary>Two lines trade places. Each keeps the kind of winch it has.</summary>
        public static void Swap(Need one, Need other, IRigCatalog catalog = null)
        {
            WinchSpec a = one.Winch, b = other.Winch;
            if (catalog != null && (RailEdits.IsForRails(catalog, a) || RailEdits.IsForRails(catalog, b)))
            {
                // Those on a fife rail are of the kind that belongs there.
                one.Sail.SetWinch(one.Line, b);
                other.Sail.SetWinch(other.Line, a);
                return;
            }
            one.Sail.SetWinch(one.Line, a.At(b.Position, b.Angles));
            other.Sail.SetWinch(other.Line, b.At(a.Position, a.Angles));
        }

        // ---- Without a yard ----

        /// <summary>The winch right opposite another one. It stays the kind of winch it is.</summary>
        public static WinchSpec Opposite(WinchSpec winch, WinchSpec other)
        {
            WinchSpec opposite = other.Mirror();
            return winch.At(opposite.Position, opposite.Angles);
        }

        /// <summary>They are opposite each other, as well as one can see. How far each is turned doesn't matter: cranks turn.</summary>
        public static bool AreMirrored(WinchSpec one, WinchSpec other)
        {
            const float place = 0.003f, facing = 0.99999f; // a quarter of a degree
            WinchSpec opposite = other.Mirror();
            return (one.Position - opposite.Position).magnitude < place
                   && Vector3.Dot(StayMath.Turned(one.Angles, Vector3.forward), StayMath.Turned(opposite.Angles, Vector3.forward)) > facing;
        }

        /// <summary>What there is on a ship to mount a winch on, whether she has her stock rig or one of ours.</summary>
        internal class Mounts
        {
            private readonly Hull hull;
            private readonly IRigCatalog catalog = new GameCatalog();
            private readonly ShipLayout layout;

            public Mounts(BoatRefs ship)
            {
                hull = new Hull(ship);
                var rig = ship.GetComponent<Rig>();
                layout = rig ? rig.Layout : new ShipLayout
                {
                    Masts = ship.masts.Where(m => m && m.gameObject.activeInHierarchy && Rig.IsUpright(m) && SparShape.Model(m.gameObject))
                        .Select(m => StockRig.Stand(ship.transform, m)).ToList()
                };
            }

            /// <summary>Where a winch goes if one looks this way: flat against what is there. In the ship's frame; null if there is nothing.</summary>
            public WinchSpec Pick(Vector3 from, Vector3 way, WinchSpec model)
            {
                Vector3? at = hull.HitDrawn(from, way, out Vector3 normal);
                return WinchSpots.Pick(layout, catalog, from, way, at, normal, new WinchSpec[0], model, model.From, new WinchSpec[0], false);
            }

            public bool Hold(Vector3 point) => hull.Touches(point)
                || layout.Masts.Any(m => catalog.Mast(m.Template) is MastInfo stock && LayoutEdits.IsOn(m, stock, point));
        }

        /// <summary>Someone standing on some deck can work it.</summary>
        public static bool InReach(IHull hull, Vector3 winch)
        {
            const float arm = 0.7f, highest = 2.2f, lowest = -0.4f;
            for (int i = -1; i < 8; i++)
            {
                float angle = i * 45f * Mathf.Deg2Rad, away = i < 0 ? 0f : arm;
                if (hull.Surfaces(winch.x + Mathf.Sin(angle) * away, winch.z + Mathf.Cos(angle) * away)
                    .Any(y => winch.y - y < highest && winch.y - y > lowest))
                    return true;
            }
            return false;
        }
    }
}
