using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Line = ShipBuilder.WinchSpec.List;

namespace ShipBuilder.Tests
{
    public class WorkDeckTests
    {
        /// <summary>A hold at 1 m under a deck at 3.5 m, and nothing above.</summary>
        private class TwoDecks : Hull
        {
            public float Worked;
            public override List<float> Surfaces(float x, float z) => new List<float> { 3.5f, 1f };
            public override List<WinchSpec> Winches(Line line) => line == Line.Halyard
                ? new List<WinchSpec> { new WinchSpec { From = line, Position = new Vector3(0f, Worked, 0f) } } : base.Winches(line);
        }

        [Test]
        public void HalyardsAreWorkedOnTheDeckWhereHerBuildersHadThem()
        {
            var foot = new Vector3(0f, 0.8f, 0f);
            Assert.AreEqual(3.5f, WinchPlacer.WorkDeck(new TwoDecks { Worked = 4.7f }, foot));
            Assert.AreEqual(1f, WinchPlacer.WorkDeck(new TwoDecks { Worked = 2.2f }, foot));
        }
    }
}
