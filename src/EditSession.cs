using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A Captain at work on a ship in a shipyard. The yard's own order holds it together: its Confirm keeps the rig, and
    /// its Cancel, or leaving, gives back the ship as she came in, rig and all.
    /// </summary>
    public class EditSession
    {
        public readonly Shipyard Yard;
        public readonly BoatRefs Ship;
        public readonly Hull Hull;
        public readonly GameCatalog Catalog = new GameCatalog();
        public readonly float Stern, Bow, Beam;

        /// <summary>What the window shows and changes. After a change, call Touch.</summary>
        public ShipLayout Work { get; private set; }
        /// <summary>Goes up when Work is a new object.</summary>
        public int Generation { get; private set; }
        public bool FitWinches = true;
        /// <summary>Masts that must have shrouds get them by themselves.</summary>
        public bool FitShrouds = true;
        /// <summary>Port and starboard sheets are kept alike.</summary>
        public bool Pairs = true;
        public List<Problem> Problems { get; private set; } = new List<Problem>();
        public string Failure { get; private set; }

        private List<Vector3> stayPoints = new List<Vector3>();
        public IEnumerable<Vector3> StayPoints => stayPoints;
        private string fitted;
        private Rig rig;
        private string shown;
        private bool touched, adopting;
        private float nextLook;
        private readonly Stack<string> undo = new Stack<string>(), redo = new Stack<string>();

        public bool CanUndo => undo.Count > 0;
        public bool CanRedo => redo.Count > 0;
        public bool Started => rig;

        public EditSession(Shipyard yard)
        {
            Yard = yard;
            Ship = yard.GetCurrentBoat().GetComponent<BoatRefs>();
            Hull = new Hull(Ship);
            Stern = Edge(Vector3.back);
            Bow = Edge(Vector3.forward);
            Beam = Mathf.Max(1f, Edge(Vector3.right));
        }

        private float Edge(Vector3 way)
        {
            float edge = 0f;
            for (float at = 0f; at < 40f; at += 0.5f)
                if (Hull.Bare(way.x * at, way.z * at).Count > 0)
                    edge = at;
            return way.x + way.z < 0f ? -edge : edge;
        }

        // ---- Starting and stopping ----

        /// <summary>Why her present rig can't be copied to start from, or null. She may still be started from a bare hull.</summary>
        public string CopyObstacle() => rig ? null : StockRig.Obstacle(Ship);

        /// <summary>Why the ship can't be rebuilt right now, or null.</summary>
        public string Obstacle()
        {
            string stock = rig ? null : StockRig.BareObstacle(Ship);
            if (stock != null)
                return stock;
            if (Ship.GetComponent<Rigidbody>().velocity.magnitude > 0.5f)
                return "she is still being hauled in";
            BoatCustomParts parts = Ship.GetComponent<BoatCustomParts>();
            int[] ordered = Yard.partsInstaller.GetCurrentOrder().orderedOptions;
            bool pending = Enumerable.Range(0, parts.availableParts.Count).Any(i => parts.availableParts[i].activeOption != ordered[i])
                           || Ship.masts.Any(m => m && m.sails != null && m.sails.Any(s => !s.GetComponent<Sail>().IsInstalled()));
            return pending ? "confirm or cancel the yard's order first" : null;
        }

        /// <summary>From her present rig, or from a bare hull if that can't be copied.</summary>
        public void Start() => Try("start", () =>
        {
            Rig.Begin(Ship);
            Look();
            Yard.UpdateOrder();
        });

        public void GiveBackStock() => Try("give back the stock rig", () =>
        {
            KeepUnfinished();
            rig.Remove();
            Look();
            Yard.UpdateOrder();
        });

        // ---- Designs ----

        private string DesignFolder => Designs.Folder(BepInEx.Paths.ConfigPath, Ship.GetComponent<SaveableObject>().sceneIndex, MastTemplate.NameOf(Ship));

        public List<string> DesignNames() => Designs.In(DesignFolder);

        public void SaveDesign(string name) => TryFile("save the design", () =>
        {
            if (string.Equals(Designs.Clean(name), Designs.Unfinished, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("that name is for what you leave unconfirmed");
            Designs.Save(DesignFolder, name, shown);
            RigReport.Note("design saved: " + name);
        });

        public void DeleteDesign(string name) => TryFile("delete the design", () => Designs.Delete(DesignFolder, name));

        /// <summary>In place of the rig that is on her. One can go back with Undo.</summary>
        public void OpenDesign(string name) => Try("open the design", () =>
        {
            ShipLayout layout = Designs.Read(DesignFolder, name, Work);
            LayoutUpgrade.Apply(Ship, layout);
            if (!rig)
                Rig.Begin(Ship);
            if (shown == null)
                Look();
            string before = shown;
            Show(layout);
            undo.Push(before);
            redo.Clear();
            unconfirmed = true;
            RigReport.Note("design opened: " + name);
        });

        /// <summary>There are changes that the yard's Confirm hasn't kept.</summary>
        private bool unconfirmed;

        internal void Confirmed() => unconfirmed = false;

        /// <summary>The order is off. What was on the ship is kept as a design.</summary>
        internal void KeepUnfinished()
        {
            if (!unconfirmed || shown == null)
                return;
            unconfirmed = false;
            try
            {
                Designs.Save(DesignFolder, Designs.Unfinished, shown);
                RigReport.Note("unfinished design kept");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ship Builder] can't keep the unfinished design: " + e.Message);
            }
        }

        // ---- Changing ----

        /// <summary>Work was changed. The ship follows once the mouse button is up.</summary>
        public void Touch() => touched = true;

        public void Update()
        {
            // The yard cancelled the order. A rig that is gone equals none at all, so ask for that too.
            if (Ship.GetComponent<Rig>() != rig || !rig && Work != null)
            {
                touched = false;
                KeepUnfinished();
                Look();
            }
            if (!rig)
                return;
            if (touched && !Input.GetMouseButton(0))
                Commit();
            else if (touched)
                Preview();
            else if (Time.unscaledTime > nextLook && !Input.GetMouseButton(0))
                Sync(); // the yard's own menus can dye a sail or take it off, and swing limits come in late
        }

        public void Commit() => Try("change the rig", () =>
        {
            touched = false;
            Work.Carried.Clear();
            Work.FromStock = false;
            foreach (SparSpec spar in Work.Spars())
                WinchNeeds.Settle(spar, Catalog, Work);
            LayoutEdits.FollowStays(ShipLayout.FromJson(shown), Work, Catalog, FitWinches);
            foreach (StaySpec stay in Work.Stays.Where(s => s.Template == null))
                stay.Template = StockStayAt(stay);
            ShroudEdits.Follow(Work, Catalog, Hull, FitShrouds);
            if (FitWinches)
                WinchPlacer.PlaceRest(Work, Catalog, Hull);
            string before = shown;
            Show(Work);
            undo.Push(before);
            unconfirmed = true;
            RigReport.Note("changed");
            redo.Clear();
        });

        /// <summary>
        /// Gives a part a name of the player's, or takes it off with nothing. Nothing else changes, so her stock rig still counts as such.
        /// </summary>
        /// <param name="name">What it goes by without one, for the record.</param>
        public void Rename(SparSpec spar, SailSpec sail, string label, string name)
        {
            label = ShipLayout.CleanLabel(label);
            if (label == (sail != null ? sail.Label : spar.Label))
                return;
            if (sail != null) sail.Label = label;
            else spar.Label = label;
            RigReport.Note((sail != null ? $"{name} on {spar.Name}" : spar.Name) + (label == null ? " has its own name again" : " named \"" + label + "\""));
            if (touched)
                return; // goes along with that change
            Try("rename it", () =>
            {
                string before = shown;
                Show(Work);
                undo.Push(before);
                redo.Clear();
                unconfirmed = true;
            });
        }

        public void Undo() => Step(undo, redo);
        public void Redo() => Step(redo, undo);

        private void Step(Stack<string> from, Stack<string> to)
        {
            if (from.Count == 0 || touched)
                return;
            Try("undo", () =>
            {
                string now = shown;
                Show(ShipLayout.FromJson(from.Peek()));
                from.Pop();
                to.Push(now);
                unconfirmed = true;
                RigReport.Note(from == undo ? "undone" : "redone");
            });
        }

        public void PlaceRest()
        {
            WinchPlacer.PlaceRest(Work, Catalog, Hull);
            Touch();
        }

        public void RefitWinches()
        {
            foreach (SailSpec sail in Work.Spars().SelectMany(s => s.Sails))
                sail.Halyard = sail.Middle = sail.Port = sail.Starboard = null;
            PlaceRest();
        }

        private void Show(ShipLayout layout)
        {
            if (!layout.FromStock)
                foreach (SailSpec sail in layout.Spars().SelectMany(s => s.Sails))
                    sail.Measured = false; // any change may free a sail or stop it
            try
            {
                rig = Rig.Rebuild(Ship, layout);
            }
            catch
            {
                RigReport.Note("rebuild failed, putting the last rig back");
                rig = Rig.Rebuild(Ship, ShipLayout.FromJson(shown)); // rather than leave her half built
                throw;
            }
            finally
            {
                rig = Ship.GetComponent<Rig>();
            }
            Unfurl();
            Sync();
            Yard.UpdateOrder();
        }

#if DEBUG
        /// <summary>Goes on from another build's session.</summary>
        internal void Resume(Stack<string> undone, Stack<string> redone, bool fit)
        {
            Look();
            FitWinches = fit;
            foreach (string step in undone.Reverse()) undo.Push(step);
            foreach (string step in redone.Reverse()) redo.Push(step);
        }

#endif

        private void Try(string what, Action action)
        {
            if (!TryFile(what, action))
                LookAgain();
        }

        /// <summary>For what doesn't change the rig.</summary>
        private bool TryFile(string what, Action action)
        {
            Failure = null;
            try
            {
                action();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                RigReport.Note(e.ToString());
                Failure = $"Couldn't {what}: {e.Message}";
                return false;
            }
        }

        /// <summary>Something went wrong, and she has her last rig back. The steps before it can still be undone.</summary>
        private void LookAgain()
        {
            touched = false;
            rig = Ship.GetComponent<Rig>();
            if (rig && shown != null)
                try
                {
                    shown = null; // so that Work is made afresh
                    Sync();
                    return;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            Look();
        }

        /// <summary>Starts from the rig that is on the ship, whoever put it there.</summary>
        private void Look()
        {
            rig = Ship.GetComponent<Rig>();
            shown = null;
            unconfirmed = false;
            Work = null;
            undo.Clear();
            redo.Clear();
            Problems = new List<Problem>();
            Generation++;
            if (!rig)
                return;
            Unfurl();
            Sync();
        }

        private static readonly AccessTools.FieldRef<RopeControllerSailReef, float> LastLength =
            AccessTools.FieldRefAccess<RopeControllerSailReef, float>("lastLength");

        /// <summary>
        /// Sets all sails, to show their full size. Their halyards stay as they are: the yard loads the ship afresh when
        /// she leaves, and then the sails are furled again.
        /// </summary>
        private void Unfurl()
        {
            foreach (Sail sail in rig.Masts.SelectMany(m => m.sails).Select(s => s.GetComponent<Sail>()))
            {
                if (sail.GetComponent<SailConnections>().reefController is RopeControllerSailReef halyard)
                    LastLength(halyard) = halyard.currentLength; // or a new one would furl the sail at its first update
                if (sail.currentUnroll >= 1f)
                    continue;
                sail.currentUnroll = 1f;
                sail.GetComponent<ReefEffectAnimUniversal>()?.RefreshCloth();
            }
        }

        private void Sync()
        {
            nextLook = Time.unscaledTime + 0.5f;
            if (AdoptBowsprits())
                return;
            string now = rig.Snapshot(), fittings = Hull.Fitted();
            bool refitted = fittings != fitted;
            if (refitted) // the yard's own menu put a bowsprit on, say
            {
                fitted = fittings;
                stayPoints = Hull.StayPoints();
                spots.Clear();
            }
            if (now == shown)
            {
                if (refitted)
                    Problems = Check(Work, Catalog, Hull);
                return;
            }
            shown = now;
            Work = ShipLayout.FromJson(now);
            Problems = Check(Work, Catalog, Hull);
            Generation++;
        }

        /// <summary>
        /// Bowsprits come and go by the yard's own menu, and older rigs don't have them. One that is taken off while there is
        /// a sail on it stays in the layout, as an error.
        /// </summary>
        private bool AdoptBowsprits()
        {
            if (adopting) // showing the new layout asks again
                return false;
            List<Mast> fittedNow = StockRig.Bowsprits(Ship).ToList();
            bool Is(SpritSpec spec, Mast mast) => spec.Template.Find() == mast;
            List<Mast> fresh = fittedNow.Where(m => !rig.Layout.Bowsprits.Any(b => Is(b, m))).ToList();
            bool gone = rig.Layout.Bowsprits.Any(b => b.Sails.Count == 0 && !fittedNow.Any(m => Is(b, m)));
            bool back = rig.Layout.Bowsprits.Any(b => fittedNow.Any(m => Is(b, m)) != rig.Masts.Any(m => m.GetComponent<BuiltMast>().Spec == b));
            if (fresh.Count == 0 && !gone && !back)
                return false;
            ShipLayout layout = ShipLayout.FromJson(rig.Snapshot());
            layout.Bowsprits.RemoveAll(b => b.Sails.Count == 0 && !fittedNow.Any(m => Is(b, m)));
            layout.Bowsprits.AddRange(fresh.Select(m => StockRig.CaptureBowsprit(Ship, m)));
            shown = shown ?? layout.ToJson(); // to fall back on
            adopting = true;
            try
            {
                Show(layout);
            }
            finally
            {
                adopting = false;
            }
            return true;
        }

        public static List<Problem> Check(ShipLayout layout, IRigCatalog catalog, IHull hull) =>
            // The game's own rules passed a stock rig, whatever ours make of it.
            layout.FromStock ? new List<Problem>() : LayoutRules.Check(layout, catalog, hull);

        /// <summary>
        /// What the yard itself has against a sail, apart from what our own rules say. It finds out by swinging each sail,
        /// which takes a while.
        /// </summary>
        public IEnumerable<Problem> SailErrors(Func<SparSpec, string> nameOf)
        {
            if (!rig)
                yield break;
            foreach (Mast mast in rig.Masts)
                foreach (GameObject hung in mast.sails)
                {
                    Sail sail = hung.GetComponent<Sail>();
                    ShipyardSailColChecker checker = sail.GetComponent<SailConnections>().colChecker;
                    Problem Wrong(string text) => new Problem
                    {
                        Error = true, Spar = Work.Spars().FirstOrDefault(s => s.Name == mast.name),
                        Text = (Work.Spars().SelectMany(s => s.Sails).FirstOrDefault(s => Hung(s).Key == hung)?.Label ?? sail.sailName) + text,
                        Parts = Work.Spars().SelectMany(s => s.Sails).Where(s => Hung(s).Key == hung).Cast<object>().ToArray()
                    };
                    if (checker.checking)
                        yield return Wrong(": seeing if it can swing...");
                    else if (checker.IsObstructed())
                        yield return Wrong(" hits " + string.Join(" and ", NameObstructions.Of(checker, rig.Masts).Select(name =>
                        {
                            SparSpec spar = Work.Spars().FirstOrDefault(s => s.Name == name);
                            return spar == null ? "the ship" : name == mast.name ? (NestBuilder.IsHitBy(checker) ? "its own mast's crow's nest" : RailParts.IsHitBy(checker) ? "its own mast's fife rail" : "its own mast's shrouds") : nameOf(spar);
                        }).Distinct().ToArray()));
                    else if (checker.IsCollidingWithSail())
                        yield return Wrong(" hits another sail");
                }
        }

        // ---- What is wrong, on the ship ----

        /// <summary>What to outline in red: renderers, and things on the copy of the ship that people walk on.</summary>
        public HashSet<UnityEngine.Object> Conflicts()
        {
            var parts = new HashSet<UnityEngine.Object>();
            if (!rig)
                return parts;
            foreach (Problem problem in Problems.Where(p => p.Error))
            {
                foreach (object part in problem.Parts)
                    parts.UnionWith(part is SailSpec sail ? Looks(Hung(sail).Key) : part is WinchSpec winch ? Looks(WinchOf(winch)) : new Renderer[0]);
                if (problem.Fitting != null)
                    parts.UnionWith(LooksOf(problem.Fitting));
                if (problem.Parts.Length == 0)
                    foreach (SparSpec spar in new[] { problem.Spar, problem.Other }.Where(s => s != null))
                        parts.UnionWith(Looks(MastOf(spar)));
            }
            foreach (Sail sail in rig.Masts.SelectMany(m => m.sails).Select(s => s.GetComponent<Sail>()))
            {
                ShipyardSailColChecker checker = sail.GetComponent<SailConnections>().colChecker;
                if (checker.checking || !checker.IsObstructed() && !checker.IsCollidingWithSail())
                    continue;
                parts.UnionWith(Looks(sail.gameObject));
                foreach (GameObject hit in NameObstructions.HitBy(checker).Where(h => h))
                {
                    var other = hit.GetComponent<Sail>();
                    Mast mast = rig.Masts.FirstOrDefault(m => hit.transform.IsChildOf(m.walkColMast));
                    if (other || mast)
                        parts.UnionWith(Looks(other ? hit : Rig.ModelOf(mast)));
                    else
                        parts.Add(hit);
                }
            }
            return parts;
        }

        /// <summary>What to outline for a part that is picked. A pulley shows by its handle.</summary>
        public HashSet<UnityEngine.Object> Shown(object part) => new HashSet<UnityEngine.Object>((!rig || part == null ? new Renderer[0]
            : part is SailSpec sail ? Looks(Hung(sail).Key) : part is FittingInfo ? LooksOf(part) : part is WinchSpec winch ? Looks(WinchOf(winch))
            : part is SparSpec spar && !(part is SpritSpec) ? Looks(MastOf(spar))
            : new Renderer[0]).Cast<UnityEngine.Object>());

        // ---- Where things are, for the camera ----

        /// <summary>The middle of the parts and how far they reach from there, in the world. False if there is nothing to see.</summary>
        public bool Whereabouts(IEnumerable<object> parts, out Vector3 center, out float radius)
        {
            Bounds? all = null;
            foreach (object part in parts.Where(p => p != null))
                foreach (Bounds box in BoxesOf(part))
                {
                    Bounds sum = all ?? box;
                    sum.Encapsulate(box);
                    all = sum;
                }
            center = all?.center ?? Vector3.zero;
            radius = all?.extents.magnitude ?? 0f;
            return all != null;
        }

        private IEnumerable<Bounds> BoxesOf(object part)
        {
            if (part is WinchSpec winch)
                return new[] { new Bounds(Ship.transform.TransformPoint(winch.Position), Vector3.one * 0.5f) };
            if (part is PointSpec pulley)
                return new[] { new Bounds(Ship.transform.TransformPoint(pulley.At), Vector3.one * 0.5f) };
            if (part is FittingInfo || part is FittingSpec)
                return LooksOf(part).Select(r => r.bounds);
            return (part is SailSpec sail ? Looks(Hung(sail).Key) : part is SpritSpec sprit ? new Renderer[0] : Looks(MastOf((SparSpec)part))).Select(r => r.bounds)
                .Concat(part is SpritSpec at ? new[] { new Bounds(Ship.transform.TransformPoint(at.At), Vector3.one * 2f) } : new Bounds[0]);
        }

        private IEnumerable<Renderer> LooksOf(object fitting)
        {
            string key = (fitting as FittingInfo)?.Key ?? FittingEdits.KeyOf((FittingSpec)fitting);
            if (fitting is HelmSpec || (fitting as FittingInfo)?.Added == true)
                return rig ? rig.LooksOfHelm(key) : new Renderer[0];
            return DeckFitting.Of(Ship).Where(f => f.Key == key).SelectMany(f => f.Looks());
        }

        /// <summary>The ship with her rig, from the waterline up. In her frame.</summary>
        public Bounds Whole()
        {
            var box = new Bounds();
            box.SetMinMax(new Vector3(-Beam, 0f, Stern), new Vector3(Beam, 5f, Bow));
            if (Work == null)
                return box;
            foreach (MastSpec mast in Work.Masts)
                box.Encapsulate(mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * (Catalog.Mast(mast.Template)?.Length ?? 0f) * mast.Scale));
            foreach (StaySpec stay in Work.Stays)
                if (StayMath.Ends(Work, stay, out Vector3 upper, out Vector3 lower))
                {
                    box.Encapsulate(upper);
                    box.Encapsulate(lower);
                }
            return box;
        }

        // ---- Previews of what isn't there yet ----

        public MastSpec NewMast(ShipLayout layout, MastTemplate template)
        {
            MastSpec mast = LayoutEdits.AddMast(layout, template.Ref, LayoutEdits.FreeSpot(layout, Hull, Stern, Bow));
            mast.Scale = template.Scale;
            // A topmast goes on the mast it was made for, if that is here and has none yet.
            MastRef on = Catalog.JointOf(template.Ref)?.On;
            MastSpec below = on == null ? null : layout.Masts.FirstOrDefault(m => m != mast && on.Is(m.Template) && IsFree(layout, m, mast));
            if (below != null)
                LayoutEdits.Stack(layout, mast, below, Catalog);
            return mast;
        }

        private bool IsFree(ShipLayout layout, MastSpec mast, MastSpec but = null) =>
            !layout.Masts.Any(m => m != but && LayoutEdits.Below(layout, m, Catalog) == mast);

        /// <summary>The topmasts her builders made for this mast, if it has none yet.</summary>
        public List<MastTemplate> TopmastsFor(MastSpec mast)
        {
            if (!IsFree(Work, mast) || !(mast.Template.Find() is Mast stock) || !stock)
                return new List<MastTemplate>();
            if (!topmasts.TryGetValue(stock, out List<MastTemplate> made))
                topmasts[stock] = made = MastTemplate.MadeFor(stock);
            return made;
        }

        private readonly Dictionary<Mast, List<MastTemplate>> topmasts = new Dictionary<Mast, List<MastTemplate>>();

        /// <summary>Puts one of those on it.</summary>
        public MastSpec AddOnTop(MastSpec below, MastTemplate template)
        {
            MastSpec mast = LayoutEdits.AddMast(Work, template.Ref, below.Foot);
            mast.Scale = template.Scale * below.Scale / (Catalog.Mast(below.Template)?.Scale ?? below.Scale);
            LayoutEdits.Stack(Work, mast, below, Catalog);
            return mast;
        }

        public SailSpec NewSail(ShipLayout layout, SparSpec spar, int prefab) =>
            LayoutEdits.AddSail(layout, spar, prefab, Yard.availableSailColors[0], Catalog);

        public GameObject Preview(MastTemplate template)
        {
            ShipLayout copy = ShipLayout.FromJson(Work.ToJson());
            MastSpec mast = NewMast(copy, template);
            // With the shrouds it gets by itself. They come first: should that fail, no mast is left standing.
            GameObject shrouds = FitShrouds && ShroudEdits.Required() && ShroudEdits.Lacks(copy, mast, Catalog, Hull) ? ShroudsOf(copy, mast) : null;
            GameObject ghost = Rig.MastGhost(Ship, mast.Template, mast.Foot, mast.Lean, mast.Scale);
            if (shrouds && ghost)
                shrouds.transform.SetParent(ghost.transform, true);
            return ghost;
        }

        /// <summary>The shrouds a mast would get. Null if there is nowhere to make them fast.</summary>
        public GameObject PreviewShrouds(string mast)
        {
            ShipLayout copy = ShipLayout.FromJson(Work.ToJson());
            return ShroudsOf(copy, copy.Masts.First(m => m.Name == mast));
        }

        private GameObject ShroudsOf(ShipLayout copy, MastSpec mast)
        {
            mast.Shrouds = ShroudEdits.For(copy, mast, Catalog, Hull);
            return mast.Shrouds == null ? null : ShroudBuilder.Shape(Ship, mast, Catalog);
        }

        public GameObject PreviewShrouds(string mast, ShroudSpec shrouds)
        {
            ShipLayout copy = ShipLayout.FromJson(Work.ToJson());
            MastSpec same = copy.Masts.First(m => m.Name == mast);
            same.Shrouds = shrouds;
            return ShroudBuilder.Shape(Ship, same, Catalog);
        }

        public GameObject PreviewStay() => Rig.StayGhost(Ship, new StaySpec().Radius);

        /// <summary>Makes the preview of a stay run from one end to the other. False if there is nothing between them.</summary>
        public bool PoseStay(GameObject ghost, Anchor from, Anchor to)
        {
            if (!StayMath.Ends(Work, new StaySpec { From = from, To = to }, out Vector3 upper, out Vector3 lower) || (upper - lower).magnitude < 0.1f)
                return false;
            Rig.PoseStay(Ship, ghost, upper, lower);
            return true;
        }

        /// <summary>The winches that a click would put there: of a pair of sheets, both.</summary>
        public List<WinchSpec> WinchesFor(Need need, WinchSpec winch) => WinchSpots.Pair(need.Sail, need.Line, winch, Pairs, Work, Catalog).Select(w => w.Value).ToList();

        public GameObject Preview(List<WinchSpec> winches) => rig.WinchGhost(winches);

        public GameObject PreviewPulley()
        {
            GameObject shape = Pulley.Shape(Ship.transform);
            shape.transform.SetParent(Ship.transform, false);
            shape.SetActive(true);
            return shape;
        }

        public GameObject Preview(SparSpec spar, int prefab)
        {
            Mast mast = rig.Masts.FirstOrDefault(m => m.name == spar.Name);
            if (!mast)
                return null;
            ShipLayout copy = ShipLayout.FromJson(Work.ToJson());
            SparSpec same = copy.Spars().First(s => s.Name == spar.Name);
            SailSpec sail = NewSail(copy, same, prefab);
            return Rig.SailGhost(mast, sail, LayoutEdits.Band(copy, same, Catalog, out _) - sail.Height);
        }

        /// <summary>Another layout in place of what is being worked on.</summary>
        public void Apply(ShipLayout layout)
        {
            Work = layout;
            Generation++;
            Touch();
        }

        /// <summary>A simple cure for a problem, or null. Takes a few milliseconds.</summary>
        public Fix FixFor(Problem problem) => touched || !rig ? null : LayoutFixes.For(problem, Work, Catalog, Hull, stayPoints);

        public bool Changing => touched;

        /// <summary>What there is to see of a part, apart from ropes.</summary>
        private static IEnumerable<Renderer> Looks(GameObject part) => !part ? new Renderer[0] :
            part.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)
                && r.GetComponentsInParent<ShipyardSailColChecker>(true).Length == 0 && r.sharedMaterial && !r.GetComponent<RopeController>() && !r.GetComponent<RopeEffect>());

        private GameObject MastOf(SparSpec spec)
        {
            Mast mast = rig.Masts.FirstOrDefault(m => m.name == spec.Name);
            return mast ? Rig.ModelOf(mast) : null;
        }

        /// <summary>The sail on the ship. Null while she is being rebuilt.</summary>
        public Sail SailOf(SailSpec sail)
        {
            GameObject hung = Hung(sail).Key;
            return hung ? hung.GetComponent<Sail>() : null;
        }

        private KeyValuePair<GameObject, BuiltMast.Lines> Hung(SailSpec sail)
        {
            SparSpec spec = Work.Spars().FirstOrDefault(s => s.Sails.Contains(sail));
            Mast mast = spec == null ? null : rig.Masts.FirstOrDefault(m => m.name == spec.Name);
            return mast ? Hung(mast.GetComponent<BuiltMast>(), spec.Sails.IndexOf(sail)) : default;
        }

        /// <summary>The rig keeps its sails in the same order as the layout it was last asked for.</summary>
        private static KeyValuePair<GameObject, BuiltMast.Lines> Hung(BuiltMast mast, int index) =>
            index < mast.Spec.Sails.Count ? mast.BySail.FirstOrDefault(s => s.Value.Spec == mast.Spec.Sails[index]) : default;

        private GameObject WinchOf(WinchSpec winch)
        {
            SailSpec sail = Work.Spars().SelectMany(s => s.Sails).FirstOrDefault(s =>
                s.Halyard == winch || s.Middle == winch || s.Port == winch || s.Starboard == winch);
            BuiltMast.Lines lines = sail == null ? null : Hung(sail).Value;
            GPButtonRopeWinch made = lines == null ? null
                : sail.Halyard == winch ? lines.Halyard : sail.Middle == winch ? lines.Middle : sail.Port == winch ? lines.Port : lines.Starboard;
            return made ? made.gameObject : null;
        }

        // ---- While dragging ----

        /// <summary>Moves what is there without rebuilding it.</summary>
        private void Preview()
        {
            rig.StandFittings(Work);
            rig.StandHelms(Work);
            foreach (MastSpec spec in Work.Masts)
            {
                Mast mast = rig.Masts.FirstOrDefault(m => m.name == spec.Name);
                MastInfo stock = Catalog.Mast(spec.Template);
                if (!mast || stock == null)
                    continue;
                Quaternion lean = Quaternion.Euler(spec.Lean);
                mast.transform.SetPositionAndRotation(
                    Ship.transform.TransformPoint(spec.Foot + lean * Vector3.up * stock.Length * spec.Scale), Ship.transform.rotation * lean * Rig.Upright);
                Transform model = mast.transform.Find("model");
                model.localScale = Vector3.one * spec.Scale;
                model.localRotation = Quaternion.Euler(0f, 0f, spec.Turn);
                RailParts.Preview(mast, spec);
            }
            foreach (StaySpec spec in Work.Stays)
            {
                Mast stay = rig.Masts.FirstOrDefault(m => m.name == spec.Name);
                if (!stay || !StayMath.Ends(Work, spec, out Vector3 upper, out Vector3 lower) || (upper - lower).magnitude < 0.1f)
                    continue;
                stay.transform.SetPositionAndRotation(Ship.transform.TransformPoint(upper), Rig.AlongStay(Ship.transform, upper, lower));
                Transform model = stay.transform.Find("model");
                model.localScale = new Vector3(1f, 1f, (upper - lower).magnitude / (SparShape.Read(model.gameObject, out SparShape shape) ? shape.Length : 1f));
            }
            foreach (SparSpec spec in Work.Spars())
            {
                Mast mast = rig.Masts.FirstOrDefault(m => m.name == spec.Name);
                if (!mast)
                    continue;
                var built = mast.GetComponent<BuiltMast>();
                float band = LayoutEdits.Band(Work, spec, Catalog, out _);
                for (int i = 0; i < Mathf.Min(spec.Sails.Count, built.Spec.Sails.Count); i++)
                {
                    SailSpec sail = spec.Sails[i];
                    KeyValuePair<GameObject, BuiltMast.Lines> hung = Hung(built, i);
                    if (!hung.Key)
                        continue;
                    hung.Key.transform.localPosition = new Vector3(0f, 0f, sail.Height - band);
                    hung.Key.GetComponent<Sail>().cloth.transform.parent.localScale = Catalog.Sail(sail.Prefab).Square
                        ? new Vector3(sail.ScaleZ, sail.ScaleY, sail.ScaleZ) : Vector3.one * sail.ScaleY;
                    Follow(hung.Value.Halyard, sail.Halyard);
                    Follow(hung.Value.Middle, sail.Middle);
                    Follow(hung.Value.Port, sail.Port);
                    Follow(hung.Value.Starboard, sail.Starboard);
                    if (hung.Value.SheetPoint && sail.SheetPoint != null)
                        Pulley.Stand(hung.Value.SheetPoint, Ship.transform, sail.SheetPoint);
                }
            }
        }

        private void Follow(GPButtonRopeWinch winch, WinchSpec spec)
        {
            if (winch && spec != null)
                winch.transform.parent.SetPositionAndRotation(Ship.transform.TransformPoint(spec.Position),
                    Ship.transform.rotation * Quaternion.Euler(spec.Angles));
        }

        /// <summary>Slides a mast along the deck, its grip to where the mouse points.</summary>
        /// <param name="grip">How far up the mast that is.</param>
        public void Drag(MastSpec mast, float grip, Ray mouse, bool snap)
        {
            Vector3 up = StayMath.Turned(mast.Lean, Vector3.up * grip);
            if (!(Slide(mast.Foot + up, mouse) is Vector3 at))
                return;
            float x = Mathf.Clamp(at.x - up.x, -Beam, Beam), z = Mathf.Clamp(at.z - up.z, Stern, Bow);
            if (snap && Mathf.Abs(x) < 0.3f)
                x = 0f;
            Move(mast, x, z);
        }

        // ---- Fittings on deck ----

        public List<FittingInfo> Fittings() => Work == null ? Hull.Fittings() : FittingEdits.All(Work, Hull);

        public List<string> FittingsToOrder() => DeckFitting.ToOrder(Ship);

        public void Place(FittingInfo fitting, Vector3 at, float turn)
        {
            FittingEdits.Place(Work, fitting, at, turn);
            Touch();
        }

        /// <summary>Along the deck it is on, or the one nearest to it there.</summary>
        public void Move(FittingInfo fitting, float x, float z)
        {
            Vector3 at = FittingEdits.At(Work, fitting);
            Place(fitting, FittingEdits.Along(Hull, fitting, Work.StoodAt(fitting.Key, at), x, z) ?? new Vector3(x, at.y, z), FittingEdits.Turn(Work, fitting));
        }

        /// <summary>Slides it along the deck, its grip to where the mouse points.</summary>
        public void Drag(FittingInfo fitting, Ray mouse, bool snap)
        {
            Vector3 stands = FittingEdits.At(Work, fitting), grip = FittingEdits.Grip(Work, fitting);
            if (!(Slide(stands + grip, mouse) is Vector3 at))
                return;
            at -= grip;
            float x = snap && Mathf.Abs(at.x) < 0.3f ? 0f : at.x;
            if (FittingEdits.Along(Hull, fitting, Work.StoodAt(fitting.Key, stands), x, at.z) is Vector3 deck)
                Place(fitting, deck, FittingEdits.Turn(Work, fitting));
        }

        private List<FittingInfo> lent;

        /// <summary>All helms she could have one like. None if she has no rudder.</summary>
        public List<FittingInfo> HelmsToLend() => lent ?? (lent = AddedHelm.RudderOn(Ship) ? DeckFitting.ToLend() : new List<FittingInfo>());

        /// <summary>Those that aren't like one of her own.</summary>
        public List<FittingInfo> HelmsOfOthers()
        {
            int ship = Ship.GetComponent<SaveableObject>().sceneIndex;
            List<string> own = OwnHelms().Select(f => f.Key).ToList();
            var looks = new HashSet<string>(DeckFitting.LooksOfOwn(Ship));
            return HelmsToLend().Where(h => !looks.Contains(h.Look) && !(h.From == ship && own.Contains(h.Key))).ToList();
        }

        private List<FittingInfo> OwnHelms() => Fittings().Where(f => !f.Pump && !f.Added && f.Wheel != null).ToList();

        /// <summary>What this helm was made from, hers or lent, or null.</summary>
        public FittingInfo ModelOf(HelmSpec helm) => (helm.From == 0 ? Fittings() : HelmsToLend()).FirstOrDefault(f => !f.Added && f.From == helm.From && f.Key == helm.What);

        /// <summary>She has one, on her or taken off by us. It may be a wheel whose stand we can't tell.</summary>
        public bool HasTiller => DeckFitting.Tillers(Ship, Work.IsTillerOff).Count > 0;

        /// <summary>The room her tiller takes as it swings, in her frame. Null if she has none.</summary>
        private Bounds? Tiller()
        {
            GPButtonSteeringWheel tiller = Work.NoTiller ? null : DeckFitting.Tillers(Ship).FirstOrDefault();
            MeshFilter shape = tiller ? tiller.GetComponent<MeshFilter>() : null;
            if (!shape || !shape.sharedMesh)
                return null;
            Bounds mesh = shape.sharedMesh.bounds;
            var room = new Bounds(Ship.transform.InverseTransformPoint(tiller.transform.position), Vector3.zero);
            float most = tiller.attachedRudder.limits.max * tiller.gearRatio;
            foreach (float angle in new[] { -most, 0f, most })
                for (int corner = 0; corner < 8; corner++)
                {
                    var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                    Vector3 at = Vector3.Scale(tiller.transform.localScale, mesh.center + Vector3.Scale(mesh.extents, side));
                    room.Encapsulate(Ship.transform.InverseTransformPoint(tiller.transform.parent.TransformPoint(tiller.transform.localPosition + Quaternion.Euler(angle, 0f, 0f) * at)));
                }
            return room;
        }

        /// <summary>Another helm like this one, hers or lent.</summary>
        public HelmSpec AddHelm(FittingInfo model)
        {
            HelmSpec helm = HelmEdits.Add(Work, model, Hull, Catalog, model.From == 0 ? null : Tiller(), OwnHelms().FirstOrDefault());
            Touch();
            return helm;
        }

        public void TakeOff(HelmSpec helm)
        {
            Work.Helms.Remove(helm);
            Touch();
        }

        private Vector3? Slide(Vector3 grip, Ray mouse) => LayoutEdits.Slide(grip,
            Ship.transform.InverseTransformPoint(mouse.origin), Ship.transform.InverseTransformDirection(mouse.direction));

        // ---- Stays ----

        /// <summary>What a stay could be made fast to where the mouse points, or null.</summary>
        public Anchor Pick(Ray mouse, StaySpec moving, bool snap)
        {
            Vector3 from = Ship.transform.InverseTransformPoint(mouse.origin), way = Ship.transform.InverseTransformDirection(mouse.direction);
            return StayEnds.Pick(Work, Catalog, from, way, Hull.Hit(from, way), stayPoints, moving, snap);
        }

        /// <summary>One of her own stays that runs just there, fitted or not. Its model is nicer than a made rope.</summary>
        private MastRef StockStayAt(StaySpec stay)
        {
            const float near = 0.25f;
            if (!StayMath.Ends(Work, stay, out Vector3 upper, out Vector3 lower))
                return null;
            Mast stock = Hull.StockStays(Ship).FirstOrDefault(m =>
            {
                StayMath.EndsOf(Ship.transform, m, out Vector3 top, out Vector3 bottom);
                return !StayMath.Reversed(m) && (top - upper).magnitude < near && (bottom - lower).magnitude < near;
            });
            return stock ? new MastRef(stock) : null;
        }

        // ---- Winches ----

        /// <summary>Where the winch of a line would go if the mouse let go of it here, or null.</summary>
        /// <param name="kind">What the player wants there. Null: what belongs on a fife rail, and elsewhere what it is.</param>
        public WinchSpec PickWinch(Ray mouse, Need need, bool snap, WinchKind? kind = null)
        {
            Vector3 from = Ship.transform.InverseTransformPoint(mouse.origin), way = Ship.transform.InverseTransformDirection(mouse.direction);
            // One that is moved off a fife rail is no longer of its kind, and one that is moved on it is. Else it stays what it is.
            bool railed = need.Winch != null && RailEdits.Under(Work, Catalog, need.Winch.Position) != null;
            WinchSpec model = kind != null ? ModelOf(need, kind.Value)
                : need.Winch == null || railed && RailEdits.IsForRails(Catalog, need.Winch) ? Model(need.Line) ?? need.Winch : need.Winch;
            WinchKind? keep = kind ?? (railed ? Catalog.KindOf(need.Winch) : (WinchKind?)null);
            if (model == null)
                return null;
            var moving = new List<WinchSpec> { need.Winch };
            if (Pairs && need.Line != WinchSpec.List.Halyard && need.Line != WinchSpec.List.Middle)
                moving.AddRange(new[] { need.Sail.Port, need.Sail.Starboard });
            Vector3? hull = Hull.Hit(from, way, out Vector3 normal);
            return WinchSpots.Pick(Work, Catalog, from, way, hull, normal, Spots(need.Line), model, need.Line, moving, snap,
                rail => keep == null || keep == WinchKinds.Of(rail.Rail, Catalog));
        }

        private readonly Dictionary<WinchSpec.List, List<WinchSpec>> spots = new Dictionary<WinchSpec.List, List<WinchSpec>>();

        /// <summary>Where her builders put such winches. Those on masts are left out, as our masts stand where they like.</summary>
        private List<WinchSpec> Spots(WinchSpec.List line)
        {
            if (!spots.TryGetValue(line, out List<WinchSpec> found))
                spots[line] = found = Hull.Winches(line).Where(w => Hull.HoldsWinch(w.Position)).ToList();
            return found;
        }

        private WinchSpec Model(WinchSpec.List line)
        {
            WinchSpec model = new[] { line, WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Starboard }.SelectMany(l => Hull.Winches(l)).FirstOrDefault();
            return model?.At(model.Position, LayoutEdits.Facing(Vector3.up));
        }

        /// <summary>She has a mast with a fife rail, so the player may choose between winches and loops of rope.</summary>
        public bool CanChooseKind => WinchKinds.IsChoice(Work, Catalog);

        private readonly Dictionary<string, WinchSpec> models = new Dictionary<string, WinchSpec>();

        /// <summary>A winch of that kind for this line, or null if no ship has one.</summary>
        public WinchSpec ModelOf(Need need, WinchKind kind)
        {
            if (need.Winch != null && Catalog.KindOf(need.Winch) == kind)
                return need.Winch;
            string key = kind + "/" + need.Line; // asked every frame, and hers are hard to find
            if (!models.TryGetValue(key, out WinchSpec model))
                models[key] = model = WinchKinds.Model(kind, need.Line, Work, Catalog, Hull.Winches);
            return model?.At(model.Position, need.Winch?.Angles ?? LayoutEdits.Facing(Vector3.up));
        }

        /// <summary>Makes it a winch or loops of rope, where it is.</summary>
        public void SetKind(Need need, WinchKind kind)
        {
            if (need.Winch != null && Catalog.KindOf(need.Winch) != kind && ModelOf(need, kind) is WinchSpec model)
                Put(need, WinchKinds.Changed(Work, Catalog, need.Winch, model));
        }

        /// <summary>Puts a mast's fife rail there, with its winches. Null takes it off, and what was on it goes on the mast.</summary>
        public void SetRail(MastSpec mast, RailSpec rail)
        {
            foreach (KeyValuePair<Need, WinchSpec> bare in RailEdits.Set(Work, mast, Catalog, rail))
                bare.Key.Sail.SetWinch(bare.Key.Line, RailEdits.BackToMast(Work, mast, Catalog, Model(bare.Key.Line) ?? bare.Value, bare.Value.Position));
            Touch();
        }

        /// <summary>Its sheet can go through a pulley.</summary>
        public bool TakesPulley(Need need) => need.Line == WinchSpec.List.Middle && Catalog.Sail(need.Sail.Prefab)?.Pulley == true;

        /// <summary>Where its pulley would go if the mouse let go of it here, or null.</summary>
        public PointSpec PickPulley(Ray mouse, Need need, bool snap)
        {
            Vector3 from = Ship.transform.InverseTransformPoint(mouse.origin), way = Ship.transform.InverseTransformDirection(mouse.direction);
            Vector3? hull = Hull.Hit(from, way, out Vector3 normal);
            return PulleySpots.Pick(Work, Catalog, from, way, hull, normal, need.Sail.SheetPoint, snap);
        }

        /// <summary>A mast's shrouds as they would be if the foremost were made fast where the mouse is, or null.</summary>
        public ShroudSpec PickShrouds(Ray mouse, MastSpec mast)
        {
            Vector3 from = Ship.transform.InverseTransformPoint(mouse.origin), way = Ship.transform.InverseTransformDirection(mouse.direction);
            return Hull.Hit(from, way, out _) is Vector3 point ? ShroudEdits.At(Work, mast, point, Catalog, Hull) : null;
        }

        /// <param name="pulley">Null takes it off, so that the sheet runs straight to its winch.</param>
        public void Put(Need need, PointSpec pulley)
        {
            need.Sail.SheetPoint = pulley;
            Touch();
        }

        /// <summary>
        /// How far out a winch is from where it would go if one clicked there. Null if there is nothing behind it.
        /// </summary>
        public float? OffOf(WinchSpec winch)
        {
            const float before = 0.3f, behind = 0.5f;
            if (WinchSpots.MastUnder(Work, Catalog, winch) is MastSpec mast)
                return WinchSeat.Off(mast, Catalog, winch);
            Vector3 outward = StayMath.Turned(winch.Angles, Vector3.forward);
            if (!(Hull.Hit(winch.Position + outward * before, -outward) is Vector3 on))
                return null;
            float off = Vector3.Dot(winch.Position - on, outward);
            return off < behind ? off - WinchSpots.Gap : (float?)null;
        }

        public void Put(Need need, WinchSpec winch)
        {
            WinchSpots.Put(need.Sail, need.Line, winch, Pairs, Work, Catalog);
            Touch();
        }

        public void Move(MastSpec mast, float x, float z) =>
            Place(mast, LayoutEdits.FollowDeck(Hull, Work.StoodAt(mast.Name, mast.Foot), x, z), mast.Lean, mast.Turn, mast.Scale);

        public void Place(MastSpec mast, Vector3 foot, Vector3 lean, float turn, float scale)
        {
            LayoutEdits.Place(Work, mast, Catalog, foot, lean, turn, scale, Hull);
            Touch();
        }
    }
}
