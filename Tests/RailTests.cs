using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    public class RailTests
    {
        private const float Length = 20f, Radius = 0.2f;
        private static readonly Catalog Game = new Catalog();

        /// <summary>1.6 m across the ship, half a metre before the mast, with its bar 2 m above the mast's foot and two winches on it.</summary>
        internal static RailInfo Rail() => new RailInfo
        {
            Bar = new Bounds(new Vector3(0f, 2f, 0.5f), new Vector3(1.6f, 0.1f, 0.2f)), Low = 1.1f,
            Places = new List<WinchSpec> { Place(0, 0.5f), Place(1, 0.1f) }
        };

        private static WinchSpec Place(int index, float x) => new WinchSpec
            { Mast = new MastRef { Name = "railed" }, From = Line.Halyard, Index = index, Position = new Vector3(x, 2.1f, 0.5f), Angles = LayoutEdits.Facing(Vector3.up) };

        private static MastSpec Mast(bool kept = false)
        {
            MastSpec mast = Make.Mast("m", 2f, Make.Gaff());
            mast.Template = new MastRef { Name = "railed" };
            mast.KeepFittings = kept;
            return mast;
        }

        private static void Near(Vector3 expected, Vector3 actual) => Assert.AreEqual(0f, (expected - actual).magnitude, 0.002f, $"{expected} but {actual}");

        private static DeckGear.Piece Piece(float x, float y, float up, float wide, float broad, float high, string name = "mast") => new DeckGear.Piece
            { Box = new Bounds(new Vector3(x, y, up - Length), new Vector3(wide, broad, high)), Name = name };

        private static int[] Found(Vector3 winch, params DeckGear.Piece[] pieces) =>
            RailFinder.Find(pieces, new[] { winch }, Length, Radius, out _).OrderBy(i => i).ToArray();

        private static readonly DeckGear.Piece Pole = Piece(0f, 0f, 10f, 0.4f, 0.4f, 20f), Bar = Piece(0.5f, 0f, 3.5f, 0.15f, 1.6f, 0.1f);

        [Test]
        public void ABarWithWinchesOnItIsARailWithItsPostsAndBrackets()
        {
            var pieces = new[] { Pole, Bar, Piece(0.5f, 0.6f, 3f, 0.15f, 0.15f, 0.9f), Piece(0.3f, 0.2f, 3.4f, 0.4f, 0.05f, 0.3f), Piece(0.25f, 0f, 2.7f, 0.02f, 0.02f, 0.02f) };
            Assert.AreEqual(new[] { 1, 2, 3 }, Found(new Vector3(0.5f, 0.3f, 3.6f - Length), pieces)); // not the bolt beside the mast
            Assert.IsEmpty(Found(new Vector3(3f, 0f, 3.6f - Length), pieces)); // some timber that only looks like one
        }

        [Test]
        public void ANamedOneNeedsNoWinches() => Assert.AreEqual(new[] { 1 }, Found(Vector3.zero, Pole, Piece(0.5f, 0f, 3.5f, 0.4f, 1.4f, 0.96f, "foremast fife")));

        [Test]
        public void AMastKeepsItsOwnUntilItIsTakenOff()
        {
            MastInfo stock = Game.Mast(Mast().Template);
            Assert.IsNull(RailSpec.On(Mast(), stock));
            Assert.AreEqual(2f, RailSpec.On(Mast(true), stock).Up, 0.001f);
            MastSpec mast = Mast(true);
            RailEdits.Set(Make.Layout(mast), mast, Game, null);
            Assert.IsNull(RailSpec.On(mast, stock));
            Assert.IsNull(RailSpec.On(Make.Mast("plain", 0f), Game.Mast(new MastRef { Name = "mast" })));
        }

        [Test]
        public void ItStandsOnTheDeck()
        {
            MastSpec mast = Mast();
            mast.Foot = new Vector3(0f, -1f, 2f);
            Assert.AreEqual(2.9f, RailSpec.For(mast, Rail(), 1f).Up, 0.001f); // posts of 0.9 m
            RailInfo held = Rail();
            held.Low = 1.7f;
            Assert.AreEqual(2.9f, RailSpec.For(mast, held, 1f).Up, 0.001f); // at hand height
        }

        [Test]
        public void WinchesGoWithTheRail()
        {
            MastSpec mast = Mast(true);
            mast.Turn = 90f; // the rail is to starboard
            ShipLayout layout = Make.Layout(mast);
            RailFrame rail = RailFrame.Of(mast, Game.Mast(mast.Template));
            WinchSpec winch = mast.Sails[0].Halyard = rail.Winch(Make.Winch(), 0.5f, true);
            Near(new Vector3(0.5f, 3.1f, 1.5f), winch.Position);
            Vector3 deck = mast.Sails[0].Middle.Position;
            RailEdits.Set(layout, mast, Game, new RailSpec { Up = 2.5f, Out = 0.3f });
            Near(new Vector3(0.3f, 3.6f, 1.5f), winch.Position);
            Near(Vector3.up, StayMath.Turned(winch.Angles, Vector3.forward));
            Near(deck, mast.Sails[0].Middle.Position);

            LayoutEdits.Place(layout, mast, Game, new Vector3(0f, 1f, 0f), new Vector3(10f, 0f, 5f), 180f, 1.5f);
            Assert.IsFalse(mast.KeepFittings);
            Assert.AreEqual(3.75f, mast.Rail.Up, 0.001f);
            Assert.AreEqual(0.45f, mast.Rail.Out, 0.001f);
            RailFrame now = RailFrame.Of(mast, Game.Mast(mast.Template));
            Assert.IsTrue(now.Holds(winch.Position));
            Assert.AreEqual(0.75f, now.Along(winch.Position), 0.01f);
            Near(StayMath.Turned(mast.Lean, Vector3.up), StayMath.Turned(winch.Angles, Vector3.forward));
        }

        [Test]
        public void ThereAndBackIsTheSame()
        {
            MastSpec mast = Mast(true);
            mast.Lean = new Vector3(7f, 0f, -4f);
            mast.Turn = 35f;
            mast.Scale = 1.2f;
            RailFrame rail = RailFrame.Of(mast, Game.Mast(mast.Template));
            var at = new Vector3(0.3f, 2.1f, 0.6f);
            Near(at, rail.FromShip(rail.ToShip(at)));
            foreach (Vector3 angles in new[] { new Vector3(-90f, 180f, 30f), new Vector3(20f, 70f, -50f) })
            {
                Vector3 back = rail.AnglesFromShip(rail.AnglesToShip(angles));
                Near(StayMath.Turned(angles, Vector3.forward), StayMath.Turned(back, Vector3.forward));
                Near(StayMath.Turned(angles, Vector3.right), StayMath.Turned(back, Vector3.right));
            }
        }

        [Test]
        public void TakenOffItLeavesItsLinesBare()
        {
            MastSpec mast = Mast(true);
            mast.Sails[0].Halyard = RailFrame.Of(mast, Game.Mast(mast.Template)).Winch(Make.Winch(), 0f, true);
            ShipLayout layout = Make.Layout(mast);
            KeyValuePair<Need, WinchSpec> bare = RailEdits.Set(layout, mast, Game, null).Single();
            Assert.AreEqual(Line.Halyard, bare.Key.Line);
            Assert.IsNull(mast.Sails[0].Halyard);
            Assert.IsNotNull(mast.Sails[0].Middle);
            WinchSpec back = RailEdits.BackToMast(layout, mast, Game.Mast(mast.Template), Make.Winch(), bare.Value.Position);
            Near(new Vector3(0f, 3.1f, 2.23f), back.Position); // before the mast, as the rail was
            Assert.AreSame(mast, WinchSpots.MastUnder(layout, Game, back));
        }

        private static WinchSpec Click(ShipLayout layout, Vector3 at, bool own, WinchSpec model = null)
        {
            var from = new Vector3(at.x, 8f, 9f);
            return WinchSpots.Pick(layout, Game, from, (at - from).normalized, new Vector3(at.x, 1f, 1f), Vector3.up, new WinchSpec[0], model ?? Make.Winch(), Line.Halyard, new WinchSpec[0], true, own);
        }

        [Test]
        public void AClickOnItTakesTheRailsOwnKindOfWinch()
        {
            MastSpec mast = Mast(true);
            mast.Sails.Clear();
            ShipLayout layout = Make.Layout(mast);
            WinchSpec winch = Click(layout, new Vector3(0.45f, 3.05f, 2.5f), true);
            Assert.IsTrue(RailEdits.IsForRails(Game, winch));
            Near(new Vector3(0.5f, 3.1f, 2.5f), winch.Position); // where her builders had one
            Near(new Vector3(-0.5f, 3.1f, 2.5f), Click(layout, new Vector3(-0.45f, 3.05f, 2.5f), true).Position); // and opposite
            Assert.IsFalse(RailEdits.IsForRails(Game, Click(layout, new Vector3(0.45f, 3.05f, 2.5f), false))); // the hammer moves the one there is
            mast.Rail = new RailSpec { Off = true };
            Assert.IsFalse(RailEdits.IsForRails(Game, Click(layout, new Vector3(0.45f, 3.05f, 2.5f), true)));
        }

        [Test]
        public void TheRulesTakeItForSomethingToStandOn()
        {
            MastSpec mast = Mast();
            WinchSpec winch = mast.Sails[0].Halyard = new WinchSpec { Mast = mast.Template, Position = new Vector3(0.7f, 5f, 2.5f), Angles = LayoutEdits.Facing(Vector3.up) };
            MastInfo stock = Game.Mast(mast.Template);
            Assert.IsFalse(LayoutEdits.IsOn(mast, stock, winch.Position));
            mast.Rail = new RailSpec { Up = 3.9f, Out = 0.5f };
            Assert.IsTrue(LayoutEdits.IsOn(mast, stock, winch.Position));
            Assert.IsNull(WinchSpots.MastUnder(Make.Layout(mast), Game, winch));
            Assert.AreSame(mast, RailEdits.Under(Make.Layout(mast), Game, winch.Position));
        }

        [Test]
        public void ASheetsPartnerIsOfTheRailsKindOnlyOnTheRail()
        {
            MastSpec mast = Mast(true);
            ShipLayout layout = Make.Layout(mast);
            RailFrame rail = RailFrame.Of(mast, Game.Mast(mast.Template));
            SailSpec sail = Make.Sail(Catalog.Square, 5f, Line.Port, Line.Starboard);
            WinchSpec was = sail.Port;
            WinchSpots.Put(sail, Line.Starboard, rail.Winch(was, 0.5f, true), true, layout, Game);
            Assert.IsTrue(RailEdits.IsForRails(Game, sail.Port));
            Near(new Vector3(-0.5f, 3.1f, 2.5f), sail.Port.Position);
            WinchSpots.Put(sail, Line.Starboard, was.At(new Vector3(2f, 1f, 0f), Vector3.zero), true, layout, Game);
            Assert.IsFalse(RailEdits.IsForRails(Game, sail.Port));
            Assert.AreEqual(-2f, sail.Port.Position.x, 0.001f);
        }

        [Test]
        public void ItIsSavedAndOlderShipsHaveNone()
        {
            MastSpec mast = Mast();
            ShipLayout layout = Make.Layout(mast);
            Assert.IsNull(ShipLayout.FromJson(layout.ToJson()).Masts[0].Rail);
            mast.Rail = new RailSpec { Up = 2.3f, Out = 0.4f };
            RailSpec back = ShipLayout.FromJson(layout.ToJson()).Masts[0].Rail;
            Assert.AreEqual(2.3f, back.Up, 0.001f);
            Assert.AreEqual(0.4f, back.Out, 0.001f);
        }
    }
}
