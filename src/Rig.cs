using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A ship's rig as we built it. While she has one, her stock masts are hidden. Rigs are only ever put on by the game
    /// loading a ship's customization with a layout attached (Records), whether from a save, a cancelled order or here.
    /// </summary>
    public class Rig : MonoBehaviour
    {
        /// <summary>A mast's frame when it stands straight: z up, x forward, y to starboard, as the game expects.</summary>
        public static readonly Quaternion Upright = Quaternion.LookRotation(Vector3.up, Vector3.right);

        /// <summary>Shipyard Expansion's cure for winches that misbehave at exact right angles.</summary>
        public static readonly Quaternion WinchTilt = Quaternion.Euler(0.1f, 0f, 0f);

        public readonly List<Mast> Masts = new List<Mast>();
        public ShipLayout Layout { get; private set; }

        private BoatRefs refs;
        private Mast reference;
        private SaveBoatCustomizationData stock;
#if DEBUG
        internal SaveBoatCustomizationData Stock { set => stock = value; }
#endif
        private readonly List<GameObject> mounts = new List<GameObject>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        /// <summary>How many sails the ship's own bowsprits take, while ours stand in for them.</summary>
        private readonly Dictionary<Mast, int> roomOnStock = new Dictionary<Mast, int>();

        /// <summary>A stock mast, fitted or not, to show where things are in the ship and in the copy people walk on.</summary>
        internal static Mast Reference(BoatRefs ship) =>
            ship.GetComponentsInChildren<Mast>(true).First(IsReference);

        private static bool IsReference(Mast mast) => mast.walkColMast && IsUpright(mast) && !mast.GetComponent<BuiltMast>();

        /// <summary>Rowing boats have no mast, and some boats of other mods can't be refitted at all.</summary>
        public static bool CanHave(BoatRefs ship) => ship && ship.masts != null && ship.GetComponent<SaveableBoatCustomization>()
            && ship.GetComponent<BoatCustomParts>() && ship.GetComponentsInChildren<Mast>(true).Any(IsReference);

        /// <summary>All of the copy of her that people walk on. On some ships the masts are in a group of their own in it.</summary>
        internal static Transform WalkedCopy(BoatRefs ship)
        {
            Transform mast = Reference(ship).walkColMast;
            return ship.walkCol && mast.IsChildOf(ship.walkCol) ? ship.walkCol : mast.parent;
        }

        /// <summary>Where our parts go. Not into a rig that is hidden as a whole, nor near it: the Swan's mod drops all masts there but its own.</summary>
        private Transform Home => wholeRigs.Count > 0 ? refs.transform : reference.transform.parent;
        private Transform WalkHome => wholeRigs.Count > 0 ? WalkedCopy(refs) : reference.walkColMast.parent;

        private List<Transform> wholeRigs = new List<Transform>();

        /// <summary>It is there, though we hide it.</summary>
        internal bool HidesWhole(BoatPartOption part) => part && wholeRigs.Any(r => r && part.transform.IsChildOf(r));

        private float nextLook;

        /// <summary>The Swan's mod may switch to another of her rigs by itself, a moment after she is loaded, or show its pieces again.</summary>
        private void Update()
        {
            if (wholeRigs.Count == 0 || Time.unscaledTime < nextLook)
                return;
            nextLook = Time.unscaledTime + 0.5f;
            wholeRigs = WholeRig.Of(refs); // some are only made a while after the ship
            if (WholeRig.Contents(refs, wholeRigs).Any(p => p.activeSelf))
                HideStock();
        }

        public static bool IsUpright(Mast mast) => !mast.onlyStaysails && !mast.onlySquareSails;

        // ---- Putting on and taking off ----

        /// <summary>Turns the ship's stock rig into one of ours, the same in every way.</summary>
        public static Rig Convert(BoatRefs ship)
        {
            ShipLayout stock = StockRig.Capture(ship);
            Bill.NoteStock(ship, stock);
            return Install(ship, stock);
        }

        /// <summary>A rig of ours to begin with: a copy of her stock rig, or none where that can't be copied.</summary>
        public static Rig Begin(BoatRefs ship)
        {
            if (WholeRig.Of(ship).Count == 0)
                return Convert(ship);
            Bill.NoteStock(ship, new ShipLayout());
            return Install(ship, new ShipLayout());
        }

        public static Rig Install(BoatRefs ship, ShipLayout layout)
        {
            if (ship.GetComponent<Rig>())
                throw new InvalidOperationException(ship.name + " already has a built rig");
            var customization = ship.GetComponent<SaveableBoatCustomization>();
            // A stock rig is legal by the game's own rules, whatever ours make of it.
            List<Problem> errors = LayoutRules.Check(layout, new GameCatalog()).Where(p => p.Error).ToList();
            if (errors.Count > 0 && !layout.FromStock)
                throw new InvalidOperationException(string.Join("; ", errors.Select(p => p.ToString()).ToArray()));
            SaveBoatCustomizationData stock = customization.GetData();
            SaveBoatCustomizationData bare = customization.GetData();
            bare.sails.Clear();
            GiveSlots(ship, layout);
            string json = layout.ToJson();
            if (ShipLayout.FromJson(json).Outline() != layout.Outline()) // before anything is taken off the ship
                throw new InvalidOperationException("the layout doesn't survive being saved");
            if (layout.FromStock)
                foreach (SparSpec spar in layout.Spars())
                    ExpansionData.Move(ship, spar.Template.Slot, spar.Slot);
            Records.Attach(bare, json);
            customization.LoadData(bare);
            var rig = ship.GetComponent<Rig>();
            if (rig)
                rig.stock = stock;
            return rig;
        }

        /// <summary>
        /// Takes our rig off. A converted ship gets her sails back on her stock masts, as they are now. Any other gets the
        /// sails she had before, if that was in this session; otherwise her poles are bare.
        /// </summary>
        public void Remove()
        {
            BoatRefs ship = refs;
            var customization = ship.GetComponent<SaveableBoatCustomization>();
            SaveBoatCustomizationData data = customization.GetData(); // also brings the layout up to date
            if (!Layout.FromStock && stock != null)
            {
                // Only the sails: her other parts and her paint may have been changed and paid for since.
                data.sails.Clear();
                data.sails.AddRange(stock.sails);
            }
            if (Layout.FromStock)
                data.sails.AddRange(Layout.Spars().SelectMany(m => m.Sails.Where(s => HasSail(s.Prefab)).Select(s => new SaveSailData
                {
                    prefabIndex = s.Prefab, mastIndex = m.Template.Slot, installHeight = s.Height / ((m as MastSpec)?.Scale ?? (m as SpritSpec)?.Scale ?? 1f), sailColor = s.Color,
                    minAngle = s.MinAngle, maxAngle = s.MaxAngle, health = 100f, scaleY = s.ScaleY, scaleZ = s.ScaleZ
                })));
            if (Layout.FromStock)
                foreach (SparSpec spar in Layout.Spars())
                    ExpansionData.Move(ship, spar.Slot, spar.Template.Slot);
            Records.Detach(data);
            customization.LoadData(data);
        }

        /// <summary>
        /// Another layout in place of this one, while the ship is in a shipyard. Unlike all other ways this doesn't go
        /// through the game's records, which would undo what has been ordered but not confirmed. It may be an illegal one.
        /// </summary>
        internal static Rig Rebuild(BoatRefs ship, ShipLayout layout)
        {
            var old = ship.GetComponent<Rig>();
            SaveBoatCustomizationData stock = old.stock;
            GiveSlots(ship, layout);
            old.TakeDown(false);
            try
            {
                Build(ship, layout);
            }
            finally
            {
                ship.GetComponent<Rig>().stock = stock; // also if it fails, as another layout is put on then
            }
            return ship.GetComponent<Rig>();
        }

        private static void GiveSlots(BoatRefs ship, ShipLayout layout)
        {
            // Masts of whole rigs that aren't fitted take their slots when they are.
            var taken = new HashSet<int>(WholeRig.Of(ship).SelectMany(r => r.GetComponentsInChildren<Mast>(true)).Select(m => m.orderIndex));
            foreach (SparSpec spar in layout.Spars().Where(m => m.Slot < 0))
            {
                IEnumerable<int> free = Enumerable.Range(0, ship.masts.Length).Reverse()
                    .Where(i => !ship.masts[i] && layout.Spars().All(m => m.Slot != i) && !taken.Contains(i));
                // The list is made longer to match when the rig is built.
                spar.Slot = free.Any() ? free.First() : Mathf.Max(ship.masts.Length, layout.Spars().Max(m => m.Slot) + 1, taken.DefaultIfEmpty(-1).Max() + 1);
            }
        }

        internal static void Build(BoatRefs ship, ShipLayout layout)
        {
            var rig = ship.gameObject.AddComponent<Rig>();
            rig.refs = ship;
            rig.Layout = layout;
            rig.reference = Reference(ship);
            rig.wholeRigs = WholeRig.Of(ship);
            foreach (Mast mast in ship.masts.Where(m => m && m.sails != null && rig.Hides(m)))
                mast.RemoveAllSails();
            rig.HideStock();
            rig.StandFittings(layout);
            rig.AddHelms();
            rig.TakeTillerOff();
            int slots = layout.Spars().Select(m => m.Slot + 1).DefaultIfEmpty(0).Max();
            if (ship.masts.Length < slots)
                Array.Resize(ref ship.masts, slots); // a mod that made the list longer is gone
            var catalog = new GameCatalog();
            foreach (SparSpec spar in layout.Spars())
                WinchNeeds.Settle(spar, catalog, layout);
            foreach (MastSpec spec in layout.Masts.OrderBy(m => m.Foot.y)) // a topmast's squares join those below
            {
                // What can't be built stays in the layout, so that it is saved again and returns with its mod.
                if (!spec.Template.Find())
                    Debug.LogWarning($"[Ship Builder] {ship.name}: {spec.Name} left out, no mast {spec.Template.Name} on ship {spec.Template.Ship}");
                else if (spec.Slot < 0 || ship.masts[spec.Slot])
                    Debug.LogError($"[Ship Builder] {ship.name}: {spec.Name} left out, slot {spec.Slot} is taken");
                else
                    rig.AddMast(spec);
            }
            foreach (StaySpec spec in layout.Stays)
            {
                if (!StayMath.Ends(layout, spec, out Vector3 upper, out Vector3 lower))
                    Debug.LogWarning($"[Ship Builder] {ship.name}: {spec.Name} left out, a mast it is made fast to is gone");
                else if (spec.Slot < 0 || ship.masts[spec.Slot])
                    Debug.LogError($"[Ship Builder] {ship.name}: {spec.Name} left out, slot {spec.Slot} is taken");
                else
                    rig.AddStay(spec, upper, lower);
            }
            foreach (SpritSpec spec in layout.Bowsprits)
            {
                Mast stock = spec.Template.Find();
                if (!stock || !StockRig.IsFitted(ship, stock))
                    Debug.LogWarning($"[Ship Builder] {ship.name}: {spec.Name} left out, it isn't fitted");
                else if (spec.Slot < 0 || ship.masts[spec.Slot])
                    Debug.LogError($"[Ship Builder] {ship.name}: {spec.Name} left out, slot {spec.Slot} is taken");
                else
                    rig.AddBowsprit(spec, stock);
            }
            Hull.RigChanged();
            CrewNames.Offer();
        }

        /// <summary>Puts each helm and pump that can be moved where the layout says, or where it came.</summary>
        internal void StandFittings(ShipLayout layout)
        {
            foreach (DeckFitting fitting in DeckFitting.Of(refs))
                fitting.Stand(layout.Fittings?.FirstOrDefault(f => f.What == fitting.Key));
        }

        private readonly Dictionary<string, HelmBuilder> helms = new Dictionary<string, HelmBuilder>();

        internal IEnumerable<Transform> HelmTwins() => helms.Values.Select(h => h.Solid);

        internal IEnumerable<Renderer> LooksOfHelm(string name) => helms.TryGetValue(name, out HelmBuilder helm) ? helm.Looks() : new Renderer[0];

        private void AddHelms()
        {
            foreach (HelmSpec spec in Layout.Helms)
                try
                {
                    if (HelmBuilder.Build(refs, spec) is HelmBuilder helm)
                        helms[spec.Name] = helm;
                    else // it stays in the layout, and returns with the other
                        Debug.LogWarning($"[Ship Builder] {refs.name}: {spec.Name} left out, she has no helm {spec.What}");
                }
                catch (Exception e) // she can do without
                {
                    Debug.LogError($"[Ship Builder] {refs.name}: {spec.Name} left out: {e}");
                }
        }

        /// <summary>
        /// Switched off and not just out of sight, as other mods steer by the first helm that is on, and Virtual Crew's pilot stands
        /// at it. But never without another one that is really there.
        /// </summary>
        private void TakeTillerOff()
        {
            if (!Layout.IsTillerOff || helms.Count == 0)
                return;
            // Also those that are switched off: she is that as a whole while a save loads, if she is far away.
            foreach (GameObject part in DeckFitting.Tillers(refs, true).SelectMany(t => DeckFitting.AllOf(refs, t)).Where(p => p.activeSelf).ToList())
            {
                hidden.Add(part);
                part.SetActive(false);
            }
        }

        internal void StandHelms(ShipLayout layout)
        {
            foreach (HelmSpec spec in layout.Helms)
                if (helms.TryGetValue(spec.Name, out HelmBuilder helm))
                    helm.Stand(spec);
        }

        /// <summary>Clears our parts away, so that the game can load the ship's customization afresh.</summary>
        internal void TakeDown(bool forGood = true)
        {
            foreach (Mast mast in Masts)
            {
                mast.GetComponent<BuiltMast>().Clearing = true;
                mast.RemoveAllSails();
                refs.masts[mast.orderIndex] = null;
                mast.reefWinch = mast.midAngleWinch = mast.leftAngleWinch = mast.rightAngleWinch = new GPButtonRopeWinch[0];
                // They are only gone at the end of the frame, and must not be in the way of the new ones until then.
                mast.gameObject.SetActive(false);
                if (!(mast.GetComponent<BuiltMast>().Spec is SpritSpec)) // that one is the ship's own
                {
                    mast.walkColMast.gameObject.SetActive(false);
                    Destroy(mast.walkColMast.gameObject);
                }
                Destroy(mast.gameObject);
            }
            foreach (KeyValuePair<Mast, int> sprit in roomOnStock.Where(s => s.Key))
                sprit.Key.maxSails = sprit.Value;
            foreach (GameObject mount in mounts)
            {
                mount.SetActive(false);
                Destroy(mount);
            }
            foreach (Mesh mesh in meshes)
                Destroy(mesh);
            Masts.Clear();
            foreach (HelmBuilder helm in helms.Values)
                helm.Remove();
            helms.Clear();
            foreach (DeckFitting fitting in DeckFitting.Of(refs))
                fitting.PutBack();
            foreach (GameObject part in hidden.Where(p => p))
                part.SetActive(true);
            // If another rig was chosen meanwhile, its mod sorts out which pieces belong to it once it is switched on.
            foreach (GameObject whole in wholeRigs.Where(r => forGood && r && r.gameObject.activeSelf && r.GetComponent<BoatPartOption>()).Select(r => r.gameObject))
            {
                whole.SetActive(false);
                whole.SetActive(true);
            }
            Hull.RigChanged();
            DestroyImmediate(this);
        }

        /// <summary>The square on the masts below that a mast's squares turn with, or null.</summary>
        internal Sail SquareBelow(BuiltMast mast)
        {
            var catalog = new GameCatalog();
            for (var spec = mast.Spec as MastSpec; spec != null;)
            {
                spec = LayoutEdits.Below(Layout, spec, catalog);
                Mast below = spec == null ? null : Masts.FirstOrDefault(m => m && m.GetComponent<BuiltMast>().Spec == spec);
                GameObject square = below ? below.sails.LastOrDefault(s => s && s.GetComponent<Sail>().squareSail) : null;
                if (square)
                    return square.GetComponent<Sail>();
            }
            return null;
        }

        /// <summary>Joins the topmasts above a mast to its squares again, after those have changed.</summary>
        internal void JoinAbove(BuiltMast mast)
        {
            var catalog = new GameCatalog();
            foreach (Mast above in Masts.Where(m => m && m.GetComponent<BuiltMast>().Spec is MastSpec spec && LayoutEdits.Below(Layout, spec, catalog) == mast.Spec).ToList())
                above.UpdateControllerAttachments();
        }

        /// <summary>The layout as the ship is now: sails may have been moved, resized, dyed or taken off in a shipyard.</summary>
        public string Snapshot()
        {
            var catalog = new GameCatalog();
            foreach (Mast mast in Masts)
            {
                if (mast.sails == null) // the ship hasn't been switched on since the rig was built, so nothing has changed
                    continue;
                var built = mast.GetComponent<BuiltMast>();
                built.Spec.Sails.Clear();
                foreach (GameObject hung in mast.sails)
                {
                    if (!built.BySail.TryGetValue(hung, out BuiltMast.Lines lines) || lines.Spec == null)
                        continue;
                    Note(hung.GetComponent<Sail>(), lines.Spec);
                    built.Spec.Sails.Add(lines.Spec);
                }
                built.Spec.Sails.AddRange(built.Missing);
                WinchNeeds.Settle(built.Spec, catalog, Layout);
            }
            return Layout.ToJson();
        }

        internal static void Note(Sail sail, SailSpec spec)
        {
            spec.Height = sail.GetCurrentInstallHeight();
            spec.ScaleY = sail.GetScaleY();
            spec.ScaleZ = sail.GetScaleZ();
            spec.Color = sail.activeColor;
            spec.Look = SailLook.Of(sail) ?? spec.Look;
            spec.MinAngle = sail.minAngle;
            spec.MaxAngle = sail.maxAngle;
        }

        // ---- The stock rig ----

        /// <summary>Bowsprits stay: they are part of the hull's fittings.</summary>
        public bool Hides(Mast mast) => !mast.GetComponent<BuiltMast>() && (!mast.onlySquareSails || IsInWhole(mast));

        private bool IsInWhole(Mast mast) => WholeRig.Holds(wholeRigs, mast);

        private readonly Dictionary<Mast, List<GameObject>> pieces = new Dictionary<Mast, List<GameObject>>();

        private List<GameObject> PiecesOf(Mast mast)
        {
            if (!pieces.TryGetValue(mast, out List<GameObject> found))
                pieces[mast] = found = SparShape.Pieces(mast.gameObject);
            return found;
        }

        public void HideStock()
        {
            Mast[] kept = Layout.Masts.Where(m => m.KeepFittings).Select(m => m.Template.Find()).Where(m => m).ToArray();
            // A mast that isn't on her may list the same shrouds.
            var stays = new HashSet<GameObject>(kept.Select(m => m.GetComponent<BoatPartOption>()).Where(o => o && o.childOptions != null).SelectMany(o => o.childOptions));
            foreach (Mast mast in refs.GetComponentsInChildren<Mast>(true).Where(m => Hides(m) && !IsInWhole(m)))
            {
                mast.gameObject.SetActive(false);
                if (mast.walkColMast)
                    mast.walkColMast.gameObject.SetActive(false);
                var option = mast.GetComponent<BoatPartOption>();
                if (kept.Contains(mast)) // its shrouds stay, but ours has a copy of its pole
                    foreach (GameObject piece in PiecesOf(mast))
                        piece.SetActive(false);
                else if (option && option.childOptions != null)
                    foreach (GameObject child in option.childOptions.Where(c => c && !stays.Contains(c)))
                    {
                        child.SetActive(false);
                        var fitting = child.GetComponent<BoatPartOption>();
                        if (fitting && fitting.walkColObject)
                            fitting.walkColObject.SetActive(false);
                    }
            }
            foreach (BoatPartOption fitting in refs.GetComponentsInChildren<BoatPartOption>(true).Where(HidesFitting))
                foreach (GameObject part in new[] { fitting.gameObject, fitting.walkColObject }.Concat(fitting.childOptions ?? new GameObject[0]).Where(p => p && !stays.Contains(p)))
                    part.SetActive(false);
            foreach (GameObject part in RigOnTheHull().Concat(WholeRig.Contents(refs, wholeRigs)).Where(p => p.activeSelf).ToList())
            {
                if (!hidden.Contains(part))
                    hidden.Add(part);
                part.SetActive(false);
            }
            FollowTheYard();
        }

        /// <summary>
        /// A stock mast that stands where it stood is a copy, with whatever the yard had fitted on it. If the yard's menu now puts a
        /// nest there or takes it off, that happens to the hidden mast, and ours has to do the same.
        /// </summary>
        private void FollowTheYard()
        {
            foreach (Mast mast in Masts)
            {
                var spec = mast.GetComponent<BuiltMast>().Spec as MastSpec;
                Mast stock = spec != null && spec.KeepFittings ? spec.Template.Find() : null;
                if (!stock || stock.GetComponentInParent<BoatRefs>() != refs)
                    continue;
                Transform model = mast.transform.Find("model");
                if (model)
                    Follow(stock.transform, model);
                if (stock.walkColMast && mast.walkColMast)
                    Follow(stock.walkColMast, mast.walkColMast);
            }
        }

        private static void Follow(Transform stock, Transform copy)
        {
            foreach (IGrouping<string, Transform> alike in copy.Cast<Transform>().GroupBy(t => t.name).ToList())
            {
                Transform[] ours = alike.ToArray(), theirs = stock.Cast<Transform>().Where(t => t.name == alike.Key).ToArray();
                if (ours.Length != theirs.Length)
                    continue; // some weren't copied, so there is no telling which is which
                for (int i = 0; i < ours.Length; i++)
                {
                    if (ours[i].gameObject.activeSelf != theirs[i].gameObject.activeSelf)
                        ours[i].gameObject.SetActive(theirs[i].gameObject.activeSelf);
                    Follow(theirs[i], ours[i]);
                }
            }
        }

        /// <summary>
        /// This part of the yard's menu is a crow's nest that isn't seen, as its mast is hidden and the one we have for it was moved.
        /// </summary>
        public bool HidesNest(BoatPartOption option)
        {
            List<Transform> nests = StockNest.Of(option);
            if (nests.Count == 0)
                return false;
            Mast[] all = Layout.Masts.Select(m => m.Template.Find()).Where(m => m).ToArray();
            MastSpec[] kept = Layout.Masts.Where(m => m.KeepFittings).ToArray();
            return !nests.Any(nest =>
            {
                if (nest.name.StartsWith("crows_nest_mid") && refs.GetComponent<SaveableObject>().sceneIndex == 70) // the jong's
                    return kept.Any(m => m.Template.Name == (nest.name == "crows_nest_mid0" ? "mast_main_1" : "mast_main_2"));
                Mast on = nest.GetComponentsInParent<Mast>(true).FirstOrDefault();
                return kept.Select(m => m.Template.Find()).Any(m => m && (on ? m == on : StockNest.Holds(m, StockNest.At(refs, nest), all)));
            });
        }

        /// <summary>
        /// This part of the yard's menu belongs to a stock mast that is hidden, but isn't below it: the San Juan's shrouds, or the
        /// Starling's reinforcements. The game only fits those with that mast, so they can't stay without it.
        /// </summary>
        public bool HidesFitting(BoatPartOption option)
        {
            if (!option || option.requires == null || option.GetComponentsInParent<Mast>(true).Length > 0)
                return false;
            List<Mast> on = option.requires.Where(r => r).Select(r => r.GetComponent<Mast>()).Where(m => m && IsUpright(m) && Hides(m)).ToList();
            return on.Count > 0 && StockNest.Of(option).Count == 0 // those have rules of their own
                && !on.All(m => Layout.Masts.Any(k => k.KeepFittings && k.Template.Find() == m));
        }

        /// <summary>What was hidden though it isn't an option, so that the game won't bring it back itself.</summary>
        private readonly List<GameObject> hidden = new List<GameObject>();

        /// <summary>
        /// Rigging that belongs to a mast, though nothing in the game says so: the small dhow's shrouds with their deadeyes, and the
        /// jong's crow's nests.
        /// </summary>
        private List<GameObject> RigOnTheHull()
        {
            bool Kept(params string[] masts) => Layout.Masts.Any(m => m.KeepFittings && masts.Contains(m.Template.Name));
            var names = new List<string>();
            switch (refs.GetComponent<SaveableObject>().sceneIndex)
            {
                case 10:
                    if (!Kept("mast", "mast_taller"))
                        names.AddRange(new[] { "Cylinder_002", "static_rig", "static_rig_001" });
                    break;
                case 70:
                    if (!Kept("mast_main_1")) names.Add("crows_nest_mid0");
                    if (!Kept("mast_main_2")) names.Add("crows_nest_mid1");
                    break;
            }
            // Shipyard Expansion's nests go with their masts, too.
            Mast[] all = Layout.Masts.Select(m => m.Template.Find()).Where(m => m).ToArray();
            Mast[] kept = Layout.Masts.Where(m => m.KeepFittings).Select(m => m.Template.Find()).Where(m => m).ToArray();
            List<GameObject> nests = StockNest.Loose(refs).Where(n => !n.GetComponentInParent<BuiltMast>() && !kept.Any(m => StockNest.Holds(m, StockNest.At(refs, n), all)))
                .SelectMany(n => new[] { n, StockNest.Twin(refs, n) }).Where(t => t).Select(t => t.gameObject).ToList();
            return names.Count == 0 ? nests : new[] { refs.boatModel, WalkedCopy(refs) }.SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .Where(t => names.Contains(t.name)).Select(t => t.gameObject).Concat(nests).Distinct().ToList();
        }

        /// <summary>
        /// How much heavier she is than the game thinks. It counts the stock masts though they are hidden, and doesn't
        /// know ours or their sails.
        /// </summary>
        public float ExtraMass(Func<Sail, float> sailMass)
        {
            float mass = 0f;
            foreach (BoatPart part in refs.GetComponent<BoatCustomParts>().availableParts)
            {
                BoatPartOption option = part.GetActiveOption();
                Mast mast = option.GetComponent<Mast>();
                if (mast && Hides(mast))
                    mass -= option.mass;
            }
            mass += Layout.Helms.Sum(h => h.Mass);
            foreach (Mast mast in Masts)
            {
                var built = mast.GetComponent<BuiltMast>();
                mass += built.Mass;
                foreach (GameObject sail in mast.sails)
                    mass += sailMass(sail.GetComponent<Sail>());
            }
            return mass;
        }

        // ---- Masts ----

        public Mast AddMast(MastSpec spec)
        {
            Mast template = spec.Template.Find();
            Transform ship = refs.transform;

            // Local axes the game expects of a mast: z up it, x forward, y to starboard. Its origin is at the top.
            Quaternion lean = Quaternion.Euler(spec.Lean);
            Quaternion facing = ship.rotation * lean * Upright;
            float length = MastLength(template) * spec.Scale;
            Vector3 top = ship.TransformPoint(spec.Foot + lean * Vector3.up * length);

            GameObject made = MakeSpar(spec, top, facing);
            var copies = new Dictionary<Transform, Transform>();
            Transform model = CopyModel(template, spec.KeepFittings, made.transform, spec.Rail != null, copies);
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.Euler(0f, 0f, spec.Turn);
            model.localScale = Vector3.one * spec.Scale;

            var part = template.GetComponent<BoatPartOption>();
            var mast = made.AddComponent<Mast>();
            mast.mastHeight = template.mastHeight * spec.Scale;
            mast.extraBottomHeight = template.extraBottomHeight * spec.Scale;
            mast.mastCols = model.GetComponents<CapsuleCollider>();
            foreach (CapsuleCollider col in mast.mastCols)
                col.isTrigger = true;
            mast.walkColMast = MakeWalkTwin(template, spec, top, facing, copies);
            if (spec.KeepFittings && template.GetComponentsInParent<BoatRefs>(true).Contains(refs)) // she may be switched off as a whole
                StarlingClimb.Link(copies);
            Complete(mast, spec, (part ? part.mass * spec.Scale * spec.Scale * spec.Scale : 0f) + (spec.Nest?.Mass ?? 0f),
                template.transform.InverseTransformPoint(template.mastReefAtt[0].position) * spec.Scale);
            if (spec.Shrouds != null)
            {
                Transform from = reference.transform, to = reference.walkColMast;
                ShroudBuilder.Build(refs, spec, made.transform, mast.walkColMast, to.TransformPoint(from.InverseTransformPoint(ship.position)),
                    to.rotation * Quaternion.Inverse(from.rotation) * ship.rotation, new GameCatalog(), meshes);
            }
            if (spec.Rail != null)
                RailParts.Of(template)?.Build(spec, made.transform, mast.walkColMast);
            if (spec.Nest != null)
                NestBuilder.Build(spec.Nest, made.transform, mast.walkColMast, Feet(spec, mast.walkColMast));
            return mast;
        }

        /// <summary>Where one comes down from a mast's nest: just inboard of its shrouds. Without any, the nest looks for the deck.</summary>
        private List<Transform> Feet(MastSpec spec, Transform twin)
        {
            const float inboard = 0.8f, above = 0.2f;
            List<Vector3> places = new[] { spec.Shrouds?.Port, spec.Shrouds?.Starboard }.Where(f => f != null && f.Count > 0)
                .Select(f => new Vector3(Mathf.MoveTowards(f[0].x, 0f, inboard), f[0].y + above, f[0].z)).ToList();
            return places.Select(place =>
            {
                Transform made = new GameObject("below the nest") { layer = twin.gameObject.layer }.transform;
                made.SetParent(twin, false);
                made.position = reference.walkColMast.TransformPoint(reference.transform.InverseTransformPoint(refs.transform.TransformPoint(place)));
                return made;
            }).ToList();
        }

        /// <summary>Inactive until it is complete: Mast.Awake registers with the ship and reads the winches at once.</summary>
        private GameObject MakeSpar(SparSpec spec, Vector3 top, Quaternion facing)
        {
            var made = new GameObject(spec.Name) { layer = reference.gameObject.layer };
            made.SetActive(false);
            made.transform.SetParent(Home, false);
            made.transform.SetPositionAndRotation(top, facing);
            return made;
        }

        private void Complete(Mast mast, SparSpec spec, float mass, Vector3 halyardPoint)
        {
            var built = mast.gameObject.AddComponent<BuiltMast>();
            built.Spec = spec;
            built.Mass = mass;
            built.HalyardPoint = halyardPoint;
            mast.orderIndex = spec.Slot;
            mast.shipRigidbody = refs.GetComponent<Rigidbody>();
            mast.maxSails = spec.Sails.Count; // the game's shipyard can't give a new sail winches
            mast.reefWinch = mast.midAngleWinch = mast.leftAngleWinch = mast.rightAngleWinch = new GPButtonRopeWinch[0];
            mast.midRopeAtt = mast.mastReefAtt = mast.mastReefAttExtension = new Transform[0];
            mast.startSailPrefabs = new GameObject[0];
            mast.startSailsHeightOffsets = new float[0];

            Masts.Add(mast);
            mast.gameObject.SetActive(true);
            foreach (SailSpec sail in spec.Sails)
                if (HasSail(sail.Prefab))
                    AddSail(mast, sail);
                else
                {
                    Debug.LogWarning($"[Ship Builder] {refs.name}: sail {sail.Prefab} on {spec.Name} left out, it isn't in the game");
                    built.Missing.Add(sail);
                }
            if (spec.Stowed.Count > 0)
            {
                foreach (SailSpec sail in spec.Stowed)
                    built.Stowed.Add(MakeLines(mast, sail));
                mast.UpdateControllerAttachments(); // hides winches without a line
            }
            Pulley.ShowBlocks(mast, spec);
        }

        internal static bool HasSail(int prefab)
        {
            GameObject[] all = PrefabsDirectory.instance.sails;
            return prefab >= 0 && prefab < all.Length && all[prefab];
        }

        // ---- Stays ----

        /// <summary>How far a stock stay may be stretched or squeezed, as a part of its length.</summary>
        private const float StayStretch = 0.03f;

        private const float StayMassPerMetre = 1f; // as most stock ones

        /// <summary>Local axes the game expects of a stay: z up it, y to starboard.</summary>
        internal static Quaternion AlongStay(Transform ship, Vector3 upper, Vector3 lower) =>
            ship.rotation * Quaternion.LookRotation(upper - lower, Vector3.right);

        private Mast AddStay(StaySpec spec, Vector3 upper, Vector3 lower)
        {
            Transform ship = refs.transform;
            float length = (upper - lower).magnitude;
            Vector3 top = ship.TransformPoint(upper);
            Quaternion facing = AlongStay(ship, upper, lower);
            GameObject made = MakeSpar(spec, top, facing);
            var mast = made.AddComponent<Mast>();
            mast.onlyStaysails = true;
            mast.mastCols = new CapsuleCollider[0];

            Mast template = spec.Template?.Find();
            float stretch = template ? length / MastLength(template) : 0f;
            float mass = StayMassPerMetre * length;
            if (template && !StayMath.Reversed(template) && Mathf.Abs(stretch - 1f) <= StayStretch)
            {
                Transform model = CopyModel(template, true, made.transform);
                model.localPosition = Vector3.zero;
                model.localRotation = Quaternion.identity;
                model.localScale = new Vector3(1f, 1f, stretch);
                mast.mastHeight = template.mastHeight * stretch;
                var part = template.GetComponent<BoatPartOption>();
                if (part)
                    mass = part.mass;
            }
            else
            {
                Mesh mesh = StayMesh.Make(length, spec.Radius);
                meshes.Add(mesh);
                var model = new GameObject("model") { layer = made.layer };
                model.transform.SetParent(made.transform, false);
                model.AddComponent<MeshFilter>().sharedMesh = mesh;
                model.AddComponent<MeshRenderer>().sharedMaterial = ShroudBuilder.Rope(refs);
                mast.mastHeight = length - StayMath.Fittings;
            }

            // As on stock stays: sails on masts must not run into it, and swing only as far as it lets them.
            GameObject twin = MakeTwinObject(spec, top, facing);
            var col = twin.AddComponent<CapsuleCollider>();
            col.direction = 2;
            col.radius = spec.Radius;
            col.height = length;
            col.center = Vector3.back * length / 2f;
            mast.walkColMast = twin.transform;
            BeAPart(made, twin, upper.z < lower.z && Layout.Masts.All(m => m.Foot.z < lower.z), mass);
            Complete(mast, spec, mass, Vector3.zero);
            return mast;
        }

        /// <summary>
        /// Every stock stay is a part from the yard's menu, and other mods rely on it: SailInfo names a stay by it, at every look at
        /// one of its winches, and without it the winch won't turn.
        /// </summary>
        private static void BeAPart(GameObject made, GameObject twin, bool forestay, float mass)
        {
            var part = made.AddComponent<BoatPartOption>();
            part.optionName = forestay ? "forestay" : "stay";
            part.mass = Mathf.RoundToInt(mass);
            part.requires = new List<BoatPartOption>();
            part.requiresDisabled = new List<BoatPartOption>();
            part.childOptions = new GameObject[0];
            part.walkColObject = twin;
            part.canInstall = true; // the yard asks
        }

        // ---- Bowsprits ----

        /// <summary>
        /// Nothing to see: a mast of ours in the very place of the ship's own bowsprit, which stays. It only keeps the sails
        /// and their winches, as our masts do.
        /// </summary>
        private void AddBowsprit(SpritSpec spec, Mast stock)
        {
            if (stock.sails != null)
                stock.RemoveAllSails();
            roomOnStock[stock] = stock.maxSails;
            stock.maxSails = 0; // or the yard's own menu could hang another sail there
            float scale = stock.transform.lossyScale.z;
            GameObject made = MakeSpar(spec, stock.transform.position, stock.transform.rotation);
            var mast = made.AddComponent<Mast>();
            mast.onlySquareSails = true;
            mast.mastHeight = stock.mastHeight * scale;
            mast.extraBottomHeight = stock.extraBottomHeight * scale;
            mast.mastCols = stock.mastCols;
            // Shipyard Expansion's have no such object, and then the game doesn't look what a sail there runs into.
            mast.walkColMast = stock.walkColMast;
            if (!mast.walkColMast)
            {
                mast.walkColMast = MakeTwinObject(spec, stock.transform.position, stock.transform.rotation).transform;
                mounts.Add(mast.walkColMast.gameObject);
            }
            Complete(mast, spec, 0f, stock.transform.InverseTransformPoint(stock.mastReefAtt[0].position) * scale);
            BoatPartOption part = StockRig.PartOf(stock);
            mast.GetComponent<BuiltMast>().OwnPart = part && part.walkColObject ? part.walkColObject.transform : null;
        }

        /// <summary>What there is to see of one of our masts, stays or bowsprits.</summary>
        internal static GameObject ModelOf(Mast mast)
        {
            Transform model = mast.transform.Find("model");
            if (model)
                return model.gameObject;
            Mast stock = mast.GetComponent<BuiltMast>().Spec.Template?.Find();
            return stock ? stock.gameObject : mast.gameObject;
        }

        /// <summary>
        /// The part people walk into, and the sails' swing is measured against. It takes its size from its mesh and stays
        /// at scale 1: the game puts the swing check inside it, and only leaves out this very object as an obstacle, so
        /// neither a scaled object nor a scaled child would do.
        /// </summary>
        private Transform MakeWalkTwin(Mast template, MastSpec spec, Vector3 top, Quaternion facing, Dictionary<Transform, Transform> copies)
        {
            GameObject twin = MakeTwinObject(spec, top, facing);
            twin.tag = template.walkColMast.tag;

            Quaternion turn = Quaternion.Euler(0f, 0f, spec.Turn);
            // A topmast may share the one of the mast below it (the Starling's). That is of another shape, and has the other's shrouds.
            bool shared = !template.GetComponent<MeshFilter>() && template.walkColMast.name != template.name && PiecesOf(template).Count == 0;
            MeshCollider source = shared ? null : template.walkColMast.GetComponent<MeshCollider>();
            if (source && source.sharedMesh.isReadable)
            {
                Mesh mesh = Instantiate(spec.KeepFittings && spec.Rail != null && RailParts.Of(template) is RailParts rail ? rail.WithoutRail(source.sharedMesh)
                    : spec.KeepFittings || StockJoints.Of(template) != null ? source.sharedMesh
                    : DeckGear.Without(source.sharedMesh, MastLength(template), MastRadius(template)));
                meshes.Add(mesh);
                mesh.vertices = mesh.vertices.Select(v => turn * v * spec.Scale).ToArray();
                mesh.RecalculateBounds();
                var col = twin.AddComponent<MeshCollider>();
                col.convex = source.convex;
                col.sharedMaterial = source.sharedMaterial;
                col.sharedMesh = mesh;
            }
            else
            {
                SparShape.Read(template.gameObject, out SparShape shape);
                var col = twin.AddComponent<CapsuleCollider>();
                col.direction = 2;
                col.center = shape.Center * spec.Scale;
                col.height = (shape.Length + shape.Above) * spec.Scale;
                col.radius = MastRadius(template) * spec.Scale;
            }

            // Its shrouds, if it stands where they fit. These may be scaled children: they are obstacles to the sails on the
            // stock mast too. The rings around a mast are left out, as a sail can't hang on it without touching them.
            foreach (Transform fitting in shared ? new Transform[0] : template.walkColMast.Cast<Transform>())
            {
                var shape = fitting.GetComponent<MeshCollider>();
                if (!spec.KeepFittings || fitting.GetComponentInChildren<ShipyardSailColChecker>(true)
                    || spec.Rail != null && RailParts.Of(template)?.IsWalked(fitting) == true
                    || !(shape ? ReachesAway(template.walkColMast, fitting, shape.sharedMesh) : HoldsRatlines(fitting)))
                    continue;
                GameObject copy = Instantiate(fitting.gameObject, twin.transform);
                Pair(fitting, copy.transform, copies);
                copy.name = fitting.name;
                copy.transform.localPosition = turn * fitting.localPosition * spec.Scale;
                copy.transform.localRotation = turn * fitting.localRotation;
                copy.transform.localScale = fitting.localScale * spec.Scale;
            }
            return twin.transform;
        }

        /// <summary>
        /// The Starling has all that belongs to one choice in the yard in a group with no shape of its own: ratlines with their
        /// ledges, or the floor of a top with the ratlines up to it.
        /// </summary>
        private static bool HoldsRatlines(Transform group) => group.GetComponentsInChildren<Collider>(true).Any(c => c.CompareTag("Ratlines"));

        /// <summary>Notes which part of a fresh copy is which. Later, parts may have been taken out of it.</summary>
        private static void Pair(Transform from, Transform copy, Dictionary<Transform, Transform> copies)
        {
            Transform[] theirs = from.GetComponentsInChildren<Transform>(true), ours = copy.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < theirs.Length && i < ours.Length; i++)
                copies[theirs[i]] = ours[i];
        }

        private GameObject MakeTwinObject(SparSpec spec, Vector3 top, Quaternion facing)
        {
            Transform from = reference.transform, to = reference.walkColMast;
            var twin = new GameObject(spec.Name) { layer = to.gameObject.layer };
            twin.transform.SetParent(WalkHome, false);
            twin.transform.position = to.TransformPoint(from.InverseTransformPoint(top));
            twin.transform.rotation = to.rotation * Quaternion.Inverse(from.rotation) * facing;
            return twin;
        }

        /// <summary>
        /// Shrouds and deck blocks hang under the stock masts, shaped for the one place each mast stands. On a mast that
        /// has moved they would end in the air. Flags are cloth, not plain meshes, and stay.
        /// </summary>
        /// <summary>Something of a stock mast's own goes down from it to the ship's side.</summary>
        internal static bool HasRopesToTheSide(Mast mast) => SparShape.ListsRopesToTheSide(mast.gameObject, MastLength(mast)) || mast.GetComponentsInChildren<MeshFilter>(true).Any(m =>
            m.transform != mast.transform && !m.GetComponentInParent<Sail>() && ReachesAway(mast.transform, m.transform, m.sharedMesh)
            && Quaternion.Inverse(mast.transform.rotation) * m.transform.TransformVector(m.sharedMesh.bounds.size) is Vector3 size
            && Mathf.Abs(size.z) > MastLength(mast) * 0.4f);

        private static bool ReachesAway(Transform mast, Transform fitting, Mesh mesh, float reach = FittingReach)
        {
            if (!mesh)
                return false;
            Bounds bounds = mesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                Vector3 at = mast.InverseTransformPoint(fitting.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, side)));
                if (new Vector2(at.x, at.y).magnitude > reach)
                    return true;
            }
            return false;
        }

        private const float FittingReach = 1f, CapReach = 1.15f; // caps hold a topmast to the mast beside it

        /// <summary>Some bowsprits have their model elsewhere.</summary>
        public static float MastLength(Mast template) =>
            SparShape.Read(template.gameObject, out SparShape shape) ? shape.Length : template.mastHeight;

        public static float MastRadius(Mast template) => SparShape.Read(template.gameObject, out SparShape shape) ? shape.Radius : 0.1f;

        /// <summary>The mast's looks and its cloth collider, without its sails, ropes and game parts.</summary>
        private static Transform CopyModel(Mast template, bool keepFittings, Transform parent, bool railGone = false, Dictionary<Transform, Transform> copies = null)
        {
            // The parent is inactive, so nothing in the copy wakes up before it is stripped.
            GameObject copy = Instantiate(template.gameObject, parent);
            copies = copies ?? new Dictionary<Transform, Transform>();
            Pair(template.transform, copy.transform, copies);
            copy.name = "model";
            if (keepFittings && railGone)
                RailParts.Of(template)?.TakeOff(copies);
            MeshFilter pole = SparShape.Model(copy); // it may be a child, with crosstrees that reach as far as shrouds do
            foreach (Component part in copy.GetComponentsInChildren<Component>(true).Where(
                         c => c is Sail || c is Pulley || c is RopeEffect || c is RopeController || c is GPButtonRopeWinch).ToList())
                if (part)
                    DestroyImmediate(part.gameObject);
            // The switchers move a rope's end between a mast and its topmast, and ours has neither.
            foreach (MonoBehaviour script in copy.GetComponents<MonoBehaviour>().Concat(copy.GetComponentsInChildren<RopeAttAutoSwitcher>(true)).ToList())
                if (script)
                    DestroyImmediate(script);
            if (!keepFittings)
            {
                // The Starling's ratlines are clicked on shapes one doesn't see, which would stay behind without them.
                foreach (GPButtonRatlines button in copy.GetComponentsInChildren<GPButtonRatlines>(true).Where(b => !b.GetComponent<MeshFilter>()).ToList())
                    DestroyImmediate(button.gameObject);
                float reach = StockJoints.Of(template) == null ? FittingReach : CapReach;
                MeshFilter[] all = copy.GetComponentsInChildren<MeshFilter>(true);
                List<MeshFilter> away = all.Where(f => f.transform != copy.transform && f != pole && ReachesAway(copy.transform, f.transform, f.sharedMesh, reach)).ToList();
                // Without them there may be no mast left to see: then it is drawn in one mesh with one of them.
                bool bare = !all.Except(away).Any(f => SparShape.IsSeen(f) && SparShape.Span(copy.transform, f) > MastLength(template) * 0.8f)
                    && SparShape.Pieces(template.gameObject).Count == 0;
                foreach (MeshFilter fitting in away.Where(f => f))
                {
                    Matrix4x4 to = copy.transform.worldToLocalMatrix * fitting.transform.localToWorldMatrix;
                    // Otherwise only its bands: there are rungs near the mast, too.
                    Mesh near = !SparShape.IsSeen(fitting) ? null : bare ? MeshParts.Near(fitting.sharedMesh, to, FittingReach)
                        : MeshParts.Only(fitting.sharedMesh, to, box => DeckGear.IsBand(box, MastRadius(template)));
                    if (near)
                        fitting.sharedMesh = near;
                    else
                        DestroyImmediate(fitting.gameObject);
                }
            }
            foreach (GameObject piece in SparShape.Pieces(template.gameObject))
                CopyPiece(piece, template.transform, copy.transform);
            if (!keepFittings)
            {
                if (StockJoints.Of(template) == null) // a topmast has none, but it may have crosstrees at its foot
                    DeckGear.Strip(copy.transform, MastLength(template), MastRadius(template));
                PoleFromBelow(template, copy.transform);
            }
            copy.SetActive(true);
            return copy.transform;
        }

        /// <summary>
        /// Some topmasts are only fittings for the upper part of the mast they stand on (the Starling's topmast rig). By itself it
        /// would be a row of blocks in the air, so it gets that part of the pole.
        /// </summary>
        private static void PoleFromBelow(Mast template, Transform copy)
        {
            const float reach = 0.8f, covered = 0.75f, tip = 1.5f;
            var option = template.GetComponent<BoatPartOption>();
            if (!option || option.requires == null || !SparShape.Read(template.gameObject, out SparShape shape))
                return;
            List<MeshFilter> below = option.requires.Where(r => r && r.gameObject != template.gameObject).Select(r => r.GetComponent<Mast>())
                .Where(m => m && IsUpright(m)).Select(SparShape.SeenPole).Where(f => f && f.sharedMesh.isReadable).ToList();
            if (below.Count == 0 || MeshParts.Covered(copy.GetComponentsInChildren<MeshFilter>(true).Where(SparShape.IsSeen)
                    .Select(f => new KeyValuePair<Mesh, Matrix4x4>(f.sharedMesh, copy.worldToLocalMatrix * f.transform.localToWorldMatrix)), -shape.Length, shape.Above, reach) > covered)
                return;
            foreach (MeshFilter pole in below)
            {
                Matrix4x4 to = template.transform.worldToLocalMatrix * pole.transform.localToWorldMatrix;
                Mesh part = MeshParts.Between(pole.sharedMesh, to, -shape.Length, shape.Above, tip, reach);
                if (!part)
                    continue;
                var made = new GameObject("pole") { layer = copy.gameObject.layer };
                made.transform.SetParent(copy, false);
                // A little thicker, for when it stands just where it did, on that very mast.
                made.transform.localScale = new Vector3(1.02f, 1.02f, 1f);
                made.AddComponent<MeshFilter>().sharedMesh = part;
                made.AddComponent<MeshRenderer>().sharedMaterials = pole.GetComponent<MeshRenderer>().sharedMaterials;
                return;
            }
        }

        /// <summary>Only what one sees of it, as it is to the mast.</summary>
        private static void CopyPiece(GameObject piece, Transform mast, Transform copy)
        {
            var made = new GameObject(piece.name) { layer = piece.layer };
            made.transform.SetParent(copy, false);
            made.transform.localPosition = mast.InverseTransformPoint(piece.transform.position);
            made.transform.localRotation = Quaternion.Inverse(mast.rotation) * piece.transform.rotation;
            made.transform.localScale = piece.transform.lossyScale / mast.lossyScale.z;
            made.AddComponent<MeshFilter>().sharedMesh = piece.GetComponent<MeshFilter>().sharedMesh;
            var looks = made.AddComponent<MeshRenderer>();
            var of = piece.GetComponent<MeshRenderer>();
            looks.sharedMaterials = of.sharedMaterials;
            looks.shadowCastingMode = of.shadowCastingMode;
            looks.receiveShadows = of.receiveShadows;
        }

        // ---- Shapes only, for a preview ----

        /// <summary>A stock mast as it would look on the ship, in green.</summary>
        internal static GameObject MastGhost(BoatRefs ship, MastRef template, Vector3 foot, Vector3 lean, float scale)
        {
            Mast mast = template.Find();
            GameObject holder = Holder(ship.transform);
            holder.transform.localPosition = foot + StayMath.Turned(lean, Vector3.up * MastLength(mast) * scale);
            holder.transform.localRotation = Quaternion.Euler(lean) * Upright;
            Transform model = CopyModel(mast, false, holder.transform);
            model.localPosition = Vector3.zero;
            model.localRotation = Quaternion.identity;
            model.localScale = Vector3.one * scale;
            Ghost.Paint(holder);
            holder.SetActive(true);
            return holder;
        }

        /// <summary>A sail as it would hang on one of our masts, set, in green.</summary>
        /// <param name="down">From the top of the mast's band to the top of the sail.</param>
        internal static GameObject SailGhost(Mast mast, SailSpec sail, float down)
        {
            GameObject holder = Holder(mast.transform);
            holder.transform.localPosition = Vector3.back * down;
            GameObject copy = Instantiate(PrefabsDirectory.instance.sails[sail.Prefab], holder.transform);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Quaternion.identity;
            var made = copy.GetComponent<Sail>();
            bool square = made.squareSail;
            Transform frame = made.cloth.transform.parent;
            // As the game sizes them (Sail.ChangeScale).
            Vector3 was = frame.localScale, at = frame.localPosition;
            frame.localScale = square ? new Vector3(sail.ScaleZ, sail.ScaleY, sail.ScaleZ) : Vector3.one * sail.ScaleY;
            frame.localPosition = new Vector3(at.x / was.x * frame.localScale.x, 0f, at.z / was.y * frame.localScale.y);
            if (FitsItself(copy) && !LetFit(made, mast, sail, down, holder.transform))
            {
                Destroy(holder);
                return null;
            }
            var reefing = copy.GetComponent<ReefEffectAnimUniversal>();
            if (reefing && reefing.furledSail)
                DestroyImmediate(reefing.furledSail.gameObject);
            foreach (Component part in copy.GetComponentsInChildren<Component>(true).Where(c => c is RopeEffect || c is RopeController || c is ShipyardSailColChecker).ToList())
                if (part && part.gameObject != copy)
                    DestroyImmediate(part.gameObject);
            Ghost.Paint(holder);
            holder.SetActive(true);
            return holder;
        }

        /// <summary>
        /// More Sailwind Sails keeps its gaffs and spritsails as they were drawn, 24 m high and lying down. A script on the sail
        /// gives them their size and place on the mast.
        /// </summary>
        private static bool FitsItself(GameObject sail) => sail.GetComponents<MonoBehaviour>().Any(c => c
            && c.GetType().FullName.StartsWith("MoreSailwindSails.") && AccessTools.Method(c.GetType(), "Refresh", new Type[0]) != null);

        /// <summary>
        /// Hangs a sail on the mast for a moment, set, so that its own script fits it, and takes it back before anything else of
        /// it runs. False if the mast is not there to be measured.
        /// </summary>
        private static bool LetFit(Sail sail, Mast mast, SailSpec spec, float down, Transform back)
        {
            if (!mast.gameObject.activeInHierarchy)
                return false;
            sail.cloth.transform.parent.localScale = new Vector3(spec.ScaleY, spec.ScaleY, spec.ScaleZ);
            sail.ChangeInstallHeight(mast.mastHeight - down - sail.GetCurrentInstallHeight());
            sail.currentUnroll = 1f;
            sail.shipRigidbody = mast.shipRigidbody;
            var cloth = sail.cloth.GetComponent<SkinnedMeshRenderer>();
            Mesh shape = cloth.sharedMesh;
            sail.transform.SetParent(mast.transform, false); // wakes it, and that fits it
            sail.transform.SetParent(back, false);
            sail.transform.localPosition = Vector3.zero;
            sail.transform.localRotation = Quaternion.identity;
            cloth.sharedMesh = shape; // it made one of its own, which goes with its script
            return true;
        }

        /// <summary>Winches like these, in green. PoseWinches puts them in their places.</summary>
        internal GameObject WinchGhost(IEnumerable<WinchSpec> winches)
        {
            GameObject holder = Holder(refs.transform);
            foreach (WinchSpec winch in winches)
            {
                GameObject shape = Ghost.Of(StockWinch(winch));
                shape.transform.SetParent(holder.transform, false);
                shape.SetActive(true);
            }
            holder.SetActive(true);
            return holder;
        }

        internal static void PoseWinches(GameObject ghost, IList<WinchSpec> winches)
        {
            for (int i = 0; i < winches.Count; i++)
            {
                Transform shape = ghost.transform.GetChild(i);
                shape.localPosition = winches[i].Position;
                shape.localRotation = Quaternion.Euler(winches[i].Angles);
            }
        }

        private const float GhostStay = 10f;

        /// <summary>A stay in green. PoseStay makes it run where it should.</summary>
        internal static GameObject StayGhost(BoatRefs ship, float radius) => Ghost.Of(StayMesh.Make(GhostStay, radius), ship.transform);

        internal static void PoseStay(BoatRefs ship, GameObject ghost, Vector3 upper, Vector3 lower)
        {
            ghost.transform.SetPositionAndRotation(ship.transform.TransformPoint(upper), AlongStay(ship.transform, upper, lower));
            ghost.transform.localScale = new Vector3(1f, 1f, (upper - lower).magnitude / GhostStay);
        }

        private static GameObject Holder(Transform parent)
        {
            var holder = new GameObject("ship builder preview");
            holder.SetActive(false);
            holder.transform.SetParent(parent, false);
            return holder;
        }

        private static Transform Point(Transform parent, string name, Vector3 at)
        {
            var point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = at;
            return point;
        }

        // ---- Sails ----

        private BuiltMast.Lines MakeLines(Mast mast, SailSpec spec)
        {
            var built = mast.GetComponent<BuiltMast>();
            Transform PointOnMast(PointSpec point, string name) =>
                point != null ? Point(mast.transform, name, point.At) : null;
            var lines = new BuiltMast.Lines
            {
                Spec = spec,
                Halyard = AddWinch(built, spec.Halyard, "halyard"),
                Middle = AddWinch(built, spec.Middle, "middle sheet"),
                Port = AddWinch(built, spec.Port, "port sheet"),
                Starboard = AddWinch(built, spec.Starboard, "starboard sheet"),
                HalyardPoint = PointOnMast(spec.HalyardPoint, "halyard point") ?? Point(mast.transform, "halyard point", built.HalyardPoint),
                HalyardPoint2 = PointOnMast(spec.HalyardPoint2, "halyard point 2")
            };
            if (spec.SheetPoint != null)
            {
                lines.SheetPoint = Point(Home, "sheet point, " + mast.name, Vector3.zero);
                if (spec.SheetPoint.Placed)
                    Pulley.On(lines.SheetPoint, refs.transform, spec.SheetPoint);
                else
                    lines.SheetPoint.position = refs.transform.TransformPoint(spec.SheetPoint.At);
                mounts.Add(lines.SheetPoint.gameObject);
            }
            if (built.Winches.Count == 0)
            {
                // The game must have a winch for every line. Until there is a real one, one too small to see stands in.
                WinchSpec any = StockRig.Winch(refs.transform, reference, WinchSpec.List.Halyard, 0);
                AddWinch(built, any.At(refs.transform.InverseTransformPoint(mast.transform.position), any.Angles), "stand-in")
                    .transform.parent.localScale = Vector3.one * 0.001f;
            }
            return lines;
        }

        public Sail AddSail(Mast mast, SailSpec spec)
        {
            var built = mast.GetComponent<BuiltMast>();
            BuiltMast.Lines lines = built.Pending = MakeLines(mast, spec);
            mast.LoadSail(new SaveSailData
            {
                prefabIndex = spec.Prefab, mastIndex = mast.orderIndex, installHeight = spec.Height, sailColor = spec.Color,
                minAngle = spec.MinAngle, maxAngle = spec.MaxAngle, health = 100f, scaleY = spec.ScaleY, scaleZ = spec.ScaleZ
            });
            return Finish(mast, lines);
        }

        /// <summary>What is left to do once the game has hung a sail.</summary>
        internal Sail Finish(Mast mast, BuiltMast.Lines lines)
        {
            SailSpec spec = lines.Spec;
            Sail sail = mast.GetComponent<BuiltMast>().BySail.First(s => s.Value == lines).Key.GetComponent<Sail>();
            // The game sorted the sails while the new one was still at the masthead. Now that it hangs at its height, join
            // the ropes again, or an upper square added before the lower one would keep the sheets.
            mast.UpdateControllerAttachments();
            spec.Look?.Apply(sail);
            if (mast.onlyStaysails)
                Luff.MakeFast(sail);
            if (!spec.Measured)
                StartCoroutine(MeasureSwing(mast, sail, spec));
            return sail;
        }

        private static IEnumerator MeasureSwing(Mast mast, Sail sail, SailSpec spec)
        {
            ShipyardSailColChecker checker = sail.GetComponent<SailConnections>().colChecker;
            while (!GameState.playing)
                yield return null;
            yield return new WaitForFixedUpdate();
            if (!checker)
                yield break;
            checker.RunColCheck();
            while (checker && checker.checking)
                yield return new WaitForFixedUpdate();
            if (!sail)
                yield break;
            sail.minAngle = checker.colAngleMin;
            sail.maxAngle = checker.colAngleMax;
            spec.Measured = true;
            mast.TopsailsApplyLowestAngle();
            // Ropes only read the new limits when their length changes.
            SailConnections lines = sail.GetComponent<SailConnections>();
            foreach (RopeController rope in new[] { lines.angleControllerMid, lines.angleControllerLeft, lines.angleControllerRight })
                if (rope)
                    rope.changed = true;
        }

        // ---- Winches ----

        /// <summary>The winch to copy.</summary>
        private GPButtonRopeWinch StockWinch(WinchSpec spec)
        {
            Mast source = spec.Mast.Find();
            GPButtonRopeWinch[] list = source ? WinchSpec.ListOf(source, spec.From) : new GPButtonRopeWinch[0];
            if (spec.Index >= list.Length)
            {
                // Its mod may be gone. Any winch of the ship's own will do: a sail must not be left without.
                Debug.LogWarning($"[Ship Builder] {refs.name}: no winch {spec.From} {spec.Index} on {spec.Mast.Name}, using another");
                list = reference.reefWinch;
            }
            return list[Mathf.Min(spec.Index, list.Length - 1)];
        }

        private float? SheetGear() => refs.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>())
            .SelectMany(m => (m.leftAngleWinch ?? new GPButtonRopeWinch[0]).Concat(m.midAngleWinch ?? new GPButtonRopeWinch[0])).Where(w => w)
            .Select(w => (float?)w.gearRatio).FirstOrDefault();

        private float? HalyardGear() => refs.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>())
            .SelectMany(m => m.reefWinch ?? new GPButtonRopeWinch[0]).Where(w => w).Select(w => (float?)w.gearRatio).FirstOrDefault();

        private GPButtonRopeWinch AddWinch(BuiltMast mast, WinchSpec spec, string line)
        {
            if (spec == null)
                return null;
            GPButtonRopeWinch template = StockWinch(spec);

            // A winch turns by its own local angles, so the mount carries the way it faces.
            var mount = new GameObject("winch mount, " + mast.name + " " + line);
            mount.SetActive(false);
            mount.transform.SetParent(Home, false);
            mount.transform.position = refs.transform.TransformPoint(spec.Position);
            mount.transform.rotation = refs.transform.rotation * Quaternion.Euler(spec.Angles);

            GPButtonRopeWinch winch = Instantiate(template, mount.transform);
            winch.name = "winch, " + line;
            winch.transform.localPosition = Vector3.zero;
            winch.transform.localRotation = WinchTilt;
            winch.transform.localScale = template.transform.lossyScale;
            winch.rope = null;
            winch.enabled = true; // the stock one may be resting
            // One from a fife rail or from another ship may have been made for another line. It pulls as the ship's others do.
            bool sheet = line.EndsWith("sheet"), made = spec.From == WinchSpec.List.Halyard != sheet;
            if (spec.Mast.Ship != refs.GetComponent<SaveableObject>().sceneIndex || !made && RailEdits.IsForRails(new GameCatalog(), spec) || !made && !sheet)
                winch.gearRatio = (sheet ? SheetGear() : HalyardGear()) ?? winch.gearRatio;
            foreach (Component outline in winch.GetComponentsInChildren<Component>(true).Where(c => c.GetType().Name == "Outline").ToList())
                DestroyImmediate(outline); // the copy makes its own
            mount.SetActive(true);
            mounts.Add(mount);
            mast.Winches.Add(winch);
            return winch;
        }
    }
}
