using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    public class WinchKindTests
    {
        private static readonly Catalog Game = new Catalog();

        private static void Near(Vector3 expected, Vector3 actual) => Assert.AreEqual(0f, (expected - actual).magnitude, 0.002f, $"{expected} but {actual}");

        private static MastSpec Railed(params SailSpec[] sails)
        {
            MastSpec mast = Make.Mast("m", 2f, sails);
            mast.Template = new MastRef { Name = "railed" };
            mast.KeepFittings = true;
            return mast;
        }

        private static WinchSpec Model(WinchKind kind, Line line, ShipLayout layout, params WinchSpec[] hers) =>
            WinchKinds.Model(kind, line, layout, Game, l => hers.Where(w => w.From == l));

        [Test]
        public void MeshesTellThemApart()
        {
            Assert.AreEqual(WinchKind.Winch, WinchKinds.Of(new[] { "paint_att_Winch_M_reef", "paint_att_Coiled_Rope" }));
            Assert.AreEqual(WinchKind.Winch, WinchKinds.Of(new[] { "rope_winch_angle" }));
            Assert.AreEqual(WinchKind.Loops, WinchKinds.Of(new[] { "paint_att_Coiled_Rope" }));
            Assert.AreEqual(WinchKind.Loops, WinchKinds.Of(new[] { "coiled rope visual.005" }));
            Assert.AreEqual(WinchKind.Loops, WinchKinds.Of(new[] { "PEG_winch_glow_main_course_left", "paint_att_Coiled_Rope" }));
            Assert.AreEqual(WinchKind.Winch, WinchKinds.Of(new string[0]));
        }

        [Test]
        public void ThereIsAChoiceIfAMastCanHaveAFifeRail()
        {
            Assert.IsTrue(WinchKinds.IsChoice(Make.Layout(Make.Mast("plain", 0f), Railed()), Game));
            Assert.IsFalse(WinchKinds.IsChoice(Make.Layout(Make.Mast("plain", 0f)), Game));
        }

        [Test]
        public void OneOfHerOwnIsCopiedBeforeAnotherShips()
        {
            ShipLayout layout = Make.Layout(Railed());
            var reef = new WinchSpec { From = Line.Halyard, Mast = new MastRef { Name = "mast" } };
            var middle = new WinchSpec { From = Line.Middle, Mast = new MastRef { Name = "mast" } };
            Assert.AreSame(reef, Model(WinchKind.Winch, Line.Halyard, layout, middle, reef));
            Assert.AreSame(middle, Model(WinchKind.Winch, Line.Port, layout, reef, middle));
            Assert.AreEqual(50, Model(WinchKind.Winch, Line.Halyard, layout, middle).Mast.Ship); // a sheet's looks different
            Assert.IsTrue(RailEdits.IsForRails(Game, Model(WinchKind.Loops, Line.Port, layout, reef, middle)));
        }

        [Test]
        public void ChangedOnTheRailAndBack()
        {
            MastSpec mast = Railed();
            ShipLayout layout = Make.Layout(mast);
            WinchSpec loops = RailFrame.Of(mast, Game.Mast(mast.Template)).Winch(Make.Winch(), 0.5f, true);
            WinchSpec ordinary = new WinchSpec { Mast = new MastRef { Name = "mast" }, From = Line.Halyard };
            WinchSpec winch = WinchKinds.Changed(layout, Game, loops, ordinary);
            Assert.AreEqual(WinchKind.Winch, Game.KindOf(winch));
            Near(new Vector3(0.5f, 3.05f + Game.Depth(ordinary), 2.5f), winch.Position); // its foot on the bar
            Assert.AreSame(mast, RailEdits.Under(layout, Game, winch.Position));
            WinchSpec back = WinchKinds.Changed(layout, Game, winch, loops);
            Assert.IsTrue(RailEdits.IsForRails(Game, back));
            Near(loops.Position, back.Position);
        }

        [Test]
        public void ChangedOnAMastItStaysThere()
        {
            MastSpec mast = Railed();
            ShipLayout layout = Make.Layout(mast);
            var ordinary = new WinchSpec { Mast = new MastRef { Name = "mast" }, From = Line.Halyard };
            WinchSpec winch = WinchSeat.On(mast, Game, ordinary, 90f, 4f);
            WinchSpec loops = WinchKinds.Changed(layout, Game, winch, new WinchSpec { Mast = new MastRef { Name = "railed" }, From = Line.Halyard });
            Assert.AreEqual(WinchKind.Loops, Game.KindOf(loops));
            Near(winch.Position, loops.Position);
        }

        [Test]
        public void BothSheetsBecomeTheSameKind()
        {
            MastSpec mast = Railed(Make.Sail(Catalog.Square, 5f, Line.Port, Line.Starboard));
            SailSpec sail = mast.Sails[0];
            ShipLayout layout = Make.Layout(mast);
            sail.Port = new WinchSpec { Mast = new MastRef { Name = "mast" }, From = Line.Port, Position = new Vector3(-2f, 1f, -3f), Angles = LayoutEdits.Facing(Vector3.up) };
            sail.Starboard = sail.Port.Mirror();
            var loops = new WinchSpec { Mast = new MastRef { Name = "railed" }, From = Line.Halyard };
            WinchSpots.Put(sail, Line.Port, WinchKinds.Changed(layout, Game, sail.Port, loops), true, layout, Game);
            Assert.AreEqual(WinchKind.Loops, Game.KindOf(sail.Port));
            Assert.AreEqual(WinchKind.Loops, Game.KindOf(sail.Starboard));
            Near(new Vector3(2f, 1f, -3f), sail.Starboard.Position);
        }
    }
}
