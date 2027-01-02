using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// How long and thick a stock mast or stay is, in its own units: its origin is near the top, and it hangs down its z axis.
    /// </summary>
    public struct SparShape
    {
        /// <summary>From its origin down to its foot.</summary>
        public float Length;
        /// <summary>From its origin up to the very top: some have a pole there. Negative if it begins lower.</summary>
        public float Above;
        public float Radius;
        public Vector3 Center;

        /// <summary>Colliders of the game's own masts are up to 25% shorter than what one sees of them.</summary>
        private const float Alike = 0.3f;

        /// <summary>
        /// Usually its model tells. But a ship mod may build on another ship's mast, hide the model that came with it, and hang
        /// its own below (the Starling is made from the cutter). The game itself needs the collider, so that one was fitted.
        /// </summary>
        public static bool UseCollider(bool modelShown, float model, float collider) =>
            !modelShown && collider > 0f && Mathf.Abs(collider - model) > Alike * model;

        /// <summary>False if it has no model of its own.</summary>
        public static bool Read(GameObject spar, out SparShape shape)
        {
            if (!ReadWithoutTimber(spar, out shape))
                return false;
            float length = WithTimber(spar, shape);
            if (length > shape.Length)
            {
                shape.Length = length;
                shape.Center = new Vector3(shape.Center.x, shape.Center.y, (shape.Above - length) / 2f);
            }
            return true;
        }

        // A mast's shape doesn't change, and it is asked for all the time.
        private static readonly Dictionary<GameObject, float> Timber = new Dictionary<GameObject, float>();

        /// <summary>
        /// A model without a renderer is never drawn: it only tells the game where sails hang. Lowland Craft's end at the deck, while
        /// the mast that one sees goes down to the keel.
        /// </summary>
        private static float WithTimber(GameObject spar, SparShape shape)
        {
            var mast = spar.GetComponent<Mast>();
            if (!mast || mast.onlyStaysails || !spar.GetComponent<MeshFilter>() || spar.GetComponent<Renderer>())
                return shape.Length;
            if (Timber.TryGetValue(spar, out float known))
                return known;
            List<MeshFilter> seen = Below(spar).ToList();
            if (seen.Count == 0)
                return shape.Length; // perhaps her mod isn't done with it yet
            return Timber[spar] = DownTo(shape.Length, shape.Radius, seen.SelectMany(f =>
                MeshParts.Boxes(f.sharedMesh, spar.transform.worldToLocalMatrix * f.transform.localToWorldMatrix)?.Values.ToArray() ?? new[] { In(spar.transform, f) }));
        }

        /// <summary>The length of a mast with the timber that goes on below its foot. What is beside it, wider or only a rope doesn't count.</summary>
        public static float DownTo(float length, float radius, IEnumerable<Bounds> pieces)
        {
            const float gap = 0.1f, least = 0.25f; // no more than a step or a collar
            List<Bounds> timber = pieces.Where(p => new Vector2(p.center.x, p.center.y).magnitude < radius * 0.6f
                && Mathf.Max(p.extents.x, p.extents.y) < radius * 2.5f && Mathf.Min(p.extents.x, p.extents.y) > radius * 0.5f).ToList();
            float foot = -length;
            while (timber.Any(p => p.max.z > foot - gap && p.min.z < foot))
                foot = timber.Where(p => p.max.z > foot - gap).Min(p => p.min.z);
            return -foot - length > least ? -foot : length;
        }

        /// <summary>As Read, but without the timber below the model, as versions 0.2 to 0.5 did.</summary>
        internal static bool ReadWithoutTimber(GameObject spar, out SparShape shape)
        {
            if (!ReadModel(spar, out shape))
                return ReadChild(spar, out shape);
            var renderer = spar.GetComponent<Renderer>();
            var col = spar.GetComponent<CapsuleCollider>();
            if (col && col.direction == 2 && UseCollider(!renderer || renderer.enabled, shape.Length, col.height / 2f - col.center.z))
                shape = new SparShape { Length = col.height / 2f - col.center.z, Above = col.height / 2f + col.center.z, Radius = col.radius, Center = col.center };
            return true;
        }

        /// <summary>
        /// The model of a mast or stay. Some ship mods hang it below (the Starling's topmast and brig masts, Lowland Craft's stays),
        /// or keep it elsewhere on the ship and list it with the part one orders (the Harun's). Null if there is none to be found,
        /// as when a whole rig is one model (the Swan's).
        /// </summary>
        public static MeshFilter Model(GameObject spar)
        {
            var own = spar.GetComponent<MeshFilter>();
            if (own && own.sharedMesh)
                return own;
            var mast = spar.GetComponent<Mast>();
            if (!mast) // a copy of a model
                return Below(spar).OrderByDescending(f => Around(spar.transform, f).size.z).FirstOrDefault();
            if (mast.onlyStaysails)
                return Longest(spar, mast, Below(spar)) ?? Longest(spar, mast, Listed(spar));
            var col = spar.GetComponent<CapsuleCollider>();
            Vector2 ends = col && col.direction == 2 ? new Vector2(col.center.z - col.height / 2f, col.center.z + col.height / 2f) : Vector2.zero;
            return spar.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh && f.GetComponent<MeshRenderer>() is MeshRenderer r && r && r.enabled
                    && !IsGear(f) && (IsAlong(In(spar.transform, f), mast.mastHeight) || HasEnds(In(spar.transform, f), ends)))
                .OrderByDescending(f => In(spar.transform, f).size.z).FirstOrDefault() ?? Longest(spar, mast, Listed(spar));
        }

        private static IEnumerable<MeshFilter> Below(GameObject spar) => spar.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh
            && f.GetComponent<MeshRenderer>() && !IsGear(f));

        /// <summary>Sails, winches and ropes. One that hangs down along its mast would look like a pole.</summary>
        private static bool IsGear(MeshFilter part) => part.GetComponentsInParent<Sail>(true).Length > 0
            || part.GetComponentsInParent<GPButtonRopeWinch>(true).Length > 0 || part.GetComponentsInParent<ClothRope>(true).Length > 0;

        /// <summary>What comes and goes with the spar, but isn't below it.</summary>
        private static IEnumerable<MeshFilter> Listed(GameObject spar)
        {
            var option = spar.GetComponent<BoatPartOption>();
            return option && option.childOptions != null ? option.childOptions.Where(c => c && !c.transform.IsChildOf(spar.transform) && !c.GetComponent<BoatPartOption>())
                .Select(c => c.GetComponent<MeshFilter>()).Where(f => f && f.sharedMesh && f.GetComponent<MeshRenderer>()) : Enumerable.Empty<MeshFilter>();
        }

        private static MeshFilter Longest(GameObject spar, Mast mast, IEnumerable<MeshFilter> among) => among
            .Select(f => new KeyValuePair<MeshFilter, Bounds>(f, Around(spar.transform, f))).Where(f => IsAlong(f.Value, mast.mastHeight))
            .OrderByDescending(f => f.Value.size.z).Select(f => f.Key).FirstOrDefault();

        /// <summary>
        /// For a spar whose model is kept elsewhere: that, and the irons, bands and the like that belong to it. Its shrouds don't,
        /// as they fit only one place. None for any other spar.
        /// </summary>
        public static List<GameObject> Pieces(GameObject spar)
        {
            const float reach = 1f;
            MeshFilter model = Model(spar);
            return !model || model.transform.IsChildOf(spar.transform) ? new List<GameObject>()
                : Listed(spar).Where(f => f == model || Reach(Around(spar.transform, f)) < reach).Select(f => f.gameObject).ToList();
        }

        private static float Reach(Bounds box) => new Vector2(Mathf.Abs(box.center.x) + box.extents.x, Mathf.Abs(box.center.y) + box.extents.y).magnitude;

        /// <summary>Something that comes with the spar, but isn't below it, goes down from it to the ship's side.</summary>
        public static bool ListsRopesToTheSide(GameObject spar, float length)
        {
            const float side = 1f;
            return Listed(spar).Select(f => Around(spar.transform, f)).Any(b => Reach(b) > side && b.size.z > length * 0.4f);
        }

        private static readonly Dictionary<Mesh, Vector3[]> Points = new Dictionary<Mesh, Vector3[]>();

        /// <summary>
        /// The space a part takes up in the spar's frame, by its points. A box would do for one that lies along its own axes, but
        /// these are drawn in the ship's, and the spar may be raked.
        /// </summary>
        private static Bounds Around(Transform spar, MeshFilter part)
        {
            Mesh mesh = part.sharedMesh;
            if (!mesh.isReadable)
                return In(spar, part);
            if (!Points.TryGetValue(mesh, out Vector3[] points))
                Points[mesh] = points = mesh.vertices;
            if (points.Length == 0)
                return new Bounds();
            Matrix4x4 to = spar.worldToLocalMatrix * part.transform.localToWorldMatrix;
            Vector3 least = to.MultiplyPoint3x4(points[0]), most = least;
            foreach (Vector3 point in points)
            {
                Vector3 at = to.MultiplyPoint3x4(point);
                least = Vector3.Min(least, at);
                most = Vector3.Max(most, at);
            }
            var box = new Bounds();
            box.SetMinMax(least, most);
            return box;
        }

        /// <summary>As long as what sails hang on, slim, and round the mast's own axis.</summary>
        public static bool IsAlong(Bounds model, float band) =>
            band > 0f && model.size.z >= band * 0.8f && Mathf.Max(model.extents.x, model.extents.y) < 1f
            && new Vector2(model.center.x, model.center.y).magnitude < 0.5f;

        /// <summary>It ends where the mast's collider does. Then it may have crosstrees, too.</summary>
        /// <param name="ends">Foot and top.</param>
        public static bool HasEnds(Bounds model, Vector2 ends)
        {
            const float near = 0.8f;
            return ends.y > ends.x && Mathf.Abs(model.min.z - ends.x) < near && Mathf.Abs(model.max.z - ends.y) < near
                && model.min.x < 0f && model.max.x > 0f && model.min.y < 0f && model.max.y > 0f;
        }

        /// <summary>The pole that one sees of a mast. Its model may be another ship's, and hidden. Null if there is none.</summary>
        internal static MeshFilter SeenPole(Mast mast) => Below(mast.gameObject).Concat(Listed(mast.gameObject))
            .Where(f => IsSeen(f) && IsAlong(Around(mast.transform, f), mast.mastHeight)).OrderByDescending(f => Around(mast.transform, f).size.z).FirstOrDefault();

        /// <summary>A mesh without a renderer is only there to be measured.</summary>
        internal static bool IsSeen(MeshFilter part) => part.sharedMesh && part.GetComponent<MeshRenderer>() is MeshRenderer looks && looks && looks.enabled;

        /// <summary>How much of the spar's length a part covers.</summary>
        internal static float Span(Transform spar, MeshFilter part) => In(spar, part).size.z;

        internal static Bounds In(Transform spar, MeshFilter part)
        {
            Bounds box = part.sharedMesh.bounds;
            Bounds? all = null;
            for (int corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                Vector3 at = spar.InverseTransformPoint(part.transform.TransformPoint(box.center + Vector3.Scale(box.extents, side)));
                if (all == null)
                    all = new Bounds(at, Vector3.zero);
                Bounds grown = all.Value;
                grown.Encapsulate(at);
                all = grown;
            }
            return all.Value;
        }

        /// <summary>Its collider tells the thickness, if it has one: the model may have a cap or a hoop on it.</summary>
        private static bool ReadChild(GameObject spar, out SparShape shape)
        {
            shape = new SparShape();
            MeshFilter model = Model(spar);
            if (!model)
                return false;
            var mast = spar.GetComponent<Mast>();
            Bounds bounds = mast && !mast.onlyStaysails && model.transform.IsChildOf(spar.transform) ? In(spar.transform, model) : Around(spar.transform, model);
            var col = spar.GetComponent<CapsuleCollider>();
            float radius = col && col.direction == 2 ? col.radius : Mathf.Min(bounds.extents.x, bounds.extents.y, bounds.size.z * 0.015f);
            shape = new SparShape { Length = -bounds.min.z, Above = bounds.max.z, Radius = radius, Center = bounds.center };
            return true;
        }

        /// <summary>By the model alone, as versions before 0.2 did.</summary>
        public static bool ReadModel(GameObject spar, out SparShape shape)
        {
            shape = new SparShape();
            var filter = spar.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh)
                return false;
            Bounds bounds = filter.sharedMesh.bounds;
            shape = new SparShape { Length = -bounds.min.z, Above = bounds.max.z, Radius = Mathf.Min(bounds.extents.x, bounds.extents.y), Center = bounds.center };
            return true;
        }
    }
}
