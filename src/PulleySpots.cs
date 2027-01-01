using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The pulley that the sheet of a gaff goes through on its way from the boom to the winch. A sail needs none: then its sheet
    /// runs straight to the winch. It only shows where the rope goes, and changes nothing in how the sail works.
    /// </summary>
    public static class PulleySpots
    {
        /// <summary>From what it is mounted on to where the rope turns, as the game's model is made.</summary>
        public const float Height = 0.17f;

        /// <summary>One that stands on the ship's own deck may be somewhat higher, on a beam or a horse.</summary>
        private const float OnDeckBelow = 0.5f;

        public static Vector3 Outward(PointSpec pulley) => StayMath.Turned(pulley.Angles, Vector3.forward);

        /// <summary>Where a pulley would be if a winch were here.</summary>
        public static PointSpec At(WinchSpec winch) => winch == null ? null : new PointSpec
        {
            At = winch.Position + StayMath.Turned(winch.Angles, Vector3.forward) * (Height - WinchSpots.Gap), Angles = winch.Angles, Placed = true
        };

        /// <summary>A winch flat where the pulley is, for what is worked out for winches. It turns as the pulley does.</summary>
        internal static WinchSpec AsWinch(PointSpec pulley)
        {
            Vector3 angles = pulley != null && pulley.Placed ? pulley.Angles : LayoutEdits.Facing(Vector3.up);
            Vector3 at = pulley == null ? Vector3.zero : pulley.At - StayMath.Turned(angles, Vector3.forward) * (Height - WinchSpots.Gap);
            return new WinchSpec { From = WinchSpec.List.Middle, Position = at, Angles = angles };
        }

        public static PointSpec Pick(ShipLayout layout, IRigCatalog catalog, Vector3 from, Vector3 way, Vector3? hull, Vector3 normal, PointSpec now, bool snap) =>
            At(WinchSpots.Pick(layout, catalog, from, way, hull, normal, new WinchSpec[0], AsWinch(now), WinchSpec.List.Middle, new WinchSpec[0], snap));

        public static PointSpec Mirror(PointSpec pulley) => At(AsWinch(pulley).Mirror());

        /// <summary>Those of the sails that have one, and whose sheet goes through it.</summary>
        public static IEnumerable<SailSpec> Sails(ShipLayout layout, IRigCatalog catalog) =>
            layout.Spars().SelectMany(s => s.Sails).Where(s => s.SheetPoint != null && catalog.Sail(s.Prefab)?.Pulley == true);

        /// <summary>There is something of hers, or a mast, for it to be fast to.</summary>
        public static bool IsHeld(ShipLayout layout, IRigCatalog catalog, IHull hull, PointSpec pulley)
        {
            Vector3 at = AsWinch(pulley).Position;
            return hull.HoldsWinch(at) || MastOf(layout, catalog, at) != null;
        }

        private static MastSpec MastOf(ShipLayout layout, IRigCatalog catalog, Vector3 at) =>
            layout.Masts.FirstOrDefault(m => catalog.Mast(m.Template) is MastInfo stock && LayoutEdits.IsOn(m, stock, at));

        private class Start
        {
            public PointSpec Pulley;
            public Vector3 At, Foot;
        }

        /// <summary>
        /// A mast was moved along the ship: the pulleys of its own sails go along on deck, as its booms do. Those on a mast go with that
        /// mast, and those that someone put on a wall stay there.
        /// </summary>
        /// <param name="foot">Where the mast stood before this move.</param>
        internal static void Follow(ShipLayout layout, MastSpec mast, Vector3 foot, IRigCatalog catalog, IHull hull)
        {
            // From where they were at first: step by step, they could end up on another deck.
            List<Start> own = layout.CarriedBy(mast.Name + " pulleys", () => mast.Sails.Select(s => s.SheetPoint)
                .Where(p => p != null && (!p.Placed || Outward(p).y > 0.7f) && MastOf(layout, catalog, p.At) == null)
                .Select(p => new Start { Pulley = p, At = p.At, Foot = foot }));
            foreach (Start start in own)
            {
                Vector3 moved = mast.Foot - start.Foot;
                moved.y = 0f;
                if (moved.magnitude < 0.001f)
                {
                    start.Pulley.At = start.At;
                    continue;
                }
                float x = start.At.x + moved.x, z = start.At.z + moved.z, under = start.At.y - Height;
                List<float> there = hull.Surfaces(x, z), here = hull.Surfaces(start.At.x, start.At.z);
                if (there.Count == 0)
                    continue; // off the ship: it stays where there was still a deck
                float deck = here.Count == 0 ? under : here.OrderBy(y => Mathf.Abs(y - under)).First(), above = under - deck;
                if (above < -0.05f || above > OnDeckBelow)
                    above = 0f;
                start.Pulley.At = new Vector3(x, there.OrderBy(y => Mathf.Abs(y - deck)).First() + above + Height, z);
                if (!start.Pulley.Placed) // the builders' own block went with the mast's old place
                    start.Pulley.Angles = LayoutEdits.Facing(Vector3.up);
                start.Pulley.Placed = true;
            }
        }
    }
}
