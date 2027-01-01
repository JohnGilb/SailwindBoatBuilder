using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Takes a mesh apart where it isn't joined. Some ship mods draw a mast and something that goes off to the ship's side or stern
    /// in one mesh (the lemsteraak's mizzens and the spar for their sheet). The mast can go elsewhere, and the rest can't.
    /// </summary>
    public static class MeshParts
    {
        private static readonly Dictionary<Mesh, Mesh> Cut = new Dictionary<Mesh, Mesh>();

        /// <summary>The joined pieces that stay within reach of the spar's axis all along. Null if there are none, or the mesh can't be read.</summary>
        /// <param name="toSpar">From the mesh to the spar's frame, whose z axis the spar lies along.</param>
        public static Mesh Near(Mesh mesh, Matrix4x4 toSpar, float reach)
        {
            if (!mesh.isReadable)
                return null;
            if (Cut.TryGetValue(mesh, out Mesh made)) // a mesh belongs to one mast
                return made;
            Vector3[] points = mesh.vertices;
            var near = new bool[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 at = toSpar.MultiplyPoint3x4(points[i]);
                near[i] = new Vector2(at.x, at.y).magnitude <= reach;
            }
            int[][] kept = Keep(points, Enumerable.Range(0, mesh.subMeshCount).Select(mesh.GetTriangles).ToArray(), near);
            if (kept.Any(t => t.Length > 0))
            {
                made = UnityEngine.Object.Instantiate(mesh);
                made.name = mesh.name + " (spar)";
                for (int i = 0; i < kept.Length; i++)
                    made.SetTriangles(kept[i], i);
                // The points of what is left out are still there, and would count.
                int[] used = kept.SelectMany(t => t).ToArray();
                var box = new Bounds(points[used[0]], Vector3.zero);
                foreach (int point in used)
                    box.Encapsulate(points[point]);
                made.bounds = box;
            }
            return Cut[mesh] = made;
        }

        /// <summary>Leaves out the triangles of every joined piece that has a point which isn't near.</summary>
        public static int[][] Keep(Vector3[] points, int[][] triangles, bool[] near)
        {
            // Points are doubled along edges and seams, so those in the same place are one.
            var places = new Dictionary<Vector3, int>();
            var joined = new int[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var place = new Vector3((float)Math.Round(points[i].x, 3), (float)Math.Round(points[i].y, 3), (float)Math.Round(points[i].z, 3));
                if (!places.TryGetValue(place, out int first))
                    places[place] = first = i;
                joined[i] = first;
            }
            int Root(int i)
            {
                while (joined[i] != i)
                    i = joined[i] = joined[joined[i]];
                return i;
            }
            foreach (int[] part in triangles)
                for (int i = 0; i + 2 < part.Length; i += 3)
                {
                    joined[Root(part[i + 1])] = Root(part[i]);
                    joined[Root(part[i + 2])] = Root(part[i]);
                }
            var away = new HashSet<int>(triangles.SelectMany(t => t).Where(p => !near[p]).Select(Root));
            return triangles.Select(part => Enumerable.Range(0, part.Length / 3).Where(t => !away.Contains(Root(part[t * 3])))
                .SelectMany(t => new[] { part[t * 3], part[t * 3 + 1], part[t * 3 + 2] }).ToArray()).ToArray();
        }
    }
}
