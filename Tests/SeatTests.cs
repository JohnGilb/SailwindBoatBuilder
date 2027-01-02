using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    /// <summary>A mast at z = 0 with its foot at 1 m, 15 cm thick there and 1 cm thinner for every metre up. Winches are 8 cm deep.</summary>
    public class SeatTests
    {
        private static readonly Catalog Tapered = new Catalog { Taper = 0.01f };
        private static readonly WinchSpec Model = new WinchSpec { Angles = new Vector3(-90f, 180f, 0f) };

        private static float FromAxis(WinchSpec winch) => new Vector2(winch.Position.x, winch.Position.z).magnitude;

        [Test]
        public void AClickPutsAWinchOnTheTimberAtItsOwnHeight()
        {
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            foreach (float up in new[] { 1f, 5f })
            {
                var from = new Vector3(10f, 1f + up, 0f);
                WinchSpec winch = WinchSpots.Pick(layout, Tapered, from, Vector3.left, null, Vector3.up, new WinchSpec[0], Model,
                    WinchSpec.List.Halyard, new WinchSpec[0], true);
                Assert.AreEqual(0.23f - up * 0.01f, FromAxis(winch), 0.001f);
            }
        }

        [Test]
        public void AClickBesideTheTimberMissesTheMast()
        {
            // 25 cm beside the axis: near a mast 15 cm thick, but not near one that is 10 cm thick there.
            ShipLayout layout = Make.Layout(Make.Mast("m", 0f));
            WinchSpec At(float up) => WinchSpots.Pick(layout, Tapered, new Vector3(10f, 1f + up, 0.235f), Vector3.left, null, Vector3.up,
                new WinchSpec[0], Model, WinchSpec.List.Halyard, new WinchSpec[0], false);
            Assert.IsNotNull(At(0.5f));
            Assert.IsNull(At(5f));
        }

        [Test]
        public void WhatWasSetByHandCanBeReadBack()
        {
            MastSpec mast = Make.Mast("m", 0f);
            mast.Scale = 1.5f;
            mast.Lean = new Vector3(5f, 0f, 3f);
            foreach (float off in new[] { -0.03f, 0f, 0.055f })
                Assert.AreEqual(off, WinchSeat.Off(mast, Tapered, WinchSeat.On(mast, Tapered, Model, 90f, 3f, off)), 0.0005f);
        }

        [Test]
        public void AWinchNeverGoesThroughTheMast()
        {
            MastSpec mast = Make.Mast("m", 0f);
            WinchSpec winch = WinchSeat.On(mast, Tapered, Model, 90f, 1f, -1f);
            Assert.Greater(winch.Position.x, 0f);
            WinchSpots.Around(mast, winch, out float degrees, out _);
            Assert.AreEqual(90f, degrees, 0.1f);
        }

        [Test]
        public void ScalingATaperedMastKeepsTheGap()
        {
            SailSpec gaff = Make.Gaff();
            MastSpec mast = Make.Mast("m", 0f, gaff);
            gaff.Halyard = WinchSeat.On(mast, Tapered, Model, 90f, 1.1f, 0.02f);
            LayoutEdits.Place(Make.Layout(mast), mast, Tapered, mast.Foot, Vector3.zero, 0f, 1.6f);
            Assert.AreEqual(0.02f, WinchSeat.Off(mast, Tapered, gaff.Halyard), 0.0005f);
        }

        [Test]
        public void AWinchFromAFifeRailEndsUpOnTheTimber()
        {
            MastSpec mast = Make.Mast("m", 0f);
            WinchSpec back = RailEdits.BackToMast(Make.Layout(mast), mast, Tapered, Model, new Vector3(0f, 3f, 0.5f));
            Assert.AreEqual(0f, WinchSeat.Off(mast, Tapered, back), 0.0005f);
        }

        [Test]
        public void AWinchIsAsDeepAsItsBodyNotItsShaft()
        {
            Assert.AreEqual(0.096f, WinchSeat.BackOf(new[] { new Vector2(-0.096f, 0.253f), new Vector2(-0.012f, 0.1f) }).Value, 0.0001f);
            Assert.AreEqual(0.011f, WinchSeat.BackOf(new[] { new Vector2(-0.646f, 0.091f), new Vector2(-0.011f, 0.142f) }).Value, 0.0001f); // a coil, and its glow
            Assert.IsNull(WinchSeat.BackOf(new[] { new Vector2(-0.533f, 0.158f) }));
        }
    }
}
