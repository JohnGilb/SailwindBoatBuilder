using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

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
        public void NamesComeBackAndNeverTouchTheOnesPartsAreKnownBy()
        {
            MastSpec mast = Make.Mast("a", 0f, Make.Gaff(5f), Make.Gaff(9f), Make.Jib());
            Assert.IsNull(ShipLayout.LabelOf(mast, mast.Sails[0], "gaff"));
            mast.Label = "Old Faithful";
            mast.Sails[2].Label = "<b>Kite</b>\n";
            ShipLayout back = ShipLayout.FromJson(Make.Layout(mast).ToJson());
            MastSpec read = back.Masts[0];
            Assert.AreEqual("a", read.Name);
            Assert.AreEqual("Old Faithful", read.Label);
            Assert.AreEqual("bKite/b", read.Sails[2].Label); // others' designs can't put tags in our text
            Assert.AreEqual("Old Faithful gaff (1)", ShipLayout.LabelOf(read, read.Sails[0], "gaff"));
            Assert.AreEqual("Old Faithful gaff (2)", ShipLayout.LabelOf(read, read.Sails[1], "gaff"));
            Assert.AreEqual("bKite/b", ShipLayout.LabelOf(read, read.Sails[2], "jib"));
        }

        [Test]
        public void AStowedSailIsKeptAndComesBackWithItsNameAndWinches()
        {
            MastSpec mast = Make.Mast("a", 0f, Make.Gaff(5f));
            SailSpec kite = Make.Jib(), other = Make.Jib();
            kite.Label = "Kite";
            kite.Height = 8f;
            kite.Halyard = new WinchSpec { Position = new Vector3(1f, 2f, 3f) };
            other.Height = 4f;
            mast.Stowed.Add(other);
            mast.Stowed.Add(kite);
            ShipLayout back = ShipLayout.FromJson(Make.Layout(mast).ToJson());
            MastSpec read = back.Masts[0];
            Assert.AreEqual(1, read.Sails.Count, "it doesn't hang");
            Assert.IsTrue(LayoutEdits.Winches(back).Any(w => w.Position == new Vector3(1f, 2f, 3f)), "its winch keeps its place");

            Assert.IsNull(read.Unstow(-5, 8f), "another kind of sail isn't it");
            SailSpec again = read.Unstow(kite.Prefab, 7.9f);
            Assert.AreEqual("Kite", again.Label);
            Assert.IsNotNull(again.Halyard);
            CollectionAssert.Contains(read.Sails, again);
            Assert.AreEqual(1, read.Stowed.Count);
        }

        [Test]
        public void ALayoutFromBeforeSailsCouldBeStowedStillLoads()
        {
            string old = Make.Layout(Make.Mast("a", 0f, Make.Gaff(5f))).ToJson().Replace(",\"Stowed\":[]", "");
            StringAssert.DoesNotContain("Stowed", old);
            Assert.IsEmpty(ShipLayout.FromJson(old).Masts[0].Stowed);
        }

        [TestCase(null, null)]
        [TestCase("  ", null)]
        [TestCase("<>", null)]
        [TestCase("  Main ", "Main")]
        public void ANameIsTidied(string given, string kept) => Assert.AreEqual(kept, ShipLayout.CleanLabel(given));

        [Test]
        public void OnesThatOthersNamedCanBeUsedToo()
        {
            string odd = " a very long name that someone gave a file they share with friends";
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, odd + ".json"), Make.Layout(Make.Mast("a", 1f)).ToJson());
            Assert.AreEqual(1, Designs.Read(folder, Designs.In(folder)[0], null).Masts.Count);
            Designs.Delete(folder, odd);
            Assert.IsEmpty(Designs.In(folder));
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
