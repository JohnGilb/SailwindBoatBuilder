using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>What a crow's nest looks like, and where its mod keeps it.</summary>
    public class NestModel
    {
        /// <summary>As in layouts. Null is the brig's, the only one there was at first.</summary>
        public string Kind;
        public string Name;
        public int Ship;
        /// <summary>The part, and the mast it is round on its own ship.</summary>
        internal string Part, Mast;
        /// <summary>From the top of that mast down to its underside, and how thick that mast is.</summary>
        internal float Underside, Radius;
        /// <summary>How far out its floor is sure to be.</summary>
        internal float Out = 1f;
        /// <summary>One can stand in it. Else it only spreads the shrouds.</summary>
        internal bool Floor = true;
        internal float Cost = 1f;

        public static readonly NestModel[] All =
        {
            new NestModel { Name = "Nest", Ship = 50, Part = "crows_nest_back0", Mast = "mast_Back_0", Underside = 3.6f, Radius = 0.4f },
            new NestModel { Kind = "cagafuego nest", Name = "Cagafuego's platform", Ship = 232, Part = "mainmast crowsnest", Mast = "mainmast 1 lower", Underside = 2.76f, Radius = 0.38f, Out = 1.4f },
            new NestModel { Kind = "cagafuego top", Name = "Her crosstrees", Ship = 232, Part = "mainmast top", Mast = "mainmast 1 lower", Underside = 2.06f, Radius = 0.38f, Floor = false, Cost = 0.1f }
        };

        /// <summary>A kind from a later version counts as the brig's.</summary>
        public static NestModel Of(string kind) => All.FirstOrDefault(m => m.Kind == kind) ?? All[0];
    }

    /// <summary>A crow's nest round a mast.</summary>
    public class NestSpec
    {
        /// <summary>From the masthead down to its underside, in metres.</summary>
        public float Down = 3.6f;
        /// <summary>1 is the brig's, for a mast of 40 cm radius.</summary>
        public float Size = 1f;
        public float Turn;
        /// <summary>Which model. Null is the brig's.</summary>
        public string Kind;
        /// <summary>It came with its mast from the yard, where the sails there now were allowed with it. They still are.</summary>
        public bool CameWithMast;

        public const float Smallest = 0.6f, Largest = 1.2f;

        // Those of the game's nests, large and small, go with the cube of their size.
        private const float PriceOfOne = 2000f, LabourOfOne = 2000f, MassOfOne = 160f;
        internal NestModel Model => NestModel.Of(Kind);
        public float Price => Model.Cost * PriceOfOne * Size * Size * Size;
        public float Labour => Model.Cost * LabourOfOne * Size * Size * Size;
        public float Mass => Model.Cost * MassOfOne * Size * Size * Size;

        /// <summary>The one on this mast, also if it is the game's own.</summary>
        public static NestSpec On(MastSpec mast, ShipLayout layout, IRigCatalog catalog) =>
            mast.Nest ?? (mast.KeepFittings && catalog.HasNest(mast.Template, layout.Masts.Select(m => m.Template)) ? Along(mast, catalog.Mast(mast.Template)) : null);

        private static NestSpec Along(MastSpec mast, MastInfo stock)
        {
            NestSpec nest = For(mast, stock);
            nest.CameWithMast = true;
            return nest;
        }

        /// <summary>One that fits this mast. Without a model it is one of its own ship's, if she has any.</summary>
        public static NestSpec For(MastSpec mast, MastInfo stock, NestModel model = null)
        {
            model = model ?? NestModel.All.FirstOrDefault(m => m.Ship == mast.Template?.Ship) ?? NestModel.All[0];
            float size = Mathf.Clamp(Mathf.Round((stock?.Radius ?? 0.2f) * mast.Scale / model.Radius * 20f) / 20f, Smallest, Largest);
            // Above the highest sail, if one hangs near the masthead: its yard would swing through the nest.
            const float highest = 0.5f, room = 0.3f;
            float clear = stock == null ? float.MaxValue : mast.Sails.Select(s => stock.Band * mast.Scale - s.Height - room).DefaultIfEmpty(float.MaxValue).Min();
            return new NestSpec { Kind = model.Kind, Size = size, Down = Mathf.Max(highest, Mathf.Min(model.Underside * size, clear)) };
        }
    }

    /// <summary>The nests that the game's yard fits. The jong's are parts of her hull, and Shipyard Expansion's stand apart.</summary>
    internal static class StockNest
    {
        private const int Jong = 70;

        /// <summary>The nests round a mast, in the ship's frame. Masts that stand on each other may all have the same one.</summary>
        /// <param name="own">It has one of its own.</param>
        public static List<Vector3> Round(Mast mast, out bool own)
        {
            own = HasOwn(mast);
            var ship = mast.GetComponentInParent<BoatRefs>();
            return ship ? Loose(ship).Select(n => At(ship, n)).Where(at => IsRound(ship, mast, at)).ToList() : new List<Vector3>();
        }

        /// <summary>A nest belongs to the lowest of the masts that reach up to it.</summary>
        public static bool Holds(Mast mast, Vector3 nest, IEnumerable<Mast> others)
        {
            const float above = 1.5f; // nests may stand a little above the masthead
            var ship = mast.GetComponentInParent<BoatRefs>();
            float Top(Mast m) => ship.transform.InverseTransformPoint(m.transform.position).y;
            bool Reaches(Mast m) => IsRound(ship, m, nest) && Top(m) > nest.y - above;
            return ship && Reaches(mast) && !others.Any(o => o && o != mast && o.GetComponentInParent<BoatRefs>() == ship && Reaches(o) && Top(o) < Top(mast) - 0.1f);
        }

        /// <summary>Fitted, whether or not the mast is hidden: a nest that is taken off is switched off as a whole, and not its parts.</summary>
        private static bool IsOn(Transform part, Transform mast)
        {
            for (; part && part != mast; part = part.parent)
                if (!part.gameObject.activeSelf)
                    return false;
            return true;
        }

        private static bool HasOwn(Mast mast)
        {
            if (mast.GetComponentsInChildren<Transform>(true).Any(t => t != mast.transform && t.name.StartsWith("crows_nest") && IsOn(t, mast.transform)))
                return true;
            var ship = mast.GetComponentInParent<BoatRefs>();
            if (!ship || !ship.boatModel || ship.GetComponent<SaveableObject>().sceneIndex != Jong)
                return false;
            Transform nest = mast.name == "mast_main_1" ? ship.boatModel.Find("crows_nest_mid0") : mast.name == "mast_main_2" ? ship.boatModel.Find("crows_nest_mid1") : null;
            return nest && nest.gameObject.activeSelf;
        }

        /// <summary>
        /// Shipyard Expansion's nests and the Cagafuego's that are on her now. Each has all of its ropes and ladders with it. Some options hold one for
        /// each place of the mast, called like the option and a number.
        /// </summary>
        public static List<Transform> Loose(BoatRefs ship) => ship.boatModel ? LooseIn(ship.boatModel, false) : new List<Transform>();

        private static List<Transform> LooseIn(Transform root, bool alsoOff)
        {
            string[] names = { "crowsnest", "foremast crowsnest", "mainmast crowsnest", "bucket_ladder" };
            List<Transform> all = root.GetComponentsInChildren<Transform>(alsoOff).Where(t => names.Any(n => t.name.StartsWith(n)) && !t.Cast<Transform>().Any(c => c.name.StartsWith(t.name + "_"))
                && t.GetComponentsInChildren<MeshRenderer>(alsoOff).Length > 0).ToList();
            return all.Where(t => !all.Any(o => o != t && t.IsChildOf(o))).ToList();
        }

        /// <summary>The nests that a part from the yard's menu puts on the ship, also while it isn't fitted. None if it is another part.</summary>
        public static List<Transform> Of(BoatPartOption option)
        {
            List<Transform> loose = LooseIn(option.transform, true);
            return loose.Count > 0 ? loose : new[] { option.gameObject }.Concat(option.childOptions ?? new GameObject[0])
                .Where(o => o && o.name.StartsWith("crows_nest")).Select(o => o.transform).ToList();
        }

        public static Vector3 At(BoatRefs ship, Transform nest)
        {
            const float lowest = 4f; // some have their pivot on the keel
            Vector3 at = ship.transform.InverseTransformPoint(nest.position);
            return at.y > lowest ? at : ship.transform.InverseTransformPoint(Middle(nest));
        }

        private static Vector3 Middle(Transform nest)
        {
            MeshFilter part = nest.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh);
            return part ? part.transform.TransformPoint(part.sharedMesh.bounds.center) : nest.position; // a renderer that is off has no bounds
        }

        private static bool IsRound(BoatRefs ship, Mast mast, Vector3 at)
        {
            const float near = 1.2f;
            Vector3 off = at - ship.transform.InverseTransformPoint(mast.transform.position);
            return new Vector2(off.x, off.z).magnitude < near;
        }

        /// <summary>The same in the copy that people walk on.</summary>
        public static Transform Twin(BoatRefs ship, Transform nest) =>
            nest.GetComponent<BoatPartOption>() is BoatPartOption option && option && option.walkColObject ? option.walkColObject.transform : !ship.walkCol ? null
            : ship.walkCol.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == nest.name && (t.parent.name == nest.parent.name || t.parent.name.StartsWith("SE_cols")));
    }

    /// <summary>
    /// The nest on the ship. The models are all in one piece, with neither ropes nor a ladder that would only fit the ship they are from.
    /// </summary>
    internal static class NestBuilder
    {
        private class Source
        {
            public Transform Nest, Mast;
        }

        private static readonly Dictionary<NestModel, Source> Found = new Dictionary<NestModel, Source>();

        /// <summary>Null if its mod is gone.</summary>
        private static Source Stock(NestModel model)
        {
            if (Found.TryGetValue(model, out Source source) && source.Nest && source.Mast)
                return source;
            foreach (BoatRefs ship in Resources.FindObjectsOfTypeAll<SaveableObject>().Where(s => s && s.gameObject.scene.IsValid() && s.sceneIndex == model.Ship)
                         .Select(s => s.GetComponent<BoatRefs>()).Where(r => r && r.boatModel))
            {
                Transform[] parts = ship.boatModel.GetComponentsInChildren<Transform>(true);
                source = new Source { Nest = parts.FirstOrDefault(t => t.name == model.Part), Mast = parts.FirstOrDefault(t => t.name == model.Mast && t.GetComponent<Mast>()) };
                if (source.Nest && source.Mast)
                    return Found[model] = source;
            }
            return null;
        }

        private static List<NestModel> offered;
        private static float looked;

        /// <summary>Those whose ship is in the game.</summary>
        public static List<NestModel> Offered()
        {
            if (offered == null || Time.unscaledTime > looked + 10f)
            {
                looked = Time.unscaledTime;
                offered = NestModel.All.Where(m => Stock(m) != null).ToList();
            }
            return offered;
        }

        /// <param name="feet">Where one comes down on deck, in the scene's frame of the walked copy.</param>
        public static void Build(NestSpec spec, Transform spar, Transform walked, List<Transform> feet)
        {
            NestModel model = spec.Model;
            Source stock = Stock(model);
            if (stock == null) // her mod is gone. It stays in the layout as it is
                stock = Stock(model = NestModel.All[0]);
            if (stock == null)
                return;
            Transform seen = Holder(spec, model, spar, spar.gameObject.layer), solid = Holder(spec, model, walked, spec.CameWithMast ? 0 : walked.gameObject.layer); // sails look out for the mast's layer only
            NestEntry entry = null;
            foreach (MeshFilter part in stock.Nest.GetComponentsInChildren<MeshFilter>(true).Where(p => p.sharedMesh))
            {
                Transform shown = Part(part.transform, stock.Mast, seen);
                shown.gameObject.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                shown.gameObject.AddComponent<MeshRenderer>().sharedMaterials = part.GetComponent<MeshRenderer>().sharedMaterials;
                Part(part.transform, stock.Mast, solid).gameObject.AddComponent<MeshCollider>().sharedMesh = part.sharedMesh;
                if (entry || !model.Floor)
                    continue;
                shown.gameObject.layer = 0;
                if (part.sharedMesh.isReadable)
                {
                    var hit = shown.gameObject.AddComponent<MeshCollider>();
                    hit.convex = true;
                    hit.sharedMesh = part.sharedMesh;
                    hit.isTrigger = true;
                }
                else // a convex shape can't be made of it
                {
                    var hit = shown.gameObject.AddComponent<BoxCollider>();
                    hit.center = part.sharedMesh.bounds.center;
                    hit.size = part.sharedMesh.bounds.size;
                    hit.isTrigger = true;
                }
                entry = shown.gameObject.AddComponent<NestEntry>();
                entry.Solid = solid;
                entry.Size = spec.Size;
                entry.Model = model;
                entry.Feet = feet;
            }
        }

        internal static bool IsHitBy(ShipyardSailColChecker checker) =>
            NameObstructions.HitBy(checker).Any(h => h && h.transform.parent && h.transform.parent.name == HolderName);

        private const string HolderName = "crows_nest";

        private static Transform Holder(NestSpec spec, NestModel model, Transform mast, int layer)
        {
            Transform made = new GameObject(HolderName) { layer = layer }.transform;
            made.SetParent(mast, false);
            made.localRotation = Quaternion.Euler(0f, 0f, spec.Turn);
            made.localScale = Vector3.one * spec.Size;
            made.localPosition = new Vector3(0f, 0f, model.Underside * spec.Size - spec.Down);
            return made;
        }

        private static Transform Part(Transform stockPart, Transform mast, Transform holder)
        {
            Transform made = new GameObject(stockPart.name) { layer = holder.gameObject.layer }.transform;
            made.SetParent(holder, false);
            made.localPosition = mast.InverseTransformPoint(stockPart.position);
            made.localRotation = Quaternion.Inverse(mast.rotation) * stockPart.rotation;
            return made;
        }
    }

    /// <summary>
    /// A click on the nest from the rungs below brings one up into it, and one from inside down to the deck. The game does the same
    /// where its ratlines end below a nest.
    /// </summary>
    public class NestEntry : GoPointerButton
    {
        internal Transform Solid;
        internal float Size;
        internal NestModel Model;
        internal List<Transform> Feet;

        private void Awake() => lookText = "crow's nest";

        public override void OnActivate()
        {
            if (!Solid || GameState.currentBoat == null || GameState.currentBoat.GetComponentInParent<BoatRefs>() != GetComponentInParent<BoatRefs>())
                return; // the player walks on the copy of the ship they are on
            Transform player = Refs.ovrController.transform;
            float half = Refs.charController.height * 0.5f + 0.05f;
            if (!(Floor(player.position) is Vector3 floor))
                return;
            bool inside = player.position.y - half > floor.y - 0.3f;
            Vector3? goal = !inside ? floor : Feet.Count > 0 ? Feet.OrderBy(f => (f.position - player.position).sqrMagnitude).First().position : Deck(player.position);
            if (goal == null)
                return;
            PlayerClimb.ClickRatlines(); // holds one still for a moment
            player.position = goal.Value + Vector3.up * half;
        }

        /// <summary>Beside the mast, what lies open to the sky: neither the hold nor the water.</summary>
        private Vector3? Deck(Vector3 near)
        {
            const float above = 0.05f, level = 0.3f, highest = 60f;
            Transform walked = GetComponentInParent<BoatRefs>().walkCol, twin = Solid.parent;
            var found = new List<Vector3>();
            foreach (float away in new[] { 0.8f, 1.2f })
                for (int i = 0; i < 8; i++)
                {
                    Vector3 from = Solid.position + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * away;
                    RaycastHit[] hits = Physics.RaycastAll(from, Vector3.down, highest, ~0, QueryTriggerInteraction.Ignore)
                        .Where(h => h.collider.transform.IsChildOf(walked) && !h.collider.transform.IsChildOf(twin) && !h.collider.GetComponentInParent<Mast>()).OrderBy(h => h.distance).ToArray();
                    if (hits.Length > 0 && hits[0].normal.y > 0.7f)
                        found.Add(hits[0].point);
                }
            if (found.Count == 0)
                return null;
            float deck = found.Select(p => p.y).OrderBy(y => y).ElementAt(found.Count / 2);
            return found.Where(p => Mathf.Abs(p.y - deck) < level).OrderBy(p => (p - near).sqrMagnitude).First() + Vector3.up * above;
        }

        /// <summary>The place on its floor nearest to this one.</summary>
        private Vector3? Floor(Vector3 near)
        {
            MeshCollider[] parts = Solid.GetComponentsInChildren<MeshCollider>();
            var found = new List<Vector3>();
            for (int i = 0; i < 12; i++)
            {
                Vector3 around = Quaternion.Euler(0f, 0f, i * 30f) * Vector3.right;
                Vector3 from = Solid.TransformPoint(around * Model.Out - Vector3.forward * (Model.Underside - 1.4f)); // above its rail
                List<Vector3> hits = parts.Select(p => p.Raycast(new Ray(from, Vector3.down), out RaycastHit hit, 2f) ? hit.point : (Vector3?)null)
                    .Where(p => p != null).Select(p => p.Value).ToList();
                if (hits.Count > 0)
                    found.Add(hits.OrderByDescending(p => p.y).First());
            }
            if (found.Count == 0)
                return null;
            // Not on the posts, nor through the hole one climbs through.
            float level = found.Select(p => p.y).OrderBy(y => y).ElementAt(found.Count / 2);
            return found.Where(p => Mathf.Abs(p.y - level) < 0.2f).OrderBy(p => (p - near).sqrMagnitude).First();
        }
    }
}
