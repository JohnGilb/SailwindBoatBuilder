using System.Linq;
using NUnit.Framework;
using ShipBuilder;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class FixTests
    {
        private static readonly Catalog Game = new Catalog();

        /// <summary>Cures the first problem of this kind, and checks that it is gone.</summary>
        private static Fix Cure(ShipLayout layout, Fault kind)
        {
            string before = layout.ToJson();
            Problem problem = LayoutRules.Check(layout, Game, new Hull()).FirstOrDefault(p => p.Kind == kind);
            Assert.IsNotNull(problem, "there should be something to cure");
            Fix fix = LayoutFixes.For(problem, layout, Game, new Hull(), new[] { new Vector3(0f, 3f, 11f) });
            Assert.AreEqual(before, layout.ToJson(), "the Captain's own layout must stay as it is");
            if (fix != null)
                Assert.IsFalse(LayoutRules.Check(fix.Layout, Game, new Hull()).Any(p => p.Kind == kind), fix.Label);
            return fix;
        }

        private static ShipLayout Rig(params SailSpec[] sails)
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f, sails));
            foreach (SailSpec sail in sails)
                sail.Halyard = sail.Middle = sail.Port = sail.Starboard = null;
            WinchPlacer.PlaceRest(layout, Game, new Hull());
            return layout;
        }

        [Test]
        public void MissingWinchIsPlaced()
        {
            ShipLayout layout = Rig(Make.Gaff());
            layout.Masts[0].Sails[0].Middle = null;
            Assert.AreEqual("Place it", Cure(layout, Fault.NoWinch).Label);
        }

        [Test]
        public void OnlyTheLineThatWasClickedGetsItsWinch()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f, Make.Sail(Catalog.Gaff, 9f)));
            Problem halyard = LayoutRules.Check(layout, Game, new Hull()).First(p => p.Kind == Fault.NoWinch);
            Fix fix = LayoutFixes.For(halyard, layout, Game, new Hull(), new Vector3[0]);
            Assert.AreEqual(1, LayoutEdits.Winches(fix.Layout).Count());
        }

        [Test]
        public void WinchInMidAirIsMoved()
        {
            ShipLayout layout = Rig(Make.Gaff());
            layout.Masts[0].Sails[0].Middle.Position = new Vector3(0f, 9f, -6f);
            Assert.AreEqual("Move it", Cure(layout, Fault.WinchInMidAir).Label);
        }

        [Test]
        public void SheetsMoveAsAPair()
        {
            ShipLayout layout = Rig(Make.Sail(Catalog.Square, 9f));
            SailSpec square = layout.Masts[0].Sails[0];
            square.Port.Position = new Vector3(-6f, 2f, 0f);
            square.Starboard.Position = new Vector3(6f, 2f, 0f);
            Problem problem = LayoutRules.Check(layout, Game, new Hull()).First(p => p.Kind == Fault.WinchInMidAir);
            SailSpec cured = LayoutFixes.For(problem, layout, Game, new Hull(), new Vector3[0]).Layout.Masts[0].Sails[0];
            Near(cured.Port.Mirror().Position, cured.Starboard.Position);
            Assert.Less(cured.Starboard.Position.x, 2.1f);
        }

        [Test]
        public void TwoWinchesInOnePlaceArePulledApart()
        {
            ShipLayout layout = Rig(Make.Gaff(), Make.Sail(Catalog.Square, 4f));
            layout.Masts[0].Sails[1].Halyard.Position = layout.Masts[0].Sails[0].Halyard.Position;
            Assert.AreEqual("Move it", Cure(layout, Fault.WinchesInOnePlace).Label);
        }

        [Test]
        public void SpareWinchComesOff()
        {
            ShipLayout layout = Rig(Make.Sail(Catalog.Square, 9f), Make.Sail(Catalog.Square, 4f));
            layout.Masts[0].Sails[0].Port = Make.Winch(); // upper squares have no sheets
            Assert.AreEqual("Take it off", Cure(layout, Fault.SpareWinch).Label);
        }

        [Test]
        public void MastInTheAirIsSetOnTheDeckWithItsWinches()
        {
            ShipLayout layout = Rig(Make.Gaff());
            LayoutEdits.Place(layout, layout.Masts[0], Game, new Vector3(0f, 3f, 0f), Vector3.zero, 0f, 1f);
            Fix fix = Cure(layout, Fault.MastOffDeck);
            Assert.AreEqual(1f, fix.Layout.Masts[0].Foot.y, 0.001f);
        }

        [Test]
        public void MastBesideTheShipIsAChoice()
        {
            ShipLayout layout = Rig();
            layout.Masts[0].Foot = new Vector3(5f, 1f, 0f);
            Assert.IsNull(Cure(layout, Fault.MastOffDeck));
        }

        [Test]
        public void StayInMidAirIsSnappedToTheHull()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Make.Stay(mast);
            stay.From = Anchor.Hull(new Vector3(0f, 3f, 15.5f));
            ShipLayout layout = Make.Layout(mast, stay);
            Near(new Vector3(0f, 3f, 11f), Cure(layout, Fault.StayInMidAir).Layout.Stays[0].From.At);
        }

        [Test]
        public void SailsAreLoweredOrShrunk()
        {
            Assert.AreEqual(10f, Cure(Rig(Make.Gaff(11f)), Fault.SailTooHigh).Layout.Masts[0].Sails[0].Height, 0.001f);
            SailSpec small = Cure(Rig(Make.Gaff(2f)), Fault.SailTooTall).Layout.Masts[0].Sails[0];
            Assert.AreEqual(2f, small.Height, 0.001f);
            Assert.AreEqual(0.8f, small.ScaleY, 0.001f); // down to the foot, 2 m below the band
        }

        [Test]
        public void OverlappingSailsAreParted()
        {
            Fix fix = Cure(Rig(Make.Sail(Catalog.Square, 10f), Make.Sail(Catalog.Square, 8f)), Fault.SailsOverlap);
            Assert.AreEqual("Lower the lower one", fix.Label);
            Assert.AreEqual(6.95f, fix.Layout.Masts[0].Sails[1].Height, 0.001f);
        }

        [Test]
        public void LowerSailShrinksWhereThereIsNoRoomBelow()
        {
            Fix fix = Cure(Rig(Make.Sail(Catalog.Square, 3.5f), Make.Sail(Catalog.Square, 2f)), Fault.SailsOverlap);
            Assert.AreEqual("Shrink the lower one", fix.Label);
        }

        [Test]
        public void SecondOfTwoWithTheSameNameIsRenamed()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f), Make.Mast("m", 4f));
            Fix fix = Cure(layout, Fault.Name);
            Assert.AreEqual("m", fix.Layout.Masts[0].Name);
            Assert.AreEqual("m 2", fix.Layout.Masts[1].Name);
        }

        private static void Near(Vector3 expected, Vector3 actual) => LayoutEditsTests.AssertNear(expected, actual);
    }
}
