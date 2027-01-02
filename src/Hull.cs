using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Reads a ship through the copy of her that people walk on, as her visible meshes can't always be read. That copy
    /// stands elsewhere in the scene; a mast and its twin there show where.
    /// </summary>
    public class Hull : IHull
    {
        private const float Above = 25f, Below = 8f;
        private const float HoldReach = 0.3f;

        private readonly BoatRefs ship;
        private readonly Mast reference;
        private readonly Transform walked;

        public Hull(BoatRefs ship)
        {
            this.ship = ship;
            reference = Rig.Reference(ship);
            walked = Rig.WalkedCopy(ship);
        }

        private Vector3 ToWalk(Vector3 at) =>
            reference.walkColMast.TransformPoint(reference.transform.InverseTransformPoint(ship.transform.TransformPoint(at)));

        /// <summary>Masts don't count: their colliders come and go with the rig.</summary>
        private bool IsShip(Collider col, HashSet<Transform> masts)
        {
            if (col.isTrigger || !col.transform.IsChildOf(walked))
                return false;
            for (Transform part = col.transform; part && part != walked; part = part.parent)
                if (masts.Contains(part))
                    return false;
            return true;
        }

        private HashSet<Transform> twins;
        private int twinsOf = -1, twinsAt;
        private static int rigs;

        /// <summary>A rig went on or came off, so the masts are others.</summary>
        internal static void RigChanged() => rigs++;

        /// <summary>The masts as she came into the yard, if she had a built rig then.</summary>
        private ShipLayout came;
        private bool cameKnown;

        public MastSpec AsSheCame(string mast)
        {
            Shipyard yard = GameState.currentShipyard;
            if (!cameKnown && yard && yard.GetCurrentBoat() == ship.gameObject)
            {
                came = Records.LayoutOf(OriginalData(yard));
                cameKnown = true;
            }
            return came?.Masts.FirstOrDefault(m => m.Name == mast);
        }

        private static readonly HarmonyLib.AccessTools.FieldRef<Shipyard, SaveBoatCustomizationData> OriginalData =
            HarmonyLib.AccessTools.FieldRefAccess<Shipyard, SaveBoatCustomizationData>("originalData");

        /// <summary>Those of all masts are asked for hundreds of times when shrouds are fitted.</summary>
        private HashSet<Transform> MastTwins()
        {
            if (twinsOf != Time.frameCount || twinsAt != rigs)
            {
                twins = MastTwins(m => true);
                var rig = ship.GetComponent<Rig>();
                if (rig)
                    twins.UnionWith(rig.HelmTwins()); // nor do the helms we added
                twinsOf = Time.frameCount;
                twinsAt = rigs;
            }
            return twins;
        }

        private HashSet<Transform> MastTwins(System.Func<Mast, bool> which) =>
            new HashSet<Transform>(ship.GetComponentsInChildren<Mast>(true).Where(m => m.walkColMast && which(m)).Select(m => m.walkColMast));

        private float? deepest;

        public float DeepestFoot => deepest ?? (deepest = ship.GetComponentsInChildren<Mast>(true)
            .Where(m => Rig.IsUpright(m) && !m.GetComponent<BuiltMast>() && SparShape.Model(m.gameObject))
            .Select(m => ship.transform.InverseTransformPoint(m.transform.TransformPoint(Vector3.back * Rig.MastLength(m))).y)
            .DefaultIfEmpty(0f).Min()).Value;

        public List<float> Surfaces(float x, float z) => Surfaces(x, z, null, false);

        public List<float> Bare(float x, float z) => Surfaces(x, z, DeckFitting.Of(ship), false);

        public List<FittingInfo> Fittings() => DeckFitting.Of(ship).Where(f => f.IsFitted)
            .Select(f => new FittingInfo { Key = f.Key, Name = DeckFitting.NameOf(ship, f), Home = f.Home, Box = f.Box, Pump = f.IsPump, Racks = f.IsRacks, Cover = f.IsCover, Pieces = f.Pieces, Hub = f.Hub, Wheel = f.WheelNamed(null)?.name, Gear = f.WheelNamed(null)?.gearRatio ?? 0f }).ToList();

        public List<float> Floors(float x, float z) => Surfaces(x, z, DeckFitting.Of(ship), true);

        internal List<float> FloorsWithout(float x, float z, DeckFitting fitting) => Surfaces(x, z, new List<DeckFitting> { fitting }, true);

        private List<float> Surfaces(float x, float z, List<DeckFitting> without, bool all)
        {
            Vector3 from = ToWalk(new Vector3(x, Above, z)), down = (ToWalk(new Vector3(x, 0f, z)) - from).normalized;
            HashSet<Transform> masts = MastTwins();
            List<RaycastHit> hits = Physics.RaycastAll(from, down, Above + Below, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => IsShip(h.collider, masts) && (without == null || !without.Any(f => f.Owns(h.collider.transform)))).ToList();
            var surfaces = hits.Where(h => Vector3.Dot(h.normal, down) < -0.5f).Select(h => Above - h.distance).ToList();
            if (!all)
                return surfaces;
            // Of each mesh that finds only the top. A hold is often one with the deck above it.
            const float below = 0.05f;
            foreach (RaycastHit top in hits)
            {
                float gone = top.distance + below;
                while (gone < Above + Below && top.collider.Raycast(new Ray(from + down * gone, down), out RaycastHit next, Above + Below - gone))
                {
                    gone += next.distance;
                    if (Vector3.Dot(next.normal, down) < -0.5f)
                        surfaces.Add(Above - gone);
                    gone += below;
                }
            }
            return surfaces;
        }

        /// <summary>The first thing on the ship that a line of sight meets, apart from masts, or null.</summary>
        public Vector3? Hit(Vector3 from, Vector3 way)
        {
            return Hit(from, way, out _);
        }

        /// <param name="normal">Which way the ship faces there: towards us.</param>
        public Vector3? Hit(Vector3 from, Vector3 way, out Vector3 normal) => Hit(from, way, MastTwins(), out normal);

        private HashSet<Transform> drawnTwins;

        /// <summary>Those of masts we can measure. The others count as hull.</summary>
        private HashSet<Transform> DrawnTwins => drawnTwins ?? (drawnTwins = MastTwins(m => SparShape.Model(m.gameObject) || m.GetComponent<BuiltMast>()));

        /// <summary>As Hit, but her masts that are part of the hull mesh are there too.</summary>
        internal Vector3? HitDrawn(Vector3 from, Vector3 way, out Vector3 normal) => Hit(from, way, DrawnTwins, out normal);

        /// <summary>Whether there is a collider of hers right here, masts that can be measured apart.</summary>
        internal bool Touches(Vector3 point) => Physics.OverlapSphere(ToWalk(point), 0.2f).Any(c => IsShip(c, DrawnTwins));

        private Vector3? Hit(Vector3 from, Vector3 way, HashSet<Transform> masts, out Vector3 normal)
        {
            Vector3 start = ToWalk(from), along = (ToWalk(from + way) - start).normalized;
            RaycastHit[] hits = Physics.RaycastAll(start, along, 200f, ~0, QueryTriggerInteraction.Ignore).Where(h => IsShip(h.collider, masts))
                .OrderBy(h => h.distance).ToArray();
            normal = Vector3.up;
            if (hits.Length == 0)
                return null;
            normal = ship.transform.InverseTransformDirection(
                reference.transform.TransformDirection(reference.walkColMast.InverseTransformDirection(hits[0].normal)));
            if (Vector3.Dot(normal, way) > 0f)
                normal = -normal;
            return from + way * hits[0].distance;
        }

        /// <summary>How far along a line of sight the ship begins, her masts too, or null. All in the scene's frame.</summary>
        public float? Sight(Ray ray)
        {
            Vector3 from = ship.transform.InverseTransformPoint(ray.origin), way = ship.transform.InverseTransformDirection(ray.direction);
            Vector3 start = ToWalk(from), along = (ToWalk(from + way) - start).normalized;
            var none = new HashSet<Transform>();
            float nearest = Physics.RaycastAll(start, along, 200f, ~0, QueryTriggerInteraction.Ignore).Where(h => IsShip(h.collider, none))
                .Select(h => h.distance).DefaultIfEmpty(float.MaxValue).Min();
            return nearest < float.MaxValue ? nearest : (float?)null;
        }

        public bool HoldsWinch(Vector3 point)
        {
            const float reach = 0.2f, same = 0.05f, mastReach = 0.6f;
            HashSet<Transform> twins = MastTwins();
            if (Physics.OverlapSphere(ToWalk(point), reach).Any(c => IsShip(c, twins)))
                return true;
            // Her builders hung a few on things without a collider. Those that were on a mast or its fife rail don't count, as it may be gone.
            Mast[] stock = ship.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>()).ToArray();
            return stock.Any(m => new[] { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard }
                       .Any(l => (WinchSpec.ListOf(m, l) ?? new GPButtonRopeWinch[0]).Any(w => w && (ship.transform.InverseTransformPoint(w.transform.position) - point).magnitude < same)))
                   && !stock.Where(Rig.IsUpright).Any(m =>
                   {
                       Vector3 at = m.transform.InverseTransformPoint(ship.transform.TransformPoint(point)) * m.transform.lossyScale.z;
                       return new Vector2(at.x, at.y).magnitude < mastReach || RailParts.Of(m) is RailParts rail
                           && RailFrame.Of(StockRig.Stand(ship.transform, m), new MastInfo { Rail = rail.Info }).Holds(point);
                   });
        }

        /// <summary>
        /// Where her builders made stays fast to the hull: the stem, the bowsprit's tip, the stern. There is often no
        /// collider to point at.
        /// </summary>
        public List<Vector3> StayPoints()
        {
            const float together = 0.4f, onMast = 0.6f;
            var found = new List<Vector3>();
            Mast[] masts = ship.GetComponentsInChildren<Mast>(true).Where(m => Rig.IsUpright(m) && !m.GetComponent<BuiltMast>() && SparShape.Model(m.gameObject)).ToArray();
            foreach (Mast stay in StockStays(ship).Where(m => !IsBetweenMasts(m) && FittingsAreThere(m)))
            {
                StayMath.EndsOf(ship.transform, stay, out _, out Vector3 lower);
                bool holdsMast = masts.Any(m =>
                {
                    Vector3 at = m.transform.InverseTransformPoint(ship.transform.TransformPoint(lower)) * m.transform.lossyScale.z;
                    return new Vector2(at.x, at.y).magnitude < onMast && at.z < onMast && at.z > -Rig.MastLength(m) * m.transform.lossyScale.z;
                });
                if (!holdsMast && found.All(p => (p - lower).magnitude > together))
                    found.Add(lower);
            }
            return found;
        }

        public Hold HoldAt(Vector3 point)
        {
            const float near = 0.4f;
            // A bowsprit that carries a spritsail is a mast to the game, and holds stays too.
            HashSet<Transform> masts = MastTwins(m => !m.onlySquareSails);
            if (Physics.OverlapSphere(ToWalk(point), HoldReach).Any(c => IsShip(c, masts)) || StayPoints().Any(p => (p - point).magnitude < near))
                return Hold.Firm;
            Vector3 at = ship.transform.TransformPoint(point);
            bool Reaches(Component part) => part.GetComponentsInChildren<MeshFilter>(true).Any(m =>
            {
                if (!m.sharedMesh)
                    return false;
                Bounds bounds = m.sharedMesh.bounds;
                Vector3 local = m.transform.InverseTransformPoint(at);
                return m.transform.TransformVector(bounds.ClosestPoint(local) - local).magnitude < near;
            });
            List<BoatPartOption> parts = Fittings(ship).ToList();
            return parts.Any(p => !p.gameObject.activeInHierarchy && Reaches(p)) && !parts.Any(p => p.gameObject.activeInHierarchy && Reaches(p))
                ? Hold.NotFitted : Hold.MidAir;
        }

        /// <summary>All parts one can order for the ship, but for masts and stays.</summary>
        private static IEnumerable<BoatPartOption> Fittings(BoatRefs ship) => ship.GetComponent<BoatCustomParts>().availableParts
            .SelectMany(p => p.partOptions).Where(o => o && (!o.GetComponent<Mast>() || o.GetComponent<Mast>().onlySquareSails));

        /// <summary>Which of them are on her now. To notice when that changes.</summary>
        public string Fitted() => new string(Fittings(ship).Select(o => o.gameObject.activeInHierarchy ? '1' : '0').ToArray());

        private static bool IsBetweenMasts(Mast stay)
        {
            var option = stay.GetComponent<BoatPartOption>();
            return option && option.requires != null && option.requires.Count(r => r && r.GetComponent<Mast>() && Rig.IsUpright(r.GetComponent<Mast>())) > 1;
        }

        /// <summary>A stay to a bowsprit needs it to be fitted. The mast it was made for doesn't matter, nor that others are gone.</summary>
        private static bool FittingsAreThere(Mast stay)
        {
            var option = stay.GetComponent<BoatPartOption>();
            return !option || option.requires == null || option.requires.Where(r => r).All(r =>
                r.gameObject.activeInHierarchy || !r.GetComponentInChildren<Renderer>(true) || r.GetComponentInChildren<Mast>(true) is Mast mast && !mast.onlySquareSails);
        }

        /// <summary>Also those that aren't fitted. Some raked masts for staysails count as stays in the game, but not here.</summary>
        public static IEnumerable<Mast> StockStays(BoatRefs ship) => ship.GetComponentsInChildren<Mast>(true).Where(m =>
        {
            if (!m.onlyStaysails || m.GetComponent<BuiltMast>() || !SparShape.Model(m.gameObject))
                return false;
            StayMath.EndsOf(ship.transform, m, out Vector3 upper, out Vector3 lower);
            return StayMath.CantCarry(upper, lower) == null;
        });

        public bool IsFitted(MastRef part)
        {
            Mast mast = part.Find();
            return mast && mast.transform.IsChildOf(ship.transform) && StockRig.IsFitted(ship, mast);
        }

        public List<WinchSpec> WinchesOf(MastRef mast, WinchSpec.List line)
        {
            Mast stock = mast.Find();
            GPButtonRopeWinch[] list = stock ? WinchSpec.ListOf(stock, line) : null;
            return list == null ? new List<WinchSpec>()
                : Enumerable.Range(0, list.Length).Where(i => list[i]).Select(i => StockRig.Winch(ship.transform, stock, line, i)).ToList();
        }

        public List<WinchSpec> Winches(WinchSpec.List line)
        {
            var found = new List<WinchSpec>();
            HashSet<Transform> twins = MastTwins();
            foreach (Mast mast in ship.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>()))
            {
                GPButtonRopeWinch[] list = WinchSpec.ListOf(mast, line);
                for (int i = 0; list != null && i < list.Length; i++)
                {
                    if (!list[i])
                        continue;
                    WinchSpec winch = StockRig.Winch(ship.transform, mast, line, i);
                    // One that hangs on a mast, or on a cabin that isn't fitted, has nothing to hold it now.
                    if (line == WinchSpec.List.Halyard || Physics.OverlapSphere(ToWalk(winch.Position), HoldReach).Any(c => IsShip(c, twins)))
                        found.Add(winch);
                }
            }
            return found;
        }
    }

    public enum VesselSize { Small, Medium, Large }

    /// <summary>A mast one can order.</summary>
    public class MastTemplate
    {
        public MastRef Ref;
        public string Ship, Name;
        public float Length, Scale;
        /// <summary>From another mod's ship.</summary>
        public bool Modded;
        /// <summary>Put on one of the game's own ships by Shipyard Expansion. It is listed with that ship, and marked.</summary>
        public bool Expansion;
        public const string ExpansionMark = " [SE]";

        /// <summary>The text on its button, where the group doesn't tell the ship by itself.</summary>
        public string Label => Name + (Modded ? On != null ? ", on " + On : "" : ", " + Ship) + $", {Length:0} m" + (Expansion ? ExpansionMark : "");

        /// <summary>The mast it stands on, if it is a topmast. Or null.</summary>
        public string On;
        public bool IsTopmast => On != null || Name != null && Name.IndexOf("topmast", System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The game's own go by the size of their ship, and modded ones by the ship herself.</summary>
        public string Group => Modded ? Ship : SizeOf(Ref.Ship).ToString();

        /// <summary>The groups there are.</summary>
        public static List<string> Groups(IEnumerable<MastTemplate> all, bool modded) => all.Where(t => t.Modded == modded).Select(t => t.Group).Distinct()
            .OrderBy(g => modded ? 0 : (int)System.Enum.Parse(typeof(VesselSize), g)).ThenBy(g => g, System.StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>One group as it is listed: ship by ship, the lower masts before the topmasts.</summary>
        public static List<MastTemplate> In(IEnumerable<MastTemplate> all, string group, bool topmasts) =>
            all.Where(t => t.Group == group && t.IsTopmast == topmasts).OrderBy(t => t.Ref?.Ship).ThenBy(t => t.Length).ToList();

        /// <summary>From a mod, the ship herself.</summary>
        public static bool IsModded(BoatRefs ship) => !ShipNames.ContainsKey(ship.GetComponent<SaveableObject>().sceneIndex);

        /// <summary>Of one of the game's own ships.</summary>
        public static VesselSize SizeOf(int ship) => ship == 10 || ship == 40 || ship == 90 ? VesselSize.Small : ship == 30 || ship == 70 ? VesselSize.Large : VesselSize.Medium;

        public static bool IsModded(Mast mast) => IsModded(mast.GetComponentsInParent<BoatRefs>(true)[0], mast);

        private static bool IsModded(BoatRefs ship, Mast mast) => IsModded(ship) || IsExpansion(mast);

        /// <summary>Shipyard Expansion puts all its parts for a ship in one object.</summary>
        public static bool IsExpansion(Component part) => part.GetComponentsInParent<Transform>(true).Any(t => t.name.StartsWith("SE_"));

        private static readonly Dictionary<int, string> ShipNames = new Dictionary<int, string>
        {
            { 10, "Dhow" }, { 20, "Sanbuq" }, { 30, "Large dhow" }, { 40, "Cog" }, { 50, "Brig" }, { 70, "Jong" }, { 80, "Junk" }, { 90, "Kakam" }
        };

        public static string NameOf(BoatRefs ship)
        {
            int index = ship.GetComponent<SaveableObject>().sceneIndex;
            return ShipNames.TryGetValue(index, out string name) ? name : ship.name.Replace("BOAT ", "").Split('(')[0].Trim();
        }

        public static string NameOf(Mast mast)
        {
            var option = mast.GetComponent<BoatPartOption>();
            if (!option && mast.onlySquareSails && !mast.GetComponent<BuiltMast>())
                option = StockRig.PartOf(mast);
            return option && !string.IsNullOrEmpty(option.optionName) ? option.optionName : mast.name;
        }

        /// <summary>Every different mast on any ship in the game. Two modded ships may have the same one, as each has her own list.</summary>
        public static List<MastTemplate> All()
        {
            var seen = new HashSet<string>();
            var all = new List<MastTemplate>();
            // The game's own come first: of two alike the later one is left out, and that should be Shipyard Expansion's.
            foreach (KeyValuePair<BoatRefs, Mast> found in Resources.FindObjectsOfTypeAll<BoatRefs>()
                         .Where(b => b.gameObject.scene.IsValid() && b.GetComponent<SaveableObject>())
                         .OrderBy(IsModded).ThenBy(b => b.GetComponent<SaveableObject>().sceneIndex)
                         .SelectMany(b => b.GetComponentsInChildren<Mast>(true).Where(CanCopy).Select(m => new KeyValuePair<BoatRefs, Mast>(b, m)))
                         .OrderBy(p => IsModded(p.Key)).ThenBy(p => IsExpansion(p.Value)).ToList())
            {
                BoatRefs ship = found.Key;
                Mast mast = found.Value;
                Mesh mesh = SparShape.Model(mast.gameObject).sharedMesh;
                float scale = mast.transform.lossyScale.z;
                string shape = mesh.name + Rig.MastLength(mast).ToString("0.0") + mesh.bounds.size.ToString("0.0") + scale.ToString("0.0");
                if (IsModded(ship) ? !seen.Contains(shape) && seen.Add(NameOf(ship) + " " + shape) : seen.Add(shape))
                    all.Add(Of(ship, mast));
            }
            return all;
        }

        private static MastTemplate Of(BoatRefs ship, Mast mast)
        {
            float scale = mast.transform.lossyScale.z;
            Mast on = StockJoints.Of(mast)?.On.Find();
            return new MastTemplate
            {
                Ref = new MastRef(mast), Ship = NameOf(ship), Name = NameOf(mast), Scale = scale, Length = Rig.MastLength(mast) * scale,
                Modded = IsModded(ship), Expansion = !IsModded(ship) && IsExpansion(mast), On = on ? NameOf(on) : null
            };
        }

        /// <summary>The topmasts that stand on this mast on its own ship.</summary>
        public static List<MastTemplate> MadeFor(Mast lower) =>
            StockJoints.MadeFor(lower).Where(CanCopy).Select(m => Of(m.GetComponentsInParent<BoatRefs>(true)[0], m)).ToList();

        private static bool CanCopy(Mast mast) =>
            Rig.IsUpright(mast) && !mast.GetComponent<BuiltMast>() && mast.walkColMast && SparShape.Model(mast.gameObject) is MeshFilter model && model
            && model.GetComponentInChildren<MeshRenderer>(true) && mast.mastReefAtt != null && mast.mastReefAtt.Length > 0 && mast.mastReefAtt[0]
            && mast.mastHeight > 0f;
    }
}
