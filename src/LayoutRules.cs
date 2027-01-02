using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Kinds of problems that LayoutFixes may have a cure for.</summary>
    public enum Fault
    {
        Other, NoWinch, WinchInMidAir, WinchOutOfReach, WinchesInOnePlace, SpareWinch, MastOffDeck, StayInMidAir, SailTooHigh, SailTooTall,
        SailsOverlap, Name, FittingOffDeck, NoShrouds, PulleyInMidAir
    }

    public class Problem
    {
        public Fault Kind;
        /// <summary>The ship can't be finished like this. Otherwise it is only advice.</summary>
        public bool Error;
        public SparSpec Spar;
        public string Text;
        /// <summary>The mast or stay that Text goes on to name, if any.</summary>
        public SparSpec Other;
        /// <summary>The sails (SailSpec) and winches (WinchSpec) it is about. If there are none, it is about the masts or stays.</summary>
        public object[] Parts = new object[0];
        /// <summary>The moved fitting it is about, if any.</summary>
        public FittingSpec Fitting;
        /// <summary>Of NoWinch: the line that has none.</summary>
        public WinchSpec.List Line;

        public string Whole => Text + (Other != null ? " " + Other.Name : "");

        public override string ToString() => (Error ? "" : "(advice) ") + (Spar != null ? Spar.Name + ": " : "") + Whole;
    }

    /// <summary>What makes a rig legal, as far as it can be told from the layout. What needs the ship itself isn't here.</summary>
    public static class LayoutRules
    {
        private const float Slack = 0.1f; // the game's own
        private const float WinchRoom = 0.1f;
        private const float ShortestStay = 1f;
        private const float StayRoom = 0.03f; // between the ropes of two stays

        /// <summary>How far above or below a surface a mast's foot may be.</summary>
        internal const float FootReach = 0.5f;

        /// <summary>The same for a helm or a pump.</summary>
        private const float FloorReach = 0.15f;

        /// <summary>How far down a nest may be, as a part of the mast.</summary>
        internal const float NestLowest = 0.6f;

        /// <param name="hull">To check where masts stand, or null.</param>
        public static List<Problem> Check(ShipLayout layout, IRigCatalog catalog, IHull hull = null)
        {
            var found = new List<Problem>();
            void Error(SparSpec spar, string text, params object[] parts) => Fail(Fault.Other, spar, text, parts);
            void Fail(Fault kind, SparSpec spar, string text, params object[] parts) =>
                found.Add(new Problem { Kind = kind, Error = true, Spar = spar, Text = text, Parts = parts });
            void Advice(Fault kind, SparSpec spar, string text, params object[] parts) =>
                found.Add(new Problem { Kind = kind, Spar = spar, Text = text, Parts = parts });

            List<SparSpec> spars = layout.Spars().ToList();
            foreach (IGrouping<string, SparSpec> same in spars.GroupBy(s => s.Name).Where(g => string.IsNullOrEmpty(g.Key) || g.Count() > 1))
                Fail(Fault.Name, same.Last(), string.IsNullOrEmpty(same.Key) ? "has no name" : "another part has the same name");
            foreach (IGrouping<int, SparSpec> same in spars.Where(s => s.Slot >= 0).GroupBy(s => s.Slot).Where(g => g.Count() > 1))
                Error(same.First(), "shares its place in the game's list with " + same.Last().Name);

            foreach (MastSpec mast in layout.Masts)
            {
                MastInfo stock = catalog.Mast(mast.Template);
                if (stock == null)
                    Error(mast, "the ship this mast comes from isn't in the game");
                foreach (SailSpec sail in mast.Sails)
                    if (catalog.Sail(sail.Prefab)?.Staysail == true)
                        Error(mast, Called(sail, catalog) + " belongs on a stay", sail);
                if (hull != null && !Stands(mast))
                    Fail(Fault.MastOffDeck, mast, !hull.Surfaces(mast.Foot.x, mast.Foot.z).Any() ? "doesn't stand on the ship"
                        : mast.Foot.y < hull.DeepestFoot - FootReach ? "goes out through her bottom" : "stands in the air");
                if (hull != null && ShroudEdits.Required())
                {
                    if (ShroudEdits.Lacks(layout, mast, catalog, hull))
                        Fail(Fault.NoShrouds, mast, "needs shrouds to hold it up");
                }
                if (hull != null && mast.Shrouds != null && (mast.Shrouds.Port.Count == 0 || mast.Shrouds.Starboard.Count == 0))
                    Error(mast, "its shrouds find no rail to be made fast to");
                if (mast.Nest != null && stock != null && mast.Nest.Down > stock.Length * mast.Scale * NestLowest)
                    Error(mast, "its crow's nest is too low");
                if (mast.Nest != null && mast.Nest.Model.Floor && mast.Shrouds?.Ratlines != true && !(mast.KeepFittings && stock?.Shrouds == true))
                    Advice(Fault.Other, mast, "its crow's nest has no rungs to climb up by");
                if (stock != null)
                    CheckHeights(mast, stock.Band * mast.Scale, stock.Reach * mast.Scale);
            }

            foreach (StaySpec stay in layout.Stays)
            {
                if (!StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower))
                {
                    Error(stay, "one of its ends is on a mast that is gone");
                    continue;
                }
                float length = (upper - lower).magnitude;
                if (length < ShortestStay)
                    Error(stay, "its ends are too close together");
                foreach (SailSpec sail in stay.Sails)
                    if (catalog.Sail(sail.Prefab)?.Staysail == false)
                        Error(stay, Called(sail, catalog) + " belongs on a mast", sail);
                string cantCarry = StayMath.CantCarry(upper, lower);
                if (cantCarry != null && stay.Sails.Count > 0)
                    Error(stay, "can't carry a sail: " + cantCarry);
                CheckHeights(stay, length, 0f);
                if (hull != null)
                {
                    Hold[] holds = new[] { stay.From, stay.To }.Where(a => string.IsNullOrEmpty(a.On)).Select(a => hull.HoldAt(a.At)).ToArray();
                    if (holds.Contains(Hold.NotFitted))
                        Error(stay, "one of its ends is on a part of the ship that isn't fitted now");
                    else if (holds.Contains(Hold.MidAir) && !stay.AsCame)
                        Fail(Fault.StayInMidAir, stay, "one of its ends hangs in mid-air");
                }
                foreach (StaySpec other in layout.Stays.Skip(layout.Stays.IndexOf(stay) + 1).Where(o => !o.AsCame || !stay.AsCame))
                    if (StayMath.Ends(layout, other, out Vector3 otherUpper, out Vector3 otherLower)
                        && StayMath.Cross(upper, lower, otherUpper, otherLower, stay.Radius + other.Radius + StayRoom))
                        found.Add(new Problem { Error = true, Spar = stay, Text = "crosses", Other = other });
            }

            foreach (SpritSpec sprit in layout.Bowsprits.Where(b => b.Sails.Count > 0))
            {
                MastInfo stock = catalog.Mast(sprit.Template);
                if (stock == null || hull != null && !hull.IsFitted(sprit.Template))
                {
                    Error(sprit, "isn't fitted, but has a sail");
                    continue;
                }
                foreach (SailSpec sail in sprit.Sails)
                    if (catalog.Sail(sail.Prefab)?.Square == false)
                        Error(sprit, Called(sail, catalog) + " doesn't fit there: a bowsprit only takes squares", sail);
                CheckHeights(sprit, stock.Band * sprit.Scale, stock.Below * sprit.Scale);
            }

            var winches = new List<KeyValuePair<Need, WinchSpec>>();
            foreach (SparSpec spar in spars)
            {
                List<Need> needs = WinchNeeds.Of(spar, catalog, layout);
                foreach (Need need in needs)
                {
                    if (need.Met)
                        winches.Add(new KeyValuePair<Need, WinchSpec>(need, need.Winch));
                    else
                        found.Add(new Problem
                            { Kind = Fault.NoWinch, Error = true, Spar = spar, Text = $"{Called(need.Sail, catalog)} needs a winch for its {NameOf(need.Line)}", Parts = new object[] { need.Sail }, Line = need.Line });
                }
                int fitted = spar.Sails.Sum(s => new[] { s.Halyard, s.Middle, s.Port, s.Starboard }.Count(w => w != null));
                int spare = fitted - needs.Count(n => n.Met) - spar.Sails.Where(s => catalog.Sail(s.Prefab) == null)
                    .Sum(s => new[] { s.Halyard, s.Middle, s.Port, s.Starboard }.Count(w => w != null));
                if (spare > 0)
                    Advice(Fault.SpareWinch, spar, spare == 1 ? "a winch works nothing" : spare + " winches work nothing");
            }
            for (int i = 0; i < winches.Count; i++)
                for (int j = i + 1; j < winches.Count; j++)
                    if ((winches[i].Value.Position - winches[j].Value.Position).magnitude < WinchRoom)
                        Fail(Fault.WinchesInOnePlace, winches[i].Key.Spar, $"two winches are in the same place ({NameOf(winches[i].Key.Line)}, {NameOf(winches[j].Key.Line)})", winches[i].Value, winches[j].Value);
            if (hull != null)
                foreach (KeyValuePair<Need, WinchSpec> winch in winches)
                {
                    string name = Called(winch.Key.Sail, catalog) + "'s " + NameOf(winch.Key.Line) + " winch ";
                    if (!hull.HoldsWinch(winch.Value.Position)
                        && !layout.Masts.Any(m => catalog.Mast(m.Template) is MastInfo stock && LayoutEdits.IsOn(m, stock, winch.Value.Position)))
                        Fail(Fault.WinchInMidAir, winch.Key.Spar, name + "hangs in mid-air", winch.Value);
                    else if (!WinchSpots.InReach(hull, winch.Value.Position))
                        Advice(Fault.WinchOutOfReach, winch.Key.Spar, name + "is out of reach", winch.Value);
                }
            if (hull != null)
                foreach (SparSpec spar in spars)
                    foreach (SailSpec sail in spar.Sails.Where(s => s.SheetPoint?.Placed == true && catalog.Sail(s.Prefab)?.Pulley == true))
                        if (!PulleySpots.IsHeld(layout, catalog, hull, sail.SheetPoint))
                            Advice(Fault.PulleyInMidAir, spar, Called(sail, catalog) + "'s pulley hangs in mid-air", sail.SheetPoint);
            if (hull != null && layout.Fittings.Count + layout.Helms.Count > 0)
                CheckFittings();
            if (spars.All(s => s.Sails.Count == 0))
                Advice(Fault.Other, null, "she has no sails");
            return found;

            void CheckFittings()
            {
                List<FittingInfo> fittings = FittingEdits.All(layout, hull);
                foreach (FittingSpec spec in layout.Fittings.Concat(layout.Helms.Cast<FittingSpec>()))
                {
                    // One whose option was taken off keeps its place for when it returns.
                    FittingInfo info = fittings.FirstOrDefault(f => f.Key == FittingEdits.KeyOf(spec));
                    if (info == null)
                        continue;
                    void Wrong(bool error, Fault kind, string text) =>
                        found.Add(new Problem { Kind = kind, Error = error, Fitting = spec, Text = info.Name + " " + text });
                    bool many = info.Name.EndsWith("s");
                    string stand = many ? "stand" : "stands", are = many ? "are" : "is";
                    List<float> floors = hull.Floors(spec.At.x, spec.At.z);
                    var helm = spec as HelmSpec;
                    if (helm != null)
                    {
                        // It may hang on a wall or lie on its side, as long as someone can get at it.
                        if (!HelmEdits.HasRoom(helm, hull, false))
                            Wrong(true, Fault.Other, "is out of reach: there is nowhere to stand at it");
                        else if (!HelmEdits.HasRoom(helm, hull, true))
                            Wrong(false, Fault.Other, "has no room behind it to stand at");
                        if (floors.Count > 0 && !floors.Any(y => Mathf.Abs(y - spec.At.y) <= FloorReach))
                            Wrong(false, Fault.FittingOffDeck, "doesn't stand on the deck");
                    }
                    else if (floors.Count == 0)
                        Wrong(true, Fault.Other, are + "n't on the ship");
                    else if (info.Cover)
                    {
                        if (FittingEdits.HangsTooHigh(info, hull, spec.At, spec.Turn))
                            Wrong(true, Fault.FittingOffDeck, floors.Any(y => y < spec.At.y) ? "hangs in mid-air" : "is below everything");
                    }
                    else if (!floors.Any(y => Mathf.Abs(y - spec.At.y) <= FloorReach))
                        Wrong(true, Fault.FittingOffDeck, floors.Any(y => y < spec.At.y) ? stand + " in the air" : are + " below everything");
                    else if (info.IsWorked && !FittingEdits.RoomToStand(spec, info, hull))
                        Wrong(true, Fault.Other, info.Pump ? "has no room to stand at it" : "has no room behind it to stand at");
                    else if (FittingEdits.ReachesOut(spec, info, hull))
                        Wrong(false, Fault.Other, many ? "reach out through the hull" : "reaches out through the hull");
                    if (FittingEdits.InTheWay(layout, spec, info, fittings) is FittingInfo other)
                        Wrong(true, Fault.Other, stand + " in the " + other.Name.ToLowerInvariant());
                    foreach (MastSpec mast in layout.Masts)
                        if (catalog.Mast(mast.Template) is MastInfo stock && (helm != null ? HelmEdits.Hits(helm, mast, stock) : FittingEdits.Hits(spec, info, mast, stock)))
                            found.Add(new Problem { Error = !info.Racks, Fitting = spec, Text = info.Name + " " + stand + " in", Other = mast }); // her builders put a mizzen through the brig's racks
                }
            }

            void CheckHeights(SparSpec spar, float band, float reach)
            {
                foreach (SailSpec sail in spar.Sails)
                {
                    SailInfo info = catalog.Sail(sail.Prefab);
                    if (info == null)
                        Error(spar, "sail " + sail.Prefab + " isn't in the game");
                    else if (sail.Height > band + Slack)
                        Fail(Fault.SailTooHigh, spar, info.Name + " is higher than the " + (spar is StaySpec ? "stay" : spar is SpritSpec ? "bowsprit" : "mast"), sail);
                    else if (sail.Height - info.Height * sail.ScaleY < -Slack - reach)
                        Fail(Fault.SailTooTall, spar, info.Name + " is too tall to hang there", sail);
                }
                for (int i = 0; i < spar.Sails.Count; i++)
                    for (int j = i + 1; j < spar.Sails.Count; j++)
                        if (Overlap(spar.Sails[i], spar.Sails[j], catalog))
                            Fail(Fault.SailsOverlap, spar, $"{Called(spar.Sails[i], catalog)} and {Called(spar.Sails[j], catalog)} overlap", spar.Sails[i], spar.Sails[j]);
            }

            bool Stands(MastSpec mast) =>
                StandsOnShip(mast, hull, catalog)
                || layout.Masts.Any(o => o != mast && LayoutEdits.Holds(o, mast, catalog));
        }

        /// <summary>
        /// On something, or down through a deck: on many ships there is no collider under the foot of a mast that goes down to
        /// the keel. It may go no deeper than her builders' own do.
        /// </summary>
        public static bool StandsOnShip(MastSpec mast, IHull hull, IRigCatalog catalog)
        {
            List<float> surfaces = hull.Surfaces(mast.Foot.x, mast.Foot.z);
            float half = (catalog.Mast(mast.Template)?.Length ?? 0f) * mast.Scale / 2f;
            return surfaces.Any(y => Mathf.Abs(y - mast.Foot.y) <= FootReach)
                   || mast.Foot.y >= hull.DeepestFoot - FootReach && surfaces.Any(y => y > mast.Foot.y && y < mast.Foot.y + half);
        }

        /// <summary>As the game has it: they may not even touch, but a gaff sail and a square share a mast.</summary>
        public static bool Overlap(SailSpec a, SailSpec b, IRigCatalog catalog)
        {
            SailInfo one = catalog.Sail(a.Prefab), other = catalog.Sail(b.Prefab);
            if (one == null || other == null || one.Gaff && other.Square || one.Square && other.Gaff)
                return false;
            return Mathf.Max(a.Height - one.Height * a.ScaleY, b.Height - other.Height * b.ScaleY) <= Mathf.Min(a.Height, b.Height);
        }

        /// <summary>The player's name for a sail, or its kind.</summary>
        public static string Called(SailSpec sail, IRigCatalog catalog) => sail.Label ?? catalog.Sail(sail.Prefab)?.Name ?? "sail " + sail.Prefab;

        public static string NameOf(WinchSpec.List line)
        {
            switch (line)
            {
                case WinchSpec.List.Halyard: return "halyard";
                case WinchSpec.List.Middle: return "sheet";
                case WinchSpec.List.Port: return "port sheet";
                default: return "starboard sheet";
            }
        }
    }
}
