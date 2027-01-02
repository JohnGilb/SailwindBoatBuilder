using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ShipBuilder;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    /// <summary>A flat deck at 1 m, 4 m wide and 20 m long, with a roof at 3.5 m aft of z = -5.</summary>
    internal class Hull : IHull
    {
        public virtual List<float> Surfaces(float x, float z) => Mathf.Abs(x) > 2f || Mathf.Abs(z) > 10f ? new List<float>()
            : z < -5f ? new List<float> { 3.5f, 1f, 0.9f } : new List<float> { 1f };

        /// <summary>There was a bowsprit from 12 m to 15 m.</summary>
        public Hold HoldAt(Vector3 point) => point.z > 15f ? Hold.MidAir : point.z > 12f ? Hold.NotFitted : Hold.Firm;

        /// <summary>Something is everywhere up to the roof.</summary>
        public bool HoldsWinch(Vector3 point) => Mathf.Abs(point.x) <= 2f && point.y < 3.6f;

        public float DeepestFoot => -2f;

        public MastSpec Came;
        public MastSpec AsSheCame(string mast) => Came?.Name == mast ? Came : null;

        public bool Fitted = true;
        public bool IsFitted(MastRef part) => Fitted;

        /// <summary>A helm on deck, 1 m high.</summary>
        public List<FittingInfo> Fittings() => new List<FittingInfo>
            { new FittingInfo { Key = "wheel", Name = "Helm", Home = new Vector3(0f, 1f, -3f), Box = new Bounds(new Vector3(0f, 1.6f, -3f), new Vector3(1f, 1.2f, 0.4f)) } };

        public List<float> Floors(float x, float z) => Surfaces(x, z);
        public virtual List<float> Bare(float x, float z) => Surfaces(x, z);

        /// <summary>The bowsprit has a halyard and a pair of sheets.</summary>
        public List<WinchSpec> WinchesOf(MastRef mast, Line line) => mast.Name != "bowsprit" || line == Line.Middle ? new List<WinchSpec>() : new List<WinchSpec>
        {
            new WinchSpec { From = line, Position = new Vector3(line == Line.Halyard ? 0f : line == Line.Port ? -1f : 1f, 1.1f, 8f), Angles = new Vector3(-90f, 180f, 0f) }
        };

        /// <summary>Her sheets' winches in the middle went with her rig.</summary>
        public bool NoMiddle;

        public virtual List<WinchSpec> Winches(Line line)
        {
            if (NoMiddle && line == Line.Middle)
                return new List<WinchSpec>();
            WinchSpec At(float x, float y, float z) => new WinchSpec { From = line, Position = new Vector3(x, y, z), Angles = new Vector3(-90f, 180f, 0f) };
            switch (line)
            {
                case Line.Halyard: return new List<WinchSpec> { At(0f, 2f, 0f) };
                case Line.Middle: return new List<WinchSpec> { At(1f, 1f, -4f), At(1f, 1f, 2f) };
                default:
                    float side = line == Line.Starboard ? 1.8f : -1.8f;
                    return new List<WinchSpec> { At(side, 2f, -3f), At(side, 2f, 3f) };
            }
        }
    }

    public class LayoutEditsTests
    {
        [Test]
        public void DraggedOffTheRoofAndBackItIsOnTheRoofAgain()
        {
            var hull = new Hull();
            ShipLayout layout = Make.Layout(Make.Mast("a", -6f));
            MastSpec mast = layout.Masts[0];
            mast.Foot = new Vector3(0f, 3.5f, -6f);
            foreach (float z in new[] { -5.5f, -4f, 0f })
                mast.Foot = LayoutEdits.FollowDeck(hull, layout.StoodAt("a", mast.Foot), 0f, z);
            Assert.AreEqual(1f, mast.Foot.y, 0.001f);
            mast.Foot = LayoutEdits.FollowDeck(hull, layout.StoodAt("a", mast.Foot), 0f, -6f);
            Assert.AreEqual(3.5f, mast.Foot.y, 0.001f);
        }

        private static readonly Catalog Game = new Catalog();

        [Test]
        public void AGripFollowsTheMouse()
        {
            var grip = new Vector3(0f, 3f, 2f);
            // From above it goes along the deck, and doesn't jump when it is taken.
            var above = new Vector3(8f, 11f, 2f);
            Assert.AreEqual(0f, (LayoutEdits.Slide(grip, above, (grip - above).normalized).Value - grip).magnitude, 0.001f);
            Assert.AreEqual(1f, LayoutEdits.Slide(grip, above, (grip + Vector3.right - above).normalized).Value.x, 0.001f);
            // From abeam only fore and aft, whatever the mouse does up and down, and from ahead only across.
            var abeam = new Vector3(15f, 3f, 2f);
            Vector3 moved = LayoutEdits.Slide(grip, abeam, (grip + new Vector3(0f, 0.5f, 1f) - abeam).normalized).Value;
            Assert.AreEqual(0f, (moved - new Vector3(0f, 3f, 3f)).magnitude, 0.001f);
            var ahead = new Vector3(0f, 3.5f, 20f);
            moved = LayoutEdits.Slide(grip, ahead, (grip + Vector3.right - ahead).normalized).Value;
            Assert.AreEqual(0f, (moved - new Vector3(1f, 3f, 2f)).magnitude, 0.001f);
            Assert.IsNull(LayoutEdits.Slide(grip, ahead, Vector3.forward)); // behind us
        }

        [Test]
        public void ANewMastGoesInTheMiddleOfTheWidestGap()
        {
            // The deck reaches from -10 to 10.
            Assert.AreEqual(0f, LayoutEdits.FreeSpot(Make.Layout(), new Hull(), -12f, 15f).z, 0.3f);
            Assert.AreEqual(-5f, LayoutEdits.FreeSpot(Make.Layout(Make.Mast("m", 2f)), new Hull(), -12f, 15f).z, 0.6f); // -4 is too near to the helm

            Assert.AreEqual(6f, LayoutEdits.FreeSpot(Make.Layout(Make.Mast("m", 2f), Make.Mast("n", -4f)), new Hull(), -12f, 15f).z, 0.3f);
        }

        [Test]
        public void WinchOnAMastGoesWithIt()
        {
            SailSpec gaff = Make.Gaff();
            MastSpec mast = Make.Mast("m", 0f, gaff);
            gaff.Halyard.Position = new Vector3(0f, 2.1f, -0.23f); // aft of it, 1.1 m up
            gaff.Halyard.Angles = LayoutEdits.Facing(Vector3.back);
            gaff.Middle.Position = new Vector3(1f, 1f, -4f);
            LayoutEdits.Place(Make.Layout(mast), mast, Game, new Vector3(0f, 1f, 5f), new Vector3(90f, 0f, 0f), 0f, 1f);
            // Flat on its face: 1.1 m along it, and what was aft of it is now on top.
            AssertNear(new Vector3(0f, 1.23f, 6.1f), gaff.Halyard.Position);
            AssertNear(Vector3.up, StayMath.Turned(gaff.Halyard.Angles, Vector3.forward));
            AssertNear(new Vector3(1f, 1f, -4f), gaff.Middle.Position); // on deck: stays
        }

        [Test]
        public void ScalingKeepsWinchesOnTheSurfaceAndSailsInPlace()
        {
            SailSpec gaff = Make.Gaff(8f);
            MastSpec mast = Make.Mast("m", 0f, gaff);
            mast.KeepFittings = true;
            gaff.Halyard.Position = new Vector3(0.23f, 2.1f, 0f);
            LayoutEdits.Place(Make.Layout(mast), mast, Game, mast.Foot, Vector3.zero, 0f, 0.5f);
            AssertNear(new Vector3(0.155f, 2.1f, 0f), gaff.Halyard.Position); // the mast is 7.5 cm thinner
            Assert.AreEqual(4f, gaff.Height, 0.001f);
            Assert.IsFalse(mast.KeepFittings);
        }

        [Test]
        public void JibWinchOnTheMastGoesWithItToo()
        {
            MastSpec mast = Make.Mast("m", 0f);
            SailSpec jib = Make.Jib();
            jib.Halyard.Position = new Vector3(0f, 2.1f, 0.23f);
            LayoutEdits.Place(Make.Layout(mast, Make.Stay(mast, jib)), mast, Game, new Vector3(0f, 1f, -3f), Vector3.zero, 0f, 1f);
            AssertNear(new Vector3(0f, 2.1f, -2.77f), jib.Halyard.Position);
        }

        [Test]
        public void StaysComeOffWithTheirMast()
        {
            MastSpec mast = Make.Mast("m", 0f), other = Make.Mast("other", 4f);
            ShipLayout layout = Make.Layout(mast, other, Make.Stay(mast));
            LayoutEdits.Remove(layout, other);
            Assert.AreEqual(1, layout.Stays.Count);
            LayoutEdits.Remove(layout, mast);
            Assert.IsEmpty(layout.Spars());
        }

        [Test]
        public void NamesStayUnique()
        {
            var layout = new ShipLayout();
            string[] names = Enumerable.Range(0, 3).Select(_ => LayoutEdits.AddMast(layout, new MastRef { Name = "mast" }, Vector3.zero).Name).ToArray();
            CollectionAssert.AllItemsAreUnique(names);
        }

        [Test]
        public void SailsFillAMastFromTheTop()
        {
            MastSpec mast = Make.Mast("m", 0f); // 10 m of room, and 1 m below for squares
            ShipLayout layout = Make.Layout(mast);
            SailSpec Add(int prefab) => LayoutEdits.AddSail(layout, mast, prefab, 0, Game);
            Assert.AreEqual(10f, Add(Catalog.Square).Height, 0.001f);
            Assert.AreEqual(6.95f, Add(Catalog.Square).Height, 0.001f);
            Assert.AreEqual(3.9f, Add(Catalog.Square).Height, 0.001f);
            Assert.IsFalse(Errors(layout).Any(e => e.Contains("overlap")));
            Add(Catalog.Square); // full
            Assert.IsTrue(Errors(layout).Any(e => e.Contains("overlap")));
        }

        [Test]
        public void GaffsFillAMastFromTheBottom()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            SailSpec Add(int prefab) => LayoutEdits.AddSail(layout, mast, prefab, 0, Game);
            Assert.AreEqual(5f, Add(Catalog.Gaff).Height, 0.001f);
            Assert.AreEqual(10f, Add(Catalog.Square).Height, 0.001f); // they may share the mast
            mast.Sails[0].ScaleY = mast.Sails[0].ScaleZ = 0.9f; // so there is room for another
            mast.Sails[0].Height = 4.5f;
            Assert.AreEqual(9.55f, Add(Catalog.Gaff).Height, 0.001f);
            Assert.IsFalse(Errors(layout).Any(e => e.Contains("overlap")));
        }

        [Test]
        public void JibsStartAtTheFootOfTheirStay()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Make.Stay(mast);
            SailSpec jib = LayoutEdits.AddSail(Make.Layout(mast, stay), stay, Catalog.Jib, 0, Game);
            Assert.AreEqual(6f * jib.ScaleY, jib.Height, 0.001f);
        }

        [Test]
        public void TallSailIsMadeToFit()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Scale = 0.4f; // 4 m
            SailSpec sail = LayoutEdits.AddSail(Make.Layout(mast), mast, Catalog.Gaff, 0, Game);
            Assert.AreEqual(0.8f, sail.ScaleY, 0.001f);
            Assert.AreEqual(4f, sail.Height, 0.001f);
        }

        [Test]
        public void ResizingKeepsASailOnItsMastAndASquareInShape()
        {
            SailSpec square = Make.Sail(Catalog.Square, 3f);
            square.AsCame = true;
            MastSpec mast = Make.Mast("m", 0f, square);
            LayoutEdits.Resize(Make.Layout(mast), mast, square, 2f, 1f, Game);
            Assert.AreEqual(1.8f, square.ScaleZ, 0.001f);
            Assert.AreEqual(4f, square.Height, 0.001f); // 6 m tall, and the mast's foot is 2 m below the band
            Assert.IsFalse(square.AsCame);
        }

        [Test]
        public void FacingPointsTheRightWay()
        {
            foreach (Vector3 way in new[] { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, new Vector3(1f, 2f, -3f).normalized })
                AssertNear(way, StayMath.Turned(LayoutEdits.Facing(way), Vector3.forward));
        }

        [Test]
        public void MirrorIsTheOtherSide()
        {
            var winch = new WinchSpec { Position = new Vector3(1f, 2f, 3f), Angles = new Vector3(20f, 50f, 10f) };
            WinchSpec mirror = winch.Mirror();
            AssertNear(new Vector3(-1f, 2f, 3f), mirror.Position);
            foreach (Vector3 axis in new[] { Vector3.forward, Vector3.up })
            {
                Vector3 seen = StayMath.Turned(winch.Angles, axis);
                AssertNear(new Vector3(-seen.x, seen.y, seen.z), StayMath.Turned(mirror.Angles, axis));
            }
        }

        [Test]
        public void HiddenModelDoesntMeasureAMast()
        {
            Assert.IsTrue(SparShape.UseCollider(false, 6.2f, 24.3f)); // the Starling's mast
            Assert.IsTrue(SparShape.UseCollider(false, 4.1f, 14.8f)); // and her forestay
            Assert.IsFalse(SparShape.UseCollider(true, 6.2f, 24.3f));
            Assert.IsFalse(SparShape.UseCollider(false, 17.2f, 12.8f)); // the sanbuq's, if another mod hid it
            Assert.IsFalse(SparShape.UseCollider(false, 0.5f, 0f));
        }

        /// <summary>The main mast of Lowland Craft's yacht: an invisible pole down to the deck, and what one sees.</summary>
        private static Bounds[] YachtMast()
        {
            Bounds Part(float from, float to, float wide, float aside = 0f) => new Bounds(new Vector3(aside, 0f, (from + to) / 2f), new Vector3(wide, wide, from - to));
            return new[] { Part(0.15f, -14.84f, 0.34f), Part(-14.8f, -17.95f, 0.36f), Part(-16f, -19f, 0.04f), Part(-14f, -19f, 0.36f, 0.5f), Part(-14f, -19f, 3f) };
        }

        [Test]
        public void MastGoesDownToTheEndOfItsTimber()
        {
            Assert.AreEqual(17.95f, SparShape.DownTo(15.89f, 0.18f, YachtMast()), 0.001f); // not to a rope, a post or the shrouds
            Assert.AreEqual(15.89f, SparShape.DownTo(15.89f, 0.18f, YachtMast().Take(1)), 0.001f);
            Assert.AreEqual(17.9f, SparShape.DownTo(17.9f, 0.18f, YachtMast()), 0.001f); // a step
            Assert.AreEqual(12f, SparShape.DownTo(12f, 0.18f, YachtMast().Skip(1)), 0.001f); // nothing joins them
        }

        /// <summary>The yacht's deck and hold, with the foot of her own masts where we measure it.</summary>
        private class Yacht : Hull, IHull
        {
            public float Foot;
            float IHull.DeepestFoot => Foot;
            public override List<float> Surfaces(float x, float z) => new List<float> { 1.465f, 1.425f, -0.603f, -0.663f };
        }

        [Test]
        public void MastStandsOnTheYachtsDeckAndGoesDownToHerHull()
        {
            IHull hull = new Yacht { Foot = 17.35f - SparShape.DownTo(15.89f, 0.18f, YachtMast()) };
            Assert.AreEqual(1.465f, WinchPlacer.TopDeck(hull, Vector3.zero).Value, 0.001f);
            Assert.AreEqual(-0.663f, WinchPlacer.Bottom(hull, Vector3.zero).Value, 0.001f);
            // As a player had it, at 120 %: on deck to the eye, and 2.5 m above it by the old measure.
            MastSpec mast = Make.Mast("a", 0f);
            mast.Foot = new Vector3(0f, 4.004f, 0f);
            Assert.IsFalse(LayoutRules.StandsOnShip(mast, hull, new Catalog()));
            mast.Scale = 1.2f;
            LayoutEdits.Lengthen(Make.Layout(mast), mast, SparShape.DownTo(15.89f, 0.18f, YachtMast()) - 15.89f);
            Assert.AreEqual(1.53f, mast.Foot.y, 0.01f);
            Assert.IsTrue(LayoutRules.StandsOnShip(mast, hull, new Catalog()));
        }

        [Test]
        public void LongerMastKeepsItsStaysWhereTheyAre()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Scale = 1.2f;
            mast.Lean = new Vector3(4f, 0f, 0f);
            StaySpec stay = Make.Stay(mast);
            ShipLayout layout = Make.Layout(mast, stay);
            Assert.IsTrue(StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower));
            LayoutEdits.Lengthen(layout, mast, 2.06f);
            Assert.IsTrue(StayMath.Ends(layout, stay, out Vector3 after, out Vector3 below));
            Assert.Less((after - upper).magnitude + (below - lower).magnitude, 0.001f);
        }

        [Test]
        public void OlderLayoutsSayWhichVersionMeasuredThem()
        {
            int Of(string json)
            {
                ShipLayout layout = ShipLayout.FromJson(json);
                LayoutUpgrade.NoteMeasures(layout);
                layout = ShipLayout.FromJson(layout.ToJson()); // her ship was missing, and she was saved again
                LayoutUpgrade.NoteMeasures(layout);
                Assert.AreEqual(ShipLayout.CurrentVersion, layout.Version);
                return layout.Masts[0].MeasuredAs;
            }
            Assert.AreEqual(1, Of("{\"Version\":1,\"Masts\":[{\"Name\":\"x\"}]}"));
            Assert.AreEqual(2, Of("{\"Version\":2,\"Masts\":[{\"Name\":\"x\"}]}"));
            Assert.AreEqual(1, Of("{\"Version\":2,\"Masts\":[{\"Name\":\"x\",\"OldMeasure\":true}]}"));
            Assert.AreEqual(0, Of("{\"Version\":3,\"Masts\":[{\"Name\":\"x\"}]}"));
        }

        [Test]
        public void ModelBelowAMastIsToldFromWhatElseHangsThere()
        {
            Bounds Down(float from, float to, float wide, float aside = 0f) => new Bounds(new Vector3(aside, 0f, (from + to) / 2f), new Vector3(wide, wide, from - to));
            Assert.IsTrue(SparShape.IsAlong(Down(-0.8f, -9f, 1.3f), 7.6f)); // the Starling's topmast
            Assert.IsTrue(SparShape.IsAlong(Down(0.1f, -23.2f, 0.5f), 17.6f)); // and her brig main mast
            Assert.IsFalse(SparShape.IsAlong(Down(-2.6f, -20.9f, 6f), 17.6f)); // its shrouds
            Assert.IsFalse(SparShape.IsAlong(Down(-1.2f, -9.3f, 1.5f), 17.6f)); // its top
            Assert.IsFalse(SparShape.IsAlong(Down(0f, -20f, 0.3f, 2f), 17.6f)); // a ladder at the side
            var fore = new Vector2(-21.6f, 0f);
            Assert.IsTrue(SparShape.HasEnds(Down(0.1f, -21.7f, 4.5f), fore)); // her brig fore mast, with its crosstrees
            Assert.IsFalse(SparShape.HasEnds(Down(-2.5f, -19.6f, 5f), fore)); // its shrouds
            Assert.IsFalse(SparShape.HasEnds(Down(0f, -21.6f, 5f), Vector2.zero)); // no collider to tell by
        }

        [Test]
        public void OneKnowsWhatTheYardAsksForAPart()
        {
            // As seen in game at a rate of 0.22, for a nest of 1500 with 1500 labour.
            Assert.AreEqual(660, Bill.Asked(0, 1500, 1500, 0.22f));
            Assert.AreEqual(248, Bill.Asked(1500, 0, 1500, 0.22f)); // labour, less a quarter of its price
            Assert.AreEqual(660, Bill.Asked(1500, 1500, 3000, 0.22f)); // one for another of the same price
            Assert.AreEqual(0, Bill.Asked(0, 0, 0, 0.22f)); // both hidden
        }

        [Test]
        public void LongerMastKeepsItsTopAndItsStays()
        {
            MastSpec mast = Make.Mast("m", 0f), other = Make.Mast("other", 4f);
            mast.Lean = new Vector3(-5f, 0f, 0f);
            mast.Scale = 1.5f;
            ShipLayout layout = Make.Layout(mast, other);
            StaySpec stay = LayoutEdits.AddStay(layout, Anchor.OnMast(mast, new Vector3(0f, 6f, 0f)), Anchor.OnMast(other, new Vector3(0f, 2f, 0f)));
            Assert.IsTrue(StayMath.PointOf(layout, stay.From, out Vector3 from) & StayMath.PointOf(layout, stay.To, out Vector3 to));
            Vector3 Top(float length) => mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * length * mast.Scale);
            Vector3 top = Top(6f);
            LayoutEdits.Lengthen(layout, mast, 18f);
            AssertNear(top, Top(24f));
            StayMath.PointOf(layout, stay.From, out Vector3 newFrom);
            StayMath.PointOf(layout, stay.To, out Vector3 newTo);
            AssertNear(from, newFrom);
            AssertNear(to, newTo);
        }

        [Test]
        public void MastMustStandOnSomething()
        {
            MastSpec mast = Make.Mast("m", 0f);
            string Stands() => string.Join(";", LayoutRules.Check(Make.Layout(mast), Game, new Hull()).Where(p => p.Error).Select(p => p.Text).ToArray());
            Assert.AreEqual("", Stands());
            mast.Foot = new Vector3(0f, 2f, 0f);
            StringAssert.Contains("in the air", Stands());
            mast.Foot = new Vector3(0f, -2f, 0f); // through the deck and down to the keel
            Assert.AreEqual("", Stands());
            mast.Foot = new Vector3(0f, -3f, 0f);
            StringAssert.Contains("through her bottom", Stands());
            mast.Foot = new Vector3(3f, 1f, 0f);
            StringAssert.Contains("doesn't stand on the ship", Stands());
        }

        [Test]
        public void TopmastStandsOnItsMast()
        {
            MastSpec mast = Make.Mast("m", 0f), top = Make.Mast("top", 5f);
            mast.Lean = new Vector3(-10f, 0f, 0f);
            ShipLayout layout = Make.Layout(mast, top);
            LayoutEdits.Stack(layout, top, mast, Game);
            Assert.AreEqual(mast.Lean, top.Lean);
            Assert.IsEmpty(LayoutRules.Check(layout, Game, new Hull()).Where(p => p.Error));
        }

        private static List<string> Errors(ShipLayout layout) =>
            LayoutRules.Check(layout, Game).Where(p => p.Error).Select(p => p.Text).ToList();

        internal static void AssertNear(Vector3 expected, Vector3 actual) => Assert.Less((expected - actual).magnitude, 0.001f, $"{expected} / {actual}");
    }

    public class WinchPlacerTests
    {
        private static readonly Catalog Game = new Catalog();

        [Test]
        public void WithoutAPlaceOfItsOwnASheetGoesOnDeck()
        {
            ShipLayout layout = Make.Layout(Make.Mast("a", 3f), Make.Mast("b", 0f));
            foreach (MastSpec mast in layout.Masts)
                mast.Sails.Add(new SailSpec { Prefab = Catalog.Gaff });
            var hull = new Hull { NoMiddle = true };
            Assert.AreEqual(0, WinchPlacer.PlaceRest(layout, Game, hull));
            foreach (WinchSpec winch in layout.Masts.Select(m => m.Sails[0].Middle))
            {
                Assert.AreEqual(0f, winch.Position.x, 0.001f);
                Assert.AreEqual(hull.Surfaces(0f, winch.Position.z).Max() + WinchSpots.Gap, winch.Position.y, 0.001f);
            }
            Assert.Greater((layout.Masts[0].Sails[0].Middle.Position - layout.Masts[1].Sails[0].Middle.Position).magnitude, 0.29f);
        }

        private static void Place(ShipLayout layout) => Assert.AreEqual(0, WinchPlacer.PlaceRest(layout, Game, new Hull()));

        [Test]
        public void SquaresOnATopmastTurnWithThoseBelow()
        {
            MastSpec main = Make.Mast("main", 0f, Make.Sail(Catalog.Gaff, 9f), Make.Sail(Catalog.Square, 9f)), top = Make.Mast("top", 0f, Make.Sail(Catalog.Square, 9f));
            ShipLayout layout = Make.Layout(main, top);
            LayoutEdits.Stack(layout, top, main, Game);
            Place(layout);
            Assert.IsNull(top.Sails[0].Port);
            Assert.IsNotNull(main.Sails[1].Port);
            Assert.IsEmpty(LayoutRules.Check(layout, Game, new Hull()));

            main.Sails.RemoveAt(1); // now it needs its own
            Assert.IsTrue(LayoutRules.Check(layout, Game, new Hull()).Any(p => p.Error));
            Place(layout);
            Assert.IsNotNull(top.Sails[0].Port);
            main.Sails.Add(Make.Sail(Catalog.Square, 9f));
            WinchNeeds.Settle(top, Game, layout);
            Assert.IsNull(top.Sails[0].Port);
        }

        [Test]
        public void TopmastIsWorkedFromTheDeck()
        {
            MastSpec main = Make.Mast("main", 0f, Make.Gaff(9f)), top = Make.Mast("top", 0f, Make.Sail(Catalog.Square, 9f)), higher = Make.Mast("higher", 0f, Make.Sail(Catalog.Square, 9f));
            ShipLayout layout = Make.Layout(main, top, higher);
            LayoutEdits.Stack(layout, top, main, Game);
            LayoutEdits.Stack(layout, higher, top, Game);
            Place(layout);
            foreach (MastSpec mast in new[] { top, higher })
                Assert.Less(mast.Sails[0].Halyard.Position.y, 3.5f);
        }

        [Test]
        public void EveryLineGetsAWinchAndNoneShareAPlace()
        {
            MastSpec main = Make.Mast("main", 0f, Make.Sail(Catalog.Square, 10f), Make.Sail(Catalog.Square, 6f), Make.Sail(Catalog.Gaff, 6f)),
                mizzen = Make.Mast("mizzen", -7f, Make.Sail(Catalog.Gaff, 9f), Make.Sail(Catalog.Gaff, 3f));
            ShipLayout layout = Make.Layout(main, mizzen, Make.Stay(main, Make.Sail(Catalog.Jib, 11f)));
            Place(layout);
            Assert.IsFalse(LayoutRules.Check(layout, Game).Any(p => p.Text.Contains("winch")));
            Assert.AreEqual(6 + 4 + 3, LayoutEdits.Winches(layout).Count());
        }

        [Test]
        public void HalyardIsAtChestHeightAboveTheDeckUnderTheRoof()
        {
            MastSpec mast = Make.Mast("m", -7f, Make.Sail(Catalog.Gaff, 9f));
            mast.Foot.y = 0.8f; // stepped below the deck
            Place(Make.Layout(mast));
            WinchSpec winch = mast.Sails[0].Halyard;
            LayoutEditsTests.AssertNear(new Vector3(0f, 2.1f, -7.23f), winch.Position); // above the board at 1 m, not the one just under it
            LayoutEditsTests.AssertNear(Vector3.back, StayMath.Turned(winch.Angles, Vector3.forward));
        }

        [Test]
        public void SheetsAreAPairAndTheNextPairGoesElsewhere()
        {
            MastSpec one = Make.Mast("one", 2f, Make.Sail(Catalog.Square, 9f)), two = Make.Mast("two", 2f, Make.Sail(Catalog.Square, 9f)),
                three = Make.Mast("three", 2f, Make.Sail(Catalog.Square, 9f));
            Place(Make.Layout(one, two, three));
            foreach (SailSpec sail in new[] { one, two, three }.Select(m => m.Sails[0]))
            {
                Assert.Greater(sail.Starboard.Position.x, 0f);
                LayoutEditsTests.AssertNear(sail.Starboard.Mirror().Position, sail.Port.Position);
            }
            Assert.AreEqual(-3f, one.Sails[0].Port.Position.z, 0.001f);
            Assert.AreEqual(3f, two.Sails[0].Port.Position.z, 0.001f);
            Assert.AreEqual(-2.6f, three.Sails[0].Port.Position.z, 0.001f); // both places taken: beside the first
        }

        [Test]
        public void WinchesThatAreThereStay()
        {
            SailSpec square = Make.Sail(Catalog.Square, 9f, Line.Port);
            WinchSpec port = square.Port;
            port.Position = new Vector3(-1.5f, 2f, -1f);
            Place(Make.Layout(Make.Mast("m", 0f, square)));
            Assert.AreSame(port, square.Port);
            LayoutEditsTests.AssertNear(new Vector3(1.5f, 2f, -1f), square.Starboard.Position);
        }
    }

    /// <summary>A mast at z = 0 with its foot at 1 m, 12 m long and 15 cm thick.</summary>
    public class WinchSpotsTests
    {
        private static readonly Catalog Game = new Catalog();
        private static readonly WinchSpec Model = new WinchSpec { Angles = new Vector3(-90f, 180f, 0f) };

        private static WinchSpec Pick(ShipLayout layout, Vector3 from, Vector3 to, Vector3? hull = null, Vector3 normal = default,
            Line line = Line.Halyard, bool snap = true, params WinchSpec[] spots) =>
            WinchSpots.Pick(layout, Game, from, (to - from).normalized, hull, normal, spots, Model, line, new WinchSpec[0], snap);

        private static Vector3 Faces(WinchSpec winch) => StayMath.Turned(winch.Angles, Vector3.forward);

        [Test]
        public void SitsOnTheSideOfTheMastOneSees()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            WinchSpec winch = Pick(layout, new Vector3(10f, 2.4f, 1f), new Vector3(0f, 2.4f, 0f));
            LayoutEditsTests.AssertNear(new Vector3(0.23f, 2.4f, 0f), winch.Position); // a little forward of abeam, snapped
            LayoutEditsTests.AssertNear(Vector3.right, Faces(winch));
            winch = Pick(layout, new Vector3(10f, 2.4f, 1f), new Vector3(0f, 2.4f, 0f), snap: false);
            Assert.Greater(winch.Position.z, 0.01f);
            Assert.AreEqual(0.23f, new Vector2(winch.Position.x, winch.Position.z).magnitude, 0.001f);
        }

        [Test]
        public void TakesTheHeightOfWinchesNearby()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Halyard = new WinchSpec { Position = new Vector3(0f, 2.1f, -0.23f), Angles = LayoutEdits.Facing(Vector3.back) };
            WinchSpec winch = Pick(Make.Layout(Make.Mast("m", 0f, gaff)), new Vector3(10f, 2.2f, 0f), new Vector3(0f, 2.2f, 0f));
            Assert.AreEqual(2.1f, winch.Position.y, 0.001f);
        }

        [Test]
        public void StandsOffTheDeckAndStraightensItself()
        {
            ShipLayout layout = Make.Layout();
            var spot = new Vector3(0.1f, 1f, 4f);
            Vector3 camber = new Vector3(0.1f, 1f, 0f).normalized;
            WinchSpec winch = Pick(layout, new Vector3(0.1f, 9f, 4f), spot, spot, camber);
            LayoutEditsTests.AssertNear(new Vector3(0f, 1.06f, 4f), winch.Position);
            LayoutEditsTests.AssertNear(Vector3.up, Faces(winch));
            Assert.AreEqual(0.1f, Pick(layout, new Vector3(0.1f, 9f, 4f), spot, spot, camber, Line.Port).Position.x, 0.001f); // a sheet stays on its side
            LayoutEditsTests.AssertNear(camber, Faces(Pick(layout, new Vector3(0.1f, 9f, 4f), spot, spot, camber, snap: false)));
            Vector3 wall = new Vector3(-1f, 0.1f, 0.1f).normalized;
            LayoutEditsTests.AssertNear(Vector3.left, Faces(Pick(layout, new Vector3(-9f, 1f, 4f), spot, spot, wall)));
        }

        [Test]
        public void SnapsToWhereHerBuildersPutThemUnlessTaken()
        {
            var spot = new WinchSpec { Position = new Vector3(1.8f, 2f, -3f), Angles = LayoutEdits.Facing(Vector3.left) };
            Vector3 from = new Vector3(1.7f, 9f, -3f), deck = new Vector3(1.7f, 1f, -3f);
            LayoutEditsTests.AssertNear(spot.Position, Pick(Make.Layout(), from, deck, deck, Vector3.up, Line.Port, true, spot).Position);
            SailSpec jib = Make.Jib();
            jib.Port.Position = spot.Position;
            Assert.AreEqual(1.06f, Pick(Make.Layout(Make.Mast("m", 5f, jib)), from, deck, deck, Vector3.up, Line.Port, true, spot).Position.y, 0.001f);
        }

        [Test]
        public void NothingToMountItOn() => Assert.IsNull(Pick(Make.Layout(Make.Mast("m", 0f)), new Vector3(9f, 2f, 5f), new Vector3(0f, 2f, 5f)));

        [Test]
        public void SheetsMoveAsAPair()
        {
            SailSpec square = Make.Sail(Catalog.Square, 9f, Line.Halyard, Line.Port, Line.Starboard);
            WinchSpec old = square.Starboard, winch = Model.At(new Vector3(-1f, 1f, 2f), new Vector3(0f, 90f, 45f));
            WinchSpots.Put(square, Line.Port, winch, false);
            Assert.AreSame(old, square.Starboard);
            WinchSpots.Put(square, Line.Port, winch, true);
            LayoutEditsTests.AssertNear(new Vector3(1f, 1f, 2f), square.Starboard.Position);
            LayoutEditsTests.AssertNear(Vector3.left, Faces(square.Starboard));
        }

        [Test]
        public void LinesTradePlacesButNotWinches()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Halyard.Index = 3;
            Vector3 halyard = gaff.Halyard.Position, sheet = gaff.Middle.Position;
            WinchSpots.Swap(new Need { Sail = gaff, Line = Line.Halyard }, new Need { Sail = gaff, Line = Line.Middle });
            Assert.AreEqual(sheet, gaff.Halyard.Position);
            Assert.AreEqual(halyard, gaff.Middle.Position);
            Assert.AreEqual(3, gaff.Halyard.Index);
        }

        [Test]
        public void TurnIsKeptWhenTheMastMoves()
        {
            SailSpec gaff = Make.Gaff();
            MastSpec mast = Make.Mast("m", 0f, gaff);
            gaff.Halyard = new WinchSpec { Position = new Vector3(0f, 2.1f, -0.23f), Angles = new Vector3(0f, 180f, 90f) };
            LayoutEdits.Place(Make.Layout(mast), mast, Game, new Vector3(0f, 1f, 5f), new Vector3(10f, 0f, 0f), 0f, 1f);
            Assert.AreEqual(90f, gaff.Halyard.Angles.z, 0.01f);
        }

        [Test]
        public void WinchesNeedSomethingToHoldThemAndSomeoneToWorkThem()
        {
            MastSpec mast = Make.Mast("m", 0f, Make.Gaff());
            string[] Winches() => LayoutRules.Check(Make.Layout(mast), Game, new Hull()).Where(p => p.Text.Contains("winch")).Select(p => p.ToString()).ToArray();
            mast.Sails[0].Halyard.Position = new Vector3(0f, 2.1f, -0.23f);
            mast.Sails[0].Middle.Position = new Vector3(1f, 1f, -4f);
            Assert.IsEmpty(Winches());
            mast.Sails[0].Halyard.Position.y = 8f; // up the mast
            Assert.IsTrue(Winches().Single().Contains("out of reach"));
            mast.Sails[0].Middle.Position.x = 5f;
            Assert.IsTrue(Winches().Any(w => w.Contains("sheet winch hangs in mid-air")));
        }
    }

    /// <summary>A mast at z = 0 with its foot at 1 m, 12 m long and 15 cm thick, seen from starboard.</summary>
    public class StayEndsTests
    {
        private static readonly Catalog Game = new Catalog();
        private static readonly Vector3 Eye = new Vector3(20f, 5f, 0f);

        private static Anchor Pick(ShipLayout layout, Vector3 at, Vector3? hull = null, StaySpec moving = null, bool snap = true, params Vector3[] marks) =>
            StayEnds.Pick(layout, Game, Eye, (at - Eye).normalized, hull, marks, moving, snap);

        [Test]
        public void PointingAtAMastGivesTheHeightThere()
        {
            Anchor end = Pick(Make.Layout(Make.Mast("m", 0f)), new Vector3(0f, 7f, 0.1f));
            Assert.AreEqual("m", end.On);
            Assert.AreEqual(6f, end.At.y, 0.02f);
            Assert.AreEqual(0f, end.At.x, 0.001f);
            Assert.IsNull(Pick(Make.Layout(Make.Mast("m", 0f)), new Vector3(0f, 7f, 1f)));
        }

        [Test]
        public void HeightIsKeptBeforeScalingAndLeaning()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Scale = 0.5f;
            mast.Lean = new Vector3(20f, 0f, 0f);
            Vector3 wanted = mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * 3f);
            ShipLayout layout = Make.Layout(mast);
            Anchor end = Pick(layout, wanted);
            Assert.AreEqual(6f, end.At.y, 0.01f);
            Assert.IsTrue(StayMath.PointOf(layout, end, out Vector3 point));
            Assert.Less((point - wanted).magnitude, 0.01f);
        }

        [Test]
        public void SnapsToTheMasthead()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            Assert.AreEqual(12f - StayEnds.HeadGap, Pick(layout, new Vector3(0f, 12.9f, 0f)).At.y, 0.001f);
            Assert.AreEqual(11.9f, Pick(layout, new Vector3(0f, 12.9f, 0f), snap: false).At.y, 0.02f);
        }

        [Test]
        public void SnapsToOtherStaysButNotToItself()
        {
            MastSpec mast = Make.Mast("m", 0f);
            var other = new StaySpec { Name = "s", From = Anchor.OnMast(mast, Vector3.up * 6f), To = Anchor.Hull(new Vector3(0f, 2f, 9f)) };
            ShipLayout layout = Make.Layout(mast, other);
            Assert.AreEqual(6f, Pick(layout, new Vector3(0f, 7.2f, 0f)).At.y, 0.001f);
            Assert.AreEqual(6.2f, Pick(layout, new Vector3(0f, 7.2f, 0f), moving: other).At.y, 0.02f);
            Assert.AreEqual(9f, Pick(layout, new Vector3(0f, 2.1f, 9.1f)).At.z, 0.001f);
        }

        [Test]
        public void TheNearestThingCounts()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            var behind = new Vector3(-2f, 6.8f, 0f);
            Assert.AreEqual("m", Pick(layout, behind, behind).On);
            Vector3 before = Eye + (behind - Eye).normalized * 5f;
            Assert.IsNull(Pick(layout, behind, before).On); // a cabin in the way
        }

        [Test]
        public void HullPointsSnapToTheCentrelineAndToMarks()
        {
            var point = new Vector3(0.2f, 2f, 8f);
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            Assert.AreEqual(0f, Pick(layout, point, point).At.x);
            Assert.AreEqual(0.2f, Pick(layout, point, point, snap: false).At.x);
            var stem = new Vector3(0f, 2.2f, 8.2f);
            Assert.AreEqual(stem, Pick(layout, point, point, marks: stem).At);
            Assert.AreEqual(stem, Pick(layout, point, marks: stem).At); // nothing there to point at
        }

        [Test]
        public void ShorterStayLowersItsSail()
        {
            MastSpec mast = Make.Mast("m", 0f);
            SailSpec jib = Make.Jib(11f);
            StaySpec stay = Make.Stay(mast, jib);
            ShipLayout layout = Make.Layout(mast, stay), before = ShipLayout.FromJson(layout.ToJson());
            LayoutEdits.FollowStays(before, layout, Game, true);
            Assert.AreEqual(11f, jib.Height);
            stay.To = Anchor.OnMast(mast, Vector3.up * 7f);
            LayoutEdits.FollowStays(before, layout, Game, true);
            LayoutEdits.HeightRange(layout, stay, jib, Game, out _, out float most);
            Assert.AreEqual(most, jib.Height);
            Assert.IsNotNull(jib.Halyard);
        }

        [Test]
        public void HalyardGoesToTheMastThatHoldsTheStayNow()
        {
            MastSpec main = Make.Mast("main", 0f), mizzen = Make.Mast("mizzen", -5f);
            SailSpec jib = Make.Jib(6f);
            StaySpec stay = Make.Stay(main, jib);
            ShipLayout layout = Make.Layout(main, mizzen, stay);
            jib.Halyard.Position = new Vector3(0f, 2.1f, -0.23f);
            ShipLayout before = ShipLayout.FromJson(layout.ToJson());
            stay.To = Anchor.OnMast(mizzen, Vector3.up * 11f);
            LayoutEdits.FollowStays(before, layout, Game, false);
            Assert.IsNotNull(jib.Halyard); // the Captain fits them by hand
            LayoutEdits.FollowStays(before, layout, Game, true);
            Assert.IsNull(jib.Halyard);
            Assert.IsNotNull(jib.Port);
        }

        private static StaySpec Stay(string name, MastSpec mast, float up, float forward, float side = 0f) => new StaySpec
            { Name = name, From = Anchor.OnMast(mast, Vector3.up * up), To = Anchor.Hull(new Vector3(side, 2f, forward)) };

        private static string[] Errors(params SparSpec[] spars) =>
            LayoutRules.Check(Make.Layout(spars), Game, new Hull()).Where(p => p.Error).Select(p => p.ToString()).ToArray();

        [Test]
        public void StaysMayNotCross()
        {
            MastSpec mast = Make.Mast("m", 0f);
            Assert.AreEqual(new[] { "a: crosses b" }, Errors(mast, Stay("a", mast, 11f, 5f), Stay("b", mast, 7f, 9f)));
            Assert.IsEmpty(Errors(mast, Stay("a", mast, 11f, 9f), Stay("b", mast, 7f, 5f))); // one inside the other
            Assert.IsEmpty(Errors(mast, Stay("a", mast, 11f, 5f, 1.5f), Stay("b", mast, 7f, 9f, -1.5f))); // side by side
            Assert.AreEqual(1, Errors(mast, Stay("a", mast, 11f, 9f), Stay("b", mast, 11f, 9f)).Length); // in one place
        }

        [Test]
        public void StaysMayShareAnEnd()
        {
            MastSpec mast = Make.Mast("m", 0f);
            Assert.IsEmpty(Errors(mast, Stay("a", mast, 11f, 5f), Stay("b", mast, 11f, 9f)));
            Assert.IsEmpty(Errors(mast, Stay("a", mast, 11f, 9f), Stay("b", mast, 7f, 9f)));
            Assert.IsEmpty(Errors(mast, Stay("a", mast, 11f, 9f), Stay("b", mast, 11f, -9f)));
        }

        [Test]
        public void StockStaysMayGoOnCrossingUntilMoved()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec a = Stay("a", mast, 11f, 5f), b = Stay("b", mast, 7f, 9f);
            a.AsCame = b.AsCame = true;
            Assert.IsEmpty(Errors(mast, a, b));
            ShipLayout layout = Make.Layout(mast, a, b), before = ShipLayout.FromJson(layout.ToJson());
            LayoutEdits.FollowStays(before, layout, Game, true);
            Assert.IsTrue(a.AsCame);
            a.To = Anchor.Hull(new Vector3(0f, 2f, 6f));
            LayoutEdits.FollowStays(before, layout, Game, true);
            Assert.IsFalse(a.AsCame);
            Assert.IsTrue(b.AsCame);
            Assert.AreEqual(1, Errors(mast, a, b).Length);
        }

        [Test]
        public void StayToABowspritThatIsGone()
        {
            MastSpec mast = Make.Mast("m", 0f);
            Assert.IsTrue(Errors(mast, Stay("a", mast, 11f, 13f)).Single().Contains("isn't fitted"));
        }

        [Test]
        public void StaysMayNotEndInMidAir()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Stay("a", mast, 11f, 16f);
            Assert.IsTrue(Errors(mast, stay).Single().Contains("mid-air"));
            stay.AsCame = true;
            Assert.IsEmpty(Errors(mast, stay));
        }

        [Test]
        public void HullEndsSnapToFittings()
        {
            var tip = new Vector3(0f, 4f, 12f);
            var stem = new Vector3(0f, 3f, 8f);
            Vector3 port = new Vector3(-1f, 1f, 2f), starboard = new Vector3(1f, 1f, 2f);
            var marks = new[] { stem, starboard, tip, port };
            var air = new Vector3(0f, 5f, 13.2f);
            Assert.AreEqual(tip, StayEnds.Mark(marks, air, 0));
            Assert.AreEqual(tip, StayEnds.Mark(marks, air, -1));
            Assert.IsNull(StayEnds.Mark(marks, air, 1));
            Assert.AreEqual(stem, StayEnds.Mark(marks, tip, -1));
            Assert.AreEqual(starboard, StayEnds.Mark(marks, stem, -1));
            Assert.AreEqual(port, StayEnds.Mark(marks, starboard, -1));
            Assert.IsNull(StayEnds.Mark(marks, port, -1));
            Assert.AreEqual(starboard, StayEnds.Mark(marks, port, 1));
            Assert.IsNull(StayEnds.Mark(new Vector3[0], air, 0));
        }

        [Test]
        public void NewStaysGetNamesOfTheirOwn()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            Anchor a = Anchor.Hull(Vector3.zero), b = Anchor.Hull(Vector3.up * 5f);
            Assert.AreNotEqual(LayoutEdits.AddStay(layout, a, b).Name, LayoutEdits.AddStay(layout, a, b).Name);
            Assert.AreEqual(layout.Outline(), ShipLayout.FromJson(layout.ToJson()).Outline());
        }
    }
}
