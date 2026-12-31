using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class NestTests
    {
        private class WithNest : Catalog, IRigCatalog
        {
            MastInfo IRigCatalog.Mast(MastRef template)
            {
                MastInfo info = Mast(template);
                info.Nest = true;
                return info;
            }
        }

        [Test]
        public void TheYardsOwnNestGoesAlongWithItsMastForFree()
        {
            ShipLayout came = Make.Layout(Make.Mast("m", 0f)), now = Make.Layout(Make.Mast("m", 0f));
            came.Masts[0].KeepFittings = now.Masts[0].KeepFittings = true;
            LayoutEdits.Place(now, now.Masts[0], new WithNest(), new Vector3(0f, 1f, 2f), Vector3.zero, 0f, 1f);
            Assert.IsNotNull(now.Masts[0].Nest);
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
