using System.Collections.Generic;
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class ShroudTests
    {
        private static readonly Hull Deck = new Hull(); // at 1 m, 2 m to each side

        /// <summary>The usual 12 m mast, with shrouds in the base game.</summary>
        private class Shrouded : IRigCatalog
        {
        public Joint JointOf(MastRef upper, MastRef lower = null) => null;
            public bool HasNest(MastRef template, IEnumerable<MastRef> all) => false;
            public bool InTheGame = true;
            private readonly Catalog game = new Catalog();
            public SailInfo Sail(int prefab) => game.Sail(prefab);
            public float Timber(MastRef template, float degrees, float up) => game.Timber(template, degrees, up);
            public float Depth(WinchSpec winch) => game.Depth(winch);
            public WinchKind KindOf(WinchSpec winch) => game.KindOf(winch);
            public WinchSpec Elsewhere(WinchKind kind, WinchSpec.List line) => game.Elsewhere(kind, line);

            public MastInfo Mast(MastRef template)
            {
                MastInfo mast = game.Mast(template);
                if (mast != null && template.Name == "mast") mast.Shrouds = InTheGame;
                return mast;
            }
        }

        private static bool Lacks(MastSpec mast, bool inTheGame = true, params SparSpec[] others) =>
            ShroudEdits.Lacks(Make.Layout(others.Concat(new[] { mast }).ToArray()), mast, new Shrouded { InTheGame = inTheGame }, Deck);

        /// <summary>A hatch from 1 m ahead of midships on, 1 m to each side, and a hold 4 m down.</summary>
        private class Hatched : Hull
        {
            private static bool IsOpen(float x, float z) => z > 1f && Mathf.Abs(x) < 1f;
            public override List<float> Surfaces(float x, float z) => IsOpen(x, z) ? new List<float> { -3f } : base.Surfaces(x, z);
            public override List<float> Bare(float x, float z) => IsOpen(x, z) ? new List<float> { -3f, 1f } : base.Surfaces(x, z);
        }

        /// <summary>A main deck at 1 m over a hold, and a cabin roof aft of 5 m.</summary>
        private class Decked : Hull
        {
            public override List<float> Surfaces(float x, float z) => base.Surfaces(x, z).Concat(new[] { -1f, -1.8f, -4f }).ToList();
        }

        [Test]
        public void AMastSnapsToTheTopDeckOrTheHull()
        {
            var hull = new Decked();
            Assert.AreEqual(1f, WinchPlacer.TopDeck(hull, new Vector3(0f, -1f, 0f)));
            Assert.AreEqual(3.5f, WinchPlacer.TopDeck(hull, new Vector3(0f, -1f, -7f)));
            Assert.AreEqual(1f, WinchPlacer.TopDeck(new Hatched(), new Vector3(0f, -3f, 1.3f))); // beside an open hatch
            Assert.AreEqual(-1.8f, WinchPlacer.Bottom(hull, new Vector3(0f, 1f, 0f))); // her own masts go down to -2 m
            Assert.IsNull(WinchPlacer.Bottom(new Hull(), new Vector3(5f, 1f, 0f)));
        }

        [Test]
        public void OverAHatchTheyStillGoToTheRail()
        {
            MastSpec mast = Make.Mast("m", 3f);
            mast.Foot = new Vector3(0f, -3f, 3f);
            ShroudSpec spec = ShroudEdits.For(Make.Layout(mast), mast, new Shrouded(), new Hatched());
            Assert.IsNotNull(spec);
            Assert.AreEqual(1f, spec.Port[0].y, 0.001f);
        }

        /// <summary>A deck at 2 m right across, with the inside of the hull under it, where the mast stands.</summary>
        private class Deep : Hull
        {
            public override List<float> Surfaces(float x, float z) => Mathf.Abs(x) > 3.5f ? new List<float>() : Mathf.Abs(x) > 3.2f ? new List<float> { 2f, 2.8f }
                : new List<float> { Mathf.Abs(x) * 0.5f - 1f, 2f };
            public override List<float> Bare(float x, float z) => Surfaces(x, z);
        }

        [Test]
        public void OnTheKeelTheyStillGoToTheRailAndNotToTheHold()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Foot = new Vector3(0f, -1f, 0f);
            ShroudSpec made = ShroudEdits.For(Make.Layout(mast), mast, new Shrouded(), new Deep());
            Assert.AreEqual(2.8f, made.Port[0].y, 0.001f);
            Assert.AreEqual(2.8f, made.Starboard[1].y, 0.001f);
        }

        [Test]
        public void OnTheKeelTheyGoToTheSideOfTheHullWhereTheCaptainPoints()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Foot = new Vector3(0f, -1f, 0f);
            Vector3 point = new Vector3(-3.1f, 1.5f, -2f); // under the deck, so the rope passes it
            ShroudSpec made = ShroudEdits.At(Make.Layout(mast), mast, point, new Shrouded(), new Deep());
            Assert.Less(Vector3.Distance(point, made.Port[0]), 0.01f);
            Assert.AreEqual(-point.x, made.Starboard[0].x, 0.01f);
        }

        [Test]
        public void ATallMastNeedsThem() => Assert.IsTrue(Lacks(Make.Mast("m", 0f)));

        [Test]
        public void OneThatHasThemOrIsAsItCameDoesnt()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Shrouds = new ShroudSpec();
            Assert.IsFalse(Lacks(mast));
            mast.Shrouds = null;
            mast.KeepFittings = true;
            Assert.IsFalse(Lacks(mast));
        }

        [Test]
        public void OneFromBeforeTheRuleDoesntUntilItIsChanged()
        {
            var hull = new Hull { Came = Make.Mast("m", 0f) };
            bool Without(MastSpec mast) => ShroudEdits.Lacks(Make.Layout(mast), mast, new Shrouded(), hull);
            Assert.IsFalse(Without(Make.Mast("m", 0f)));
            Assert.IsTrue(Without(Make.Mast("m", 1f)));
            hull.Came.KeepFittings = true; // it had her builders'
            Assert.IsTrue(Without(Make.Mast("m", 0f)));
            hull.Came.KeepFittings = false;
            hull.Came.Shrouds = new ShroudSpec(); // it had some and they were taken off
            Assert.IsTrue(Without(Make.Mast("m", 0f)));
        }

        [Test]
        public void AShortOneDoesnt()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Scale = 0.66f; // 7.9 m
            Assert.IsFalse(Lacks(mast));
            mast.Scale = 0.7f;
            Assert.IsTrue(Lacks(mast));
        }

        [Test]
        public void OneWithNoneInTheGameOnlyNeedsThemWhenItIsLarger()
        {
            MastSpec mast = Make.Mast("m", 0f);
            Assert.IsFalse(Lacks(mast, false));
            mast.Scale = 1.1f;
            Assert.IsTrue(Lacks(mast, false));
        }

        [Test]
        public void ATopmastDoesnt()
        {
            MastSpec low = Make.Mast("low", 0f), top = Make.Mast("top", 0f);
            top.Foot = new Vector3(0f, 12f, 0f);
            Assert.IsFalse(Lacks(top, true, low));
            Assert.IsTrue(Lacks(low, true, top));
        }

        [Test]
        public void TheyEndAtTheRailOnBothSides()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShroudSpec made = ShroudEdits.For(Make.Layout(mast), mast, new Shrouded(), Deck);
            Assert.AreEqual(2, made.Port.Count);
            Assert.AreEqual(2, made.Starboard.Count);
            foreach (Vector3 foot in made.Starboard)
            {
                Assert.AreEqual(1f, foot.y, 0.001f);
                Assert.That(foot.x, Is.InRange(1.8f, 2f));
                Assert.Less(foot.z, 0f);
            }
            Assert.AreEqual(made.Starboard.Select(p => new Vector3(-p.x, p.y, p.z)), made.Port);
        }

        [Test]
        public void WithNoDeckOnEitherSideThereAreNone()
        {
            MastSpec mast = Make.Mast("m", 14f);
            Assert.IsNull(ShroudEdits.For(Make.Layout(mast), mast, new Shrouded(), Deck));
        }

        [Test]
        public void TheyFollowTheirMast()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            ShroudEdits.Follow(layout, new Shrouded(), Deck, true);
            float before = mast.Shrouds.Port[0].z;
            mast.Foot.z = 3f;
            ShroudEdits.Follow(layout, new Shrouded(), Deck, false);
            Assert.AreEqual(before + 3f, mast.Shrouds.Port[0].z, 0.001f);
        }

        [Test]
        public void TheyAreOnlyFittedByThemselvesIfWanted()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShroudEdits.Follow(Make.Layout(mast), new Shrouded(), Deck, false);
            Assert.IsNull(mast.Shrouds);
            Func<bool> was = ShroudEdits.Required;
            try
            {
                ShroudEdits.Required = () => false;
                ShroudEdits.Follow(Make.Layout(mast), new Shrouded(), Deck, true);
                Assert.IsNull(mast.Shrouds);
            }
            finally
            {
                ShroudEdits.Required = was;
            }
        }

        [Test]
        public void TheForemostGoesWhereTheCaptainPoints()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            mast.Shrouds = ShroudEdits.For(layout, mast, new Shrouded(), Deck);
            var point = new Vector3(-1.2f, 1.4f, -1.5f);
            ShroudSpec made = ShroudEdits.At(layout, mast, point, new Shrouded(), Deck);
            Assert.Less((made.Port[0] - point).magnitude, 0.001f);
            Assert.Less((made.Starboard[0] - new Vector3(1.2f, 1.4f, -1.5f)).magnitude, 0.001f);
            Assert.AreEqual(mast.Shrouds.Apart, made.Port[0].z - made.Port[1].z, 0.001f);
            Assert.AreEqual(-1.2f, made.Port[1].x, 0.001f);

            mast.Shrouds = made; // and they stay there, as far from the rail, when the mast moves
            mast.Foot.z = 2f;
            ShroudEdits.Follow(layout, new Shrouded(), Deck, false);
            Assert.Less((made.Port[0] - new Vector3(-1.2f, 1.4f, 0.5f)).magnitude, 0.001f);
            Assert.AreEqual(made.Out, ShipLayout.FromJson(layout.ToJson()).Masts[0].Shrouds.Out);
        }

        [Test]
        public void TheyDontGoWhereThereIsNoRailOrTooFarOff()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            foreach (Vector3 point in new[] { new Vector3(1f, 1f, 11f), new Vector3(0.1f, 1f, -1f), new Vector3(5f, 1f, -1f), new Vector3(1f, 9f, -1f) })
                Assert.IsNull(ShroudEdits.At(layout, mast, point, new Shrouded(), Deck));
        }

        [Test]
        public void TheLastOnePullsAgainstARake()
        {
            MastSpec mast = Make.Mast("m", 0f);
            float Last(float rake)
            {
                mast.Lean = new Vector3(-rake, 0f, 0f);
                ShipLayout layout = Make.Layout(mast);
                ShroudSpec made = ShroudEdits.For(layout, mast, new Shrouded(), Deck);
                return made.Port.Last().z - ShroudEdits.Top(mast, made, new Shrouded()).z;
            }
            Assert.Less(Last(0f), 0f);
            Assert.Less(Last(6f), 0.05f);
        }

        [Test]
        public void TheySurviveTheRecord()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            mast.Shrouds = ShroudEdits.For(layout, mast, new Shrouded(), Deck);
            mast.Shrouds.Ratlines = true;
            ShroudSpec back = ShipLayout.FromJson(layout.ToJson()).Masts[0].Shrouds;
            Assert.AreEqual(mast.Shrouds.Port, back.Port);
            Assert.IsTrue(back.Ratlines);
            Assert.AreEqual(mast.Shrouds.Radius, back.Radius);
        }
    }

    public class FittingTests
    {
        private static readonly Hull Deck = new Hull();
        private static FittingInfo Helm => Deck.Fittings()[0]; // at (0, 1, -3)

        [Test]
        public void AWinchOnItGoesAlong()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Middle = new WinchSpec { Position = new Vector3(0.3f, 1.5f, -3f) };
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f, gaff));
            Vector3 halyard = gaff.Halyard.Position;
            FittingEdits.Place(layout, Helm, new Vector3(1f, 1f, -4f), 90f);
            Assert.Less((gaff.Middle.Position - new Vector3(1f, 1.5f, -4.3f)).magnitude, 0.001f);
            Assert.AreEqual(halyard, gaff.Halyard.Position);
            Assert.AreEqual(1, layout.Fittings.Count);

            FittingEdits.Place(layout, Helm, Helm.Home, 0f);
            Assert.Less((gaff.Middle.Position - new Vector3(0.3f, 1.5f, -3f)).magnitude, 0.001f);
            Assert.AreEqual(0, layout.Fittings.Count); // as she came
        }

        private static readonly FittingInfo Pump = new FittingInfo
            { Key = "pump", Name = "Bilge pump", Pump = true, Home = new Vector3(1f, 1f, 5f), Box = new Bounds(new Vector3(1f, 1.2f, 5f), new Vector3(0.5f, 1.6f, 0.5f)) };

        [Test]
        public void TwoDontStandInEachOther()
        {
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, Pump, new Vector3(0.3f, 1f, -3f), 0f);
            Assert.AreEqual("wheel", FittingEdits.InTheWay(layout, layout.Fittings[0], Pump, new[] { Pump, Helm })?.Key);
            FittingEdits.Place(layout, Pump, new Vector3(1f, 1f, -3f), 0f);
            Assert.IsNull(FittingEdits.InTheWay(layout, layout.Fittings[0], Pump, new[] { Pump, Helm }));
        }

        [Test]
        public void APumpIsWorkedFromAnySideAndAHelmFromBehind()
        {
            var aft = new FittingSpec { At = new Vector3(0f, 1f, 9.5f), Turn = 180f }; // the deck ends at 10 m
            Assert.IsTrue(FittingEdits.RoomToStand(aft, Pump, Deck));
            Assert.IsFalse(FittingEdits.RoomToStand(aft, Helm, Deck));
        }

        [Test]
        public void ItStaysOnItsOwnDeck()
        {
            Assert.AreEqual(3.5f, FittingEdits.OnDeck(Deck, new Vector3(0f, 3f, 0f), 0f, -6f).Value.y);
            Assert.AreEqual(1f, FittingEdits.OnDeck(Deck, new Vector3(0f, 1f, 0f), 0f, -6f).Value.y);
            Assert.IsNull(FittingEdits.OnDeck(Deck, new Vector3(0f, 1f, 0f), 5f, 0f));
        }

        // ---- Racks and covers ----

        private class Loaded : Hull, IHull
        {
            public List<FittingInfo> Aboard;
            List<FittingInfo> IHull.Fittings() => Aboard;
        }

        /// <summary>A shelf on each side, with a way between them.</summary>
        private static FittingInfo Shelves => new FittingInfo
        {
            Key = "racks", Name = "Cargo racks", Racks = true, Home = new Vector3(0f, 1f, 3f), Box = new Bounds(new Vector3(0f, 1.5f, 3f), new Vector3(3.6f, 1f, 4f)),
            Pieces = new[] { new Bounds(new Vector3(-1.4f, 1.9f, 3f), new Vector3(0.8f, 0.1f, 4f)), new Bounds(new Vector3(1.4f, 1.9f, 3f), new Vector3(0.8f, 0.1f, 4f)) }
        };

        private static FittingInfo Canvas => new FittingInfo
            { Key = "canvas", Name = "Canvas cover", Cover = true, Home = new Vector3(0f, 2f, 0f), Box = new Bounds(new Vector3(0f, 2.5f, 0f), new Vector3(3f, 1f, 6f)) };

        private static List<Problem> Problems(ShipLayout layout, params FittingInfo[] aboard) =>
            LayoutRules.Check(layout, new Catalog(), new Loaded { Aboard = aboard.ToList() }).Where(p => p.Fitting != null).ToList();

        [Test]
        public void WhatIsUnderACoverStaysWhenThatIsMoved()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Middle = new WinchSpec { Position = new Vector3(0.3f, 2.2f, 1f) };
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f, gaff));
            FittingEdits.Place(layout, Canvas, new Vector3(0f, 2f, 3f), 0f);
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 1f, 4f), 90f);
            Assert.AreEqual(new Vector3(0.3f, 2.2f, 1f), gaff.Middle.Position);
            Assert.AreEqual(2, ShipLayout.FromJson(layout.ToJson()).Fittings.Count);
        }

        [Test]
        public void OneMayStandBetweenRacksButNotInThem()
        {
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 1f, 4f), 0f);
            FittingInfo[] all = { Pump, Shelves };
            FittingEdits.Place(layout, Pump, new Vector3(0f, 1f, 4f), 0f);
            Assert.IsNull(FittingEdits.InTheWay(layout, layout.Fittings[0], Shelves, all));
            FittingEdits.Place(layout, Pump, new Vector3(1.2f, 1f, 4f), 0f);
            Assert.AreEqual("pump", FittingEdits.InTheWay(layout, FittingEdits.SpecOf(layout, Shelves), Shelves, all)?.Key);
            Assert.AreEqual("racks", FittingEdits.InTheWay(layout, FittingEdits.SpecOf(layout, Pump), Pump, all)?.Key);
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 1f, 4f), 90f); // the shelves are fore and aft of it now
            Assert.IsNull(FittingEdits.InTheWay(layout, FittingEdits.SpecOf(layout, Pump), Pump, all));
        }

        [Test]
        public void AnAddedHelmMayStandBetweenRacksButNotInThem()
        {
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 1f, 4f), 0f);
            var helm = new HelmSpec { Name = "h", What = "wheel", Home = new Vector3(0f, 1f, -5f), Hub = new Vector3(0f, 2f, -5f), Low = new Vector3(-0.3f, 1f, -5.3f), High = new Vector3(0.3f, 2.5f, -4.7f), At = new Vector3(0f, 1f, 4f) };
            layout.Helms.Add(helm);
            string Met() => FittingEdits.InTheWay(layout, helm, helm.Info(layout), FittingEdits.All(layout, new Loaded { Aboard = new List<FittingInfo> { Shelves } }))?.Key;
            Assert.IsNull(Met());
            helm.At = new Vector3(1.2f, 1f, 4f);
            Assert.AreEqual("racks", Met());
            helm.At = new Vector3(0f, 1f, 4f);
            helm.Scale = 2f;
            helm.Lean = new Vector3(0f, 0f, 80f); // upright it has room, leaning to port it reaches the shelves
            Assert.AreEqual("racks", Met());
            helm.Lean = Vector3.zero;
            Assert.IsNull(Met());
        }

        [Test]
        public void AMastBetweenRacksIsFineAndOneThroughThemIsOnlyANote()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 4f));
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 1f, 4f), 0f);
            Assert.IsEmpty(Problems(layout, Shelves));
            layout.Masts[0].Foot.x = 1.2f;
            Problem[] found = Problems(layout, Shelves).ToArray();
            Assert.AreEqual("Cargo racks stand in", found.Single().Text);
            Assert.IsFalse(found[0].Error);
        }

        [Test]
        public void RacksHaveToStandOnSomething()
        {
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, Shelves, new Vector3(0f, 2f, 4f), 0f);
            Problem found = Problems(layout, Shelves).Single();
            Assert.AreEqual("Cargo racks stand in the air", found.Text);
            var hull = new Loaded { Aboard = new List<FittingInfo> { Shelves } };
            Assert.AreEqual(1f, LayoutFixes.For(found, layout, new Catalog(), hull, new Vector3[0]).Layout.Fittings[0].At.y);
        }

        [Test]
        public void RacksMayStandUnderADeckThatAPumpGoesThrough()
        {
            // Its pipe reaches 2 m down into the hold, where the shelves are.
            var pump = new FittingInfo { Key = "pump", Name = "Pump", Pump = true, Home = new Vector3(0f, 3f, 3f), Box = new Bounds(new Vector3(0f, 2.5f, 3f), new Vector3(0.4f, 3f, 0.4f)) };
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, pump, new Vector3(1.4f, 3f, 3f), 0f);
            Assert.IsNull(FittingEdits.InTheWay(layout, layout.Fittings[0], pump, new[] { pump, Shelves }));
        }

        [Test]
        public void RacksThatReachOutOfTheHullAreNoted()
        {
            FittingInfo racks = Shelves; // the ship is 4 m wide and 20 m long
            racks.Pieces = new[] { new Bounds(new Vector3(-1.4f, 1.5f, 1.2f), new Vector3(0.1f, 1f, 0.1f)), new Bounds(new Vector3(1.4f, 1.5f, 4.8f), new Vector3(0.1f, 1f, 0.1f)) };
            ShipLayout layout = Make.Layout();
            FittingEdits.Place(layout, racks, new Vector3(0f, 1f, 5f), 0f);
            Assert.IsEmpty(Problems(layout, racks));
            FittingEdits.Place(layout, racks, new Vector3(0f, 1f, 9f), 0f);
            Problem found = Problems(layout, racks).Single();
            Assert.IsTrue(!found.Error && found.Text == "Cargo racks reach out through the hull");
            FittingEdits.Place(layout, racks, new Vector3(1f, 1f, 3f), 0f);
            Assert.AreEqual(1, Problems(layout, racks).Count);
        }

        [Test]
        public void ACabinUnderOneEdgeDoesNotHoldACoverUp()
        {
            // The cabin's roof, aft of -5 m, is at 3.5 m. The deck is at 1 m.
            FittingInfo canvas = Canvas;
            canvas.Box = new Bounds(new Vector3(0f, 2.5f, 0f), new Vector3(3f, 1f, 12f));
            Assert.IsTrue(FittingEdits.HangsTooHigh(canvas, Deck, new Vector3(0f, 4f, 0f), 0f));
            Assert.AreEqual(2f, FittingEdits.CoverHeight(canvas, Deck, new Vector3(0f, 4f, 0f), 0f).Value, 0.001f);
        }

        [Test]
        public void ACoverThatCameBelowACabinRoofIsLoweredToWhereItCame()
        {
            FittingInfo canvas = Canvas;
            canvas.Home = new Vector3(0f, 2f, -10f);
            Assert.AreEqual(2f, FittingEdits.CoverHeight(canvas, Deck, new Vector3(0f, 7f, -10f), 0f).Value, 0.001f);
        }

        [Test]
        public void ACoverKeepsItsHeightAndMayHangOverAnything()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            Assert.AreEqual(new Vector3(0f, 2f, -3f), FittingEdits.Along(Deck, Canvas, Canvas.Home, 0f, -3f));
            Assert.IsNull(FittingEdits.Along(Deck, Canvas, Canvas.Home, 5f, 0f));
            FittingEdits.Place(layout, Canvas, new Vector3(0f, 2f, -2f), 0f); // over the helm, and round the mast
            Assert.IsEmpty(Problems(layout, Canvas, Helm));

            FittingEdits.Place(layout, Canvas, new Vector3(0f, 5f, 2f), 0f);
            Problem found = Problems(layout, Canvas).Single();
            Assert.IsTrue(found.Error && found.Text == "Canvas cover hangs in mid-air");
            var hull = new Loaded { Aboard = new List<FittingInfo> { Canvas } };
            Assert.AreEqual(2f, LayoutFixes.For(found, layout, new Catalog(), hull, new Vector3[0]).Layout.Fittings[0].At.y, 0.001f);
        }

        [Test]
        public void AMeshIsTakenApartIntoItsPieces()
        {
            // Two sides of one board, which share no point in the mesh, and another board.
            Vector3[] points =
            {
                new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 2f),
                new Vector3(1f, 0f, 0f), new Vector3(0f, 0f, 2f), new Vector3(1f, 0.5f, 2f),
                new Vector3(5f, 0f, 0f), new Vector3(6f, 0f, 0f), new Vector3(5f, 0f, 1f)
            };
            Bounds[] pieces = FittingEdits.Pieces(points, Enumerable.Range(0, 9).ToArray()).OrderBy(p => p.min.x).ToArray();
            Assert.AreEqual(2, pieces.Length);
            Assert.AreEqual(new Vector3(1f, 0.5f, 2f), pieces[0].max);
            Assert.AreEqual(new Vector3(5f, 0f, 0f), pieces[1].min);
        }

        [Test]
        public void ThePreviewShowsBothWinchesOfAPair()
        {
            var sail = new SailSpec();
            var winch = new WinchSpec { Position = new Vector3(1f, 2f, 3f) };
            Assert.AreEqual(1, WinchSpots.Pair(sail, WinchSpec.List.Middle, winch, true).Count);
            Assert.AreEqual(1, WinchSpots.Pair(sail, WinchSpec.List.Port, winch, false).Count);
            List<KeyValuePair<WinchSpec.List, WinchSpec>> pair = WinchSpots.Pair(sail, WinchSpec.List.Starboard, winch, true);
            Assert.AreEqual(WinchSpec.List.Port, pair[1].Key);
            Assert.AreEqual(new Vector3(-1f, 2f, 3f), pair[1].Value.Position);
            Assert.IsNull(sail.Starboard); // looking changes nothing
        }
    }
}
