using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Where a stay runs, and whether it can carry a sail. In the ship's frame.</summary>
    public static class StayMath
    {
        public const float MostAcross = 20f, LeastSlope = 15f, MostSlope = 75f;

        /// <summary>The part of a made stay that its end fittings take, both together.</summary>
        public const float Fittings = 0.3f;

        /// <summary>False if a mast it holds on to isn't there.</summary>
        public static bool Ends(ShipLayout layout, StaySpec stay, out Vector3 upper, out Vector3 lower)
        {
            lower = Vector3.zero;
            if (!PointOf(layout, stay.From, out upper) || !PointOf(layout, stay.To, out lower))
                return false;
            if (lower.y > upper.y)
            {
                Vector3 swap = upper;
                upper = lower;
                lower = swap;
            }
            return true;
        }

        /// <summary>Where an end is. False if its mast isn't there.</summary>
        public static bool PointOf(ShipLayout layout, Anchor anchor, out Vector3 point)
        {
            point = Vector3.zero;
            if (anchor == null)
                return false;
            point = anchor.At;
            if (string.IsNullOrEmpty(anchor.On))
                return true;
            MastSpec mast = layout.Masts.FirstOrDefault(m => m.Name == anchor.On);
            if (mast == null)
                return false;
            point = mast.Foot + Turned(mast.Lean, anchor.At * mast.Scale);
            return true;
        }

        /// <summary>Why it can't carry a sail, or null.</summary>
        public static string CantCarry(Vector3 upper, Vector3 lower)
        {
            Vector3 along = upper - lower;
            float level = new Vector2(along.x, along.z).magnitude;
            float across = Mathf.Atan2(Mathf.Abs(along.x), Mathf.Abs(along.z)) * Mathf.Rad2Deg;
            float slope = Mathf.Atan2(along.y, level) * Mathf.Rad2Deg;
            if (slope > MostSlope)
                return $"it is too steep ({slope:0}°, at most {MostSlope:0}°)";
            if (slope < LeastSlope)
                return $"it is too flat ({slope:0}°, at least {LeastSlope:0}°)";
            return across > MostAcross ? $"it runs too far across the ship ({across:0}°, at most {MostAcross:0}°)" : null;
        }

        /// <summary>
        /// True if two stays touch, other than close to an end of both, where they may be made fast together, and also if
        /// they run in the same place.
        /// </summary>
        public static bool Cross(Vector3 upper, Vector3 lower, Vector3 otherUpper, Vector3 otherLower, float room)
        {
            const float together = 0.5f, same = 0.1f;
            if ((upper - otherUpper).magnitude < same && (lower - otherLower).magnitude < same)
                return true;
            Closest(upper, lower, otherUpper, otherLower, out Vector3 on, out Vector3 onOther);
            return (on - onOther).magnitude < room
                   && !(Mathf.Min((on - upper).magnitude, (on - lower).magnitude) < together
                        && Mathf.Min((onOther - otherUpper).magnitude, (onOther - otherLower).magnitude) < together);
        }

        /// <summary>Where two pieces of line come closest.</summary>
        private static void Closest(Vector3 a, Vector3 aEnd, Vector3 b, Vector3 bEnd, out Vector3 onA, out Vector3 onB)
        {
            Vector3 u = aEnd - a, v = bEnd - b, w = a - b;
            float uu = Vector3.Dot(u, u), uv = Vector3.Dot(u, v), vv = Vector3.Dot(v, v), uw = Vector3.Dot(u, w), vw = Vector3.Dot(v, w);
            float apart = uu * vv - uv * uv;
            float s = apart < 0.0001f * uu * vv ? 0f : Mathf.Clamp01((uv * vw - vv * uw) / apart);
            float t = vv < 0.0001f ? 0f : (uv * s + vw) / vv;
            if (t < 0f || t > 1f)
            {
                t = Mathf.Clamp01(t);
                s = uu < 0.0001f ? 0f : Mathf.Clamp01((uv * t - uw) / uu);
            }
            onA = a + u * s;
            onB = b + v * t;
        }

        /// <summary>A point in the ship's frame, as an anchor on this mast keeps it.</summary>
        public static Vector3 OnMast(MastSpec mast, Vector3 point) => TurnedBack(mast.Lean, point - mast.Foot) / mast.Scale;

        /// <param name="length">Of the mast before scaling.</param>
        public static float DistanceToMast(MastSpec mast, float length, Vector3 point)
        {
            Vector3 at = OnMast(mast, point);
            return (at - Vector3.up * Mathf.Clamp(at.y, 0f, length)).magnitude * mast.Scale;
        }

        /// <summary>The ends of a stock stay. Its origin is at the top; the rope hangs down its own z axis.</summary>
        public static void EndsOf(Transform ship, Mast stay, out Vector3 upper, out Vector3 lower)
        {
            Bounds rope = stay.GetComponent<MeshFilter>().sharedMesh.bounds;
            float far = Reversed(stay) ? rope.max.z : rope.min.z;
            Vector3 origin = ship.InverseTransformPoint(stay.transform.position);
            Vector3 end = ship.InverseTransformPoint(stay.transform.TransformPoint(Vector3.forward * far));
            upper = origin.y >= end.y ? origin : end;
            lower = origin.y >= end.y ? end : origin;
        }

        /// <summary>One stock stay lies the other way round (the large dhow's low mainstay), so its model can't be used as is.</summary>
        public static bool Reversed(Mast stay)
        {
            Bounds rope = stay.GetComponent<MeshFilter>().sharedMesh.bounds;
            return rope.max.z > -rope.min.z;
        }

        // As Quaternion.Euler turns a point (z, then x, then y). That one only works inside the game, and these are tested outside.
        public static Vector3 Turned(Vector3 degrees, Vector3 v) => AboutY(degrees.y, AboutX(degrees.x, AboutZ(degrees.z, v)));

        public static Vector3 TurnedBack(Vector3 degrees, Vector3 v) => AboutZ(-degrees.z, AboutX(-degrees.x, AboutY(-degrees.y, v)));

        private static Vector3 AboutX(float degrees, Vector3 v)
        {
            Pair(degrees, v.y, v.z, out float y, out float z);
            return new Vector3(v.x, y, z);
        }

        private static Vector3 AboutY(float degrees, Vector3 v)
        {
            Pair(degrees, v.z, v.x, out float z, out float x);
            return new Vector3(x, v.y, z);
        }

        private static Vector3 AboutZ(float degrees, Vector3 v)
        {
            Pair(degrees, v.x, v.y, out float x, out float y);
            return new Vector3(x, y, v.z);
        }

        private static void Pair(float degrees, float a, float b, out float turnedA, out float turnedB)
        {
            float cos = Mathf.Cos(degrees * Mathf.Deg2Rad), sin = Mathf.Sin(degrees * Mathf.Deg2Rad);
            turnedA = a * cos - b * sin;
            turnedB = a * sin + b * cos;
        }
    }
}
