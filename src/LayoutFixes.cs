using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>A cure for a problem: the whole layout with the problem gone.</summary>
    public class Fix
    {
        /// <summary>What it does, for its button.</summary>
        public string Label;
        public ShipLayout Layout;
    }

    /// <summary>
    /// Cures for problems with one obvious way out. Each is tried on a copy first, and only offered if the problem goes away
    /// and nothing else goes wrong. Where the cure is a choice there is none: that is the Captain's design.
    /// </summary>
    public static class LayoutFixes
    {
        /// <param name="marks">Good places on the hull for a stay's end.</param>
        /// <returns>Null if there is no simple cure.</returns>
        public static Fix For(Problem problem, ShipLayout layout, IRigCatalog catalog, IHull hull, IEnumerable<Vector3> marks)
        {
            if (problem.Kind == Fault.FittingOffDeck)
            {
                ShipLayout moved = ShipLayout.FromJson(layout.ToJson());
                FittingInfo info = FittingEdits.All(moved, hull).First(f => f.Key == FittingEdits.KeyOf(problem.Fitting));
                FittingSpec fitting = FittingEdits.SpecOf(moved, info);
                if (info.Cover)
                {
                    if (!(FittingEdits.CoverHeight(info, hull, fitting.At, fitting.Turn) is float height))
                        return null;
                    FittingEdits.Place(moved, info, new Vector3(fitting.At.x, height, fitting.At.z), fitting.Turn);
                    return Checked(problem, layout, moved, "Lower it", catalog, hull);
                }
                float deck = hull.Floors(fitting.At.x, fitting.At.z).OrderBy(y => Mathf.Abs(y - fitting.At.y)).First();
                FittingEdits.Place(moved, info, new Vector3(fitting.At.x, deck, fitting.At.z), fitting.Turn);
                return Checked(problem, layout, moved, "Set it on the deck", catalog, hull);
            }
            if (problem.Kind == Fault.NoShrouds)
            {
                ShipLayout held = ShipLayout.FromJson(layout.ToJson());
                MastSpec mast = held.Masts.First(m => m.Name == problem.Spar.Name);
                mast.Shrouds = ShroudEdits.For(held, mast, catalog, hull);
                return mast.Shrouds == null ? null : Checked(problem, layout, held, "Fit shrouds", catalog, hull);
            }
            if (problem.Kind == Fault.Other || problem.Spar == null)
                return null;
            // A copy keeps the order of everything, so its parts are found by their place.
            int spar = layout.Spars().ToList().IndexOf(problem.Spar);
            return spar < 0 ? null : Try(false) ?? (problem.Kind == Fault.SailsOverlap ? Try(true) : null);

            Fix Try(bool second) => LayoutFixes.Try(problem, layout, spar, second, catalog, hull, marks);
        }

        private static Fix Try(Problem problem, ShipLayout layout, int spar, bool second, IRigCatalog catalog, IHull hull, IEnumerable<Vector3> marks)
        {
            ShipLayout copy = ShipLayout.FromJson(layout.ToJson());
            copy.FromStock = false;
            string label = Apply(problem, copy, copy.Spars().ElementAt(spar), second, catalog, hull, marks);
            if (label == null)
                return null;
            foreach (SparSpec each in copy.Spars())
                WinchNeeds.Settle(each, catalog, copy);
            return Checked(problem, layout, copy, label, catalog, hull);
        }

        /// <summary>Only a cure if the problem goes away and no other comes instead.</summary>
        private static Fix Checked(Problem problem, ShipLayout layout, ShipLayout copy, string label, IRigCatalog catalog, IHull hull)
        {
            // Counted, as the same words may stand there twice.
            Dictionary<string, int> before = Count(LayoutRules.Check(layout, catalog, hull)), after = Count(LayoutRules.Check(copy, catalog, hull));
            string cured = problem.ToString();
            bool gone = Of(after, cured) < Of(before, cured), sound = after.All(p => p.Key.StartsWith("(advice)") || p.Value <= Of(before, p.Key));
            return gone && sound ? new Fix { Label = label, Layout = copy } : null;
        }

        private static Dictionary<string, int> Count(IEnumerable<Problem> problems) =>
            problems.GroupBy(p => p.ToString()).ToDictionary(g => g.Key, g => g.Count());

        private static int Of(Dictionary<string, int> counts, string key) => counts.TryGetValue(key, out int count) ? count : 0;

        /// <summary>Changes the copy. Null if there is nothing it can do.</summary>
        /// <param name="second">The other way, as the first one didn't do.</param>
        private static string Apply(Problem problem, ShipLayout copy, SparSpec spar, bool second, IRigCatalog catalog, IHull hull, IEnumerable<Vector3> marks)
        {
            SailSpec Same(object sail) => spar.Sails.ElementAtOrDefault(problem.Spar.Sails.IndexOf(sail as SailSpec));
            switch (problem.Kind)
            {
                case Fault.NoWinch:
                {
                    SailSpec sail = Same(problem.Parts[0]);
                    WinchPlacer.PlaceRest(copy, catalog, hull, n => n.Sail == sail && n.Line == problem.Line);
                    return sail?.Winch(problem.Line) == null ? null : "Place it";
                }
                case Fault.WinchInMidAir:
                case Fault.WinchOutOfReach:
                case Fault.WinchesInOnePlace:
                    return MoveWinch(problem, copy, catalog, hull) ? "Move it" : null;
                case Fault.PulleyInMidAir:
                {
                    int at = problem.Spar.Sails.FindIndex(s => s.SheetPoint == problem.Parts[0]);
                    if (at < 0)
                        return null;
                    spar.Sails[at].SheetPoint = null;
                    return "Take it off";
                }
                case Fault.SpareWinch:
                {
                    List<Need> needs = WinchNeeds.Of(spar, catalog, copy);
                    foreach (SailSpec sail in spar.Sails.Where(s => catalog.Sail(s.Prefab) != null))
                        foreach (WinchSpec.List line in Lines.Where(l => !needs.Any(n => n.Sail == sail && n.Line == l)))
                            sail.SetWinch(line, null);
                    return "Take it off";
                }
                case Fault.MastOffDeck:
                {
                    var mast = (MastSpec)spar;
                    List<float> decks = hull.Surfaces(mast.Foot.x, mast.Foot.z);
                    if (decks.Count == 0)
                        return null;
                    var foot = new Vector3(mast.Foot.x, decks.OrderBy(y => Mathf.Abs(y - mast.Foot.y)).First(), mast.Foot.z);
                    LayoutEdits.Place(copy, mast, catalog, foot, mast.Lean, mast.Turn, mast.Scale, hull);
                    return "Set it on the deck";
                }
                case Fault.StayInMidAir:
                {
                    var stay = (StaySpec)spar;
                    foreach (Anchor end in new[] { stay.From, stay.To }.Where(e => string.IsNullOrEmpty(e.On) && hull.HoldAt(e.At) == Hold.MidAir))
                    {
                        if (!(Nearest(end.At, hull, marks) is Vector3 firm))
                            return null;
                        end.At = firm;
                    }
                    return "Snap it to the hull";
                }
                case Fault.SailTooHigh:
                {
                    SailSpec sail = Same(problem.Parts[0]);
                    LayoutEdits.HeightRange(copy, spar, sail, catalog, out _, out float most);
                    LayoutEdits.Hang(sail, most);
                    return "Lower it";
                }
                case Fault.SailTooTall:
                    return Shrink(copy, spar, Same(problem.Parts[0]), catalog, null) ? "Shrink it to fit" : null;
                case Fault.SailsOverlap:
                {
                    SailSpec[] two = problem.Parts.Select(Same).OrderBy(s => s.Height).ToArray();
                    float top = LayoutEdits.Bottom(two[1], catalog) - LayoutEdits.Gap;
                    LayoutEdits.HeightRange(copy, spar, two[0], catalog, out float least, out _);
                    if (second || top < least)
                        return Shrink(copy, spar, two[0], catalog, top) ? "Shrink the lower one" : null;
                    LayoutEdits.Hang(two[0], top);
                    return "Lower the lower one";
                }
                case Fault.Name:
                {
                    int number = 2;
                    string stem = string.IsNullOrEmpty(spar.Name) ? "built part" : spar.Name;
                    while (copy.Spars().Any(s => s.Name == stem + " " + number))
                        number++;
                    spar.Name = stem + " " + number;
                    return "Rename it";
                }
                default:
                    return null;
            }
        }

        private static readonly WinchSpec.List[] Lines =
            { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard };

        /// <summary>Where "place the rest" would have put it. A pair of sheets stays a pair.</summary>
        private static bool MoveWinch(Problem problem, ShipLayout copy, IRigCatalog catalog, IHull hull)
        {
            // The last one that is named, as the other may have been there first.
            var winch = problem.Parts.LastOrDefault() as WinchSpec;
            Need need = winch == null ? null : WinchNeeds.ByMast(copy, catalog).SelectMany(m => m.Value)
                .LastOrDefault(n => n.Met && (n.Winch.Position - winch.Position).magnitude < 0.001f);
            if (need == null)
                return false;
            var lines = new List<WinchSpec.List> { need.Line };
            WinchSpec.List across = need.Line == WinchSpec.List.Port ? WinchSpec.List.Starboard : WinchSpec.List.Port;
            if ((need.Line == WinchSpec.List.Port || need.Line == WinchSpec.List.Starboard) && need.Sail.Winch(across) is WinchSpec other
                && (other.Position - winch.Mirror().Position).magnitude < 0.05f)
                lines.Add(across);
            foreach (WinchSpec.List line in lines)
                need.Sail.SetWinch(line, null);
            return WinchPlacer.PlaceRest(copy, catalog, hull, n => n.Sail == need.Sail && lines.Contains(n.Line)) == 0;
        }

        /// <param name="top">Where its top goes, or null to leave it there.</param>
        private static bool Shrink(ShipLayout copy, SparSpec spar, SailSpec sail, IRigCatalog catalog, float? top)
        {
            const float step = 0.05f;
            LayoutEdits.Band(copy, spar, catalog, out float reach);
            float height = catalog.Sail(sail.Prefab).Height, room = (top ?? sail.Height) + reach;
            float size = Mathf.Floor(room / height / step + 0.001f) * step;
            if (size < LayoutEdits.SmallestSail || size >= sail.ScaleY)
                return false;
            float share = size / sail.ScaleY;
            LayoutEdits.Resize(copy, spar, sail, size, sail.ScaleZ * share, catalog);
            LayoutEdits.Hang(sail, top ?? sail.Height);
            return true;
        }

        /// <summary>The nearest place that would hold a stay.</summary>
        private static Vector3? Nearest(Vector3 at, IHull hull, IEnumerable<Vector3> marks)
        {
            const float around = 3f, step = 0.5f;
            var places = new List<Vector3>(marks);
            for (float x = -around; x <= around; x += step)
                for (float z = -around; z <= around; z += step)
                    places.AddRange(hull.Surfaces(at.x + x, at.z + z).Select(y => new Vector3(at.x + x, y, at.z + z)));
            return places.Where(p => (p - at).magnitude < 2f * around).OrderBy(p => (p - at).magnitude).Take(12)
                .Where(p => hull.HoldAt(p) == Hold.Firm).Select(p => (Vector3?)p).FirstOrDefault();
        }
    }
}
