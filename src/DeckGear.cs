using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// What stands on deck round the foot of a stock mast: fife rails with their belaying pins. Ship mods make those part of the
    /// mast, but they fit one deck height and one thickness, so a mast that goes elsewhere is better off without.
    /// </summary>
    public static class DeckGear
    {
        private const float Highest = 0.5f; // of the mast's length: no deck is above that
        private const float Widest = 0.35f, Tallest = 1.3f, Least = 0.6f; // across, and along, a rail
        private const float Around = 0.2f, Under = 1.1f;

        private static readonly string[] Names = { "fife", "belaying", "bellaying", "pinrail", "pin rail" };

        /// <summary>A part of a mast, or a piece of one that isn't joined to the rest.</summary>
        public struct Piece
        {
            /// <summary>In the mast's frame: it hangs down z from its top.</summary>
            public Bounds Box;
            public string Name;
        }

        /// <summary>Which of these are fife rails, stand or hang on one, or stand clear of the mast.</summary>
        public static HashSet<int> Of(IList<Piece> pieces, float length, float radius)
        {
            float highest = -length * (1f - Highest);
            List<int> low = Enumerable.Range(0, pieces.Count).Where(i => pieces[i].Box.max.z < highest && IsAside(pieces[i].Box, radius)).ToList();
            List<Bounds> rails = low.Where(i => IsNamed(pieces[i]) || IsRail(pieces[i].Box)).Select(i => pieces[i].Box).ToList();
            var gone = new HashSet<int>(low.Where(i => rails.Any(r => Touches(r, pieces[i].Box))));
            // What is joined to the mast by nothing that is left, such as a spar that went to the ship's side, hangs in the air.
            List<int> loose = low.Where(i => !gone.Contains(i)).ToList();
            var held = new List<Bounds>(Enumerable.Range(0, pieces.Count).Except(low).Select(i => pieces[i].Box));
            for (List<int> reached; (reached = loose.Where(i => held.Any(h => Meets(h, pieces[i].Box))).ToList()).Count > 0;)
            {
                held.AddRange(reached.Select(i => pieces[i].Box));
                loose = loose.Except(reached).ToList();
            }
            gone.UnionWith(loose);
            return gone;
        }

        private static bool Meets(Bounds one, Bounds other)
        {
            one.Expand(0.1f);
            return one.Intersects(other);
        }

        /// <summary>A band, a collar or a truck: round the mast, and hardly wider.</summary>
        public static bool IsBand(Bounds box, float radius) =>
            !IsAside(box, radius) && Mathf.Max(box.size.x, box.size.y) < Mathf.Max(0.3f, radius * 4f);

        internal static bool IsNamed(Piece piece) => Names.Any(n => piece.Name.ToLowerInvariant().Contains(n));

        /// <summary>Not round the mast, as a hoop, a collar or the step is.</summary>
        internal static bool IsAside(Bounds box, float radius) => new Vector2(box.center.x, box.center.y).magnitude > radius * 0.6f;

        private static bool IsRail(Bounds box)
        {
            float along = Mathf.Max(box.size.x, box.size.y), across = Mathf.Min(box.size.x, box.size.y);
            return along >= Least && across <= Widest && box.size.z <= Tallest;
        }

        /// <summary>Near enough to a rail to be a post or a pin of it, or a rope on one.</summary>
        private static bool Touches(Bounds rail, Bounds other)
        {
            Vector3 low = rail.min - new Vector3(Around, Around, Under), high = rail.max + Vector3.one * Around;
            return Enumerable.Range(0, 3).All(i => other.max[i] > low[i] && other.min[i] < high[i]);
        }

        /// <summary>The shape that people walk into, without them, or they would bump into nothing.</summary>
        internal static Mesh Without(Mesh walked, float length, float radius)
        {
            List<KeyValuePair<int, Bounds>> pieces = MeshParts.Boxes(walked, Matrix4x4.identity).ToList();
            HashSet<int> gone = Of(pieces.Select(p => new Piece { Box = p.Value, Name = "" }).ToList(), length, radius);
            return gone.Count == 0 || gone.Count == pieces.Count ? walked : MeshParts.Without(walked, gone.Select(i => pieces[i].Key).ToList());
        }

        /// <summary>Takes them off a copy of a mast.</summary>
        internal static void Strip(Transform mast, float length, float radius)
        {
            var pieces = new List<Piece>();
            var from = new List<KeyValuePair<MeshFilter, int>>(); // a part, and the number of the piece in its mesh
            foreach (MeshFilter part in mast.GetComponentsInChildren<MeshFilter>(true).Where(SparShape.IsSeen))
            {
                Matrix4x4 to = mast.worldToLocalMatrix * part.transform.localToWorldMatrix;
                foreach (KeyValuePair<int, Bounds> piece in MeshParts.Boxes(part.sharedMesh, to) ?? new Dictionary<int, Bounds> { { -1, SparShape.In(mast, part) } })
                {
                    pieces.Add(new Piece { Box = piece.Value, Name = part.name });
                    from.Add(new KeyValuePair<MeshFilter, int>(part, piece.Key));
                }
            }
            HashSet<int> gone = Of(pieces, length, radius);
            foreach (IGrouping<MeshFilter, int> part in Enumerable.Range(0, pieces.Count).GroupBy(i => from[i].Key).ToList())
            {
                List<int> off = part.Where(gone.Contains).ToList();
                if (off.Count == 0)
                    continue;
                if (off.Count < part.Count())
                    part.Key.sharedMesh = MeshParts.Without(part.Key.sharedMesh, off.Select(i => from[i].Value).ToList());
                else if (part.Key.transform != mast && part.Key.transform.childCount == 0)
                    Object.DestroyImmediate(part.Key.gameObject);
                else
                    part.Key.GetComponent<MeshRenderer>().enabled = false;
            }
        }
    }
}
