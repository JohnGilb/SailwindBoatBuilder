using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class DeckGearTests
    {
        private const float Length = 20f, Radius = 0.2f;

        private static DeckGear.Piece Piece(float x, float y, float up, float wide, float broad, float high, string name = "mast") => new DeckGear.Piece
            { Box = new Bounds(new Vector3(x, y, up - Length), new Vector3(wide, broad, high)), Name = name };

        private static int[] Gear(params DeckGear.Piece[] pieces) => DeckGear.Of(pieces, Length, Radius).OrderBy(i => i).ToArray();

        private static readonly DeckGear.Piece Pole = Piece(0f, 0f, 10f, 0.4f, 0.4f, 20f), Rail = Piece(0.5f, 0f, 3.5f, 0.15f, 2.4f, 0.1f);

        [Test]
        public void AFifeRailGoesWithItsPostsAndPins() => Assert.AreEqual(new[] { 1, 2, 3 },
            Gear(Pole, Rail, Piece(0.5f, 1f, 3f, 0.15f, 0.15f, 0.9f), Piece(0.5f, 0.3f, 3.6f, 0.03f, 0.03f, 0.3f)));

        [Test]
        public void TheMastKeepsItsHoopsAndWhatHangsOnItElsewhere() => Assert.AreEqual(new[] { 2 },
            Gear(Pole, Piece(0f, 0f, 3.5f, 0.5f, 0.5f, 0.1f), Rail, Piece(0.3f, 0f, 6f, 0.2f, 0.1f, 0.2f), Piece(0f, 0f, 0f, 0.8f, 0.8f, 0.2f)));

        [Test]
        public void WhatIsJoinedToNothingGoesToo() => Assert.AreEqual(new[] { 3 },
            Gear(Pole, Piece(0.3f, 0f, 2f, 0.3f, 0.1f, 0.1f), Piece(0.5f, 0f, 2f, 0.2f, 0.1f, 0.1f), Piece(0.6f, 0.4f, 2f, 0.2f, 0.2f, 0.4f)));

        [Test]
        public void BandsAreRoundTheMast()
        {
            Assert.IsTrue(DeckGear.IsBand(Piece(0f, 0f, 9f, 0.5f, 0.5f, 0.1f).Box, Radius));
            Assert.IsFalse(DeckGear.IsBand(Piece(0.5f, 0f, 9f, 0.05f, 0.4f, 0.05f).Box, Radius)); // a rung
            Assert.IsFalse(DeckGear.IsBand(Piece(0f, 0f, 9f, 2f, 2f, 1f).Box, Radius)); // a nest
        }

        [Test]
        public void ThoseUpInTheRigAreNone() => Assert.IsEmpty(Gear(Pole, Piece(0.5f, 0f, 14f, 0.15f, 2.4f, 0.1f)));

        [Test]
        public void SomeGoByTheirNameAlone() => Assert.AreEqual(new[] { 1 }, Gear(Pole, Piece(0f, 0.25f, 3f, 0.2f, 0.1f, 0.9f, "Bellaying_Post_1")));

        [Test]
        public void SpansCountOnceWhereTheyOverlap()
        {
            Assert.AreEqual(0.5f, MeshParts.Share(new[] { new Vector2(-9f, -7f), new Vector2(-8f, -6f), new Vector2(-2f, 3f) }, -10f, 0f), 0.001f);
            Assert.AreEqual(0f, MeshParts.Share(new Vector2[0], -10f, 0f));
        }

        [Test]
        public void ALengthOfAPoleEndsWhereItIsCut()
        {
            // A square pole from -10 to 0, without ends.
            Vector2[] round = { new Vector2(-0.2f, -0.2f), new Vector2(0.2f, -0.2f), new Vector2(0.2f, 0.2f), new Vector2(-0.2f, 0.2f) };
            Vector3[] points = new[] { -10f, 0f }.SelectMany(z => round.Select(r => new Vector3(r.x, r.y, z))).ToArray();
            int[] sides = Enumerable.Range(0, 4).SelectMany(i => new[] { i, (i + 1) % 4, i + 4, (i + 1) % 4, (i + 1) % 4 + 4, i + 4 }).ToArray();
            var cut = new MeshParts.Cutter(points, points, new Vector2[8]);
            List<int> made = cut.Cut(sides, -7f, -2f, 1f);
            Assert.AreEqual(0, made.Count % 3);
            Assert.AreEqual(-7f, cut.Points.Min(p => p.z), 0.001f);
            Assert.AreEqual(-2f, cut.Points.Max(p => p.z), 0.001f);
            // Its surface, with both ends closed: four sides of 0.4 by 5 m and two squares.
            float area = Enumerable.Range(0, made.Count / 3).Sum(t => Vector3.Cross(cut.Points[made[t * 3 + 1]] - cut.Points[made[t * 3]], cut.Points[made[t * 3 + 2]] - cut.Points[made[t * 3]]).magnitude / 2f);
            Assert.AreEqual(4 * 0.4f * 5f + 2 * 0.16f, area, 0.01f);
            // All of it faces outwards.
            for (int t = 0; t < made.Count; t += 3)
            {
                Vector3 a = cut.Points[made[t]], b = cut.Points[made[t + 1]], c = cut.Points[made[t + 2]];
                Assert.Greater(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - new Vector3(0f, 0f, -4.5f)), -0.0001f);
            }
        }
    }
}
