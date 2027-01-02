using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class HelmTests
    {
        private static readonly Hull Deck = new Hull();
        private static FittingInfo Model
        {
            get
            {
                FittingInfo helm = Deck.Fittings()[0]; // at (0, 1, -3)
                helm.Hub = new Vector3(0f, 2f, -3f);
                helm.Wheel = "steering_wheel";
                return helm;
            }
        }

        private static HelmSpec Added(ShipLayout layout) => HelmEdits.Add(layout, Model, Deck, new Catalog());

        private static Problem[] Wrong(ShipLayout layout, HelmSpec helm) => LayoutRules.Check(layout, new Catalog(), Deck).Where(p => p.Fitting == helm).ToArray();

        [Test]
        public void ANewOneStandsFreeAndCanBeSteeredFrom()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            HelmSpec one = Added(layout), two = Added(layout);
            Assert.AreNotEqual(one.Name, two.Name);
            Assert.Greater((one.At - two.At).magnitude, 0.3f);
            Assert.IsEmpty(Wrong(layout, one).Concat(Wrong(layout, two)).Select(p => p.ToString()));
        }

        [Test]
        public void ItSurvivesBeingSaved()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            HelmSpec helm = Added(layout);
            helm.Lean = new Vector3(-20f, 0f, 5f);
            helm.Scale = 1.5f;
            helm.Turn = 90f;
            ShipLayout back = ShipLayout.FromJson(layout.ToJson());
            HelmSpec same = back.Helms.Single();
            Assert.AreEqual(layout.Outline(), back.Outline());
            Assert.AreEqual((helm.Name, helm.What, helm.Wheel, helm.Home, helm.At), (same.Name, same.What, same.Wheel, same.Home, same.At));
            Assert.AreEqual((helm.Hub, helm.Low, helm.High, helm.Lean, helm.Turn, helm.Scale), (same.Hub, same.Low, same.High, same.Lean, same.Turn, same.Scale));
            Assert.IsEmpty(ShipLayout.FromJson("{\"Version\":2}").Helms); // from before there were any
        }

        /// <summary>On a ship whose deck is at 2 m, 7 m forward.</summary>
        private static FittingInfo Lent => new FittingInfo
        {
            Key = "steering_wheel", From = 40, Wheel = "steering_wheel", Hub = new Vector3(0f, 3.1f, 7f), Home = new Vector3(0f, 2f, 7f),
            Box = new Bounds(new Vector3(0f, 2.8f, 7f), new Vector3(1f, 1.6f, 0.5f))
        };

        [Test]
        public void AnotherShipsStandsByTheTillerAndClearOfIt()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            var tiller = new Bounds(new Vector3(0f, 1.8f, -3.5f), new Vector3(1.5f, 0.3f, 2f));
            HelmSpec helm = HelmEdits.Add(layout, Lent, Deck, new Catalog(), tiller);
            Assert.AreEqual((40, 1f, 0f), (helm.From, helm.At.y, helm.Turn));
            Vector3 low = helm.Point(helm.Low), high = helm.Point(helm.High);
            Assert.IsTrue(low.z > tiller.max.z || high.z < tiller.min.z || low.x > tiller.max.x || high.x < tiller.min.x);
            Assert.Less((helm.At - tiller.center).magnitude, 3f);
            Assert.IsEmpty(Wrong(layout, helm).Where(p => p.Error).Select(p => p.ToString()));
        }

        [Test]
        public void AnotherShipsStandsByHerOwnWheelAndClearOfIt()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            FittingInfo own = Model;
            FittingEdits.Place(layout, own, new Vector3(0f, 1f, -2f), 180f); // it was moved
            HelmSpec helm = HelmEdits.Add(layout, Lent, Deck, new Catalog(), null, own);
            Assert.AreEqual((40, 1f, 180f), (helm.From, helm.At.y, helm.Turn));
            Assert.Less((helm.At - new Vector3(0f, 1f, -2f)).magnitude, 3f);
            Assert.IsEmpty(Wrong(layout, helm).Where(p => p.Error).Select(p => p.ToString()));
        }

        [Test]
        public void ATillerOverTheSternIsNoHindrance()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            HelmSpec helm = HelmEdits.Add(layout, Lent, Deck, new Catalog(), new Bounds(new Vector3(0f, 5.2f, -11f), new Vector3(0.2f, 0.2f, 1f)));
            Assert.IsNotEmpty(Deck.Floors(helm.At.x, helm.At.z));
            Assert.IsEmpty(Wrong(layout, helm).Where(p => p.Error).Select(p => p.ToString()));
        }

        [Test]
        public void WhoseItIsSurvivesBeingSaved()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            HelmEdits.Add(layout, Lent, Deck, new Catalog());
            Added(layout);
            ShipLayout back = ShipLayout.FromJson(layout.ToJson());
            CollectionAssert.AreEqual(new[] { 40, 0 }, back.Helms.Select(h => h.From));
            Assert.AreEqual(layout.Outline(), back.Outline());
            Assert.AreEqual(0, ShipLayout.FromJson(layout.ToJson().Replace("\"From\":40,", "")).Helms[0].From); // from before there were any
        }

        [Test]
        public void AWheelIsRoundAndATillerIsNot()
        {
            foreach (Vector3 wheel in new[] { new Vector3(0.41f, 1.19f, 1f), new Vector3(0.09f, 1f, 1f), new Vector3(1.13f, -1.62f, 1.62f) })
                Assert.IsTrue(HelmEdits.IsRound(wheel), wheel.ToString());
            foreach (Vector3 other in new[] { new Vector3(0.41f, 2.22f, 0.13f), new Vector3(1.06f, 1.33f, 0.21f), new Vector3(0.14f, 0.14f, 3.65f), Vector3.zero })
                Assert.IsFalse(HelmEdits.IsRound(other), other.ToString());
        }

        [Test]
        public void APostThatGoesOnBelowDeckIsCutOffThere()
        {
            Assert.AreEqual(2.01f, HelmEdits.Foot(-0.46f, 3.36f), 0.001f); // the sanbuq's
            Assert.AreEqual(1f, HelmEdits.Foot(1f, 2.04f), 0.001f);
        }

        [Test]
        public void TheGearingReadsTheSameInAnyLanguage()
        {
            Assert.AreEqual("7:1", new FittingInfo { Gear = 7f }.Gearing);
            Assert.AreEqual("2.3:1", new FittingInfo { Gear = 2.25f }.Gearing);
            Assert.AreEqual("", new FittingInfo().Gearing);
        }

        [Test]
        public void HerTillerIsOnlyOffWhileThereIsAnotherHelm()
        {
            ShipLayout came = Make.Layout(Make.Mast("m", 0f));
            Assert.IsFalse(came.NoTiller);
            HelmEdits.Add(came, Lent, Deck, new Catalog());
            ShipLayout now = ShipLayout.FromJson(came.ToJson());
            now.NoTiller = true;
            Assert.IsTrue(ShipLayout.FromJson(now.ToJson()).IsTillerOff);
            Assert.AreNotEqual(came.Outline(), now.Outline());
            Assert.AreEqual(150f, Bill.For(came, now, new Catalog(), 100f, 150f).Sum(i => i.Price), 0.1f);
            now.Helms.Clear();
            Assert.IsFalse(now.IsTillerOff);
        }

        [Test]
        public void PointsGoThereAndBack()
        {
            var helm = new HelmSpec { Home = new Vector3(0f, 1f, -3f), At = new Vector3(1f, 2f, 3f), Lean = new Vector3(30f, 0f, -40f), Turn = 70f, Scale = 1.7f };
            var point = new Vector3(0.4f, 1.9f, -3.2f);
            Assert.Less((helm.ToHome(helm.Point(point)) - point).magnitude, 0.001f);
            Assert.AreEqual(0.9f * 1.7f, (helm.Point(new Vector3(0f, 1.9f, -3f)) - helm.At).magnitude, 0.001f);
        }

        [Test]
        public void HighUpItIsOutOfReachAndALittleOnlyOffTheDeck()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            HelmSpec helm = Added(layout);
            FittingInfo info = helm.Info(layout);
            FittingEdits.Place(layout, info, helm.At + Vector3.up * 0.8f, 0f);
            Assert.IsTrue(Wrong(layout, helm).Any() && Wrong(layout, helm).All(p => !p.Error));
            FittingEdits.Place(layout, info, helm.At + Vector3.up * 5f, 0f);
            Assert.IsTrue(Wrong(layout, helm).Any(p => p.Error));
        }

        [Test]
        public void ItMayNotStandInAMastNorInAnotherHelm()
        {
            MastSpec mast = Make.Mast("m", 0f);
            ShipLayout layout = Make.Layout(mast);
            HelmSpec helm = Added(layout);
            helm.At = new Vector3(mast.Foot.x, 1f, mast.Foot.z);
            Assert.IsTrue(Wrong(layout, helm).Any(p => p.Other == mast));
            helm.At = Model.Home;
            Assert.IsTrue(Wrong(layout, helm).Any(p => p.Error && p.Other == null));
        }

        [Test]
        public void ItKeepsItsHeightOverTheDeck()
        {
            ShipLayout layout = Make.Layout();
            HelmSpec helm = Added(layout);
            Vector3 from = new Vector3(0f, 1.6f, 0f);
            Assert.AreEqual(1.6f, FittingEdits.Along(Deck, helm.Info(layout), from, 0f, 2f).Value.y, 0.001f);
            Assert.AreEqual(1f, FittingEdits.Along(Deck, Model, from, 0f, 2f).Value.y, 0.001f); // her own goes back on it
        }

        [Test]
        public void ItIsOnTheBill()
        {
            ShipLayout came = Make.Layout(Make.Mast("m", 0f)), now = ShipLayout.FromJson(came.ToJson());
            HelmSpec helm = Added(now);
            float Total(ShipLayout a, ShipLayout b) => Bill.For(a, b, new Catalog(), 100f, 150f).Sum(i => i.Price);
            Assert.AreEqual(650f, Total(came, now), 0.1f);
            Assert.AreEqual(150f - 250f, Total(now, came), 0.1f);
            ShipLayout moved = ShipLayout.FromJson(now.ToJson());
            moved.Helms[0].Turn += 90f;
            Assert.AreEqual(150f, Total(now, moved), 0.1f);
        }
    }
}
