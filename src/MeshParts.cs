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
                made = Made(mesh, kept);
            return Cut[mesh] = made;
        }

        /// <summary>Leaves out the triangles of every joined piece that has a point which isn't near.</summary>
        public static int[][] Keep(Vector3[] points, int[][] triangles, bool[] near)
        {
            int[] piece = Pieces(points, triangles);
            var away = new HashSet<int>(triangles.SelectMany(t => t).Where(p => !near[p]).Select(p => piece[p]));
            return Without(triangles, piece, away);
        }

        private static int[][] Without(int[][] triangles, int[] piece, HashSet<int> left) =>
            triangles.Select(part => Enumerable.Range(0, part.Length / 3).Where(t => !left.Contains(piece[part[t * 3]]))
                .SelectMany(t => new[] { part[t * 3], part[t * 3 + 1], part[t * 3 + 2] }).ToArray()).ToArray();

        /// <summary>For each point, the joined piece that it belongs to.</summary>
        public static int[] Pieces(Vector3[] points, int[][] triangles)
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
            return Enumerable.Range(0, points.Length).Select(Root).ToArray();
        }

        // ---- The pieces of a mesh ----

        private static readonly Dictionary<Mesh, int[]> Joined = new Dictionary<Mesh, int[]>();
        private static readonly Dictionary<string, Mesh> Fewer = new Dictionary<string, Mesh>();

        /// <summary>The joined pieces of a mesh, each with the space it takes up in another frame. Null if the mesh can't be read.</summary>
        public static Dictionary<int, Bounds> Boxes(Mesh mesh, Matrix4x4 to)
        {
            if (!mesh.isReadable)
                return null;
            if (!Joined.TryGetValue(mesh, out int[] piece))
                Joined[mesh] = piece = Pieces(mesh.vertices, Triangles(mesh));
            var boxes = new Dictionary<int, Bounds>();
            Vector3[] points = mesh.vertices;
            foreach (int point in Triangles(mesh).SelectMany(t => t).Distinct())
            {
                Vector3 at = to.MultiplyPoint3x4(points[point]);
                if (!boxes.TryGetValue(piece[point], out Bounds box))
                    box = new Bounds(at, Vector3.zero);
                box.Encapsulate(at);
                boxes[piece[point]] = box;
            }
            return boxes;
        }

        /// <summary>The mesh without some of its pieces, as Boxes numbers them.</summary>
        public static Mesh Without(Mesh mesh, ICollection<int> pieces)
        {
            string key = mesh.GetInstanceID() + ":" + string.Join(",", pieces.OrderBy(p => p).Select(p => p.ToString()).ToArray());
            if (!Fewer.TryGetValue(key, out Mesh made) || !made)
                Fewer[key] = made = Made(mesh, Without(Triangles(mesh), Joined[mesh], new HashSet<int>(pieces)));
            return made;
        }

        /// <summary>The mesh with only those of its pieces. Null if there are none, or it can't be read.</summary>
        public static Mesh Only(Mesh mesh, Matrix4x4 to, Func<Bounds, bool> which)
        {
            Dictionary<int, Bounds> boxes = Boxes(mesh, to);
            List<int> others = boxes?.Where(b => !which(b.Value)).Select(b => b.Key).ToList();
            return others == null || others.Count == boxes.Count ? null : Without(mesh, others);
        }

        private static int[][] Triangles(Mesh mesh) => Enumerable.Range(0, mesh.subMeshCount).Select(mesh.GetTriangles).ToArray();

        private static Mesh Made(Mesh mesh, int[][] kept)
        {
            Mesh made = UnityEngine.Object.Instantiate(mesh);
            made.name = mesh.name + " (spar)";
            for (int i = 0; i < kept.Length; i++)
                made.SetTriangles(kept[i], i);
            // The points of what is left out are still there, and would count.
            Vector3[] points = mesh.vertices;
            int[] used = kept.SelectMany(t => t).ToArray();
            var box = new Bounds(points[used[0]], Vector3.zero);
            foreach (int point in used)
                box.Encapsulate(points[point]);
            made.bounds = box;
            return made;
        }

        // ---- A length of a spar ----

        /// <summary>How much of the way from low to high along z has something of these meshes near the axis, from 0 to 1.</summary>
        public static float Covered(IEnumerable<KeyValuePair<Mesh, Matrix4x4>> meshes, float low, float high, float reach)
        {
            var spans = new List<Vector2>();
            foreach (KeyValuePair<Mesh, Matrix4x4> part in meshes)
            {
                if (!part.Key.isReadable)
                {
                    Bounds box = part.Key.bounds;
                    float a = part.Value.MultiplyPoint3x4(box.min).z, b = part.Value.MultiplyPoint3x4(box.max).z;
                    spans.Add(new Vector2(Mathf.Min(a, b), Mathf.Max(a, b)));
                    continue;
                }
                Vector3[] points = part.Key.vertices.Select(part.Value.MultiplyPoint3x4).ToArray();
                spans.AddRange(Spans(points, Triangles(part.Key).SelectMany(t => t).ToArray(), reach));
            }
            return Share(spans, low, high);
        }

        private static IEnumerable<Vector2> Spans(Vector3[] points, int[] triangles, float reach)
        {
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
                if (new[] { a, b, c }.All(p => new Vector2(p.x, p.y).magnitude <= reach))
                    yield return new Vector2(Mathf.Min(a.z, b.z, c.z), Mathf.Max(a.z, b.z, c.z));
            }
        }

        /// <summary>How much of the way from low to high these spans cover together.</summary>
        public static float Share(IEnumerable<Vector2> spans, float low, float high)
        {
            float sum = 0f, at = low;
            foreach (Vector2 span in spans.Where(s => s.y > low && s.x < high).OrderBy(s => s.x))
            {
                sum += Mathf.Max(0f, Mathf.Min(span.y, high) - Mathf.Max(span.x, at));
                at = Mathf.Max(at, span.y);
            }
            return high > low ? sum / (high - low) : 0f;
        }

        private static readonly Dictionary<string, Mesh> Lengths = new Dictionary<string, Mesh>();

        /// <summary>The length of a spar from low to high, in the frame that it is measured in. Null if there is none of it there.</summary>
        /// <param name="tip">If no more than this is left above, it goes up to its own top.</param>
        public static Mesh Between(Mesh mesh, Matrix4x4 to, float low, float high, float tip, float reach)
        {
            if (!mesh.isReadable)
                return null;
            string key = $"{mesh.GetInstanceID()} {low:0.00} {high:0.00} {to.MultiplyPoint3x4(Vector3.zero):0.00}";
            if (Lengths.TryGetValue(key, out Mesh made) && made)
                return made;
            Vector3[] points = mesh.vertices.Select(to.MultiplyPoint3x4).ToArray();
            Vector3[] normals = mesh.normals.Select(n => to.MultiplyVector(n).normalized).ToArray();
            Vector2[] uv = mesh.uv;
            float top = points.Max(p => p.z);
            if (top - high < tip)
                high = top;
            var cut = new Cutter(points, normals.Length == points.Length ? normals : new Vector3[points.Length], uv.Length == points.Length ? uv : new Vector2[points.Length]);
            List<int>[] parts = Triangles(mesh).Select(t => cut.Cut(t, low, high, reach)).ToArray();
            if (parts.All(p => p.Count == 0))
                return null;
            made = new Mesh { name = mesh.name + " (length)", indexFormat = cut.Points.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            made.SetVertices(cut.Points);
            made.SetNormals(cut.Normals);
            made.SetUVs(0, cut.Uv);
            made.subMeshCount = parts.Length;
            for (int i = 0; i < parts.Length; i++)
                made.SetTriangles(parts[i], i);
            made.RecalculateBounds();
            made.RecalculateTangents();
            return Lengths[key] = made;
        }

        /// <summary>Cuts triangles off at two heights. The ends stay open where no cap is made, so each cut gets one.</summary>
        public class Cutter
        {
            public readonly List<Vector3> Points = new List<Vector3>(), Normals = new List<Vector3>();
            public readonly List<Vector2> Uv = new List<Vector2>();
            private readonly Vector3[] points, normals;
            private readonly Vector2[] uv;

            private struct Corner
            {
                public Vector3 At, Normal;
                public Vector2 Uv;
            }

            public Cutter(Vector3[] points, Vector3[] normals, Vector2[] uv)
            {
                this.points = points;
                this.normals = normals;
                this.uv = uv;
            }

            public List<int> Cut(int[] triangles, float low, float high, float reach)
            {
                var made = new List<int>();
                List<Corner> atLow = new List<Corner>(), atHigh = new List<Corner>();
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    List<Corner> shape = new[] { triangles[i], triangles[i + 1], triangles[i + 2] }
                        .Select(p => new Corner { At = points[p], Normal = normals[p], Uv = uv[p] }).ToList();
                    if (shape.Any(c => new Vector2(c.At.x, c.At.y).magnitude > reach))
                        continue;
                    shape = Clip(Clip(shape, low, 1f, atLow), high, -1f, atHigh);
                    for (int j = 1; j + 1 < shape.Count; j++)
                        made.AddRange(new[] { Add(shape[0]), Add(shape[j]), Add(shape[j + 1]) });
                }
                Cap(atLow, Vector3.back, made);
                Cap(atHigh, Vector3.forward, made);
                return made;
            }

            private int Add(Corner corner)
            {
                Points.Add(corner.At);
                Normals.Add(corner.Normal);
                Uv.Add(corner.Uv);
                return Points.Count - 1;
            }

            /// <param name="side">1 keeps what is above, -1 what is below.</param>
            private static List<Corner> Clip(List<Corner> shape, float height, float side, List<Corner> cuts)
            {
                var kept = new List<Corner>();
                for (int i = 0; i < shape.Count; i++)
                {
                    Corner a = shape[i], b = shape[(i + 1) % shape.Count];
                    float over = (a.At.z - height) * side, next = (b.At.z - height) * side;
                    if (over >= 0f)
                        kept.Add(a);
                    if (over >= 0f == next >= 0f)
                        continue;
                    float share = over / (over - next);
                    var cut = new Corner { At = Vector3.Lerp(a.At, b.At, share), Normal = Vector3.Lerp(a.Normal, b.Normal, share).normalized, Uv = Vector2.Lerp(a.Uv, b.Uv, share) };
                    kept.Add(cut);
                    cuts.Add(cut);
                }
                return kept;
            }

            /// <summary>A spar is round, so a fan about the middle closes it.</summary>
            private void Cap(List<Corner> edge, Vector3 facing, List<int> made)
            {
                if (edge.Count < 3)
                    return;
                Vector3 middle = edge.Aggregate(Vector3.zero, (sum, c) => sum + c.At) / edge.Count;
                List<Corner> round = edge.OrderBy(c => Mathf.Atan2(c.At.y - middle.y, c.At.x - middle.x)).ToList();
                for (int i = 0; i < round.Count; i++)
                {
                    Corner a = round[i], b = round[(i + 1) % round.Count];
                    a.Normal = b.Normal = facing;
                    int center = Add(new Corner { At = middle, Normal = facing, Uv = a.Uv }), first = Add(a), second = Add(b);
                    made.AddRange(facing.z > 0f ? new[] { center, first, second } : new[] { center, second, first });
                }
            }
        }
    }
}
