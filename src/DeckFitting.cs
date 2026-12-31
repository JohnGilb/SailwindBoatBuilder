using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A fitting of the ship's own that can stand elsewhere on deck: a helm or a bilge pump. It isn't copied but moved, so it keeps its link
    /// to the rudder. The wheel sets its own angles in every frame, and the stand is often not its parent, so all that
    /// belongs together goes under a pivot, which is moved. The same with its shape in the copy that people walk on.
    /// </summary>
    public class DeckFitting
    {
        /// <summary>The path of its first part below the ship's model: how a layout knows it.</summary>
        public string Key;
        public string Name;
        /// <summary>Where it stood as she was built: the middle of its foot. In the ship's frame.
        /// Only the editor needs it, and only near her are there colliders to find her deck with.</summary>
        public Vector3 Home
        {
            get
            {
                if (home == null)
                {
                    // Where one stands at it. A pump goes down through the deck, and may be close to a wall.
                    var hull = new Hull(ship);
                    // Unless it stands on what is right below it, at a height one can work it from.
                    const float reach = 1.5f;
                    if (IsPump && hub.y - Box.min.y < reach && hull.FloorsWithout(hub.x, hub.z, this).Any(y => Mathf.Abs(y - Box.min.y) < 0.05f))
                        return (home = new Vector3(hub.x, Box.min.y, hub.z)).Value;
                    Vector2[] sides = IsPump ? new[] { new Vector2(0f, -0.6f), new Vector2(0f, 0.6f), new Vector2(-0.6f, 0f), new Vector2(0.6f, 0f) } : new[] { new Vector2(0f, -0.8f) };
                    List<float> decks = sides.Select(s => hull.FloorsWithout(hub.x + s.x, hub.z + s.y, this).Where(y => y < hub.y - 0.3f).ToList())
                        .Where(f => f.Count > 0).Select(f => f.Max()).OrderBy(y => y).ToList();
                    float deck = decks.Count > 0 ? decks[decks.Count / 2] : Box.min.y;
                    home = new Vector3(hub.x, deck, hub.z);
                }
                return home.Value;
            }
        }

        private Vector3? home;
        private readonly Vector3 hub;
        /// <summary>As it stands at home, in the ship's frame.</summary>
        public Bounds Box;
        public readonly List<Transform> Parts = new List<Transform>();
        private readonly List<Transform> twins = new List<Transform>();

        private struct Place
        {
            public Transform Part, Parent;
            public int Order;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
        }

        private readonly List<Place> places = new List<Place>();
        private BoatRefs ship;
        private Transform pivot, walkPivot;

        public bool IsMoved => pivot;

        /// <summary>It is on her now. Some helms and pumps are parts one orders.</summary>
        public bool IsFitted => Parts.Any(p => p && p.gameObject.activeSelf && Handles(p).Any(h => IsOn(h.transform)));

        public bool IsPump { get; private set; }

        /// <summary>What one takes hold of.</summary>
        private IEnumerable<Component> Handles(Transform part) => HandlesOf(part, IsPump);

        private static IEnumerable<Component> HandlesOf(Transform part, bool pump) => pump
            ? part.GetComponentsInChildren<BilgePump>(true).Cast<Component>() : part.GetComponentsInChildren<GPButtonSteeringWheel>(true);

        private bool IsOn(Transform part)
        {
            for (; part && part != ship.transform; part = part.parent)
                if (!part.gameObject.activeSelf)
                    return false;
            return true;
        }

        public bool Owns(Transform part) => twins.Any(t => t && part.IsChildOf(t));

        /// <summary>Everything one can see of it.</summary>
        public IEnumerable<Renderer> Looks() => Parts.Where(p => p).SelectMany(p => p.GetComponentsInChildren<Renderer>()).Where(r => r.enabled);

        // ---- Which there are ----

        /// <summary>
        /// The stands of the game's own ships, by scene index: one line for each helm, with the parts that make it up. The first is
        /// its key.
        /// </summary>
        private static readonly Dictionary<int, string[][]> Known = new Dictionary<int, string[][]>
        {
            // The main sheet's block sits on the small dhow's post.
            { 10, new[] { new[] { "steering_wheel", "Cube_004", "rope_holder", "rope_att_angle_extension" } } },
            { 20, new[] { new[] { "steering_wheel", "steering_wheel (big)", "structure/Cube_005" } } }, // one or the other wheel
            { 30, new[] { new[] { "steering_wheel_A", "structure/steering_wheel_tower_A" } } },
            { 40, new[] { new[] { "steering_wheel", "structure/Cube_004" } } },
            { 50, new[] { new[] { "helm_base__bottom" }, new[] { "helm_base__top" } } },
            { 70, new[] { new[] { "steering wheel holder" }, new[] { "steering wheel holder back" } } },
            { 80, new[] { new[] { "steering_wheel", "structure/steering_wheel_holder" } } },
            { 90, new[] { new[] { "steering_wheel", "structure/steering_wheel_holder" } } }
        };

        /// <summary>Their pumps, each one part with everything on it.</summary>
        private static readonly Dictionary<int, string[]> KnownPumps = new Dictionary<int, string[]>
        {
            { 10, new string[0] },
            { 20, new[] { "bilge pumps/bilge_pump_A" } },
            { 30, new[] { "bilge pumps (1)/bilge_pump_A" } },
            { 40, new string[0] },
            { 50, new[] { "bilge pumps (stern/bilge_pump_M", "bilge pumps (midship/bilge_pump_M" } },
            { 70, new[] { "bilge pumps/bilge_pump_E2_001" } },
            { 80, new[] { "bilge pumps (1)/bilge_pump_E" } },
            { 90, new string[0] }
        };

        private static readonly ConditionalWeakTable<BoatRefs, List<DeckFitting>> Found = new ConditionalWeakTable<BoatRefs, List<DeckFitting>>();

        /// <summary>All helms and pumps of hers that can be moved, fitted or not. Looked for once, while they stand where they came.</summary>
        public static List<DeckFitting> Of(BoatRefs ship)
        {
            if (!Found.TryGetValue(ship, out List<DeckFitting> found))
                Found.Add(ship, found = Search(ship));
            return found;
        }

        private static List<DeckFitting> Search(BoatRefs ship)
        {
            var found = new List<DeckFitting>();
            Transform model = ship.boatModel;
            if (!model || !Rig.CanHave(ship))
                return found;
            if (Known.TryGetValue(ship.GetComponent<SaveableObject>().sceneIndex, out string[][] helms))
            {
                foreach (string[] parts in helms)
                {
                    Transform[] there = parts.Select(model.Find).Where(p => p).ToArray();
                    if (there.Any(p => p.GetComponentInChildren<GPButtonSteeringWheel>(true)))
                        found.Add(new DeckFitting(ship, parts[0], there, false));
                }
            }
            else
                Stands(false);
            if (KnownPumps.TryGetValue(ship.GetComponent<SaveableObject>().sceneIndex, out string[] pumps))
                foreach (Transform pump in pumps.Select(model.Find).Where(p => p && HandlesOf(p, true).Any()))
                    found.Add(new DeckFitting(ship, PathOf(pump, model), new[] { pump }, true));
            else
                Stands(true);
            NameThem(found.Where(f => !f.IsPump).ToList(), "Helm");
            NameThem(found.Where(f => f.IsPump).ToList(), "Bilge pump");
            return found;

            // On other ships only if the handle is part of its stand. Else there is no telling what belongs to it.
            void Stands(bool pump)
            {
                foreach (Component handle in HandlesOf(model, pump).Where(h => !(h is GPButtonSteeringWheel wheel) || wheel.attachedRudder))
                {
                    Transform stand = handle.transform.parent;
                    if (stand == model || !stand.GetComponent<MeshFilter>() || found.Any(f => f.Parts.Contains(stand)))
                        continue;
                    var fitting = new DeckFitting(ship, PathOf(stand, model), new[] { stand }, pump);
                    if (fitting.Box.size.magnitude < LargestStand)
                        found.Add(fitting);
                }
            }
        }

        private static void NameThem(List<DeckFitting> alike, string name)
        {
            for (int i = 0; i < alike.Count; i++)
                alike[i].Name = alike.Count == 1 ? name : alike.Count > 2 ? $"{name} {i + 1}"
                    : name + (alike[i].hub.z >= alike.Max(f => f.hub.z) ? ", forward" : ", aft");
        }

        /// <summary>Not counting the marks that Outlines puts on what is in conflict, which may be anywhere.</summary>
        private static IEnumerable<MeshFilter> ShapesOf(Transform part) =>
            part.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && m.name != Outlines.MarkName);

        private const float LargestStand = 5f;

        private static string PathOf(Transform part, Transform root) => part == root ? "" : (part.parent == root ? "" : PathOf(part.parent, root) + "/") + part.name;

        private DeckFitting(BoatRefs ship, string key, Transform[] parts, bool pump)
        {
            IsPump = pump;
            this.ship = ship;
            Key = key;
            Parts.AddRange(parts);
            Bounds? box = null;
            var hubs = new List<Vector3>();
            foreach (MeshFilter mesh in parts.SelectMany(ShapesOf))
            {
                Bounds shape = mesh.sharedMesh.bounds;
                if (HandlesOf(mesh.transform, pump).Any(h => h.transform == mesh.transform))
                    hubs.Add(ship.transform.InverseTransformPoint(mesh.transform.position));
                for (int corner = 0; corner < 8; corner++)
                {
                    var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    Vector3 at = ship.transform.InverseTransformPoint(mesh.transform.TransformPoint(shape.center + Vector3.Scale(shape.extents, side)));
                    Bounds sum = box ?? new Bounds(at, Vector3.zero);
                    sum.Encapsulate(at);
                    box = sum;
                }
            }
            Box = box ?? new Bounds();
            hub = hubs.Count > 0 ? hubs[0] : Box.center;
            twins.AddRange(Twins(ship, parts));
        }

        /// <summary>Their shapes in the copy that people walk on: the same mesh in the same place. Some have other names there.</summary>
        private static List<Transform> Twins(BoatRefs ship, Transform[] parts)
        {
            const float same = 0.02f;
            Mast mast = Rig.Reference(ship);
            Transform walked = Rig.WalkedCopy(ship);
            MeshCollider[] shapes = walked.GetComponentsInChildren<MeshCollider>(true).Where(c => c.sharedMesh).ToArray();
            var found = new List<Transform>();
            foreach (MeshFilter mesh in parts.SelectMany(ShapesOf))
            {
                Vector3 there = mast.walkColMast.TransformPoint(mast.transform.InverseTransformPoint(mesh.transform.position));
                // While a save loads she may be far from the scene's middle, where places are only good to some centimetres.
                float close = same + there.magnitude * 1e-6f;
                foreach (MeshCollider shape in shapes)
                    if (shape.sharedMesh.name == mesh.sharedMesh.name && (shape.transform.position - there).magnitude < close && !found.Contains(shape.transform))
                        found.Add(shape.transform);
            }
            // A part of a part goes along by itself.
            return found.Where(t => !found.Any(o => o != t && t.IsChildOf(o))).ToList();
        }

        // ---- Moving ----

        /// <summary>Stands it here, or at home if spec is null.</summary>
        public void Stand(FittingSpec spec)
        {
            if (spec == null)
            {
                PutBack();
                return;
            }
            if (!pivot)
                Gather();
            // As if the ship had turned about the fitting's home by its turn, and then been moved.
            Quaternion turn = ship.transform.rotation * Quaternion.Euler(0f, spec.Turn, 0f) * Quaternion.Inverse(ship.transform.rotation);
            Vector3 home = ship.transform.TransformPoint(spec.Home), at = ship.transform.TransformPoint(spec.At);
            pivot.SetPositionAndRotation(at + turn * (pivot.parent.position - home), turn * pivot.parent.rotation);
            walkPivot.localPosition = walkPivot.parent.InverseTransformPoint(ToWalk(pivot.position));
            walkPivot.rotation = WalkTurn * pivot.rotation;
        }

        private Vector3 ToWalk(Vector3 at)
        {
            Mast mast = Rig.Reference(ship);
            return mast.walkColMast.TransformPoint(mast.transform.InverseTransformPoint(at));
        }

        private Quaternion WalkTurn
        {
            get
            {
                Mast mast = Rig.Reference(ship);
                return mast.walkColMast.rotation * Quaternion.Inverse(mast.transform.rotation);
            }
        }

        private void Gather()
        {
            // Below what it was in, if that is one thing: it may be a part that one orders, and goes when that is taken off.
            Transform around = CommonParent(Parts, ship.boatModel);
            pivot = NewPivot(around, around.position, around.rotation);
            walkPivot = NewPivot(CommonParent(twins, Rig.WalkedCopy(ship)), ToWalk(pivot.position), WalkTurn * pivot.rotation);
            // Some mods take the first wheel they find, so the order stays.
            int order = Parts.Where(p => p && p.parent == around).Select(p => p.GetSiblingIndex()).DefaultIfEmpty(around.childCount).Min();
            foreach (Transform part in Parts.Concat(twins).Where(p => p))
                places.Add(new Place { Part = part, Parent = part.parent, Order = part.GetSiblingIndex(), Position = part.localPosition, Rotation = part.localRotation, Scale = part.localScale });
            foreach (Transform part in Parts.Where(p => p))
                part.SetParent(pivot, true);
            foreach (Transform twin in twins.Where(t => t))
                twin.SetParent(walkPivot, true);
            pivot.SetSiblingIndex(order);
        }

        /// <summary>What all of them are in, or else this. Not one that is stretched, as what turns in it would be bent.</summary>
        private static Transform CommonParent(List<Transform> parts, Transform otherwise)
        {
            List<Transform> parents = parts.Where(p => p).Select(p => p.parent).Distinct().ToList();
            if (parents.Count != 1 || !parents[0])
                return otherwise;
            Vector3 scale = parents[0].lossyScale;
            return Mathf.Abs(scale.x - scale.y) < 0.001f && Mathf.Abs(scale.x - scale.z) < 0.001f ? parents[0] : otherwise;
        }

        private static Transform NewPivot(Transform parent, Vector3 position, Quaternion rotation)
        {
            Transform made = new GameObject("moved fitting") { layer = parent.gameObject.layer }.transform;
            made.SetParent(parent, false);
            made.SetPositionAndRotation(position, rotation);
            return made;
        }

        public void PutBack()
        {
            if (!pivot)
                return;
            foreach (Place place in places.Where(p => p.Part && p.Parent).OrderBy(p => p.Order))
            {
                place.Part.SetParent(place.Parent, false);
                place.Part.SetSiblingIndex(place.Order);
                place.Part.localPosition = place.Position;
                place.Part.localRotation = place.Rotation;
                place.Part.localScale = place.Scale;
            }
            places.Clear();
            Object.Destroy(pivot.gameObject);
            Object.Destroy(walkPivot.gameObject);
            pivot = walkPivot = null;
        }
    }
}
