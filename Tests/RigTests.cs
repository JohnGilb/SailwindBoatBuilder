using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ShipBuilder;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    internal class Catalog : IRigCatalog
    {
        public const int Gaff = 1, Square = 2, Jib = 3;

        public SailInfo Sail(int prefab)
        {
            switch (prefab)
            {
                case Gaff: return new SailInfo { Name = "gaff", Price = 300f, Halyard = true, Middle = true, Pulley = true, Gaff = true, Height = 5f };
                case Square: return new SailInfo { Name = "square", Price = 200f, Halyard = true, Port = true, Starboard = true, Square = true, Low = true, Height = 3f };
                case Jib: return new SailInfo { Name = "jib", Halyard = true, Port = true, Starboard = true, Staysail = true, Height = 6f };
                default: return null;
            }
        }

        /// <summary>How much thinner a mast is for every metre up.</summary>
        public float Taper;

        public float Timber(MastRef template, float degrees, float up) => (Mast(template)?.Radius ?? 0.1f) - Taper * up;

        public float Depth(WinchSpec winch) => 0.08f;

        /// <summary>The railed mast's are loops of rope.</summary>
        public WinchKind KindOf(WinchSpec winch) => winch?.Mast?.Name == "railed" ? WinchKind.Loops : WinchKind.Winch;

        public WinchSpec Elsewhere(WinchKind kind, Line line) => new WinchSpec { Mast = new MastRef { Ship = 50, Name = kind == WinchKind.Loops ? "railed" : "brig" }, From = line };

        public virtual bool HasNest(MastRef template, IEnumerable<MastRef> all) => false;

        public virtual Joint JointOf(MastRef upper, MastRef lower = null) => null;

        public MastInfo Mast(MastRef template) =>
            template?.Name == "bowsprit" ? new MastInfo { Length = 5f, Band = 4f, Below = 0f, Radius = 0.1f } :
            template?.Name == "railed" ? new MastInfo { Name = "railed mast", Length = 12f, Band = 10f, Below = 1f, Radius = 0.15f, Price = 1000f, Labour = 200f, Rail = RailTests.Rail() } :
            template?.Name == "mast" ? new MastInfo { Name = "main mast", Length = 12f, Band = 10f, Below = 1f, Radius = 0.15f, Price = 1000f, Labour = 200f } : null;
    }

    internal static class Make
    {
        private static float next;

        public static MastSpec Mast(string name, float z, params SailSpec[] sails) =>
            new MastSpec { Name = name, Template = new MastRef { Name = "mast" }, Foot = new Vector3(0f, 1f, z), Sails = sails.ToList() };

        /// <summary>From 11 m up a mast at z = 0 to the stem.</summary>
        public static StaySpec Stay(MastSpec mast, params SailSpec[] sails) => new StaySpec
        {
            Name = "stay", From = Anchor.Hull(new Vector3(0f, 3f, 8f)), To = Anchor.OnMast(mast, new Vector3(0f, 11f, 0f)), Sails = sails.ToList()
        };

        public static SpritSpec Bowsprit(params SailSpec[] sails) => new SpritSpec
            { Name = "bowsprit", Template = new MastRef { Name = "bowsprit" }, At = new Vector3(0f, 3f, 12f), Sails = sails.ToList() };

        public static WinchSpec Winch() => new WinchSpec { Position = new Vector3(next += 1f, 0f, 0f) };

        public static SailSpec Sail(int prefab, float height, params Line[] winches) => new SailSpec
        {
            Prefab = prefab, Height = height,
            Halyard = winches.Contains(Line.Halyard) ? Winch() : null, Middle = winches.Contains(Line.Middle) ? Winch() : null,
            Port = winches.Contains(Line.Port) ? Winch() : null, Starboard = winches.Contains(Line.Starboard) ? Winch() : null
        };

        public static SailSpec Gaff(float height = 9f) => Sail(Catalog.Gaff, height, Line.Halyard, Line.Middle);
        public static SailSpec Jib(float height = 11f) => Sail(Catalog.Jib, height, Line.Halyard, Line.Port, Line.Starboard);

        public static ShipLayout Layout(params SparSpec[] spars) => new ShipLayout
            { Masts = spars.OfType<MastSpec>().ToList(), Stays = spars.OfType<StaySpec>().ToList(), Bowsprits = spars.OfType<SpritSpec>().ToList() };
    }

    public class WinchNeedsTests
    {
        private static readonly Catalog Game = new Catalog();

        private static string Lines(IEnumerable<Need> needs) => string.Join(" ", needs.Select(n => n.Line.ToString()).ToArray());

        [Test]
        public void EachKindOfSailNeedsItsLines()
        {
            Assert.AreEqual("Halyard Middle", Lines(WinchNeeds.Of(Make.Mast("m", 0f, Make.Gaff()), Game)));
            Assert.AreEqual("Halyard Port Starboard", Lines(WinchNeeds.Of(Make.Mast("m", 0f, Make.Sail(Catalog.Square, 9f)), Game)));
        }

        [Test]
        public void OnlyTheLowestSquareNeedsSheets()
        {
            SailSpec top = Make.Sail(Catalog.Square, 9f), low = Make.Sail(Catalog.Square, 5f);
            List<Need> needs = WinchNeeds.Of(Make.Mast("m", 0f, top, low), Game);
            Assert.AreEqual("Halyard", Lines(needs.Where(n => n.Sail == top)));
            Assert.AreEqual("Halyard Port Starboard", Lines(needs.Where(n => n.Sail == low)));
        }

        [Test]
        public void SquareOverGaffKeepsItsSheets()
        {
            SailSpec square = Make.Sail(Catalog.Square, 9.5f);
            Assert.AreEqual(3, WinchNeeds.Of(Make.Mast("m", 0f, Make.Gaff(5f), square), Game).Count(n => n.Sail == square));
        }

        [Test]
        public void UnknownSailNeedsNothing() => Assert.IsEmpty(WinchNeeds.Of(Make.Mast("m", 0f, Make.Sail(99, 5f)), Game));

        [Test]
        public void NewLowestSquareTakesTheSheetWinches()
        {
            SailSpec old = Make.Sail(Catalog.Square, 9f, Line.Halyard, Line.Port, Line.Starboard), added = Make.Sail(Catalog.Square, 5f, Line.Halyard);
            WinchSpec port = old.Port;
            WinchNeeds.Settle(Make.Mast("m", 0f, old, added), Game);
            Assert.AreSame(port, added.Port);
            Assert.IsNotNull(added.Starboard);
            Assert.IsNull(old.Port);
            Assert.IsNull(old.Starboard);
        }

        [Test]
        public void StayBelongsToTheMastItsUpperEndIsOn()
        {
            MastSpec main = Make.Mast("main", 0f), fore = Make.Mast("fore", 6f);
            StaySpec stay = Make.Stay(main, Make.Sail(Catalog.Jib, 11f)); // ends beyond the foremast, which is nearer its middle
            List<KeyValuePair<SparSpec, List<Need>>> all = WinchNeeds.ByMast(Make.Layout(main, fore, stay), Game);
            Assert.AreEqual(3, all.First(m => m.Key == main).Value.Count);
            Assert.IsEmpty(all.First(m => m.Key == fore).Value);
        }

        [Test]
        public void StayBetweenHullPointsBelongsToTheNearestMast()
        {
            MastSpec main = Make.Mast("main", 0f), fore = Make.Mast("fore", 6f);
            var stay = new StaySpec { Name = "stay", From = Anchor.Hull(new Vector3(0f, 9f, 5f)), To = Anchor.Hull(new Vector3(0f, 3f, 9f)) };
            Assert.AreSame(fore, WinchNeeds.MastOf(Make.Layout(main, fore, stay), stay, Game));
        }
    }

    public class StayTests
    {
        [Test]
        public void UpperEndIsTheHigherOne()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Make.Stay(mast);
            Assert.IsTrue(StayMath.Ends(Make.Layout(mast, stay), stay, out Vector3 upper, out Vector3 lower));
            AssertNear(new Vector3(0f, 12f, 0f), upper);
            AssertNear(new Vector3(0f, 3f, 8f), lower);
        }

        [Test]
        public void StayFollowsItsMast()
        {
            MastSpec mast = Make.Mast("m", 2f);
            StaySpec stay = Make.Stay(mast);
            mast.Scale = 0.5f;
            mast.Lean = new Vector3(90f, 0f, 0f); // flat on its face, towards the bow
            StayMath.Ends(Make.Layout(mast, stay), stay, out Vector3 upper, out Vector3 lower);
            AssertNear(new Vector3(0f, 1f, 7.5f), lower);
        }

        [Test]
        public void LeanTurnsAsTheGameDoes()
        {
            // Unity: z first, then x, then y, each clockwise when looking along the axis from its tip.
            AssertNear(new Vector3(0f, 0f, 1f), StayMath.Turned(new Vector3(90f, 0f, 0f), Vector3.up));
            AssertNear(new Vector3(-1f, 0f, 0f), StayMath.Turned(new Vector3(0f, 0f, 90f), Vector3.up));
            AssertNear(new Vector3(1f, 0f, 0f), StayMath.Turned(new Vector3(0f, 90f, 0f), Vector3.forward));
            AssertNear(new Vector3(1f, 0f, 0f), StayMath.Turned(new Vector3(90f, 90f, 0f), Vector3.up));
            var lean = new Vector3(8f, 33f, -12f);
            AssertNear(new Vector3(1f, 2f, 3f), StayMath.TurnedBack(lean, StayMath.Turned(lean, new Vector3(1f, 2f, 3f))));
        }

        [Test]
        public void PointOnMastComesBack()
        {
            MastSpec mast = Make.Mast("m", 2f);
            mast.Scale = 1.3f;
            mast.Lean = new Vector3(-8f, 0f, 3f);
            var stay = new StaySpec { From = Anchor.OnMast(mast, StayMath.OnMast(mast, new Vector3(0.4f, 9f, 2.5f))), To = Anchor.Hull(Vector3.zero) };
            StayMath.Ends(Make.Layout(mast), stay, out Vector3 upper, out _);
            AssertNear(new Vector3(0.4f, 9f, 2.5f), upper);
        }

        [TestCase(0f, 8f, 8f, true)]
        [TestCase(0f, 8f, 1f, false)] // steep
        [TestCase(0f, 1f, 8f, false)] // flat
        [TestCase(4f, 8f, 8f, false)] // across
        [TestCase(0f, 8f, -8f, true)] // to the stern
        public void WhichStaysCarrySails(float across, float up, float along, bool can) =>
            Assert.AreEqual(can, StayMath.CantCarry(new Vector3(0f, up, 0f), new Vector3(across, 0f, along)) == null);

        // The flattest and the steepest stay of the vanilla ships.
        [TestCase(5.05f, 14.93f)]
        [TestCase(17.05f, 8.35f)]
        public void StockStaysMayCarrySails(float up, float along) =>
            Assert.IsNull(StayMath.CantCarry(new Vector3(0f, up, 0f), new Vector3(0f, 0f, along)));

        private static void AssertNear(Vector3 expected, Vector3 actual) => Assert.Less((expected - actual).magnitude, 0.0005f, $"{expected} / {actual}");
    }

    public class LayoutRulesTests
    {
        private static string[] Errors(params SparSpec[] spars) =>
            LayoutRules.Check(Make.Layout(spars), new Catalog()).Where(p => p.Error).Select(p => p.ToString()).ToArray();

        private static void AssertError(string part, params SparSpec[] spars)
        {
            string[] errors = Errors(spars);
            Assert.AreEqual(1, errors.Length, string.Join("; ", errors));
            StringAssert.Contains(part, errors[0]);
        }

        [Test]
        public void ProperRigIsLegal()
        {
            MastSpec mast = Make.Mast("m", 0f, Make.Gaff());
            Assert.IsEmpty(LayoutRules.Check(Make.Layout(mast, Make.Stay(mast, Make.Jib())), new Catalog()));
        }

        [Test]
        public void EveryLineNeedsAWinch() =>
            AssertError("gaff needs a winch for its sheet", Make.Mast("m", 0f, Make.Sail(Catalog.Gaff, 9f, Line.Halyard)));

        [Test]
        public void SailsBelongWhereTheyBelong()
        {
            AssertError("belongs on a stay", Make.Mast("m", 0f, Make.Jib(9f)));
            MastSpec mast = Make.Mast("m", 0f);
            AssertError("belongs on a mast", mast, Make.Stay(mast, Make.Gaff()));
        }

        [Test]
        public void HeightsAreChecked()
        {
            AssertError("higher than the mast", Make.Mast("m", 0f, Make.Gaff(10.5f)));
            Assert.IsEmpty(Errors(Make.Mast("m", 0f, Make.Gaff(3f)))); // 5 m tall, down to the foot, 2 m below the band
            AssertError("too tall", Make.Mast("m", 0f, Make.Gaff(2.8f)));
            Assert.IsEmpty(Errors(Make.Mast("m", 0f, Make.Sail(Catalog.Square, 2.2f, Line.Halyard, Line.Port, Line.Starboard)))); // may hang low
        }

        [Test]
        public void SailsMayNotOverlapExceptSquareAndGaff()
        {
            AssertError("overlap", Make.Mast("m", 0f, Make.Gaff(9f), Make.Gaff(6f)));
            Assert.IsEmpty(Errors(Make.Mast("m", 0f, Make.Gaff(9f), Make.Sail(Catalog.Square, 9.5f, Line.Halyard, Line.Port, Line.Starboard))));
        }

        [Test]
        public void StayNeedsItsMastAndAnAngle()
        {
            MastSpec mast = Make.Mast("m", 0f), other = Make.Mast("other", 0f);
            AssertError("is gone", other, Make.Stay(mast));
            StaySpec steep = Make.Stay(mast, Make.Jib(9f));
            steep.From = Anchor.Hull(new Vector3(0f, 1f, 1f));
            AssertError("too steep", mast, steep);
            steep.Sails.Clear();
            Assert.IsEmpty(Errors(mast, steep)); // for looks
        }

        [Test]
        public void MissingTemplateAndSameNames()
        {
            MastSpec foreign = Make.Mast("m", 0f);
            foreign.Template.Name = "gone";
            AssertError("isn't in the game", foreign);
            AssertError("same name", Make.Mast("m", 0f), Make.Mast("m", 3f));
        }

        [Test]
        public void WinchesNeedRoom()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Middle.Position = gaff.Halyard.Position;
            AssertError("same place", Make.Mast("m", 0f, gaff));
        }

        [Test]
        public void SpareWinchIsOnlyAdvice()
        {
            SailSpec gaff = Make.Gaff();
            gaff.Port = Make.Winch();
            Problem only = LayoutRules.Check(Make.Layout(Make.Mast("m", 0f, gaff)), new Catalog()).Single();
            Assert.IsFalse(only.Error);
            StringAssert.Contains("works nothing", only.Text);
        }
    }

    public class LayoutTextTests
    {
        [Test]
        public void StaysSurviveBeingSaved()
        {
            MastSpec mast = Make.Mast("m", 0f, Make.Gaff());
            ShipLayout layout = Make.Layout(mast, Make.Stay(mast, Make.Jib()));
            ShipLayout back = ShipLayout.FromJson(layout.ToJson());
            Assert.AreEqual(layout.ToJson(), back.ToJson());
            Assert.AreEqual("m", back.Stays[0].To.On);
            Assert.AreEqual(1, back.Stays[0].Sails.Count);
        }

        [Test]
        public void MissingValuesTakeTheirDefaults()
        {
            ShipLayout layout = ShipLayout.FromJson("{\"Version\":1,\"Masts\":[{\"Name\":\"x\"}]}");
            Assert.AreEqual(1f, layout.Masts[0].Scale);
            Assert.AreEqual(-1, layout.Masts[0].Slot);
            Assert.IsEmpty(layout.Stays);
        }
    }
}
