using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Where a shipbuilder's hammer could lie on a table, and how large it is.</summary>
    public static class HammerSpots
    {
        /// <summary>The game's hammer is 0.074 x 0.271 x 0.508 m; half as large again.</summary>
        public const float Thick = 0.11f, Wide = 0.406f, Long = 0.763f;

        /// <summary>From its pivot, in its own axes.</summary>
        public static readonly Vector3 Middle = new Vector3(0.15f, 0.04f, 0.263f);

        /// <summary>Of nine rows from -4 at the end of its handle to 4 at its head, those before this one can hang over the edge.</summary>
        public const int Overhang = -1;

        public struct Spot
        {
            public float X, Z, Turn;
        }

        /// <summary>Round the papers, the nearest first.</summary>
        public static IEnumerable<Spot> InOrder()
        {
            const int steps = 20;
            const float step = 0.075f;
            return from x in Enumerable.Range(-steps, 2 * steps + 1)
                   from z in Enumerable.Range(-steps, 2 * steps + 1)
                   let far = x * x + z * z
                   where far <= steps * steps
                   orderby far
                   from turn in Enumerable.Range(0, 12)
                   select new Spot { X = x * step, Z = z * step, Turn = turn * 30f };
        }
    }
}
