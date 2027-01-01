using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Many of the game's jibs are made fast to their stay at every second point of the luff only, so that the wind folds the
    /// edge in and out between them. On our stays the points between are made fast too.
    /// </summary>
    public static class Luff
    {
        private const float InLine = 0.005f, Fixed = 0.001f; // InLine as a part of the sail's size
        private const int Many = 200; // no luff of the game's has nearly as many

        public static void MakeFast(Sail sail)
        {
            Cloth cloth = sail.cloth;
            var skin = cloth ? cloth.GetComponent<SkinnedMeshRenderer>() : null;
            if (sail.category != SailCategory.staysail || !skin || !skin.sharedMesh || !skin.sharedMesh.isReadable)
                return;
            Vector3[] rest = skin.sharedMesh.vertices;
            ClothSkinningCoefficient[] points = cloth.coefficients;
            if (points.Length != rest.Length)
                return; // the cloth merged some, so we can't tell which is which
            int[] loose = Loose(rest, points.Select(p => p.maxDistance < Fixed).ToArray());
            if (loose.Length == 0)
                return;
            foreach (int i in loose)
                points[i].maxDistance = 0f;
            cloth.coefficients = points;
        }

        /// <summary>The loose points between the first and last fast one of the luff: the line that has the most fast points on it.</summary>
        public static int[] Loose(Vector3[] rest, bool[] fast)
        {
            int[] held = Enumerable.Range(0, rest.Length).Where(i => fast[i]).ToArray();
            if (held.Length < 3 || held.Length > Many)
                return new int[0];
            Vector3 least = rest[0], most = rest[0];
            foreach (Vector3 at in rest)
            {
                least = Vector3.Min(least, at);
                most = Vector3.Max(most, at);
            }
            float near = (most - least).magnitude * InLine;

            int first = 0, last = 0, best = 2;
            float longest = 0f;
            foreach (int a in held)
                foreach (int b in held.Where(h => h > a))
                {
                    int on = held.Count(h => IsBetween(rest[h], rest[a], rest[b], near));
                    float length = (rest[b] - rest[a]).magnitude;
                    if (on < best || on == best && length <= longest)
                        continue;
                    best = on;
                    longest = length;
                    first = a;
                    last = b;
                }
            return best < 3 ? new int[0]
                : Enumerable.Range(0, rest.Length).Where(i => !fast[i] && IsBetween(rest[i], rest[first], rest[last], near)).ToArray();
        }

        private static bool IsBetween(Vector3 at, Vector3 from, Vector3 to, float near)
        {
            Vector3 along = to - from;
            float length = along.magnitude;
            if (length <= near)
                return false;
            float way = Vector3.Dot(at - from, along) / length;
            return way >= -near && way <= length + near && (from + along * (way / length) - at).magnitude <= near;
        }
    }
}
