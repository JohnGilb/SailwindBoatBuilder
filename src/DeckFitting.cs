using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A fitting of the ship's own that can stand elsewhere: a helm, a bilge pump, cargo racks or a cover. It isn't copied but moved, so it keeps its link
    /// to the rudder. The wheel sets its own angles in every frame, and the stand is often not its parent, so all that
    /// belongs together goes under pivots, which are moved. The same with its shape in the copy that people walk on.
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
                    if (part)
                        return (home = new Vector3(hub.x, IsCover ? Box.min.y : hull.Floors(hub.x, hub.z).OrderBy(y => Mathf.Abs(y - Box.min.y)).DefaultIfEmpty(Box.min.y).First(), hub.z)).Value;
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
        public Vector3 Hub => hub;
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
        private readonly List<Transform> pivots = new List<Transform>(), walkPivots = new List<Transform>();

        public bool IsMoved => pivots.Any(p => p);

        /// <summary>It is on her now. Some helms and pumps are parts one orders.</summary>
        public bool IsFitted => Parts.Any(p => p && p.gameObject.activeSelf && Handles(p).Any(h => IsOn(h.transform)));

        /// <summary>What it is, for the Captain. Those of a kind are numbered.</summary>
        private readonly string kind;
        /// <summary>The part one orders that it is: racks or a cover.</summary>
        private readonly BoatPartOption part;

        public bool IsPump => !part && kind == Pump;
        public bool IsRacks => part && Racks.IsMatch(part.optionName);
        public bool IsCover => part && !IsRacks;

        /// <summary>The boards and legs of racks, at home.</summary>
        public readonly Bounds[] Pieces = new Bounds[0];

        /// <summary>What one takes hold of. Racks and covers are only there.</summary>
        private IEnumerable<Component> Handles(Transform of) => part ? new Component[] { of } : HandlesOf(of, IsPump);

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
            // One or the other wheel. Shipyard Expansion puts them in a part of its own, and offers another helm further aft.
            { 20, new[] { new[] { "steering_wheel", "steering_wheel (big)", "structure/Cube_005", "front_helm_parent/steering_wheel", "front_helm_parent/steering_wheel (big)" },
                new[] { "SE_parts_sanbuq(Clone)/wheel_holder" } } },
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
            { 20, new[] { "bilge pumps/bilge_pump_A", "SE_parts_sanbuq(Clone)/bilge_pump_A" } },
            { 30, new[] { "bilge pumps (1)/bilge_pump_A" } },
            { 40, new string[0] },
            { 50, new[] { "bilge pumps (stern/bilge_pump_M", "bilge pumps (midship/bilge_pump_M" } },
            { 70, new[] { "bilge pumps/bilge_pump_E2_001" } },
            { 80, new[] { "bilge pumps (1)/bilge_pump_E" } },
            { 90, new string[0] }
        };

        private static readonly ConditionalWeakTable<BoatRefs, List<DeckFitting>> Found = new ConditionalWeakTable<BoatRefs, List<DeckFitting>>();

        /// <summary>All helms, pumps, racks and covers of hers that can be moved, fitted or not. Looked for once, while they stand where they came.</summary>
        public static List<DeckFitting> Of(BoatRefs ship)
        {
            if (!Found.TryGetValue(ship, out List<DeckFitting> found))
                Found.Add(ship, found = Search(ship));
            return found;
        }

        /// <summary>Just "Helm" while she has only one, also if another could be ordered.</summary>
        public static string NameOf(BoatRefs ship, DeckFitting fitting) =>
            Of(ship).Count(f => f.kind == fitting.kind && f.IsFitted) > 1 ? fitting.Name : fitting.kind;

        private const string Helm = "Helm", Pump = "Bilge pump";

        /// <summary>What she has none of, but could order.</summary>
        public static List<string> ToOrder(BoatRefs ship) =>
            Of(ship).GroupBy(f => f.kind).Where(kind => !kind.Any(f => f.IsFitted)).Select(kind => kind.Key).ToList();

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
                        found.Add(new DeckFitting(ship, parts[0], there, Helm));
                }
            }
            else
                Stands(false);
            if (KnownPumps.TryGetValue(ship.GetComponent<SaveableObject>().sceneIndex, out string[] pumps))
                foreach (Transform pump in pumps.Select(model.Find).Where(p => p && HandlesOf(p, true).Any()))
                    found.Add(new DeckFitting(ship, PathOf(pump, model), new[] { pump }, Pump));
            else
                Stands(true);
            foreach (BoatPartOption option in ship.GetComponent<BoatCustomParts>().availableParts.SelectMany(p => p.partOptions).Where(IsRacksOrCover))
                found.Add(new DeckFitting(ship, PathOf(option.transform, model), new[] { option.transform }, option.optionName.Substring(0, 1).ToUpper() + option.optionName.Substring(1), option));
            foreach (IGrouping<string, DeckFitting> alike in found.GroupBy(f => f.kind))
                NameThem(alike.ToList(), alike.Key);
            return found;

            // The brig has racks and the medium junk a canvas cover; on ships of mods they are known by their names.
            bool IsRacksOrCover(BoatPartOption option) => option && !string.IsNullOrEmpty(option.optionName) && !option.optionName.StartsWith("(")
                && (Racks.IsMatch(option.optionName) || Cover.IsMatch(option.optionName)) && option.transform != model && option.transform.IsChildOf(model)
                && option.walkColObject && option.walkColObject.transform.IsChildOf(Rig.WalkedCopy(ship)) && (option.childOptions == null || option.childOptions.All(c => !c))
                && Seen(option.transform).Any() && !option.GetComponentInChildren<Mast>(true) && !option.GetComponentInChildren<HullPlayerCollider>(true)
                && !option.GetComponentInChildren<GoPointerButton>(true);

            // Lowland Craft's: the handle and the pieces of the pump side by side in the option.
            BoatPartOption PumpToOrder(Transform holder)
            {
                var option = holder.GetComponent<BoatPartOption>();
                return option && !option.GetComponent<MeshFilter>() && (option.childOptions == null || option.childOptions.All(c => !c))
                    && (!option.walkColObject || option.walkColObject.transform.IsChildOf(Rig.WalkedCopy(ship))) && !option.GetComponentInChildren<Mast>(true)
                    && !option.GetComponentInChildren<HullPlayerCollider>(true) && option.GetComponentsInChildren<GoPointerButton>(true).All(b => b is BilgePump) ? option : null;
            }

            // On other ships only if the handle is part of its stand, or a pump is a part one orders, with all that is in it. Else there
            // is no telling what belongs to it.
            void Stands(bool pump)
            {
                foreach (Component handle in HandlesOf(model, pump).Where(h => !(h is GPButtonSteeringWheel wheel) || wheel.attachedRudder))
                {
                    Transform stand = handle.transform.parent;
                    BoatPartOption whole = pump ? PumpToOrder(stand) : null;
                    if (stand == model || !stand.GetComponent<MeshFilter>() && !whole || found.Any(f => f.Parts.Contains(stand)))
                        continue;
                    var fitting = new DeckFitting(ship, PathOf(stand, model), new[] { stand }, pump ? Pump : Helm);
                    if (whole && whole.walkColObject && fitting.twins.Count == 0) // what people walk into may be a simpler shape
                        fitting.twins.Add(whole.walkColObject.transform);
                    if (fitting.Box.size.magnitude < LargestStand)
                        found.Add(fitting);
                }
            }
        }

        private static readonly Regex Racks = new Regex(@"\bracks?$", RegexOptions.IgnoreCase), Cover = new Regex(@"\bcover$", RegexOptions.IgnoreCase);

        /// <summary>What can be seen once the part itself is on her. A cover has spare shapes that are switched off.</summary>
        private static IEnumerable<MeshFilter> Seen(Transform part) => ShapesOf(part).Where(m =>
        {
            for (Transform at = m.transform; at != part; at = at.parent)
                if (!at.gameObject.activeSelf)
                    return false;
            return m.GetComponent<Renderer>() is Renderer look && look && look.enabled;
        });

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

        private DeckFitting(BoatRefs ship, string key, Transform[] parts, string kind, BoatPartOption part = null)
        {
            this.kind = kind;
            this.part = part;
            bool pump = IsPump;
            this.ship = ship;
            Key = key;
            Parts.AddRange(parts);
            Bounds? box = null;
            var hubs = new List<Vector3>();
            foreach (MeshFilter mesh in parts.SelectMany(part ? (System.Func<Transform, IEnumerable<MeshFilter>>)Seen : ShapesOf))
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
            if (!part)
                twins.AddRange(Twins(ship, parts));
            else
                twins.Add(part.walkColObject.transform); // the game itself says which
            if (IsRacks)
                Pieces = parts.SelectMany(Seen).Where(m => m.sharedMesh.isReadable).SelectMany(m => FittingEdits.Pieces(
                    m.sharedMesh.vertices.Select(v => ship.transform.InverseTransformPoint(m.transform.TransformPoint(v))).ToArray(), m.sharedMesh.triangles)).ToArray();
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

        // ---- Tillers ----

        /// <summary>
        /// Her tiller, or any other helm of hers that isn't one of these, as there is no telling its stand. One that is itself a
        /// part to order isn't listed: the yard takes that off.
        /// </summary>
        /// <param name="off">Also those that are switched off.</param>
        internal static List<GPButtonSteeringWheel> Tillers(BoatRefs ship, bool off = false)
        {
            List<DeckFitting> helms = Of(ship).Where(f => f.kind == Helm).ToList();
            return ship.GetComponentsInChildren<GPButtonSteeringWheel>(off).Where(w => w.attachedRudder && !w.GetComponent<AddedHelm>() && !w.GetComponent<BoatPartOption>()
                && !helms.Any(f => f.Parts.Any(p => p && w.transform.IsChildOf(p)))).ToList();
        }

        /// <summary>It and its shape in the copy that people walk on, if it has one.</summary>
        internal static IEnumerable<GameObject> AllOf(BoatRefs ship, GPButtonSteeringWheel tiller) =>
            new[] { tiller.transform }.Concat(Twins(ship, new[] { tiller.transform })).Select(t => t.gameObject);

        // ---- To copy it ----

        /// <summary>Ships whose helm is a wheel on a post of its own, which looks right on any deck.</summary>
        private static readonly int[] Lenders = { 40, 10, 20, 90, 80, 30, 70, 50 };

        /// <summary>Her two helms stand on different things.</summary>
        private const int LargeJunk = 70;

        /// <summary>Helms of mods' ships whose stand is somewhere else on her, so that there is no finding it: the Harun Al-Rashid's.</summary>
        private static readonly Dictionary<int, string[][]> KnownToLend = new Dictionary<int, string[][]>
        {
            { 280, new[] { new[] { "wheel control", "harun_frame/HARUN_VISUAL/frame/Xebec_Helm_Stand" } } }
        };

        /// <summary>
        /// Helms that any ship can have one like. Of those that look and steer alike
        /// only the first, as many mods took the brig's.
        /// </summary>
        public static List<FittingInfo> ToLend()
        {
            var all = new List<FittingInfo>();
            var seen = new HashSet<string>();
            foreach (int lender in Lenders)
                Add(lender, HelmsToLend(Lender(lender)).Take(lender == LargeJunk ? 2 : 1)); // the brig's are alike, and a mod's may be in the sanbuq
            foreach (int lender in SaveLoadManager.instance.GetCurrentObjects().Where(o => o && o.GetComponent<BoatRefs>()).Select(o => o.sceneIndex).Where(i => !Known.ContainsKey(i)))
                try
                {
                    Add(lender, HelmsToLend(Lender(lender)).Where(h => IsWheelOnAStand(h, h.WheelNamed(null))));
                }
                catch (System.Exception e) // a ship that is built in some other way
                {
                    Debug.LogWarning($"[Ship Builder] No helm like that of ship {lender}: {e}");
                }
            return all;

            void Add(int lender, IEnumerable<DeckFitting> helms)
            {
                List<FittingInfo> hers = helms.Where(h => h.WheelNamed(null) && seen.Add(h.LooksLike())).Select(h => h.ToLend(lender)).ToList();
                for (int i = 1; i < hers.Count; i++)
                    hers[i].FromWhich = i + 1;
                all.AddRange(hers);
            }
        }

        /// <summary>How the helms look that are on her and can be moved, which are offered as her own.</summary>
        public static IEnumerable<string> LooksOfOwn(BoatRefs ship) => Of(ship).Where(f => f.kind == Helm && f.IsFitted && f.WheelNamed(null)).Select(f => f.LooksLike());

        private FittingInfo ToLend(int lender)
        {
            GPButtonSteeringWheel wheel = WheelNamed(null);
                // She is far away and switched off, so there is no asking what it stands on. But it is a post, and has a foot.
            Bounds box = BoxAtHome(StandShapes());
            float foot = HelmEdits.Foot(box.min.y, Hub.y);
            box.SetMinMax(new Vector3(box.min.x, foot, box.min.z), box.max);
            box.Encapsulate(BoxAtHome(ShapesOf(wheel.transform)));
            string name = MastTemplate.NameOf(ship).Replace('_', ' ');
            return new FittingInfo
            {
                Key = Key, Name = Helm, From = lender, FromName = name.StartsWith("The ") ? name.Substring(4) : name, Wheel = wheel.name, Gear = wheel.gearRatio, Look = LooksLike(),
                Hub = Hub, Home = new Vector3(Hub.x, foot, Hub.z), Box = box
            };
        }

        /// <summary>The same for two helms that one can't tell apart. Paint doesn't count, as that may change.</summary>
        private string LooksLike()
        {
            GPButtonSteeringWheel wheel = WheelNamed(null);
            return $"{wheel.gearRatio:0.0} " + string.Join(", ", StandShapes().Concat(ShapesOf(wheel.transform)).Select(m =>
            {
                Vector3 size = Vector3.Scale(m.sharedMesh.bounds.size, m.transform.lossyScale);
                Material paint = m.GetComponent<Renderer>() ? m.GetComponent<Renderer>().sharedMaterial : null;
                return $"{m.sharedMesh.vertexCount} {Mathf.Abs(size.x):0.0} {Mathf.Abs(size.y):0.0} {Mathf.Abs(size.z):0.0} {(paint ? paint.name.Replace(" (Instance)", "") : "")}";
            }).ToArray());
        }

        /// <summary>Mods' ships also have tillers, and handles that can't be seen over a wheel that is part of something larger.</summary>
        private static bool IsWheelOnAStand(DeckFitting helm, GPButtonSteeringWheel wheel) => wheel && IsRound(wheel) && helm.StandShapes().Any();

        /// <summary>It turns about its x. A tiller is long and thin.</summary>
        private static bool IsRound(GPButtonSteeringWheel wheel)
        {
            var shape = wheel.GetComponent<MeshFilter>();
            var look = wheel.GetComponent<MeshRenderer>();
            if (!shape || !shape.sharedMesh || !look || !look.enabled)
                return false;
            Vector3 size = Vector3.Scale(shape.sharedMesh.bounds.size, wheel.transform.lossyScale);
            return HelmEdits.IsRound(size);
        }

        /// <summary>
        /// The helms of a mod's ship with all that they stand on, for a copy only: the nearest thing that holds the wheel and something
        /// else to see, and nothing that has another use.
        /// </summary>
        private static IEnumerable<DeckFitting> Mounts(BoatRefs ship)
        {
            Transform model = ship.boatModel;
            int index = ship.GetComponent<SaveableObject>().sceneIndex;
            if (Known.ContainsKey(index))
                yield break;
            if (KnownToLend.TryGetValue(index, out string[][] known))
                foreach (string[] parts in known)
                {
                    Transform[] there = parts.Select(model.Find).Where(p => p).ToArray();
                    if (there.Length == parts.Length)
                        yield return new DeckFitting(ship, parts[0], there, Helm);
                }
            foreach (GPButtonSteeringWheel wheel in model.GetComponentsInChildren<GPButtonSteeringWheel>(true).Where(w => w.attachedRudder && !w.GetComponent<AddedHelm>() && IsRound(w)))
                for (Transform holder = wheel.transform.parent; holder && holder != model && holder.IsChildOf(model); holder = holder.parent)
                {
                    if (holder.GetComponentsInChildren<GoPointerButton>(true).Any(b => b != wheel) || holder.GetComponentInChildren<Mast>(true) || holder.GetComponentInChildren<HullPlayerCollider>(true))
                        break;
                    if (ShapesOf(holder).All(m => m.transform.IsChildOf(wheel.transform)))
                        continue;
                    var helm = new DeckFitting(ship, PathOf(holder, model), new[] { holder }, Helm);
                    if (helm.Box.size.magnitude < LargestStand)
                        yield return helm;
                    break;
                }
        }

        /// <summary>The helm that this one is made from, or null.</summary>
        internal static DeckFitting ModelOf(BoatRefs ship, HelmSpec spec) =>
            (spec.From == 0 ? Of(ship) : HelmsToLend(Lender(spec.From))).FirstOrDefault(f => f.kind == Helm && f.Key == spec.What);

        private static BoatRefs Lender(int ship)
        {
            SaveableObject there = MastRef.Registered(ship);
            return there ? there.GetComponent<BoatRefs>() : null;
        }

        /// <summary>
        /// Once she has been looked at for herself, that counts, as her helm may have been moved since. But this isn't kept: while a
        /// save loads, other mods may not be done with her.
        /// </summary>
        private static List<DeckFitting> HelmsToLend(BoatRefs ship)
        {
            if (!ship || !ship.boatModel || !Rig.CanHave(ship))
                return new List<DeckFitting>();
            List<DeckFitting> helms = (Found.TryGetValue(ship, out List<DeckFitting> found) ? found : Search(ship)).Where(f => f.kind == Helm).ToList();
            helms.AddRange(Mounts(ship).Where(m => helms.All(h => h.Key != m.Key)).ToList());
            return helms;
        }

        private Bounds BoxAtHome(IEnumerable<MeshFilter> shapes)
        {
            Bounds? box = null;
            foreach (MeshFilter mesh in shapes)
                for (int corner = 0; corner < 8; corner++)
                {
                    Bounds shape = mesh.sharedMesh.bounds;
                    var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    ToHome(mesh.transform.TransformPoint(shape.center + Vector3.Scale(shape.extents, side)), Quaternion.identity, out Vector3 at, out _);
                    Bounds sum = box ?? new Bounds(at, Vector3.zero);
                    sum.Encapsulate(at);
                    box = sum;
                }
            return box ?? new Bounds(hub, Vector3.zero);
        }

        /// <summary>The wheel of this name, or else the one that is on her. A ship may come with a choice of them.</summary>
        public GPButtonSteeringWheel WheelNamed(string name)
        {
            List<GPButtonSteeringWheel> wheels = Parts.Where(p => p).SelectMany(p => p.GetComponentsInChildren<GPButtonSteeringWheel>(true)).Where(w => w.attachedRudder).ToList();
            return wheels.FirstOrDefault(w => w.name == name) ?? wheels.FirstOrDefault(w => IsOn(w.transform)) ?? wheels.FirstOrDefault();
        }

        /// <summary>What one can see of it apart from the wheel, winches and ropes.</summary>
        public IEnumerable<MeshFilter> StandShapes() => Parts.Where(p => p && !p.name.StartsWith("rope")).SelectMany(part => ShapesOf(part).Where(m =>
        {
            var look = m.GetComponent<MeshRenderer>();
            if (!look || !look.enabled || m.GetComponentInParent<RopeController>() || m.GetComponent<RopeEffect>())
                return false;
            for (Transform t = m.transform; t; t = t.parent)
            {
                if (t.GetComponent<GPButtonSteeringWheel>() || t.GetComponent<GPButtonRopeWinch>())
                    return false;
                if (t == part) // which may be off her itself
                    return true;
                if (!t.gameObject.activeSelf)
                    return false;
            }
            return false;
        }));

        public IEnumerable<MeshCollider> SolidShapes() => twins.Where(t => t).SelectMany(t => t.GetComponentsInChildren<MeshCollider>(true)).Where(c => c.sharedMesh && !c.isTrigger);

        /// <summary>Where a part of it was before it was moved, in the ship's frame.</summary>
        public void HomeOfPart(Transform part, out Vector3 at, out Quaternion facing) => ToHome(part.position, part.rotation, out at, out facing);

        public void HomeOfTwin(Transform twin, out Vector3 at, out Quaternion facing)
        {
            Mast mast = Rig.Reference(ship);
            ToHome(mast.transform.TransformPoint(mast.walkColMast.InverseTransformPoint(twin.position)), Quaternion.Inverse(WalkTurn) * twin.rotation, out at, out facing);
        }

        private void ToHome(Vector3 at, Quaternion facing, out Vector3 homeAt, out Quaternion homeFacing)
        {
            homeAt = ship.transform.InverseTransformPoint(at);
            homeFacing = Quaternion.Inverse(ship.transform.rotation) * facing;
            if (standing == null)
                return;
            Quaternion back = Quaternion.Euler(0f, -standing.Turn, 0f);
            homeAt = back * (homeAt - standing.At) + standing.Home;
            homeFacing = back * homeFacing;
        }

        /// <summary>How it was moved, or null.</summary>
        private FittingSpec standing;

        // ---- Moving ----

        /// <summary>Stands it here, or at home if spec is null.</summary>
        public void Stand(FittingSpec spec)
        {
            if (spec == null)
            {
                PutBack();
                return;
            }
            if (!IsMoved)
                Gather();
            standing = new FittingSpec { Home = spec.Home, At = spec.At, Turn = spec.Turn }; // the other one goes on changing in the editor
            // As if the ship had turned about the fitting's home by its turn, and then been moved.
            Quaternion turn = ship.transform.rotation * Quaternion.Euler(0f, spec.Turn, 0f) * Quaternion.Inverse(ship.transform.rotation);
            Vector3 home = ship.transform.TransformPoint(spec.Home), at = ship.transform.TransformPoint(spec.At);
            Pose(pivots, home, at, turn);
            Quaternion walk = WalkTurn;
            Pose(walkPivots, ToWalk(home), ToWalk(at), walk * turn * Quaternion.Inverse(walk));
            Settle();
        }

        /// <summary>Canvas would be flung about as if the wind had moved it.</summary>
        private void Settle()
        {
            if (IsCover)
                foreach (Cloth canvas in Parts.Where(p => p).SelectMany(p => p.GetComponentsInChildren<Cloth>()))
                    canvas.ClearTransformMotion();
        }

        /// <summary>A pivot at rest is where its parent is.</summary>
        private static void Pose(List<Transform> pivots, Vector3 home, Vector3 at, Quaternion turn)
        {
            foreach (Transform pivot in pivots.Where(p => p))
                pivot.SetPositionAndRotation(at + turn * (pivot.parent.position - home), turn * pivot.parent.rotation);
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
            Gather(Parts, ship.boatModel, pivots);
            Gather(twins, Rig.WalkedCopy(ship), walkPivots);
        }

        /// <summary>
        /// Each part stays in what it was in, as that may be a part that one orders, and goes when that is taken off. Not if that
        /// is stretched: what turns in it would be bent.
        /// </summary>
        private void Gather(List<Transform> parts, Transform otherwise, List<Transform> made)
        {
            foreach (IGrouping<Transform, Transform> group in parts.Where(p => p).GroupBy(p => IsStretched(p.parent) ? otherwise : p.parent).ToList())
            {
                Transform pivot = new GameObject("moved fitting") { layer = group.Key.gameObject.layer }.transform;
                pivot.SetParent(group.Key, false);
                // Some mods take the first wheel they find, so the order stays.
                int order = group.Where(p => p.parent == group.Key).Select(p => p.GetSiblingIndex()).DefaultIfEmpty(group.Key.childCount).Min();
                foreach (Transform part in group)
                    places.Add(new Place { Part = part, Parent = part.parent, Order = part.GetSiblingIndex(), Position = part.localPosition, Rotation = part.localRotation, Scale = part.localScale });
                foreach (Transform part in group)
                    part.SetParent(pivot, true);
                pivot.SetSiblingIndex(order);
                made.Add(pivot);
            }
        }

        private static bool IsStretched(Transform around)
        {
            Vector3 scale = around.lossyScale;
            return Mathf.Abs(scale.x - scale.y) > 0.001f || Mathf.Abs(scale.x - scale.z) > 0.001f;
        }

        public void PutBack()
        {
            standing = null;
            if (!IsMoved)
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
            foreach (Transform pivot in pivots.Concat(walkPivots).Where(p => p))
                Object.Destroy(pivot.gameObject);
            pivots.Clear();
            walkPivots.Clear();
            Settle();
        }
    }
}
