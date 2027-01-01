using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class PulleyTests
    {
        private static readonly Catalog Game = new Catalog();

        private static SailSpec Gaff(PointSpec pulley) => new SailSpec { Prefab = Catalog.Gaff, Height = 8f, SheetPoint = pulley };

        private static PointSpec On(Vector3 outward, float x, float y, float z) => new PointSpec(new Vector3(x, y, z)) { Angles = LayoutEdits.Facing(outward), Placed = true };

        private static void Near(Vector3 wanted, Vector3 got) => Assert.Less((wanted - got).magnitude, 0.001f, $"{wanted} but {got}");

        private static void Move(ShipLayout layout, MastSpec mast, float z) =>
            LayoutEdits.Place(layout, mast, Game, new Vector3(0f, 1f, z), Vector3.zero, 0f, 1f, new Hull());

        [Test]
        public void ItIsSavedAndOldMovesStillLoad()
        {
            ShipLayout back = ShipLayout.FromJson(Make.Layout(Make.Mast("a", 0f, Gaff(On(Vector3.up, 0.5f, 1.17f, -4f)))).ToJson());
            PointSpec pulley = back.Masts[0].Sails[0].SheetPoint;
            Assert.IsTrue(pulley.Placed);
            Near(new Vector3(0.5f, 1.17f, -4f), pulley.At);
            Near(Vector3.up, PulleySpots.Outward(pulley));
            Assert.IsEmpty(WinchMoves.FromJson("{\"Version\":1,\"Moved\":[]}").Pulleys);
        }

        [Test]
        public void MovesOfPulleysAreSaved()
        {
            var moves = new WinchMoves();
            moves.Pulleys.Add(new PulleyMove { Mast = new MastRef { Ship = 50, Slot = 3, Name = "mast" }, Index = 1, To = On(Vector3.up, 1f, 2f, 3f) });
            PulleyMove back = WinchMoves.FromJson(moves.ToJson()).Pulleys[0];
            Assert.AreEqual("mast", back.Mast.Name);
            Assert.AreEqual(1, back.Index);
            Near(new Vector3(1f, 2f, 3f), back.To.At);
            Assert.IsTrue(back.To.Placed);
        }

        [Test]
        public void ItStandsOnWhatIsPointedAt()
        {
            foreach (Vector3 normal in new[] { Vector3.up, Vector3.left })
            {
                var at = new Vector3(1f, 1f, -3f);
                PointSpec pulley = PulleySpots.Pick(Make.Layout(), Game, at + normal * 3f, -normal, at, normal, null, true);
                Near(at + normal * PulleySpots.Height, pulley.At);
                Near(normal, PulleySpots.Outward(pulley));
                Assert.IsTrue(pulley.Placed);
            }
            Assert.AreEqual(0f, PulleySpots.Pick(Make.Layout(), Game, new Vector3(0.1f, 4f, -3f), Vector3.down, new Vector3(0.1f, 1f, -3f), Vector3.up, null, true).At.x, 0.001f);
        }

        [Test]
        public void TheOtherSideIsOpposite()
        {
            PointSpec wall = PulleySpots.Mirror(On(Vector3.left, 1.5f, 2f, -3f));
            Near(new Vector3(-1.5f, 2f, -3f), wall.At);
            Near(Vector3.right, PulleySpots.Outward(wall));
        }

        [Test]
        public void ItFollowsItsMastAlongTheDeck()
        {
            SailSpec sail = Gaff(new PointSpec(new Vector3(0.5f, 1.17f, -4f))); // the builders' own
            MastSpec mast = Make.Mast("a", 0f, sail);
            ShipLayout layout = Make.Layout(mast);
            foreach (float z in new[] { 1f, 2f, 3f }) // a drag
                Move(layout, mast, z);
            Near(new Vector3(0.5f, 1.17f, -1f), sail.SheetPoint.At);
            Assert.IsTrue(sail.SheetPoint.Placed, "the block of the stock rig isn't there");
            Near(Vector3.up, PulleySpots.Outward(sail.SheetPoint));
        }

        [Test]
        public void OneOnARailComesDownToTheDeck()
        {
            SailSpec sail = Gaff(new PointSpec(new Vector3(0f, 2f, -4f)));
            MastSpec mast = Make.Mast("a", 0f, sail);
            Move(Make.Layout(mast), mast, 2f);
            Near(new Vector3(0f, 1f + PulleySpots.Height, -2f), sail.SheetPoint.At);
        }

        [Test]
        public void ItDoesNotGoOffTheShip()
        {
            SailSpec sail = Gaff(On(Vector3.up, 0f, 3.67f, -9.5f));
            MastSpec mast = Make.Mast("a", -4f, sail);
            Move(Make.Layout(mast), mast, -5f);
            Near(new Vector3(0f, 3.67f, -9.5f), sail.SheetPoint.At);
        }

        [Test]
        public void OneThatWasPutOnAWallStays()
        {
            SailSpec sail = Gaff(On(Vector3.left, 1.8f, 2f, -4f));
            MastSpec mast = Make.Mast("a", 0f, sail);
            Move(Make.Layout(mast), mast, 2f);
            Near(new Vector3(1.8f, 2f, -4f), sail.SheetPoint.At);
        }

        [Test]
        public void OneOnAnotherMastGoesWithThatMast()
        {
            SailSpec sail = Gaff(On(Vector3.forward, 0f, 2.5f, -3.7f));
            MastSpec main = Make.Mast("a", 0f, sail), mizzen = Make.Mast("b", -4f);
            ShipLayout layout = Make.Layout(main, mizzen);
            Move(layout, main, 2f);
            Near(new Vector3(0f, 2.5f, -3.7f), sail.SheetPoint.At);
            layout = Make.Layout(main, mizzen); // another drag
            Move(layout, mizzen, -5f);
            Near(new Vector3(0f, 2.5f, -4.7f), sail.SheetPoint.At);
            Near(Vector3.forward, PulleySpots.Outward(sail.SheetPoint));
        }

        [Test]
        public void OneInMidAirIsPointedOutAndCanBeTakenOff()
        {
            MastSpec mast = Make.Mast("a", 0f, Gaff(On(Vector3.up, 0f, 5f, -3f)));
            ShipLayout layout = Make.Layout(mast);
            Problem problem = LayoutRules.Check(layout, Game, new Hull()).Single(p => p.Kind == Fault.PulleyInMidAir);
            Assert.IsFalse(problem.Error);
            Fix fix = LayoutFixes.For(problem, layout, Game, new Hull(), new List<Vector3>());
            Assert.IsNull(fix.Layout.Masts[0].Sails[0].SheetPoint);
            mast.Sails[0].SheetPoint = On(Vector3.up, 0f, 1.17f, -3f);
            Assert.IsFalse(LayoutRules.Check(layout, Game, new Hull()).Any(p => p.Kind == Fault.PulleyInMidAir));
        }
    }
}
