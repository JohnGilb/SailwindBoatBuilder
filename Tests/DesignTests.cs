using System;
using System.IO;
using NUnit.Framework;

namespace ShipBuilder.Tests
{
    public class DesignTests
    {
        private string root, folder;

        [SetUp]
        public void Make1()
        {
            root = Path.Combine(Path.GetTempPath(), "ShipBuilderTests-" + Guid.NewGuid());
            folder = Designs.Folder(root, 10, "Dhow");
        }

        [TearDown]
        public void Gone()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void ComesBackAsItWas()
        {
            Assert.IsEmpty(Designs.In(folder));
            Designs.Save(folder, "two masts", Make.Layout(Make.Mast("a", 0f), Make.Mast("b", 3f)).ToJson());
            Designs.Save(folder, "two masts", Make.Layout(Make.Mast("a", 1f), Make.Mast("b", 3f)).ToJson()); // over the old one
            Designs.Save(folder, Designs.Unfinished, Make.Layout().ToJson());
            Designs.Save(folder, "Alone", Make.Layout().ToJson());
            CollectionAssert.AreEqual(new[] { "Unfinished", "Alone", "two masts" }, Designs.In(folder));
            Assert.AreEqual(1f, Designs.Read(folder, "two masts", null).Masts[0].Foot.z, 0.001f);
            Designs.Delete(folder, "two masts");
            CollectionAssert.AreEqual(new[] { "Unfinished", "Alone" }, Designs.In(folder));
        }

        [Test]
        public void PartsThatAreOnHerKeepTheirPlaces()
        {
            ShipLayout now = Make.Layout(Make.Mast("a", 0f)), design = Make.Layout(Make.Mast("a", 2f), Make.Mast("b", 3f));
            now.Masts[0].Slot = 100;
            design.Masts[0].Slot = 7;
            design.Masts[1].Slot = 100;
            Designs.Save(folder, "x", design.ToJson());
            ShipLayout read = Designs.Read(folder, "x", now);
            Assert.AreEqual(100, read.Masts[0].Slot);
            Assert.AreEqual(-1, read.Masts[1].Slot);
            Assert.IsFalse(read.FromStock);
        }

        [TestCase("  my rig. ", "my rig")]
        [TestCase("a/b:c*?", "abc")]
        [TestCase("..\\..\\x", "x")]
        [TestCase("///", "")]
        [TestCase(null, "")]
        public void NamesAreSafe(string name, string clean) => Assert.AreEqual(clean, Designs.Clean(name));
    }
}
