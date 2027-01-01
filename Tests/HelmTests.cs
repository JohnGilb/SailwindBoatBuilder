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
