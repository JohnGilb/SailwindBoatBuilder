using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    public class HammerTests
    {
        private static WinchSpec Winch(Line line, Vector3 at, Vector3 outward) =>
            WinchSpec.Facing(new MastRef { Ship = 50, Slot = 3, Name = "mast" }, line, at, outward);

        private static Vector3 Faces(WinchSpec winch) => StayMath.Turned(winch.Angles, Vector3.forward);

        [Test]
        public void MovesSurviveBeingSaved()
        {
            var moves = new WinchMoves();
            WinchSpec winch = Winch(Line.Port, new Vector3(-1.2f, 2f, -3f), new Vector3(1f, 0.2f, 0f));
            winch.Index = 2;
            moves.Moved.Add(winch);
            WinchSpec back = WinchMoves.FromJson(moves.ToJson()).Moved[0];
            Assert.AreEqual(50, back.Mast.Ship);
            Assert.AreEqual(3, back.Mast.Slot);
            Assert.AreEqual("mast", back.Mast.Name);
            Assert.AreEqual(Line.Port, back.From);
            Assert.AreEqual(2, back.Index);
            Assert.Less((back.Position - winch.Position).magnitude, 0.0001f);
            Assert.Less((back.Angles - winch.Angles).magnitude, 0.001f);
        }

        [Test]
        public void OppositeIsOnTheOtherSideAndFacesTheOtherWay()
        {
            WinchSpec port = Winch(Line.Port, new Vector3(-1.2f, 2f, -3f), new Vector3(1f, 0.3f, 0.2f).normalized);
            WinchSpec starboard = Winch(Line.Starboard, new Vector3(1.15f, 2f, -2.9f), Vector3.up);
            Assert.IsFalse(WinchSpots.AreMirrored(starboard, port));
            WinchSpec moved = WinchSpots.Opposite(starboard, port);
            Assert.AreEqual(Line.Starboard, moved.From, "it is still the same winch");
            Assert.Less((moved.Position - new Vector3(1.2f, 2f, -3f)).magnitude, 0.0001f);
            Vector3 wanted = Faces(port);
            wanted.x = -wanted.x;
            Assert.Less((Faces(moved) - wanted).magnitude, 0.001f);
            Assert.IsTrue(WinchSpots.AreMirrored(moved, port));
            Assert.IsTrue(WinchSpots.AreMirrored(port, moved));
        }

        [Test]
        public void ACrankThatWasTurnedIsStillOpposite()
        {
            WinchSpec port = Winch(Line.Port, new Vector3(-1f, 2f, 0f), Vector3.right), starboard = WinchSpots.Opposite(port, port);
            starboard.Angles.z += 130f;
            Assert.IsTrue(WinchSpots.AreMirrored(starboard, port));
        }

        [Test]
        public void ASmallMisalignmentCounts()
        {
            WinchSpec port = Winch(Line.Port, new Vector3(-1f, 2f, 0f), Vector3.right), starboard = WinchSpots.Opposite(port, port);
            Assert.IsFalse(WinchSpots.AreMirrored(starboard.At(starboard.Position + new Vector3(0f, 0f, 0.01f), starboard.Angles), port));
            Assert.IsFalse(WinchSpots.AreMirrored(starboard.At(starboard.Position, starboard.Angles + new Vector3(1f, 0f, 0f)), port));
        }

        [Test]
        public void ItLiesFlatOnALeaningWall()
        {
            var layout = new ShipLayout();
            Vector3 normal = new Vector3(-1f, 0.4f, 0.1f).normalized, at = new Vector3(2f, 1f, 0f);
            WinchSpec model = Winch(Line.Halyard, Vector3.zero, Vector3.up);
            WinchSpec spot = WinchSpots.Pick(layout, new Catalog(), Vector3.zero, at.normalized, at, normal, new WinchSpec[0], model, Line.Halyard, new WinchSpec[0], false);
            Assert.Less((Faces(spot) - normal).magnitude, 0.001f);
            Assert.Less((spot.Position - (at + normal * WinchSpots.Gap)).magnitude, 0.001f);
        }

        [Test]
        public void TheHammerForSaleIsLaidAsNearToThePapersAsCanBe()
        {
            HammerSpots.Spot[] spots = HammerSpots.InOrder().ToArray();
            float[] far = spots.Select(s => Mathf.Sqrt(s.X * s.X + s.Z * s.Z)).ToArray();
            Assert.AreEqual(0f, far[0]);
            for (int i = 1; i < far.Length; i++)
                Assert.GreaterOrEqual(far[i], far[i - 1] - 0.0001f);
            Assert.Greater(far.Last(), 1.4f); // to the end of a long table
            Assert.IsTrue(spots.Take(12).Any(s => s.Turn == 0f) && spots.Take(12).Any(s => s.Turn == 90f)); // square to it
        }
    }
}
