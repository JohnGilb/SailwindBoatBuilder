using System.Linq;
using NUnit.Framework;
using ShipBuilder;
using UnityEngine;

public class MastListTests
{
    private static MastTemplate Of(int index, string ship, string name, float length, bool modded = false, string on = null) =>
        new MastTemplate { Ref = new MastRef { Ship = index, Name = name }, Ship = ship, Name = name, Length = length, Modded = modded, On = on };

    private static readonly MastTemplate[] All =
    {
        Of(406, "yacht", "mizzen", 9f, true), Of(20, "Sanbuq", "topmast 1", 9f, false, "main mast 1"), Of(50, "Brig", "main", 26f), Of(20, "Sanbuq", "main mast 1", 17f),
        Of(136, "Brigantine", "raked", 21f, true), Of(10, "Dhow", "short", 6f), Of(70, "Jong", "main", 29f), Of(90, "Kakam", "main", 11f)
    };

    [Test]
    public void GroupsGoByTheSizeOfTheShipAndModdedOnesByShip()
    {
        CollectionAssert.AreEqual(new[] { "Small", "Medium", "Large" }, MastTemplate.Groups(All, false));
        CollectionAssert.AreEqual(new[] { "Brigantine", "yacht" }, MastTemplate.Groups(All, true));
        CollectionAssert.AreEqual(new[] { "short", "main" }, MastTemplate.In(All, "Small", false).Select(t => t.Name));
        CollectionAssert.AreEqual(new[] { "main mast 1", "main" }, MastTemplate.In(All, "Medium", false).Select(t => t.Name));
        CollectionAssert.AreEqual(new[] { "topmast 1" }, MastTemplate.In(All, "Medium", true).Select(t => t.Name));
    }

    [Test]
    public void AThickTopmastStandsOnItsMast()
    {
        var game = new ShipBuilder.Tests.Catalog();
        MastSpec low = ShipBuilder.Tests.Make.Mast("low", 0f), top = ShipBuilder.Tests.Make.Mast("top", 0.6f);
        top.Foot = new Vector3(0f, 9f, 0.6f); // 15 cm masts, 30 cm between their sides
        ShipLayout layout = ShipBuilder.Tests.Make.Layout(low, top);
        Assert.AreSame(low, LayoutEdits.Below(layout, top, game));
        top.Foot = new Vector3(0f, 9f, 0.8f);
        Assert.IsNull(LayoutEdits.Below(layout, top, game));
    }

    [Test]
    public void ShipyardExpansionsAreMarkedAmongTheShipsOwn()
    {
        MastTemplate mizzen = Of(10, "Dhow", "mizzen", 7f);
        mizzen.Expansion = true;
        Assert.AreEqual("Small", mizzen.Group);
        Assert.AreEqual("mizzen, Dhow, 7 m [SE]", mizzen.Label);
        Assert.AreEqual("topmast 1, on mast, 9 m", Of(400, "lemsteraak", "topmast 1", 9f, true, "mast").Label);
    }

    private class Tiered : ShipBuilder.Tests.Catalog
    {
        /// <summary>As on the Cagafuego, 4 m of overlap and 65 cm ahead.</summary>
        public override Joint JointOf(MastRef upper, MastRef lower = null) =>
            new Joint { On = new MastRef { Name = "mast" }, Overlap = 4f, Side = new Vector3(0f, 0f, 0.4f) };
    }

    [Test]
    public void TiersOverlapAsOnTheirOwnShipAndFollowTheLowestMast()
    {
        var game = new Tiered();
        MastSpec low = ShipBuilder.Tests.Make.Mast("low", 0f), mid = ShipBuilder.Tests.Make.Mast("mid", 5f), top = ShipBuilder.Tests.Make.Mast("top", 8f);
        ShipLayout layout = ShipBuilder.Tests.Make.Layout(low, mid, top);
        LayoutEdits.Stack(layout, mid, low, game);
        LayoutEdits.Stack(layout, top, mid, game);
        Assert.Less((mid.Foot - new Vector3(0f, 9f, 0.4f)).magnitude, 0.001f);
        Assert.Less((top.Foot - new Vector3(0f, 17f, 0.8f)).magnitude, 0.001f);
        CollectionAssert.AreEqual(new[] { mid, top }, LayoutEdits.Above(layout, low, game));

        LayoutEdits.Place(layout, low, game, new Vector3(0f, 1f, -3f), new Vector3(-10f, 0f, 0f), 0f, 1f);
        Assert.AreEqual(low.Lean, top.Lean);
        Assert.Less((StayMath.OnMast(low, mid.Foot) - new Vector3(0f, 8f, 0.4f)).magnitude, 0.001f);
        Assert.Less((StayMath.OnMast(low, top.Foot) - new Vector3(0f, 16f, 0.8f)).magnitude, 0.001f);
    }

    [Test]
    public void ANewSailHangsBelowTheTopmast()
    {
        var game = new Tiered();
        MastSpec low = ShipBuilder.Tests.Make.Mast("low", 0f), top = ShipBuilder.Tests.Make.Mast("top", 5f);
        ShipLayout layout = ShipBuilder.Tests.Make.Layout(low, top);
        LayoutEdits.Stack(layout, top, low, game);
        Assert.AreEqual(10f - 4.3f, LayoutEdits.AddSail(layout, low, ShipBuilder.Tests.Catalog.Square, 0, game).Height, 0.001f);
        Assert.AreEqual(10f, LayoutEdits.AddSail(layout, top, ShipBuilder.Tests.Catalog.Square, 0, game).Height, 0.001f);
    }

    [Test]
    public void HerOwnMastsGetHerOwnPlatform()
    {
        MastInfo stock = new MastInfo { Length = 26f, Band = 20f, Radius = 0.38f };
        var mast = new MastSpec { Name = "m", Template = new MastRef { Ship = 232, Name = "mainmast 1 lower" } };
        NestSpec nest = NestSpec.For(mast, stock);
        Assert.AreEqual("cagafuego nest", nest.Kind);
        Assert.AreEqual(1f, nest.Size, 0.001f);
        Assert.AreEqual(2.76f, nest.Down, 0.001f);
        mast.Template.Ship = 50;
        Assert.IsNull(NestSpec.For(mast, stock).Kind);
    }

    [Test]
    public void APieceThatReachesAwayIsLeftOutWhole()
    {
        // Two triangles that meet in doubled points, near the mast, and two that go off.
        var points = new[]
        {
            new Vector3(0, 0, 0), new Vector3(0, 0, 1), new Vector3(0.1f, 0, 1), new Vector3(0, 0, 1), new Vector3(0.1f, 0, 1), new Vector3(0, 0, 2),
            new Vector3(0.5f, 0, 0), new Vector3(0.5f, 0, 0.1f), new Vector3(0.9f, 0, 0), new Vector3(0.9f, 0, 0), new Vector3(0.5f, 0, 0.1f), new Vector3(4, 0, 0)
        };
        int[][] kept = MeshParts.Keep(points, new[] { new[] { 0, 1, 2, 6, 7, 8 }, new[] { 3, 4, 5, 9, 10, 11 } }, points.Select(p => p.x < 1f).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, kept[0]);
        CollectionAssert.AreEqual(new[] { 3, 4, 5 }, kept[1]);
    }
}
