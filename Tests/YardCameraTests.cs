using NUnit.Framework;
using UnityEngine;

namespace ShipBuilder.Tests
{
    [TestFixture]
    public class YardCameraTests
    {
        [Test]
        public void BeyondEightMetresTheGameOrAnotherModDecides()
        {
            Assert.AreEqual(19f, CloserYardCamera.Distance(20f, 1f, 19f), 1e-4f);
            Assert.AreEqual(60f, CloserYardCamera.Distance(59f, -1f, 60f), 1e-4f);
        }

        [Test]
        public void OneComesMuchCloserAndBackOutAgain()
        {
            float at = 8f;
            for (int i = 0; i < 200; i++)
                at = CloserYardCamera.Distance(at, 1f, 8f); // the game would stay at 8 m
            Assert.AreEqual(CloserYardCamera.Closest, at, 1e-4f);
            for (int i = 0; i < 200 && at < 9f; i++)
                at = CloserYardCamera.Distance(at, -1f, Mathf.Max(8f, at + 1f));
            Assert.Greater(at, 8f);
        }

        [Test]
        public void ReturningToANormalViewWithoutScrollingKeepsTheDistance() =>
            Assert.AreEqual(3f, CloserYardCamera.Distance(3f, 0f, 8f), 1e-4f);

        /// <summary>From outside 8 m, where the camera looks from 2 m up, to inside, where it doesn't.</summary>
        [TestCase(20f, 12f)]
        [TestCase(10f, 6f)]
        [TestCase(5f, 0.5f)]
        public void WhatTheMouseIsOnStaysUnderIt(float was, float now)
        {
            Vector3 pivot = new Vector3(1f, 2f, 3f), target = new Vector3(2f, 1f, 5f);
            Vector3 Eye(Vector3 about, float far) => about + new Vector3(0f, 2f * Mathf.Min(1f, far / 8f), -far);
            Vector3 before = target - Eye(pivot, was);
            Vector3 after = target - Eye(pivot + CloserYardCamera.Shift(pivot, target, Vector3.up, was, now, 2f), now);
            Assert.AreEqual(0f, (after - before * (now / was)).magnitude, 1e-4f);
        }
    }
}
