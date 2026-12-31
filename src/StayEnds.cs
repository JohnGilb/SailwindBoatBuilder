using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>What a stay's end is made fast to where the Captain points. In the ship's frame.</summary>
    public static class StayEnds
    {
        /// <summary>How far beside a mast one may point and still mean it.</summary>
        private const float MastReach = 0.2f;
        private const float MarkReach = 0.4f, Centre = 0.3f;

        /// <summary>From the top of a mast to where a stay goes round its head.</summary>
        public const float HeadGap = 0.3f;

        /// <param name="way">Where the mouse points, from there. Length 1.</param>
        /// <param name="hull">The point of the ship under the mouse, or null.</param>
        /// <param name="marks">Good places on the hull, to snap to.</param>
        /// <param name="moving">The stay whose end it is, if there is one yet.</param>
        /// <returns>Null if there is nothing to make it fast to.</returns>
        public static Anchor Pick(ShipLayout layout, IRigCatalog catalog, Vector3 from, Vector3 way, Vector3? hull,
            IEnumerable<Vector3> marks, StaySpec moving, bool snap)
        {
            float nearest = hull == null ? float.MaxValue : Vector3.Dot(hull.Value - from, way);
            Anchor picked = hull == null ? null : Anchor.Hull(hull.Value);
            List<Anchor> others = layout.Stays.Where(s => s != moving).SelectMany(s => new[] { s.From, s.To }).Where(a => a != null).ToList();
            if (snap)
            {
                if (picked != null && Mathf.Abs(picked.At.x) < Centre)
                    picked.At.x = 0f;
                // A mark counts from the side too, as what is there may have nothing to point at.
                Vector3[] seen = marks.Concat(others.Where(a => string.IsNullOrEmpty(a.On)).Select(a => a.At)).Where(m =>
                {
                    float ahead = Vector3.Dot(m - from, way);
                    return ahead > 0f && ahead < nearest + MarkReach && (m - (from + way * ahead)).magnitude < MarkReach;
                }).OrderBy(m => Vector3.Cross(m - from, way).magnitude).Take(1).ToArray();
                if (seen.Length > 0)
                {
                    picked = Anchor.Hull(seen[0]);
                    nearest = Vector3.Dot(seen[0] - from, way);
                }
            }
            foreach (MastSpec mast in layout.Masts)
            {
                MastInfo stock = catalog.Mast(mast.Template);
                if (stock == null || !Along(mast, stock.Length * mast.Scale, from, way, out float up, out float ahead, out float beside)
                    || beside > stock.Radius * mast.Scale + MastReach || ahead > nearest + MastReach)
                    continue;
                nearest = ahead;
                picked = OnMast(mast, stock, up);
                if (!snap)
                    continue;
                float[] places = others.Where(a => a.On == mast.Name).Select(a => a.At.y * mast.Scale)
                    .Concat(new[] { stock.Length * mast.Scale - HeadGap }).Where(h => Mathf.Abs(h - up) < MarkReach)
                    .OrderBy(h => Mathf.Abs(h - up)).Take(1).ToArray();
                if (places.Length > 0)
                    picked = OnMast(mast, stock, places[0]);
            }
            return picked;
        }

        /// <param name="up">Metres from the mast's foot.</param>
        public static Anchor OnMast(MastSpec mast, MastInfo stock, float up) =>
            Anchor.OnMast(mast, Vector3.up * Mathf.Clamp(up / mast.Scale, 0f, stock.Length));

        /// <summary>The nearest of the good places on the hull, or the next one forward (step 1) or aft (-1). Null if there is none.</summary>
        public static Vector3? Mark(IEnumerable<Vector3> marks, Vector3 at, int step)
        {
            const float there = 0.01f;
            Vector3[] row = marks.OrderBy(m => m.z).ThenBy(m => m.x).ThenBy(m => m.y).ToArray();
            if (row.Length == 0)
                return null;
            int now = System.Array.IndexOf(row, row.OrderBy(m => (m - at).sqrMagnitude).First());
            int next = step == 0 ? now
                : (row[now] - at).magnitude < there ? now + step
                : step > 0 ? System.Array.FindIndex(row, m => m.z > at.z) : System.Array.FindLastIndex(row, m => m.z < at.z);
            return next < 0 || next >= row.Length ? (Vector3?)null : row[next];
        }

        /// <summary>Where a line of sight passes closest to a mast. False if it looks along the mast, or away from it.</summary>
        internal static bool Along(MastSpec mast, float length, Vector3 from, Vector3 way, out float up, out float ahead, out float beside)
        {
            Vector3 axis = StayMath.Turned(mast.Lean, Vector3.up), off = from - mast.Foot;
            float same = Vector3.Dot(way, axis);
            up = ahead = beside = 0f;
            if (1f - same * same < 0.001f)
                return false;
            up = Mathf.Clamp((Vector3.Dot(axis, off) - same * Vector3.Dot(way, off)) / (1f - same * same), 0f, length);
            Vector3 at = mast.Foot + axis * up;
            ahead = Vector3.Dot(way, at - from);
            beside = (from + way * ahead - at).magnitude;
            return ahead > 0f;
        }
    }
}
