using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class BowspritTests
    {
        private static readonly Catalog Game = new Catalog();

        private static string[] Errors(ShipLayout layout, IHull hull) => LayoutRules.Check(layout, Game, hull).Where(p => p.Error).Select(p => p.Text).ToArray();

        [Test]
        public void OneThatWasNotedTwiceIsKeptOnce()
        {
            SpritSpec bare = Make.Bowsprit(), used = Make.Bowsprit(Make.Sail(Catalog.Square, 3f)), other = Make.Bowsprit();
            other.Template = new MastRef { Name = "bowsprit", Slot = 5 };
            ShipLayout layout = Make.Layout(bare, used, other);
            LayoutUpgrade.DropDoubles(layout);
            CollectionAssert.AreEqual(new[] { used, other }, layout.Bowsprits);
        }

        [Test]
        public void ItsSailGetsTheWinchesItsBuildersGaveIt()
        {
            SpritSpec sprit = Make.Bowsprit();
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f), sprit);
            SailSpec sail = LayoutEdits.AddSail(layout, sprit, Catalog.Square, 0, Game);
            Assert.AreEqual(4f, sail.Height, 1e-4f);
            Assert.AreEqual(0, WinchPlacer.PlaceRest(layout, Game, new Hull()));
            Assert.AreEqual(8f, sail.Halyard.Position.z, 1e-4f);
            Assert.AreEqual(-1f, sail.Port.Position.x, 1e-4f);
            Assert.AreEqual(1f, sail.Starboard.Position.x, 1e-4f);
            Assert.IsEmpty(Errors(layout, new Hull()));
        }

        [Test]
        public void WhenThoseAreTakenTheNearestMastHasTheHalyard()
        {
            SpritSpec sprit = Make.Bowsprit(Make.Sail(Catalog.Square, 4f));
            SailSpec gaff = Make.Gaff();
            gaff.Halyard.Position = new Vector3(0f, 1.1f, 8f);
            gaff.Middle.Position = new Vector3(-1f, 1.1f, 8f);
            ShipLayout layout = Make.Layout(Make.Mast("aft", -4f, gaff), Make.Mast("fore", 4f), sprit);
            Assert.AreEqual(0, WinchPlacer.PlaceRest(layout, Game, new Hull()));
            Assert.AreEqual(4f, sprit.Sails[0].Halyard.Position.z, 0.5f);
            Assert.AreEqual(-sprit.Sails[0].Port.Position.x, sprit.Sails[0].Starboard.Position.x, 1e-4f);
        }

        [Test]
        public void OnlySquaresHangThere()
        {
            string[] errors = Errors(Make.Layout(Make.Bowsprit(Make.Gaff(4f))), null);
            Assert.IsTrue(errors.Any(e => e.Contains("only takes squares")));
        }

        [Test]
        public void OneThatIsTakenOffMustNotHaveASail()
        {
            var hull = new Hull { Fitted = false };
            Assert.IsEmpty(Errors(Make.Layout(Make.Bowsprit()), hull));
            Assert.IsTrue(Errors(Make.Layout(Make.Bowsprit(Make.Sail(Catalog.Square, 4f))), hull).Any(e => e.Contains("isn't fitted")));
        }

        [Test]
        public void SurvivesBeingSaved()
        {
            ShipLayout back = ShipLayout.FromJson(Make.Layout(Make.Bowsprit(Make.Sail(Catalog.Square, 3f))).ToJson());
            Assert.AreEqual(3f, back.Bowsprits.Single().Sails.Single().Height);
            Assert.AreEqual(new Vector3(0f, 3f, 12f), back.Bowsprits[0].At);
        }
    }
}
