using NUnit.Framework;

namespace ShipBuilder.Tests
{
    public class NestTests
    {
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
