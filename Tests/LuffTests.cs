using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    public class LuffTests
    {
        /// <summary>A jib of rows by rows points, a tiny one as the game's are: the luff is the first of each row, the clew the last of the lowest.</summary>
        private static Vector3[] Jib(int rows)
        {
            var points = new List<Vector3>();
            for (int row = 0; row < rows; row++)
                for (int i = 0; i < rows; i++)
                {
                    float up = row / (rows - 1f);
                    points.Add(new Vector3(0f, 0.01f * i / (rows - 1f) * (1f - up) - 0.008f * up, 0.02f * up));
                }
            return points.ToArray();
        }

        [Test]
        public void EverySecondPointOfTheLuffIsMadeFast()
        {
            Vector3[] jib = Jib(9);
            var fast = new bool[jib.Length];
            for (int row = 0; row < 9; row += 2)
                fast[row * 9] = true;
            fast[8] = true; // the clew
            // At the head all points of a row fall together.
            Assert.That(Luff.Loose(jib, fast).Where(i => i < 72), Is.EqualTo(new[] { 9, 27, 45, 63 }));
        }

        [Test]
        public void OneHeldByItsCornersIsLeftAlone()
        {
            Vector3[] jib = Jib(9);
            var fast = new bool[jib.Length];
            fast[0] = fast[8] = fast[72] = true;
            Assert.That(Luff.Loose(jib, fast), Is.Empty);
        }

        [Test]
        public void OneAlreadyFastAllAlongIsLeftAlone()
        {
            Vector3[] jib = Jib(9);
            var fast = new bool[jib.Length];
            for (int row = 0; row < 9; row++)
                fast[row * 9] = true;
            Assert.That(Luff.Loose(jib, fast).Where(i => i < 72), Is.Empty);
        }
    }
}
