using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class NestTests
    {
        /// <summary>A keel timber stands proud amidships, and the walk copy shows it through the deck.</summary>
        private class Keelson : IHull
        {
            private readonly Hull hull = new Hull();
            public List<float> Surfaces(float x, float z) => Mathf.Abs(x) < 0.2f ? hull.Surfaces(x, z).Concat(new[] { -1.2f }).ToList() : hull.Surfaces(x, z);
            public List<float> Floors(float x, float z) => Surfaces(x, z);
            public List<float> Bare(float x, float z) => Surfaces(x, z);
            public List<FittingInfo> Fittings() => new List<FittingInfo>();
            public Hold HoldAt(Vector3 point) => hull.HoldAt(point);
            public bool HoldsWinch(Vector3 point) => hull.HoldsWinch(point);
            public float DeepestFoot => hull.DeepestFoot;
            public MastSpec AsSheCame(string mast) => null;
            public bool IsFitted(MastRef mast) => hull.IsFitted(mast);
            public List<WinchSpec> Winches(WinchSpec.List list) => hull.Winches(list);
            public List<WinchSpec> WinchesOf(MastRef mast, WinchSpec.List list) => hull.WinchesOf(mast, list);
        }

        [Test]
        public void AKeelsonIsNoDeck() => Assert.AreEqual(1f, WinchPlacer.Deck(new Keelson(), new Vector3(0f, -1.4f, 0f)), 0.001f);

        [Test]
        public void ADraggedMastLeavesTheWinchesItPasses()
        {
            ShipLayout layout = Make.Layout(Make.Mast("a", 0f), Make.Mast("b", 3f));
            var own = new WinchSpec { Position = new Vector3(0.2f, 2f, 0f) };
            var passed = new WinchSpec { Position = new Vector3(0.2f, 2f, 3f) };
            layout.Masts[0].Sails.Add(new SailSpec { Prefab = Catalog.Gaff, Halyard = own });
            layout.Masts[1].Sails.Add(new SailSpec { Prefab = Catalog.Gaff, Halyard = passed });
            for (int i = 1; i <= 12; i++)
                LayoutEdits.Place(layout, layout.Masts[0], new Catalog(), layout.Masts[0].Foot + new Vector3(0f, 0f, 0.5f), Vector3.zero, 0f, 1f);
            Assert.AreEqual(6f, own.Position.z, 0.01f);
            Assert.AreEqual(3f, passed.Position.z, 0.01f);
        }

        private class WithNest : Catalog
        {
            public override bool HasNest(MastRef template, IEnumerable<MastRef> all) => true;
        }

        [Test]
        public void TheYardsOwnNestGoesAlongWithItsMastForFree()
        {
            ShipLayout came = Make.Layout(Make.Mast("m", 0f)), now = Make.Layout(Make.Mast("m", 0f));
            came.Masts[0].KeepFittings = now.Masts[0].KeepFittings = true;
            LayoutEdits.Place(now, now.Masts[0], new WithNest(), new Vector3(0f, 1f, 2f), Vector3.zero, 0f, 1f);
            Assert.IsTrue(now.Masts[0].Nest.CameWithMast);
            Assert.AreEqual(1, Bill.For(came, now, new WithNest(), 100f, 150f).Count); // only moving the mast
            LayoutEdits.Place(came, came.Masts[0], new Catalog(), new Vector3(0f, 1f, 2f), Vector3.zero, 0f, 1f);
            Assert.IsNull(came.Masts[0].Nest);
        }

        [Test]
        public void ANewNestFitsItsMastAndKeepsAboveItsSails()
        {
            MastInfo stock = new Catalog().Mast(new MastRef { Name = "mast" }); // its band is 10 m, its radius 15 cm
            MastSpec bare = Make.Mast("m", 0f), low = Make.Mast("m", 0f, new SailSpec { Height = 6f }), high = Make.Mast("m", 0f, new SailSpec { Height = 9f });
            Assert.AreEqual(NestSpec.Smallest, NestSpec.For(bare, stock).Size, 0.001f);
            Assert.AreEqual(3.6f * NestSpec.Smallest, NestSpec.For(bare, stock).Down, 0.001f);
            Assert.AreEqual(3.6f * NestSpec.Smallest, NestSpec.For(low, stock).Down, 0.001f);
            Assert.AreEqual(0.7f, NestSpec.For(high, stock).Down, 0.001f);
        }
    }
}
