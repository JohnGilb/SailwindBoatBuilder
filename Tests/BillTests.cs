using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class BillTests
    {
        private static float Total(ShipLayout came, ShipLayout now) => Bill.For(came, now, new Catalog(), 100f, 150f).Sum(i => i.Price);

        [Test]
        public void NothingChangedCostsNothing() => Assert.AreEqual(0, Bill.For(Rig(), Rig(), new Catalog(), 100f, 150f).Count);

        private static ShipLayout Rig()
        {
            MastSpec mast = Make.Mast("m", 0f);
            return Make.Layout(mast, Make.Stay(mast));
        }

        [Test]
        public void MastsArePricedByTheirSize()
        {
            ShipLayout one = Make.Layout(Make.Mast("a", 0f)), two = Make.Layout(Make.Mast("a", 0f), Make.Mast("b", 4f));
            Assert.AreEqual(1200f, Total(one, two), 0.1f);
            Assert.AreEqual(200f - 500f, Total(two, one), 0.1f); // half back, less the work
            two.Masts[1].Scale = 2f;
            Assert.AreEqual(4400f, Total(one, two), 0.1f);
        }

        [Test]
        public void MovingAndResizing()
        {
            ShipLayout came = Make.Layout(Make.Mast("a", 0f)), now = Make.Layout(Make.Mast("a", 1f));
            Assert.AreEqual(200f, Total(came, now), 0.1f);
            now.Masts[0].Turn = 30f;
            now.Masts[0].Foot = came.Masts[0].Foot;
            Assert.AreEqual(0f, Total(came, now), 0.1f); // only its looks
            now.Masts[0].Scale = 1.5f;
            Assert.AreEqual(1250f + 300f, Total(came, now), 0.1f);
            Assert.AreEqual(-625f + 200f, Total(now, came), 0.1f);
        }

        [Test]
        public void SailsArePricedByTheirAreaWhereverTheyHang()
        {
            SailSpec Gaff(float scale) => new SailSpec { Prefab = Catalog.Gaff, ScaleY = scale, ScaleZ = scale };
            ShipLayout none = Make.Layout(Make.Mast("a", 0f), Make.Mast("b", 4f)), one = Make.Layout(Make.Mast("a", 0f, Gaff(1f)), Make.Mast("b", 4f)),
                other = Make.Layout(Make.Mast("a", 0f), Make.Mast("b", 4f, Gaff(1f))), two = Make.Layout(Make.Mast("a", 0f, Gaff(2f)), Make.Mast("b", 4f, Gaff(1f)));
            Assert.AreEqual(300f, Total(none, one), 0.1f);
            Assert.AreEqual(-150f, Total(one, none), 0.1f);
            Assert.AreEqual(0f, Total(one, other), 0.1f);
            Assert.AreEqual(1200f, Total(one, two), 0.1f); // the small one is the old one
        }

        [Test]
        public void ACrowsNestIsPricedByItsSize()
        {
            ShipLayout without = Make.Layout(Make.Mast("a", 0f)), with = Make.Layout(Make.Mast("a", 0f));
            with.Masts[0].Nest = new NestSpec();
            Assert.AreEqual(4000f, Total(without, with), 0.1f);
            Assert.AreEqual(-1000f, Total(with, without), 0.1f);
            Assert.AreEqual(1000f, ShipLayout.FromJson(with.ToJson()).Masts[0].Nest.Price / 2f, 0.1f);
        }

        [Test]
        public void AStayThatGetsATemplateIsStillTheSame()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Make.Stay(mast), same = Make.Stay(mast);
            same.Template = new MastRef { Name = "forestay" };
            Assert.AreEqual(0f, Total(Make.Layout(mast, stay), Make.Layout(mast, same)), 0.1f);
        }

        [Test]
        public void NobodyEarnsByPuttingOnAndTakingOff()
        {
            ShipLayout bare = Make.Layout(), full = Rig();
            Assert.Greater(Total(bare, full) + Total(full, bare), 0f);
        }

        [Test]
        public void TheSameMastUnderAnotherNameIsTheSame() =>
            Assert.AreEqual(0f, Total(Make.Layout(Make.Mast("a", 0f)), Make.Layout(Make.Mast("b", 0f))), 0.1f);

        [Test]
        public void AStayIsPricedByItsLengthAndAFittingByTheShip()
        {
            MastSpec mast = Make.Mast("m", 0f);
            StaySpec stay = Make.Stay(mast);
            ShipLayout came = Make.Layout(mast), now = Make.Layout(mast, stay);
            Assert.IsTrue(StayMath.Ends(now, stay, out Vector3 upper, out Vector3 lower));
            Assert.AreEqual((upper - lower).magnitude * 125f, Total(came, now), 0.1f);
            now = Make.Layout(mast);
            now.Fittings.Add(new FittingSpec { What = "wheel" });
            Assert.AreEqual(150f, Total(came, now), 0.1f);
            Assert.AreEqual(0, Bill.For(came, now, new Catalog(), 100f, 150f, nameOf: key => null).Count); // taken off since
        }
    }
}
