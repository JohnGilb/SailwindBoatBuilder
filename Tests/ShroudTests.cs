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
            public bool HasNest(MastRef template, IEnumerable<MastRef> all) => false;
            public bool InTheGame = true;
            private readonly Catalog game = new Catalog();
            public SailInfo Sail(int prefab) => game.Sail(prefab);

            public MastInfo Mast(MastRef template)
            {
                MastInfo mast = game.Mast(template);
                if (mast != null && template.Name == "mast") mast.Shrouds = InTheGame;
                return mast;
            }
        }

        private static bool Lacks(MastSpec mast, bool inTheGame = true, params SparSpec[] others) =>
            ShroudEdits.Lacks(Make.Layout(others.Concat(new[] { mast }).ToArray()), mast, new Shrouded { InTheGame = inTheGame }, Deck);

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
    }
}
