using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>The editor: a window beside the yard's own, and handles on masts and stays.</summary>
    public class EditorWindow : MonoBehaviour
    {
        private const float Width = 372f;

        /// <summary>The mouse is on our window or handles, so the yard should leave it alone.</summary>
        public static bool HasMouse { get; private set; }

        /// <summary>The mouse is on our window itself, so scrolling is for its lists.</summary>
        public static bool OverWindow { get; private set; }

        /// <summary>What the mouse is on: a handle, or the place where a click would put something. In the ship's frame.</summary>
        public static Vector3? PointedAt { get; private set; }

        public EditSession Session
        {
            get => AtWork;
            private set
            {
                if (AtWork != value)
                    AtWork?.KeepUnfinished(); // she has left the yard
                AtWork = value;
            }
        }

        public static EditSession AtWork { get; private set; }
        public bool Open;

        private enum Tab { Masts, Stays, Sails, Winches, Deck }

        private Tab tab;
        private string mastName, stayName, sparName; // selected
        private int sailIndex = -1;
        private string lineSpar; // the line whose winch is selected: its mast or stay, its sail there, and which it is
        private int lineSail;
        private WinchSpec.List line;
        private bool placing, swapping;
        private WinchSpec pointedWinch; // where the mouse would put it
        private bool onPulley; // it isn't the line's winch that is selected, but its pulley
        private PointSpec pointedPulley;
        private bool addingMast, addingStay, addingSail;
        private Anchor start, pointed; // of the stay being added: its first end, and what the mouse is on
        private SailCategory category = SailCategory.gaff;
        private List<MastTemplate> templates;
        private List<Problem> yardErrors = new List<Problem>();
        private float nextErrors;
        private int seen;
        private readonly Outlines outlines = new Outlines(Outlines.Wrong), picks = new Outlines(Outlines.Picked);
        private object shownPick;
        private string tying; // the mast whose shrouds go where the next click is
        private ShroudSpec pointedShrouds;
        private Grip dragging;
        private Vector2 scroll, listScroll;
        private Rect window, launcher;
        private string noReport;
        private GameObject judged;
        private bool fit;
        private GUIStyle solid, solidText, heading, wrapped, bad, good, handle, small, tabs, badLine, noteLine;
        private Texture2D dark;

        private float Scale => Mathf.Max(1f, Screen.height / 900f);
        private Vector2 Mouse => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale;

        /// <summary>Over our window or right below it, where Black Box's own reaches: a click there isn't meant for the ship.</summary>
        private bool OverCorner => Mouse.x >= window.x && Mouse.y >= window.y;

        private void OnDestroy()
        {
            ClearOutlines();
            ghost.Clear();
            YardSailText.Show(null);
        }

        private void ClearOutlines()
        {
            outlines.Clear();
            picks.Clear();
            shownPick = null;
        }

#if DEBUG
        internal void Resume(EditSession session) { Session = session; Open = true; tab = Tab.Sails; }
#endif

        private void Update()
        {
            Shipyard yard = GameState.currentShipyard;
            GameObject boat = yard ? yard.GetCurrentBoat() : null;
            if (boat != judged) // Rowing boats, say, have nothing for us to do
            {
                judged = boat;
                fit = boat && Rig.CanHave(boat.GetComponent<BoatRefs>());
            }
            if (!fit)
                boat = null;
            if (!boat || !Open)
            {
                ClearOutlines();
                ghost.Clear();
                YardSailText.Show(null);
            }
            if (!boat)
            {
                Session = null;
                Open = HasMouse = OverWindow = false;
                PointedAt = null;
                StopPicking();
                StopPlacing();
                StopTying();
                return;
            }
            if (Session == null)
                showDesigns = false;
            if (Open && (Session == null || Session.Yard != yard || Session.Ship.gameObject != boat))
            {
                Session = new EditSession(yard);
                othersHelms = null;
            }
            OverWindow = (Open ? window : launcher).Contains(Mouse);
            PointedAt = !Open || OverWindow ? null : HandleAt(Mouse)?.At ?? pointedWinch?.Position ?? pointedPulley?.At ?? FirstFoot() ?? (pointed != null && StayMath.PointOf(Session.Work, pointed, out Vector3 end) ? end : (Vector3?)null);
            HasMouse = dragging != null || OverWindow || PointedAt != null || Open && pointed != null;
            if (!Open)
                return;
            Session.Update();
            if (!Session.Started)
            {
                ClearOutlines();
                ghost.Clear();
                YardSailText.Show(null);
                return;
            }
            if (tab != Tab.Winches)
                StopPlacing();
            if (tab != Tab.Masts || addingMast || tying != mastName)
                StopTying();
            if (Picking)
                Point();
            else if (tying != null)
                PointShrouds();
            else if (placing)
                PointWinch();
            else
                Drag();
            bool command = Input.GetKey(KeyCode.LeftControl) && GUIUtility.keyboardControl == 0; // not while typing in a report's note
            if (command && Input.GetKeyDown(KeyCode.Z))
                Session.Undo();
            if (command && Input.GetKeyDown(KeyCode.Y))
                Session.Redo();
            object pick = Picked();
            Sail hung = tab == Tab.Sails && pick is SailSpec selected ? Session.SailOf(selected) : null;
            if (hung || !Session.Changing) // else she is being rebuilt, and it will be back
                YardSailText.Show(hung);
            bool again = Time.unscaledTime > nextErrors || seen != Session.Generation;
            if (again || !ReferenceEquals(pick, shownPick))
            {
                shownPick = pick;
                HashSet<UnityEngine.Object> shown = Session.Shown(pick);
                if (tab == Tab.Winches)
                    shown.UnionWith(Session.Shown(Chosen()?.Sail)); // what the winch works
                shown.ExceptWith(Session.Conflicts()); // red tells more
                picks.Show(Session.Ship, shown);
            }
            if (again)
            {
                nextErrors = Time.unscaledTime + 0.5f;
                seen = Session.Generation;
                outlines.Show(Session.Ship, Session.Conflicts());
                yardErrors = Session.SailErrors(NameOf).ToList();
                fittings = Session.Fittings();
                toOrder = Session.FittingsToOrder();
                if (!HasDeck && tab == Tab.Deck)
                    tab = Tab.Masts;
            }
            LookForFixes();
            ShowGhost();
        }

        // ---- What the mouse is on in a list ----

        private readonly Ghost ghost = new Ghost();
        private object hovered; // a mast to order, or the prefab of a sail

        private struct Offer
        {
            public object Thing;
            public string Spar;
            public int Generation;
        }

        private void ShowGhost()
        {
            if (tab == Tab.Masts && addingMast && hovered is MastTemplate mast)
                ghost.Show(new Offer { Thing = mast, Generation = Session.Generation }, () => Session.Preview(mast));
            else if (tab == Tab.Sails && addingSail && hovered is int prefab && Session.Work.Spars().FirstOrDefault(s => s.Name == sparName) is SparSpec spar)
                ghost.Show(new Offer { Thing = prefab, Spar = sparName, Generation = Session.Generation }, () => Session.Preview(spar, prefab));
            else if (tying != null)
                Follow(pointedShrouds != null, new Offer { Thing = pointedShrouds == null ? "" : Feet(pointedShrouds), Spar = tying, Generation = Session.Generation },
                    () => Session.PreviewShrouds(tying, pointedShrouds), shape => true);
            else if (tab == Tab.Masts && !addingMast && shroudsPointedAt != null && !Session.Changing && Session.Work.Masts.Any(m => m.Name == shroudsPointedAt))
                ghost.Show(new Offer { Thing = "shrouds", Spar = shroudsPointedAt, Generation = Session.Generation }, () => Session.PreviewShrouds(shroudsPointedAt));
            else if (Picking && start != null)
                Follow(pointed != null, new Offer { Thing = "stay" }, Session.PreviewStay, shape => Session.PoseStay(shape, start, pointed));
            else if (placing && onPulley)
                Follow(pointedPulley != null, new Offer { Thing = "pulley", Generation = Session.Generation }, Session.PreviewPulley, shape =>
                {
                    Pulley.Stand(shape.transform, Session.Ship.transform, pointedPulley);
                    return true;
                });
            else if (placing && Chosen() is Need need)
            {
                // The shape stays as long as the line does, and goes along with the mouse.
                List<WinchSpec> winches = pointedWinch == null ? null : Session.WinchesFor(need, pointedWinch);
                Follow(winches != null, new Offer { Thing = need.Line, Spar = need.Spar.Name + " " + lineSail + (Session.Pairs ? " pair " : " ") + (winches == null ? "" : Session.Catalog.KindOf(winches[0]).ToString()), Generation = Session.Generation },
                    () => Session.Preview(winches), shape =>
                    {
                        Rig.PoseWinches(shape, winches);
                        return true;
                    });
            }
            else
                ghost.Clear();
        }

        /// <summary>A shape that goes along with the mouse, and isn't there while that points at nothing.</summary>
        private void Follow(bool there, Offer what, Func<GameObject> make, Func<GameObject, bool> pose)
        {
            if (there)
                ghost.Show(what, make);
            if (ghost.Shape)
                ghost.Shape.SetActive(there && pose(ghost.Shape));
        }

        /// <summary>The mast for which the button to fit shrouds is under the mouse, or null.</summary>
        private string shroudsPointedAt;
        private Rect page; // the part of the window that scrolls

        /// <summary>A line in a list. While the mouse is on it, what it stands for is shown on the ship.</summary>
        private bool Offered(string text, object thing)
        {
            bool taken = GUILayout.Button(text);
            if (Event.current.type == EventType.Repaint)
            {
                Vector2 mouse = Event.current.mousePosition;
                // Lines that are scrolled out of the list are still there.
                if (GUILayoutUtility.GetLastRect().Contains(mouse) && mouse.y >= listScroll.y && mouse.y < listScroll.y + listHeight)
                    hoveredNow = thing;
            }
            return taken;
        }

        private object hoveredNow;
        private float listHeight;

        private void BeginOffers(float height)
        {
            listHeight = height;
            hoveredNow = null;
            listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(height));
        }

        private void EndOffers()
        {
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                hovered = hoveredNow;
        }

        // ---- Problems ----

        /// <summary>How many errors, and how many notes, the window has room for.</summary>
        private const int ErrorsShown = 6, NotesShown = 2;

        private List<Problem> looked;
        private readonly Dictionary<Problem, Fix> fixes = new Dictionary<Problem, Fix>();

        private List<Problem> Errors()
        {
            var seenTexts = new HashSet<string>();
            return Session.Problems.Where(p => p.Error).Concat(yardErrors).Where(p => seenTexts.Add(Text(p))).ToList();
        }

        private IEnumerable<Problem> Notes() => Session.Problems.Where(p => !p.Error).Take(NotesShown);

        /// <summary>One a frame, as each takes a few milliseconds.</summary>
        private void LookForFixes()
        {
            if (!ReferenceEquals(looked, Session.Problems))
            {
                looked = Session.Problems;
                fixes.Clear();
            }
            if (Session.Changing || Input.GetMouseButton(0))
                return;
            Problem next = Errors().Take(ErrorsShown).Concat(Notes()).FirstOrDefault(p => p.Kind != Fault.Other && !fixes.ContainsKey(p));
            if (next != null)
                fixes[next] = Session.FixFor(next);
        }

        /// <summary>Opens the page a problem is on, picks what it is about, and turns the camera there.</summary>
        private void GoTo(Problem problem)
        {
            addingMast = addingSail = false;
            StopPicking();
            StopPlacing();
            object part = problem.Parts.FirstOrDefault();
            if (problem.Fitting != null)
            {
                tab = Tab.Deck;
                fittingKey = FittingEdits.KeyOf(problem.Fitting);
                Focus("problem " + Text(problem), new object[] { problem.Fitting });
                return;
            }
            Need need = problem.Kind == Fault.NoWinch ? Needs().FirstOrDefault(n => n.Sail == part && n.Line == problem.Line)
                : part is WinchSpec ? Needs().FirstOrDefault(n => n.Winch == problem.Parts.Last())
                : part is PointSpec ? Needs().FirstOrDefault(n => n.Line == WinchSpec.List.Middle && n.Sail.SheetPoint == part) : null;
            var focus = new List<object>(problem.Parts);
            if (need != null)
            {
                tab = Tab.Winches;
                PickLine(need, part is PointSpec);
                placing = !need.Met && !onPulley;
                if (placing)
                {
                    // Where winches go: the lower part of its mast.
                    SparSpec by = WinchNeeds.ByMast(Session.Work, Session.Catalog).First(m => m.Value.Any(n => n.Sail == need.Sail)).Key;
                    focus = new List<object> { new WinchSpec { Position = by is MastSpec mast ? mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * 1.5f) : ((SpritSpec)by).At } };
                }
            }
            else if (part is SailSpec sail)
            {
                tab = Tab.Sails;
                SparSpec on = Session.Work.Spars().FirstOrDefault(s => s.Sails.Contains(sail));
                sparName = on?.Name;
                sailIndex = on?.Sails.IndexOf(sail) ?? -1;
            }
            else if (problem.Spar is MastSpec)
            {
                tab = Tab.Masts;
                mastName = problem.Spar.Name;
            }
            else if (problem.Spar is StaySpec)
            {
                tab = Tab.Stays;
                stayName = problem.Spar.Name;
            }
            else
            {
                tab = Tab.Sails;
                sparName = problem.Spar?.Name;
            }
            if (focus.Count == 0)
                focus.AddRange(new object[] { problem.Spar, problem.Other });
            Focus("problem " + Text(problem), focus);
        }

        // ---- Views ----

        /// <summary>The part of the screen's width that our window leaves free.</summary>
        private float FreeShare => Mathf.Clamp(window.x * Scale / Screen.width, 0.3f, 1f);

        private void Focus(string name, IEnumerable<object> parts)
        {
            if (Session.Whereabouts(parts, out Vector3 center, out float radius))
                YardView.Go(name, YardView.Close(center, Mathf.Max(radius, 0.4f), FreeShare, Session.Hull));
        }

        /// <summary>What is picked on this page, or null.</summary>
        private object Picked()
        {
            ShipLayout work = Session.Work;
            switch (tab)
            {
                case Tab.Masts: return work.Masts.FirstOrDefault(m => m.Name == mastName);
                case Tab.Stays: return work.Stays.FirstOrDefault(s => s.Name == stayName);
                case Tab.Winches: return onPulley ? Chosen()?.Sail.SheetPoint : (object)Chosen()?.Winch;
                case Tab.Deck: return fittings.FirstOrDefault(f => f.Key == fittingKey);
                default:
                    SparSpec spar = work.Spars().FirstOrDefault(s => s.Name == sparName);
                    return spar != null && sailIndex >= 0 && sailIndex < spar.Sails.Count ? (object)spar.Sails[sailIndex] : spar;
            }
        }

        private void Views()
        {
            GUILayout.BeginHorizontal();
            void View(string name, Vector3 look)
            {
                if (GUILayout.Button(name, small))
                    YardView.Go(name, YardView.Whole(Session.Ship.transform, Session.Whole(), look, FreeShare));
            }
            View("Port", Vector3.right);
            View("Starboard", Vector3.left);
            View("Bow", Vector3.back);
            View("Stern", Vector3.forward);
            View("Top", Vector3.down);
            object picked = Picked();
            GUI.enabled = picked != null;
            if (GUILayout.Button("Focus", small))
                Focus("focus " + picked.GetHashCode(), new[] { picked });
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        // ---- Handles on the ship ----

        /// <summary>Something to take hold of: a mast or a stay, one end of a stay, or the winch of a line.</summary>
        private const float MastGrip = 2.5f;

        private class Grip
        {
            public string Spar, Label;
            public bool IsEnd, IsFrom;
            public Need Need;
            /// <summary>Of the line: its pulley, not its winch.</summary>
            public bool Pulley;
            public FittingInfo Fitting;
            /// <summary>In the ship's frame.</summary>
            public Vector3 At;
        }

        private IEnumerable<Grip> Grips()
        {
            if (Session?.Work == null || Picking || tying != null)
                yield break;
            ShipLayout work = Session.Work;
            if (tab == Tab.Masts)
                for (int i = 0; i < work.Masts.Count; i++)
                    yield return new Grip
                    {
                        Spar = work.Masts[i].Name, Label = (i + 1).ToString(),
                        At = work.Masts[i].Foot + StayMath.Turned(work.Masts[i].Lean, Vector3.up * MastGrip)
                    };
            if (tab == Tab.Winches && !placing)
            {
                int number = 0;
                foreach (Need need in Needs())
                {
                    number++;
                    if (need.Met)
                        yield return new Grip { Need = need, Label = number.ToString(), At = need.Winch.Position };
                    if (need.Sail.SheetPoint != null && Session.TakesPulley(need))
                        yield return new Grip { Need = need, Pulley = true, Label = number + "p", At = need.Sail.SheetPoint.At };
                }
            }
            if (tab == Tab.Deck)
                foreach (FittingInfo fitting in fittings)
                    yield return new Grip { Fitting = fitting, Label = (fittings.IndexOf(fitting) + 1).ToString(), At = FittingEdits.At(work, fitting) + FittingEdits.Grip(work, fitting) };
            if (tab != Tab.Stays)
                yield break;
            StaySpec chosen = work.Stays.FirstOrDefault(s => s.Name == stayName);
            if (chosen != null)
                foreach (bool from in new[] { true, false })
                    if (StayMath.PointOf(work, from ? chosen.From : chosen.To, out Vector3 end))
                        yield return new Grip { Spar = chosen.Name, Label = "o", IsEnd = true, IsFrom = from, At = end };
            for (int i = 0; i < work.Stays.Count; i++)
                if (StayMath.Ends(work, work.Stays[i], out Vector3 upper, out Vector3 lower))
                    yield return new Grip { Spar = work.Stays[i].Name, Label = (i + 1).ToString(), At = (upper + lower) / 2f };
        }

        private Grip HandleAt(Vector2 mouse)
        {
            Grip best = null;
            float nearest = float.MaxValue;
            foreach (Grip grip in Grips())
                if (OnScreen(grip.At, out Vector2 at) && HandleRect(at, grip).Contains(mouse)
                    && (grip.Need == null ? 0f : (at - mouse).magnitude) < nearest) // winches crowd together
                {
                    best = grip;
                    nearest = grip.Need == null ? 0f : (at - mouse).magnitude;
                }
            return best;
        }

        private static Rect HandleRect(Vector2 at, bool small = false)
        {
            float half = small ? 10f : 14f;
            return new Rect(at.x - half, at.y - half, half * 2f, half * 2f);
        }

        /// <summary>As wide as its label needs.</summary>
        private static Rect HandleRect(Vector2 at, Grip grip)
        {
            Rect rect = HandleRect(at, grip.Need != null);
            float more = Mathf.Max(0, grip.Label.Length - 2) * 8f;
            return new Rect(rect.x - more / 2f, rect.y, rect.width + more, rect.height);
        }

        private bool OnScreen(Vector3 point, out Vector2 at)
        {
            at = Vector2.zero;
            Camera camera = Camera.main;
            if (!camera)
                return false;
            Vector3 screen = camera.WorldToScreenPoint(Session.Ship.transform.TransformPoint(point));
            at = new Vector2(screen.x, Screen.height - screen.y) / Scale;
            return screen.z >= 0f;
        }

        private static Ray MouseRay => Camera.main.ScreenPointToRay(Input.mousePosition);
        private static bool Snap => !Input.GetKey(KeyCode.LeftShift);

        private void Drag()
        {
            if (Input.GetMouseButtonDown(0) && !OverCorner)
            {
                dragging = HandleAt(Mouse);
                if (dragging != null)
                {
                    if (dragging.Need != null)
                        PickLine(dragging.Need, dragging.Pulley);
                    else if (dragging.Fitting != null)
                        fittingKey = dragging.Fitting.Key;
                    else if (tab == Tab.Masts)
                        mastName = dragging.Spar;
                    else
                        stayName = dragging.Spar;
                    addingMast = false;
                    dragStart = Mouse;
                }
            }
            if (dragging == null)
                return;
            if (dragging.Need != null)
            {
                Need need = Chosen();
                if (!Input.GetMouseButton(0) || need == null)
                {
                    dragging = null;
                    moved = false;
                }
                else if (moved || (Mouse - dragStart).magnitude > 4f)
                {
                    moved = true;
                    if (dragging.Pulley)
                    {
                        if (!OverCorner && Session.PickPulley(MouseRay, need, Snap) is PointSpec pulley)
                            Session.Put(need, pulley);
                    }
                    else if (!OverCorner && Session.PickWinch(MouseRay, need, Snap) is WinchSpec winch)
                        Session.Put(need, winch);
                }
                return;
            }
            if (dragging.Fitting != null)
            {
                if (!Input.GetMouseButton(0))
                {
                    dragging = null;
                    moved = false;
                }
                else if (moved || (Mouse - dragStart).magnitude > 4f)
                {
                    moved = true;
                    if (!OverCorner)
                        Session.Drag(dragging.Fitting, MouseRay, Snap);
                }
                return;
            }
            SparSpec spar = Session.Work.Spars().FirstOrDefault(s => s.Name == dragging.Spar);
            if (!Input.GetMouseButton(0) || spar == null)
                dragging = null;
            else if (moved || (Mouse - dragStart).magnitude > 4f) // a click only selects
            {
                moved = true;
                if (spar is MastSpec mast)
                    Session.Drag(mast, MastGrip, MouseRay, Snap);
                else if (dragging.IsEnd && Session.Pick(MouseRay, (StaySpec)spar, Snap) is Anchor end)
                    Fasten((StaySpec)spar, dragging.IsFrom, end);
            }
            if (dragging == null)
                moved = false;
        }

        private Vector2 dragStart;
        private bool moved;

        /// <summary>Adding a stay: the next click on the ship makes an end fast there.</summary>
        private bool Picking => addingStay && tab == Tab.Stays;

        private void Point()
        {
            pointed = OverCorner ? null : Session.Pick(MouseRay, null, Snap);
            if (pointed == null || !Input.GetMouseButtonDown(0))
                return;
            if (start == null)
                start = pointed;
            else
            {
                stayName = LayoutEdits.AddStay(Session.Work, start, pointed).Name;
                StopPicking();
                Session.Touch();
            }
        }

        private void StopPicking()
        {
            addingStay = false;
            start = pointed = null;
        }

        /// <summary>The next click on the ship makes the foremost shroud fast there, and the others next to it.</summary>
        private void PointShrouds()
        {
            MastSpec mast = Session.Work.Masts.FirstOrDefault(m => m.Name == tying);
            if (mast?.Shrouds == null)
            {
                StopTying();
                return;
            }
            pointedShrouds = OverCorner ? null : Session.PickShrouds(MouseRay, mast);
            if (pointedShrouds == null || !Input.GetMouseButtonDown(0))
                return;
            mast.Shrouds = pointedShrouds;
            StopTying();
            Session.Touch();
        }

        private void StopTying()
        {
            tying = null;
            pointedShrouds = null;
        }

        /// <summary>The foot that goes where the mouse is.</summary>
        private Vector3? FirstFoot() => pointedShrouds == null ? (Vector3?)null
            : pointedShrouds.Port.Concat(pointedShrouds.Starboard).OrderBy(f => OnScreen(f, out Vector2 at) ? (at - Mouse).sqrMagnitude : float.MaxValue).First();

        /// <summary>To the nearest few centimetres, so that the shape isn't made anew for every small move of the mouse.</summary>
        private static string Feet(ShroudSpec spec) => $"{spec.Aft:0.00} {spec.Out:0.00} {spec.Up:0.00}";

        /// <summary>The next click on the ship puts the winch of the chosen line there.</summary>
        private void PointWinch()
        {
            Need need = Chosen();
            if (need == null)
            {
                StopPlacing();
                return;
            }
            if (onPulley)
            {
                pointedPulley = OverCorner || !Session.TakesPulley(need) ? null : Session.PickPulley(MouseRay, need, Snap);
                if (pointedPulley == null || !Input.GetMouseButtonDown(0))
                    return;
                Session.Put(need, pointedPulley);
                StopPlacing();
                return;
            }
            pointedWinch = OverCorner ? null : Session.PickWinch(MouseRay, need, Snap, Session.CanChooseKind ? placeKind : null);
            if (pointedWinch == null || !Input.GetMouseButtonDown(0))
                return;
            Session.Put(need, pointedWinch);
            Need next = Needs().FirstOrDefault(n => !n.Met);
            if (next != null)
                PickLine(next);
            else
                StopPlacing();
        }

        private void StopPlacing()
        {
            placing = swapping = false;
            pointedWinch = null;
            pointedPulley = null;
        }

        private void DrawHandles()
        {
            foreach (Grip grip in Grips().Reverse().OrderBy(g => g.Need != null && IsChosen(g))) // the first ones on top, or the chosen winch
                if (OnScreen(grip.At, out Vector2 at))
                {
                    GUI.color = (grip.Need != null ? IsChosen(grip) : grip.Fitting != null ? grip.Fitting.Key == fittingKey : grip.Spar == (tab == Tab.Masts ? mastName : stayName)) ? Color.yellow : Color.white;
                    GUI.Label(HandleRect(at, grip), grip.Label, handle);
                }
            GUI.color = Color.yellow;
            if (placing && pointedWinch != null && OnScreen(pointedWinch.Position, out Vector2 spot))
            {
                GUI.Label(HandleRect(spot, true), "o", handle);
                GUI.color = Color.white;
                GUI.Label(new Rect(spot.x + 14f, spot.y - 13f, 190f, 26f), Where(pointedWinch), solidText);
            }
            if (placing && pointedPulley != null && OnScreen(pointedPulley.At, out Vector2 turning))
            {
                GUI.Label(HandleRect(turning, true), "o", handle);
                GUI.color = Color.white;
                GUI.Label(new Rect(turning.x + 14f, turning.y - 13f, 190f, 26f), Where(PulleySpots.AsWinch(pointedPulley)), solidText);
            }
            if (FirstFoot() is Vector3 tied && OnScreen(tied, out Vector2 foot))
                GUI.Label(HandleRect(foot, true), "o", handle);
            if (Picking)
            {
                if (start != null && StayMath.PointOf(Session.Work, start, out Vector3 first) && OnScreen(first, out Vector2 from))
                    GUI.Label(HandleRect(from), "o", handle);
                if (pointed != null && StayMath.PointOf(Session.Work, pointed, out Vector3 second) && OnScreen(second, out Vector2 to))
                {
                    GUI.Label(HandleRect(to), "o", handle);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(to.x + 18f, to.y - 13f, 190f, 26f), Where(pointed), solidText);
                }
            }
            GUI.color = Color.white;
        }

        // ---- Window ----

        private void OnGUI()
        {
            Shipyard yard = GameState.currentShipyard;
            if (!yard || !yard.GetCurrentBoat() || !fit)
                return;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            GUI.depth = -10;
            MakeStyles();
            if (Event.current.type == EventType.MouseDown) // one in a text field is used up before it comes here
                GUIUtility.keyboardControl = 0;
            float right = Screen.width / Scale;
            if (!Open)
            {
                launcher = new Rect(right / 2f - 90f, 62f, 180f, 30f);
                if (GUI.Button(launcher, "Build her freely"))
                    Open = true;
                return;
            }
            if (Session == null)
                return;
            if (Session.Started)
                DrawHandles();
            window = new Rect(right - Width - 8f, 40f, Width, Screen.height / Scale - 80f);
            GUI.Box(window, GUIContent.none, solid);
            GUILayout.BeginArea(new Rect(window.x + 10f, window.y + 8f, window.width - 20f, window.height - 16f));
            Contents();
            GUILayout.EndArea();
        }

        private void Contents()
        {
            if (Event.current.type == EventType.Repaint)
                shroudsPointedAt = null; // the button says so again if the mouse is still there
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>" + MastTemplate.NameOf(Session.Ship) + "</b>", heading);
            GUILayout.FlexibleSpace();
            if (GUILayout.Toggle(showDesigns, "Designs", GUI.skin.button, GUILayout.Width(70f)) != showDesigns)
                ShowDesigns(!showDesigns);
            if (GUILayout.Button("Report issue", GUILayout.Width(96f)))
                noReport = noReport == null ? RigReport.OpenWindow() : null; // a second press takes the message away
            if (GUILayout.Button("Hide", GUILayout.Width(56f)))
                Open = false;
            GUILayout.EndHorizontal();

            if (noReport != null)
                GUILayout.Label(noReport, bad);

            if (Session.Failure != null)
                GUILayout.Label(Session.Failure, bad);
            if (showDesigns)
            {
                DesignPage();
                return;
            }
            if (!Session.Started)
            {
                StartPage();
                return;
            }
            GUILayout.BeginHorizontal();
            void Page(Tab page, string name)
            {
                if (GUILayout.Toggle(tab == page, name, tabs)) tab = page;
            }
            Page(Tab.Masts, "Masts");
            Page(Tab.Stays, "Stays");
            Page(Tab.Sails, "Sails");
            Page(Tab.Winches, "Winches");
            if (HasDeck)
                Page(Tab.Deck, "Deck");
            GUILayout.FlexibleSpace();
            GUI.enabled = Session.CanUndo;
            if (GUILayout.Button("Undo", tabs)) Session.Undo();
            GUI.enabled = Session.CanRedo;
            if (GUILayout.Button("Redo", tabs)) Session.Redo();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            Views();

            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            if (tab == Tab.Masts)
                Masts();
            else if (tab == Tab.Stays)
                Stays();
            else if (tab == Tab.Sails)
                Sails();
            else if (tab == Tab.Deck)
                Deck();
            else
                Winches();
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                page = GUILayoutUtility.GetLastRect();
            Footer();
        }

        // ---- Designs ----

        private bool showDesigns;
        private List<string> designs = new List<string>();
        private string designName = "", deleting;

        private void ShowDesigns(bool show)
        {
            showDesigns = show;
            deleting = null;
            designs = Session.DesignNames();
        }

        private void DesignPage()
        {
            GUILayout.Label("Rigs kept outside your save, for any ship of this kind. What you leave unconfirmed is kept here too.", wrapped);
            GUILayout.Space(6f);
            if (Session.Started)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Name", GUILayout.Width(44f));
                designName = GUILayout.TextField(designName, 40);
                string clean = Designs.Clean(designName);
                bool there = designs.Any(d => string.Equals(d, clean, StringComparison.OrdinalIgnoreCase));
                GUI.enabled = clean.Length > 0;
                if (GUILayout.Button(there ? "Save over it" : "Save this rig", GUILayout.Width(100f)))
                {
                    Session.SaveDesign(clean);
                    ShowDesigns(true);
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.Space(6f);
            }
            string obstacle = Session.Started ? null : Session.Obstacle();
            if (obstacle != null)
                GUILayout.Label("Not possible: " + obstacle + ".", bad);
            if (designs.Count == 0)
                GUILayout.Label("None yet.", wrapped);
            listScroll = GUILayout.BeginScrollView(listScroll);
            foreach (string design in designs)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(design, wrapped);
                GUILayout.FlexibleSpace();
                GUI.enabled = obstacle == null;
                bool open = GUILayout.Button("Put on her", GUILayout.Width(84f));
                GUI.enabled = true;
                bool delete = GUILayout.Button(deleting == design ? "Really?" : "Delete", GUILayout.Width(64f));
                GUILayout.EndHorizontal();
                if (open)
                {
                    Session.OpenDesign(design);
                    if (Session.Failure == null)
                    {
                        if (design != Designs.Unfinished)
                            designName = design;
                        ShowDesigns(false);
                    }
                    break;
                }
                if (!delete)
                    continue;
                if (deleting == design)
                {
                    Session.DeleteDesign(design);
                    ShowDesigns(true);
                    break;
                }
                deleting = design;
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Back"))
                ShowDesigns(false);
        }

        private void StartPage()
        {
            GUILayout.Label("Place masts, sails and winches where you like. The yard's own menus for masts, stays and sails no longer count for "
                            + "her then.\n\nThe yard's Confirm keeps what you build. Its Cancel, or leaving without "
                            + "confirming, gives her back as she came in.", wrapped);
            string obstacle = Session.Obstacle();
            if (obstacle != null)
                GUILayout.Label("Not possible: " + obstacle + ".", bad);
            string noCopy = obstacle == null ? Session.CopyObstacle() : null;
            if (noCopy != null)
                GUILayout.Label("You can't start from her present rig: " + noCopy + ". From a bare hull you can.", wrapped);
            GUI.enabled = obstacle == null && noCopy == null;
            if (GUILayout.Button("Start from her present rig", GUILayout.Height(30f)))
                Session.Start();
            GUI.enabled = obstacle == null;
            if (GUILayout.Button("Start from a bare hull", GUILayout.Height(30f)))
            {
                Session.Start();
                if (Session.Started && Session.Work.FromStock)
                    Strip();
            }
            GUI.enabled = true;
        }

        private void Strip()
        {
            Session.Work.Masts.Clear();
            Session.Work.Stays.Clear();
            foreach (SpritSpec sprit in Session.Work.Bowsprits)
                sprit.Sails.Clear();
            Session.Touch();
        }

        // ---- Masts ----

        private void Masts()
        {
            ShipLayout work = Session.Work;
            if (addingMast)
            {
                MastMenu();
                return;
            }
            for (int i = 0; i < work.Masts.Count; i++)
                if (GUILayout.Toggle(work.Masts[i].Name == mastName, $"{i + 1}. {NameOf(work.Masts[i])}{Mark(work.Masts[i])}", GUI.skin.button))
                    mastName = work.Masts[i].Name;
            if (GUILayout.Button("Add a mast..."))
            {
                templates = templates ?? MastTemplate.All();
                group = group ?? OwnGroup();
                addingMast = true;
                listScroll = Vector2.zero;
            }
            MastSpec mast = work.Masts.FirstOrDefault(m => m.Name == mastName);
            if (mast != null)
                MastFields(mast);
            else
                GUILayout.Label(work.Masts.Count > 0 ? "Pick a mast here, or drag it by its number on the ship." : "She has no masts.", wrapped);

            GUILayout.Space(8f);
            if (ShroudEdits.Required())
            {
                bool fit = GUILayout.Toggle(Session.FitShrouds, " Fit shrouds for me where a mast needs them");
                if (fit && !Session.FitShrouds)
                    Session.Touch();
                Session.FitShrouds = fit;
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Strip her bare")) Strip();
            if (GUILayout.Button("Back to stock masts"))
            {
                yardErrors.Clear(); // they speak of parts that are gone
                Session.GiveBackStock();
            }
            GUILayout.EndHorizontal();
        }

        private void MastFields(MastSpec mast)
        {
            GUILayout.Space(6f);
            NameField(mast);
            Vector3 foot = mast.Foot, lean = Signed(mast.Lean);
            if (Number("Fore and aft", ref foot.z, Session.Stern, Session.Bow, 0.05f, "m"))
                Session.Move(mast, foot.x, foot.z);
            if (Number("Sideways", ref foot.x, -Session.Beam, Session.Beam, 0.05f, "m"))
                Session.Move(mast, foot.x, foot.z);
            if (Number("Foot height", ref foot.y, -2f, 8f, 0.05f, "m"))
                Session.Place(mast, foot, mast.Lean, mast.Turn, mast.Scale);
            float back = -lean.x, right = -lean.z, size = mast.Scale * 100f, turn = mast.Turn;
            if (Number("Rake aft", ref back, -LayoutEdits.MostLean, LayoutEdits.MostLean, 1f, "°"))
                Session.Place(mast, mast.Foot, new Vector3(-back, lean.y, lean.z), mast.Turn, mast.Scale);
            if (Number("Lean to starboard", ref right, -LayoutEdits.MostLean, LayoutEdits.MostLean, 1f, "°"))
                Session.Place(mast, mast.Foot, new Vector3(lean.x, lean.y, -right), mast.Turn, mast.Scale);
            if (Number("Turn", ref turn, -180f, 180f, 5f, "°"))
                Session.Place(mast, mast.Foot, mast.Lean, turn, mast.Scale);
            if (Number("Size", ref size, LayoutEdits.SmallestMast * 100f, LayoutEdits.LargestMast * 100f, 5f, "%"))
                Session.Place(mast, mast.Foot, mast.Lean, mast.Turn, size / 100f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Centreline")) Session.Move(mast, 0f, mast.Foot.z);
            if (GUILayout.Button("Upright")) Session.Place(mast, mast.Foot, Vector3.zero, mast.Turn, mast.Scale);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Snap to top deck")) StandAt(mast, WinchPlacer.TopDeck(Session.Hull, mast.Foot));
            if (GUILayout.Button("Snap to hull")) StandAt(mast, WinchPlacer.Bottom(Session.Hull, mast.Foot));
            GUILayout.EndHorizontal();
            List<MastSpec> others = Session.Work.Masts.Where(m => m != mast && Session.Catalog.Mast(m.Template) != null).ToList();
            if (others.Count > 0 && Session.Catalog.Mast(mast.Template) != null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Stand on top of", GUILayout.Width(110f));
                foreach (MastSpec other in others)
                    if (GUILayout.Button((Session.Work.Masts.IndexOf(other) + 1).ToString()))
                    {
                        LayoutEdits.Stack(Session.Work, mast, other, Session.Catalog);
                        Session.Touch();
                    }
                GUILayout.EndHorizontal();
            }
            foreach (MastTemplate top in Session.TopmastsFor(mast))
                if (GUILayout.Button($"Add {top.Name} on top, {top.Length:0} m{(top.Expansion ? MastTemplate.ExpansionMark : "")}"))
                {
                    Session.AddOnTop(mast, top);
                    Session.Touch();
                }
            Shrouds(mast);
            FifeRail(mast);
            Nest(mast);
            if (GUILayout.Button("Take this mast off" + (mast.Sails.Count > 0 ? ", with its sails" : "")))
            {
                LayoutEdits.Remove(Session.Work, mast);
                Session.Touch();
            }
        }

        /// <summary>The mouse is on something in the page that isn't scrolled out of it.</summary>
        private bool OnPage(Rect place)
        {
            Vector2 mouse = Event.current.mousePosition;
            return place.Contains(mouse) && mouse.y >= scroll.y && mouse.y < scroll.y + page.height;
        }

        private bool shroudFields;

        private void StandAt(MastSpec mast, float? height)
        {
            if (height != null)
                Session.Place(mast, new Vector3(mast.Foot.x, height.Value, mast.Foot.z), mast.Lean, mast.Turn, mast.Scale);
        }

        private void Shrouds(MastSpec mast)
        {
            GUILayout.Space(6f);
            if (mast.KeepFittings)
            {
                GUILayout.Label("It has the shrouds her builders gave it.", wrapped);
                if (GUILayout.Button("Take off its shrouds"))
                {
                    mast.Nest = NestSpec.On(mast, Session.Work, Session.Catalog);
                    if (Session.Catalog.Mast(mast.Template) is MastInfo of)
                        mast.Rail = RailSpec.On(mast, of);
                    mast.KeepFittings = false;
                    Session.Touch();
                }
                return;
            }
            ShroudSpec shrouds = mast.Shrouds;
            if (shrouds == null)
            {
                bool taken = GUILayout.Button("Fit shrouds");
                if (Event.current.type == EventType.Repaint && OnPage(GUILayoutUtility.GetLastRect()))
                    shroudsPointedAt = mast.Name;
                if (taken)
                {
                    mast.Shrouds = ShroudEdits.For(Session.Work, mast, Session.Catalog, Session.Hull) ?? new ShroudSpec();
                    Session.Touch();
                }
                return;
            }
            if (GUILayout.Toggle(shroudFields, $"Shrouds: {shrouds.Ropes} on each side{(shrouds.Ratlines ? ", with rungs" : "")}...", GUI.skin.button) != shroudFields)
                shroudFields = !shroudFields;
            if (!shroudFields)
                return;
            float ropes = shrouds.Ropes;
            if (Number("On each side", ref ropes, 1f, ShroudEdits.MostRopes, 1f, ""))
            {
                shrouds.Ropes = Mathf.RoundToInt(ropes);
                Session.Touch();
            }
            if (Number("Below the head", ref shrouds.Down, 0f, Session.Catalog.Mast(mast.Template) is MastInfo stock ? stock.Length * mast.Scale * 0.6f : 5f, 0.05f, "m")
                | Number("Aft of the mast", ref shrouds.Aft, -ShroudEdits.FurthestFore, ShroudEdits.FurthestAft, 0.05f, "m") | Number("Apart", ref shrouds.Apart, 0.2f, 2f, 0.05f, "m")
                | Number("Out from the rail", ref shrouds.Out, -ShroudEdits.FurthestIn, ShroudEdits.FurthestBeyond, 0.05f, "m")
                | Number("Up from the rail", ref shrouds.Up, -ShroudEdits.Lowest, ShroudEdits.MostUp, 0.05f, "m"))
                Session.Touch();
            if (GUILayout.Toggle(tying == mast.Name, tying == mast.Name ? "Click on the ship where the foremost goes..." : "Click where they go on the ship...", GUI.skin.button) != (tying == mast.Name))
            {
                if (tying == null)
                    tying = mast.Name;
                else
                    StopTying();
            }
            if (GUILayout.Button("Place them for me") && ShroudEdits.For(Session.Work, mast, Session.Catalog, Session.Hull) is ShroudSpec usual)
            {
                shrouds.Down = usual.Down;
                shrouds.Aft = usual.Aft;
                shrouds.Apart = usual.Apart;
                shrouds.Out = shrouds.Up = 0f;
                Session.Touch();
            }
            bool climbed = GUILayout.Toggle(shrouds.Ratlines, " With rungs to climb (sails can't swing through)");
            if (climbed != shrouds.Ratlines)
            {
                shrouds.Ratlines = climbed;
                Session.Touch();
            }
            if (GUILayout.Button("Take off its shrouds"))
            {
                mast.Shrouds = null;
                Session.FitShrouds = false; // or they would be back at once
                Session.Touch();
            }
        }

        /// <summary>For masts whose own ship has a fife rail at their foot.</summary>
        private void FifeRail(MastSpec mast)
        {
            if (!(Session.Catalog.Mast(mast.Template) is MastInfo stock) || stock.Rail == null)
                return;
            RailSpec rail = RailSpec.On(mast, stock);
            bool has = GUILayout.Toggle(rail != null, " Fife rail");
            if (has != (rail != null))
            {
                Session.SetRail(mast, !has ? null : mast.KeepFittings ? RailSpec.AsBuilt(mast, stock.Rail)
                    : RailSpec.For(mast, stock.Rail, WinchPlacer.TopDeck(Session.Hull, mast.Foot) ?? mast.Foot.y));
                return;
            }
            if (!has)
                return;
            float up = rail.Up, far = rail.Out;
            if (Number("Rail's height", ref up, 0.1f, stock.Length * mast.Scale, 0.05f, "m") | Number("Out from centre", ref far, 0.05f, 2f, 0.02f, "m"))
                Session.SetRail(mast, new RailSpec { Up = up, Out = far });
        }

        private bool nestFields;

        private void Nest(MastSpec mast)
        {
            NestSpec nest = mast.Nest;
            if (!(Session.Catalog.Mast(mast.Template) is MastInfo stock))
                return;
            if (nest == null && NestSpec.On(mast, Session.Work, Session.Catalog) != null)
                return; // the yard's own, for which there is the yard's own menu
            if (nest == null)
            {
                if (!GUILayout.Button("Add a crow's nest"))
                    return;
                mast.Nest = NestSpec.For(mast, stock);
                if (!mast.KeepFittings && mast.Shrouds == null)
                    mast.Shrouds = ShroudEdits.For(Session.Work, mast, Session.Catalog, Session.Hull);
                if (mast.Shrouds != null)
                    mast.Shrouds.Ratlines = true; // or nobody gets up there
                nestFields = true;
                Session.Touch();
                return;
            }
            if (GUILayout.Toggle(nestFields, "Crow's nest...", GUI.skin.button) != nestFields)
                nestFields = !nestFields;
            if (!nestFields)
                return;
            List<NestModel> models = NestBuilder.Offered();
            if (models.Count > 1)
            {
                GUILayout.BeginHorizontal();
                foreach (NestModel model in models)
                    if (GUILayout.Toggle(nest.Kind == model.Kind, model.Name, small) && nest.Kind != model.Kind)
                    {
                        mast.Nest = NestSpec.For(mast, stock, model);
                        mast.Nest.Turn = nest.Turn;
                        Session.Touch();
                    }
                GUILayout.EndHorizontal();
                nest = mast.Nest;
            }
            float size = nest.Size * 100f;
            if (Number("Below the head", ref nest.Down, 0.5f, stock.Length * mast.Scale * LayoutRules.NestLowest, 0.1f, "m") | Number("Turn", ref nest.Turn, -180f, 180f, 15f, "°"))
                Session.Touch();
            if (Number("Size", ref size, NestSpec.Smallest * 100f, NestSpec.Largest * 100f, 5f, "%"))
            {
                nest.Size = size / 100f;
                Session.Touch();
            }
            if (GUILayout.Button("Take off its crow's nest"))
            {
                mast.Nest = null;
                Session.Touch();
            }
        }

        private string group, modGroup;

        /// <summary>That of the ship in the yard.</summary>
        private string OwnGroup()
        {
            bool modded = MastTemplate.IsModded(Session.Ship);
            string own = modded ? MastTemplate.NameOf(Session.Ship) : MastTemplate.SizeOf(Session.Ship.GetComponent<SaveableObject>().sceneIndex).ToString();
            return templates.Any(t => t.Modded == modded && t.Group == own) ? own : templates[0].Group;
        }

        private void MastMenu()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Which mast?</b>", wrapped);
            if (GUILayout.Button("Back", GUILayout.Width(56f)))
                addingMast = false;
            GUILayout.EndHorizontal();
            List<string> sizes = MastTemplate.Groups(templates, false), ships = MastTemplate.Groups(templates, true);
            bool modded = ships.Contains(group);
            GUILayout.BeginHorizontal();
            foreach (string each in sizes)
                GroupButton(each, GUI.skin.button);
            if (ships.Count > 0 && GUILayout.Toggle(modded, "Modded", GUI.skin.button) && !modded)
                Show(ships.Contains(modGroup) ? modGroup : ships[0]);
            GUILayout.EndHorizontal();
            int rows = 1 + (modded ? GroupButtons(ships) : 0);
            BeginOffers(Mathf.Max(220f, 440f - rows * 24f));
            foreach (MastTemplate template in MastTemplate.In(templates, group, false))
                OfferMast(template);
            List<MastTemplate> topmasts = MastTemplate.In(templates, group, true);
            if (topmasts.Count > 0)
                GUILayout.Label("<b>Topmasts</b>", wrapped);
            foreach (MastTemplate template in topmasts)
                OfferMast(template);
            EndOffers();
        }

        private void OfferMast(MastTemplate template)
        {
            if (!Offered(template.Label, template))
                return;
            mastName = Session.NewMast(Session.Work, template).Name;
            addingMast = false;
            Session.Touch();
        }

        private void Show(string which)
        {
            group = which;
            if (templates.Any(t => t.Modded && t.Group == which))
                modGroup = which;
            listScroll = Vector2.zero;
        }

        private void GroupButton(string each, GUIStyle style)
        {
            if (GUILayout.Toggle(group == each, each, style) && group != each)
                Show(each);
        }

        /// <summary>As many to a row as there is room for. Returns the number of rows.</summary>
        private int GroupButtons(List<string> groups)
        {
            const float room = Width - 20f;
            int rows = 1;
            float taken = 0f;
            GUILayout.BeginHorizontal();
            foreach (string each in groups)
            {
                float needs = small.CalcSize(new GUIContent(each)).x + 4f;
                if (taken > 0f && taken + needs > room)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                    rows++;
                    taken = 0f;
                }
                taken += needs;
                GroupButton(each, small);
            }
            GUILayout.EndHorizontal();
            return rows;
        }

        // ---- Stays ----

        private void Stays()
        {
            ShipLayout work = Session.Work;
            if (addingStay)
            {
                GUILayout.Label("<b>" + (start == null ? "Click where the stay begins" : "Now click where it ends") + "</b>\n\n"
                                + "On a mast, the deck, the bow or the stern. It snaps to mastheads, to other stays' ends, to where her builders "
                                + "made stays fast and to the centreline; hold Shift to go without. Empty water still turns the view.", wrapped);
                GUILayout.BeginHorizontal();
                if (start != null && GUILayout.Button("Another start"))
                    start = null;
                if (GUILayout.Button("Back"))
                    StopPicking();
                GUILayout.EndHorizontal();
                return;
            }
            for (int i = 0; i < work.Stays.Count; i++)
                if (GUILayout.Toggle(work.Stays[i].Name == stayName, $"{i + 1}. {NameOf(work.Stays[i])}{Mark(work.Stays[i])}", GUI.skin.button))
                    stayName = work.Stays[i].Name;
            if (GUILayout.Button("Add a stay..."))
                addingStay = true;
            StaySpec stay = work.Stays.FirstOrDefault(s => s.Name == stayName);
            if (stay != null)
                StayFields(stay);
            else
                GUILayout.Label(work.Stays.Count > 0 ? "Pick a stay here, or by its number on the ship." : "She has no stays.", wrapped);
        }

        private void StayFields(StaySpec stay)
        {
            GUILayout.Space(6f);
            NameField(stay);
            if (StayMath.Ends(Session.Work, stay, out Vector3 upper, out Vector3 lower))
            {
                string cant = StayMath.CantCarry(upper, lower);
                GUILayout.Label($"{(upper - lower).magnitude:0.0} m long. " + (cant == null ? "It can carry sails." : "It can't carry a sail: " + cant + "."), wrapped);
            }
            EndFields(stay, true);
            EndFields(stay, false);
            GUILayout.Space(6f);
            float thick = stay.Radius * 200f;
            if (stay.Template == null && Number("Thickness", ref thick, 2f, 12f, 1f, "cm"))
            {
                stay.Radius = thick / 200f;
                Session.Touch();
            }
            if (GUILayout.Button("Take this stay off" + (stay.Sails.Count > 0 ? ", with its sails" : "")))
            {
                LayoutEdits.Remove(Session.Work, stay);
                Session.Touch();
            }
        }

        private void EndFields(StaySpec stay, bool from)
        {
            Anchor end = from ? stay.From : stay.To, other = from ? stay.To : stay.From;
            if (!StayMath.PointOf(Session.Work, end, out Vector3 at) || !StayMath.PointOf(Session.Work, other, out Vector3 far))
                return;
            GUILayout.Space(6f);
            GUILayout.Label($"<b>{(at.y > far.y || at.y == far.y && from ? "Upper" : "Lower")} end</b>: {Where(end)}", wrapped);
            MastSpec mast = Session.Work.Masts.FirstOrDefault(m => m.Name == end.On);
            if (mast != null)
            {
                if (!(Session.Catalog.Mast(mast.Template) is MastInfo stock))
                    return;
                float up = end.At.y * mast.Scale;
                if (Number("Height on it", ref up, 0f, stock.Length * mast.Scale, 0.05f, "m"))
                    Fasten(stay, from, StayEnds.OnMast(mast, stock, up));
                if (GUILayout.Button("At the masthead"))
                    Fasten(stay, from, StayEnds.OnMast(mast, stock, stock.Length * mast.Scale - StayEnds.HeadGap));
                return;
            }
            Vector3 point = end.At;
            if (Number("Fore and aft", ref point.z, Session.Stern - 8f, Session.Bow + 8f, 0.05f, "m")
                | Number("Sideways", ref point.x, -Session.Beam - 1f, Session.Beam + 1f, 0.05f, "m")
                | Number("Height", ref point.y, -2f, 15f, 0.05f, "m"))
                Fasten(stay, from, Anchor.Hull(point));
            GUILayout.BeginHorizontal();
            SnapButton("Next one aft", -1);
            SnapButton("At the nearest fitting", 0);
            SnapButton("Next one forward", 1);
            GUILayout.EndHorizontal();

            void SnapButton(string text, int step)
            {
                Vector3? mark = StayEnds.Mark(Session.StayPoints, end.At, step);
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && mark != null && (mark.Value - end.At).magnitude > 0.001f;
                if (GUILayout.Button(text))
                    Fasten(stay, from, Anchor.Hull(mark.Value));
                GUI.enabled = enabled;
            }

            if (Mathf.Abs(point.x) > 0.001f && GUILayout.Button("Centreline"))
                Fasten(stay, from, Anchor.Hull(new Vector3(0f, point.y, point.z)));
        }

        private void Fasten(StaySpec stay, bool from, Anchor end)
        {
            if (from)
                stay.From = end;
            else
                stay.To = end;
            Session.Touch();
        }

        private string Where(Anchor end)
        {
            MastSpec mast = Session.Work.Masts.FirstOrDefault(m => m.Name == end.On);
            return mast == null ? "on the hull" : $"mast {Session.Work.Masts.IndexOf(mast) + 1}, {end.At.y * mast.Scale:0.0} m up";
        }

        // ---- Sails ----

        private void Sails()
        {
            ShipLayout work = Session.Work;
            List<SparSpec> spars = work.Spars().ToList();
            SparSpec spar = spars.FirstOrDefault(s => s.Name == sparName);
            foreach (SparSpec each in spars)
                if (GUILayout.Toggle(each == spar, $"{NameOf(each)}{Mark(each)}: {(each.Sails.Count == 0 ? "bare" : each.Sails.Count == 1 ? "1 sail" : each.Sails.Count + " sails")}", GUI.skin.button)
                    && each != spar)
                {
                    sparName = each.Name;
                    spar = each;
                    sailIndex = each.Sails.Count - 1;
                    addingSail = false;
                }
            if (spar == null)
            {
                GUILayout.Label("Pick a mast, stay or bowsprit.", wrapped);
                return;
            }
            GUILayout.Space(6f);
            if (addingSail)
            {
                SailMenu(spar);
                return;
            }
            for (int i = spar.Sails.Count - 1; i >= 0; i--) // as they hang
                if (GUILayout.Toggle(i == sailIndex, SailName(spar.Sails[i]), GUI.skin.button))
                    sailIndex = i;
            string cant = spar is StaySpec stay && StayMath.Ends(work, stay, out Vector3 upper, out Vector3 lower) ? StayMath.CantCarry(upper, lower) : null;
            if (cant != null)
                GUILayout.Label("It can't carry a sail: " + cant + ".", wrapped);
            else if (GUILayout.Button("Add a sail..."))
            {
                addingSail = true;
                listScroll = Vector2.zero;
            }
            if (sailIndex >= 0 && sailIndex < spar.Sails.Count)
                SailFields(spar, spar.Sails[sailIndex]);
            int missing = Needs().Count(n => !n.Met);
            if (missing > 0)
                GUILayout.Label((missing == 1 ? "One line has" : missing + " lines have") + " no winch yet: see Winches.", bad);

        }

        // ---- Winches ----

        /// <summary>All lines that need a winch, as the page lists them.</summary>
        private IEnumerable<Need> Needs() => WinchNeeds.ByMast(Session.Work, Session.Catalog).SelectMany(m => m.Value);

        private Need Chosen() => Needs().FirstOrDefault(IsChosen);

        private bool IsChosen(Need need) => need.Spar.Name == lineSpar && need.Line == line && need.Spar.Sails.IndexOf(need.Sail) == lineSail;

        private bool IsChosen(Grip grip) => grip.Pulley == onPulley && IsChosen(grip.Need);

        /// <summary>A click on a line or its winch. While swapping it is the other one.</summary>
        private void PickLine(Need need, bool pulley = false)
        {
            onPulley = pulley;
            Need old = Chosen();
            if (swapping && old != null && old.Met && need.Met && !IsChosen(need))
            {
                WinchSpots.Swap(old, need, Session.Catalog);
                Session.Touch();
            }
            swapping = false;
            lineSpar = need.Spar.Name;
            lineSail = need.Spar.Sails.IndexOf(need.Sail);
            line = need.Line;
        }

        private void Winches()
        {
            int number = 0;
            foreach (KeyValuePair<SparSpec, List<Need>> mast in WinchNeeds.ByMast(Session.Work, Session.Catalog).Where(m => m.Value.Count > 0))
            {
                GUILayout.Label($"<b>{NameOf(mast.Key)}</b>: {mast.Value.Count(n => n.Met)} of {mast.Value.Count} fitted", mast.Value.All(n => n.Met) ? wrapped : bad);
                foreach (Need need in mast.Value)
                {
                    number++;
                    bool was = IsChosen(need);
                    if (GUILayout.Toggle(was, $"{number}. {LayoutRules.Called(need.Sail, Session.Catalog)}, {LayoutRules.NameOf(need.Line)}{(need.Met ? "" : ": none")}", GUI.skin.button) && !was)
                    {
                        PickLine(need);
                        placing = !need.Met;
                    }
                }
            }
            GUILayout.Space(6f);
            Need chosen = Chosen();
            if (onPulley && !placing && chosen?.Sail.SheetPoint == null)
                onPulley = false; // it was taken off
            if (number == 0)
                GUILayout.Label("She has no sails, so she needs no winches.", wrapped);
            else if (chosen == null)
                GUILayout.Label("Pick a line here, or drag its winch by its number on the ship.", wrapped);
            else if (onPulley && Session.TakesPulley(chosen) && (placing || chosen.Sail.SheetPoint != null))
                PulleyFields(chosen);
            else if (placing)
            {
                GUILayout.Label("<b>Click where the winch goes</b>\n\nOn a mast, its fife rail, the deck, a rail or a wall. It snaps to eight places round a mast, to the "
                                + "height of the winches there, to where her builders put such winches and to the centreline; hold Shift to go without.", wrapped);
                if (Session.CanChooseKind)
                    placeKind = KindButtons(chosen, placeKind, true);
                if (GUILayout.Button("Back"))
                    StopPlacing();
            }
            else if (!chosen.Met)
            {
                if (GUILayout.Button("Place it..."))
                    placing = true;
            }
            else
                WinchFields(chosen);

            GUILayout.Space(8f);
            Session.Pairs = GUILayout.Toggle(Session.Pairs, " Keep port and starboard sheets alike");
            Session.FitWinches = GUILayout.Toggle(Session.FitWinches, " Fit missing winches for me");
            GUILayout.BeginHorizontal();
            if (!Session.FitWinches && GUILayout.Button("Place the rest")) Session.PlaceRest();
            if (GUILayout.Button("Place them all afresh")) Session.RefitWinches();
            GUILayout.EndHorizontal();
        }

        /// <summary>What the next winches that one places are. Null: what suits the place.</summary>
        private WinchKind? placeKind;

        private WinchKind? KindButtons(Need need, WinchKind? now, bool any)
        {
            WinchKind? picked = now;
            GUILayout.BeginHorizontal();
            if (any && GUILayout.Toggle(now == null, "As it suits", GUI.skin.button) && now != null)
                picked = null;
            foreach (WinchKind kind in new[] { WinchKind.Winch, WinchKind.Loops })
                if (Session.ModelOf(need, kind) != null && GUILayout.Toggle(now == kind, WinchKinds.NameOf(kind), GUI.skin.button) && now != kind)
                    picked = kind;
            GUILayout.EndHorizontal();
            return picked;
        }

        private void WinchFields(Need need)
        {
            WinchSpec winch = need.Winch;
            GUILayout.Label("The winch is " + Where(winch) + ".", wrapped);
            WinchKind kind = Session.Catalog.KindOf(winch);
            if (Session.CanChooseKind && KindButtons(need, kind, false) is WinchKind other && other != kind)
            {
                Session.SetKind(need, other);
                return;
            }
            MastSpec mast = WinchSpots.MastUnder(Session.Work, Session.Catalog, winch), railed = RailEdits.Under(Session.Work, Session.Catalog, winch.Position);
            if (railed != null)
            {
                RailFrame rail = RailFrame.Of(railed, Session.Catalog.Mast(railed.Template));
                float along = rail.Along(winch.Position);
                if (Number("Along the rail", ref along, -rail.Most, rail.Most, 0.05f, "m"))
                    Session.Put(need, RailEdits.On(rail, Session.Catalog, winch, along, RailEdits.IsForRails(Session.Catalog, winch)));
            }
            else if (mast != null)
            {
                MastInfo stock = Session.Catalog.Mast(mast.Template);
                WinchSpots.Around(mast, winch, out float around, out float up);
                if (Number("Round the mast", ref around, -180f, 180f, 45f, "°") | Number("Height on it", ref up, 0f, stock.Length * mast.Scale, 0.05f, "m"))
                    Session.Put(need, WinchSeat.On(mast, Session.Catalog, winch, around, up, WinchSeat.Off(mast, Session.Catalog, winch), true));
            }
            else
            {
                Vector3 at = winch.Position;
                if (Number("Fore and aft", ref at.z, Session.Stern - 2f, Session.Bow + 2f, 0.05f, "m")
                    | Number("Sideways", ref at.x, -Session.Beam - 1f, Session.Beam + 1f, 0.05f, "m"))
                    Session.Put(need, winch.At(StayMath.Turned(winch.Angles, Vector3.forward).y > 0.7f
                        ? LayoutEdits.FollowDeck(Session.Hull, winch.Position, at.x, at.z) : at, winch.Angles)); // on a wall it stays level
                else if (Number("Height", ref at.y, -2f, 15f, 0.05f, "m"))
                    Session.Put(need, winch.At(at, winch.Angles));
            }
            OffField(need, winch, mast);
            Vector3 angles = Signed(winch.Angles);
            if (Number("Turn", ref angles.z, -180f, 180f, 45f, "°"))
                Session.Put(need, winch.At(winch.Position, angles));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Place it anew..."))
                placing = true;
            bool paired = Session.Pairs && (need.Line == WinchSpec.List.Port || need.Line == WinchSpec.List.Starboard);
            if (!paired && Mathf.Abs(winch.Position.x) > 0.05f && GUILayout.Button("To the other side"))
                Session.Put(need, winch.Mirror());
            GUILayout.EndHorizontal();
            if (GUILayout.Toggle(swapping, swapping ? "Pick the other line, or its winch" : "Swap with another line...", GUI.skin.button) != swapping)
                swapping = !swapping;
            if (!Session.FitWinches && GUILayout.Button("Take this winch off"))
            {
                need.Sail.SetWinch(need.Line, null);
                Session.Touch();
            }
            PulleyLine(need);
        }

        /// <summary>To close the last bit of air behind a winch, or to bring it out. 0 is where a click puts it.</summary>
        private void OffField(Need need, WinchSpec winch, MastSpec mast)
        {
            const float most = 10f; // centimetres
            if (!(Session.OffOf(winch) is float off))
                return;
            float now = off * 100f;
            if (!Number(mast != null ? "Off the mast" : "Off the surface", ref now, -most, most, 0.5f, "cm"))
                return;
            if (mast != null)
            {
                WinchSpots.Around(mast, winch, out float around, out float up);
                WinchSpec moved = WinchSeat.On(mast, Session.Catalog, winch, around, up, now / 100f);
                Session.Put(need, winch.At(moved.Position, winch.Angles));
            }
            else
                Session.Put(need, winch.At(winch.Position + StayMath.Turned(winch.Angles, Vector3.forward) * (now / 100f - off), winch.Angles));
        }

        /// <summary>On the winch of a sheet that can go through a pulley.</summary>
        private void PulleyLine(Need need)
        {
            if (!Session.TakesPulley(need))
                return;
            GUILayout.Space(6f);
            bool has = need.Sail.SheetPoint != null;
            GUILayout.Label(has ? "Its sheet goes through a pulley." : "Its sheet runs straight from the sail to the winch.", wrapped);
            if (!GUILayout.Button(has ? "Its pulley..." : "Put in a pulley..."))
                return;
            swapping = false;
            onPulley = true;
            placing = !has;
        }

        private void PulleyFields(Need need)
        {
            PointSpec pulley = need.Sail.SheetPoint;
            if (placing)
            {
                GUILayout.Label("<b>Click where the pulley goes</b>\n\nOn the deck, a rail, a wall or a mast. It snaps to the centreline and lies straight; "
                                + "hold Shift to go without.", wrapped);
                if (GUILayout.Button("Back"))
                {
                    StopPlacing();
                    onPulley = pulley != null;
                }
                return;
            }
            WinchSpec flat = PulleySpots.AsWinch(pulley);
            GUILayout.Label("The pulley is " + Where(flat) + ". It only leads the rope: the sail works the same wherever it is.", wrapped);
            Vector3 at = pulley.At;
            if (Number("Fore and aft", ref at.z, Session.Stern - 2f, Session.Bow + 2f, 0.05f, "m")
                | Number("Sideways", ref at.x, -Session.Beam - 1f, Session.Beam + 1f, 0.05f, "m"))
                Put(StayMath.Turned(flat.Angles, Vector3.forward).y > 0.7f ? LayoutEdits.FollowDeck(Session.Hull, pulley.At, at.x, at.z) : at, flat.Angles);
            else if (Number("Height", ref at.y, -2f, 15f, 0.05f, "m"))
                Put(at, flat.Angles);
            Vector3 angles = Signed(flat.Angles);
            if (Number("Turn", ref angles.z, -180f, 180f, 45f, "°"))
                Put(pulley.At, angles);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Place it anew..."))
                placing = true;
            if (Mathf.Abs(pulley.At.x) > 0.05f && GUILayout.Button("To the other side"))
                Session.Put(need, PulleySpots.Mirror(pulley));
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Take the pulley off"))
            {
                onPulley = false;
                Session.Put(need, (PointSpec)null);
            }
            if (GUILayout.Button("Its winch..."))
                onPulley = false;

            void Put(Vector3 place, Vector3 facing) => Session.Put(need, new PointSpec(place) { Angles = facing, Placed = true });
        }

        private string Where(WinchSpec winch)
        {
            if (RailEdits.Under(Session.Work, Session.Catalog, winch.Position) is MastSpec railed)
                return $"on the fife rail of mast {Session.Work.Masts.IndexOf(railed) + 1}";
            MastSpec mast = WinchSpots.MastUnder(Session.Work, Session.Catalog, winch);
            if (mast == null)
                return StayMath.Turned(winch.Angles, Vector3.forward).y > 0.7f ? "on deck" : "on the side of something";
            WinchSpots.Around(mast, winch, out _, out float up);
            return $"on mast {Session.Work.Masts.IndexOf(mast) + 1}, {up:0.0} m up";
        }

        private void SailFields(SparSpec spar, SailSpec sail)
        {
            GUILayout.Space(6f);
            NameField(spar, sail);
            LayoutEdits.HeightRange(Session.Work, spar, sail, Session.Catalog, out float least, out float most);
            float height = sail.Height, size = sail.ScaleY * 100f, width = sail.ScaleZ * 100f;
            if (Number("Height", ref height, least, most, 0.05f, "m"))
            {
                LayoutEdits.Hang(sail, height);
                Session.Touch();
            }
            bool square = Session.Catalog.Sail(sail.Prefab)?.Square == true;
            if (Number(square ? "Length" : "Size", ref size, LayoutEdits.SmallestSail * 100f, LayoutEdits.LargestSail * 100f, 5f, "%"))
                Resize(size / 100f, square ? sail.ScaleZ : size / 100f);
            if (square && Number("Width", ref width, LayoutEdits.SmallestSail * 100f, LayoutEdits.LargestSail * 100f, 5f, "%"))
                Resize(sail.ScaleY, width / 100f);

            GUILayout.BeginHorizontal();
            foreach (int color in Session.Yard.availableSailColors)
            {
                GUI.backgroundColor = PrefabsDirectory.instance.sailColors[color];
                if (GUILayout.Button(color == sail.Color ? "X" : " ", handle, GUILayout.Width(28f), GUILayout.Height(24f)))
                {
                    sail.Color = color;
                    Session.Touch();
                }
            }
            GUI.backgroundColor = Color.white;
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Take this sail off"))
            {
                spar.Sails.Remove(sail);
                sailIndex = -1;
                Session.Touch();
            }

            void Resize(float y, float z)
            {
                LayoutEdits.Resize(Session.Work, spar, sail, y, z, Session.Catalog);
                Session.Touch();
            }
        }

        private void SailMenu(SparSpec spar)
        {
            bool stay = spar is StaySpec;
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Which sail?</b>", wrapped);
            if (GUILayout.Button("Back", GUILayout.Width(56f)))
                addingSail = false;
            GUILayout.EndHorizontal();
            List<Sail> sails = Session.Yard.sailPrefabs.Select(p => p.GetComponent<Sail>()).Where(s => !s.obsolete
                && (spar is SpritSpec ? s.category == SailCategory.square : s.category == SailCategory.staysail == stay)).ToList();
            List<SailCategory> kinds = sails.Select(s => s.category).Distinct().OrderBy(c => c).ToList();
            if (!kinds.Contains(category) && kinds.Count > 0)
                category = kinds[0];
            if (kinds.Count > 1)
            {
                GUILayout.BeginHorizontal();
                foreach (SailCategory kind in kinds)
                    if (GUILayout.Toggle(category == kind, kind.ToString(), GUI.skin.button))
                        category = kind;
                GUILayout.EndHorizontal();
            }
            BeginOffers(340f);
            foreach (Sail prefab in sails.Where(s => s.category == category))
                if (Offered(prefab.sailName, prefab.prefabIndex))
                {
                    SailSpec sail = Session.NewSail(Session.Work, spar, prefab.prefabIndex);
                    // They are listed from the lowest up once she is rebuilt.
                    sailIndex = spar.Sails.Count(s => s != sail && s.Height <= sail.Height);
                    addingSail = false;
                    Session.Touch();
                }
            EndOffers();
        }

        // ---- Deck ----

        private List<FittingInfo> fittings = new List<FittingInfo>();
        private List<string> toOrder = new List<string>();
        private string fittingKey;
        /// <summary>The helms of other ships while they are listed, if she has one of her own. Else null.</summary>
        private List<FittingInfo> othersHelms;

        /// <summary>There is something to move, or a helm to add: a ship with a tiller may have nothing that moves.</summary>
        private bool HasDeck => fittings.Count > 0 || Session.HelmsToLend().Count > 0;

        private void Deck()
        {
            GUILayout.Label("Her helms and pumps. Drag them by their numbers, or pick one here.", wrapped);
            foreach (FittingInfo each in fittings)
                if (GUILayout.Toggle(each.Key == fittingKey, $"{fittings.IndexOf(each) + 1}. {each.Name}{(each.Added || FittingEdits.SpecOf(Session.Work, each) == null ? "" : ", moved")}{Mark(each)}", GUI.skin.button))
                    fittingKey = each.Key;
            if (toOrder.Count > 0)
                GUILayout.Label($"She can also have: {string.Join(", ", toOrder.ToArray()).ToLower()}. Order that on the yard's own page of parts, then place it here.", wrapped);
            List<FittingInfo> own = fittings.Where(f => !f.Pump && !f.Added && f.Wheel != null).ToList();
            if (own.Count == 0 && Session.HelmsToLend().Count > 0)
                GUILayout.Label("She has no wheel of her own to copy, but can have one like another ship's. A tiller stays until you hide it, and both turn the rudder.", wrapped);
            List<FittingInfo> models = own.ToList();
            if (own.Count == 0)
                models = Session.HelmsToLend();
            else if (othersHelms != null)
                models.AddRange(othersHelms);
            if (models.Any(m => m.Gear > 0f))
                GUILayout.Label("7:1 means that the wheel turns 7° for each degree of rudder. The more it has to turn, the finer and slower she steers.", wrapped);
            foreach (FittingInfo model in models)
                if (GUILayout.Button((model.From != 0 ? $"Add a helm like the {model.FromName}'s{(model.FromWhich > 0 ? ", no. " + model.FromWhich : "")}" : own.Count == 1 ? "Add a helm like her own" : "Add a helm like: " + model.Name.ToLower() + Mark(model))
                    + (model.Gear > 0f ? $" ({model.Gearing})" : "")))
                {
                    fittingKey = Session.AddHelm(model).Name;
                    fittings = Session.Fittings();
                    othersHelms = null; // what comes next is its place
                    return;
                }
            if (own.Count > 0 && Session.HelmsToLend().Count > 0)
                if (GUILayout.Button(othersHelms != null ? "Fewer helms" : "Add a helm like another ship's..."))
                    othersHelms = othersHelms != null ? null : Session.HelmsOfOthers();
            if (Session.Work.Helms.Count > 0 && Session.HasTiller)
            {
                bool off = GUILayout.Toggle(Session.Work.NoTiller, " Hide her tiller (or other old helm)");
                if (off != Session.Work.NoTiller)
                {
                    Session.Work.NoTiller = off;
                    Session.Touch();
                }
            }
            FittingInfo fitting = fittings.FirstOrDefault(f => f.Key == fittingKey);
            if (fitting == null)
                return;
            GUILayout.Space(6f);
            Vector3 at = FittingEdits.At(Session.Work, fitting);
            float turn = FittingEdits.Turn(Session.Work, fitting);
            if (fitting.Racks)
                GUILayout.Label("They move as one. Take cargo off them first: it stays where it is.", wrapped);
            if (Number("Fore and aft", ref at.z, Session.Stern, Session.Bow, 0.05f, "m") | Number("Sideways", ref at.x, -Session.Beam, Session.Beam, 0.05f, "m"))
                Session.Move(fitting, at.x, at.z);
            if (Number("Height", ref at.y, -2f, 10f, 0.05f, "m"))
                Session.Place(fitting, at, turn);
            if (Number("Turn", ref turn, -180f, 180f, 15f, "°"))
                Session.Place(fitting, at, turn);
            if (FittingEdits.SpecOf(Session.Work, fitting) is HelmSpec helm)
            {
                HelmFields(fitting, helm);
                return;
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Centreline"))
                Session.Move(fitting, 0f, at.z);
            if (fitting.Cover)
            {
                if (GUILayout.Button("At its old height"))
                    Session.Place(fitting, new Vector3(at.x, fitting.Home.y, at.z), turn);
            }
            else if (GUILayout.Button("On deck"))
                Session.Move(fitting, at.x, at.z);
            GUI.enabled = FittingEdits.SpecOf(Session.Work, fitting) != null;
            if (GUILayout.Button("Put it back"))
                Session.Place(fitting, fitting.Home, 0f);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        private void HelmFields(FittingInfo fitting, HelmSpec helm)
        {
            if (Session.ModelOf(helm) is FittingInfo model && model.Gear > 0f)
                GUILayout.Label($"This helm's gearing is {model.Gearing}, at any size.", wrapped);
            float back = -helm.Lean.x, right = -helm.Lean.z, size = helm.Scale * 100f;
            if (Number("Tilt aft", ref back, -HelmEdits.MostLean, HelmEdits.MostLean, 5f, "°") | Number("Tilt to starboard", ref right, -HelmEdits.MostLean, HelmEdits.MostLean, 5f, "°"))
            {
                helm.Lean = new Vector3(-back, 0f, -right);
                Session.Touch();
            }
            if (Number("Size", ref size, HelmEdits.Smallest * 100f, HelmEdits.Largest * 100f, 5f, "%"))
            {
                helm.Scale = size / 100f;
                Session.Touch();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Centreline"))
                Session.Move(fitting, 0f, helm.At.z);
            if (GUILayout.Button("Upright"))
            {
                helm.Lean = Vector3.zero;
                Session.Touch();
            }
            if (GUILayout.Button("On deck") && FittingEdits.OnDeck(Session.Hull, helm.At, helm.At.x, helm.At.z) is Vector3 deck)
                Session.Place(fitting, deck, helm.Turn);
            GUILayout.EndHorizontal();
            if (GUILayout.Button("Take it off"))
            {
                Session.TakeOff(helm);
                fittings = Session.Fittings();
            }
        }

        // ---- Foot of the window ----

        private void Footer()
        {
            GUILayout.Space(4f);
            List<Problem> errors = Errors();
            foreach (Problem error in errors.Take(ErrorsShown))
                Line(error, Text(error), badLine);
            if (errors.Count > ErrorsShown)
                GUILayout.Label($"and {errors.Count - ErrorsShown} more", bad);
            foreach (Problem advice in Notes())
                Line(advice, "Note: " + Text(advice), noteLine);
            GUILayout.Label(errors.Count == 0 ? "Her rig is sound. The yard's Confirm keeps it." : "Confirm waits until these are settled.",
                errors.Count == 0 ? good : wrapped);
        }

        /// <summary>A click on a problem goes there. One with a simple cure has a button for that beside it.</summary>
        private void Line(Problem problem, string text, GUIStyle style)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(text, style))
                GoTo(problem);
            if (fixes.TryGetValue(problem, out Fix fix) && fix != null && GUILayout.Button(fix.Label, small, GUILayout.ExpandWidth(false)))
                Session.Apply(fix.Layout);
            GUILayout.EndHorizontal();
        }

        private string Text(Problem problem) => (problem.Spar != null ? NameOf(problem.Spar) + ": " : "") + problem.Text
            + (problem.Other != null ? " " + NameOf(problem.Other) : "");

        // ---- Small things ----

        /// <summary>For buttons: what Shipyard Expansion put on the game's own ships.</summary>
        private static string Mark(SparSpec spar) => spar.Template?.Find() is Mast template && template && !template.GetComponent<BuiltMast>()
            && !MastTemplate.IsModded(template.GetComponentsInParent<BoatRefs>(true)[0]) && MastTemplate.IsExpansion(template) ? MastTemplate.ExpansionMark : "";

        private static string Mark(FittingInfo fitting) => fitting.Key.StartsWith("SE_") ? MastTemplate.ExpansionMark : "";

        /// <summary>What it says in the field for a new name, and for which part, with the name it had then.</summary>
        private string newName = "", naming;

        /// <summary>A field to name a part. It keeps what it is made from in sight.</summary>
        private void NameField(SparSpec spar, SailSpec sail = null)
        {
            string label = sail != null ? sail.Label : spar.Label, own = sail != null ? Session.Catalog.Sail(sail.Prefab)?.Name ?? "sail" : StockNameOf(spar);
            string key = spar.Name + "/" + (sail == null ? -1 : spar.Sails.IndexOf(sail)) + "/" + label;
            if (naming != key)
            {
                naming = key;
                newName = label ?? "";
            }
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == NameControl;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Name", GUILayout.Width(44f));
            GUI.SetNextControlName(NameControl);
            newName = GUILayout.TextField(newName, ShipLayout.LongestLabel);
            string clean = ShipLayout.CleanLabel(newName);
            bool was = GUI.enabled;
            GUI.enabled = was && clean != label;
            if (GUILayout.Button(clean == null && label != null ? "Take off" : "Rename", GUILayout.Width(80f)) || enter && GUI.enabled)
            {
                if (enter)
                    Event.current.Use();
                GUIUtility.keyboardControl = 0;
                Session.Rename(spar, sail, clean, own);
            }
            GUI.enabled = was;
            GUILayout.EndHorizontal();
            if (label != null)
                GUILayout.Label("Original name: " + own, wrapped);
        }

        private const string NameControl = "ship builder name";

        private string NameOf(SparSpec spar) => spar.Label ?? StockNameOf(spar);

        private string StockNameOf(SparSpec spar)
        {
            Mast template = spar.Template?.Find();
            string name = template ? MastTemplate.NameOf(template) : spar.Name;
            BoatRefs from = template ? template.GetComponentsInParent<BoatRefs>(true).FirstOrDefault() : null;
            if (from && from != Session.Ship)
                name += ", " + MastTemplate.NameOf(from);
            List<SparSpec> same = Session.Work.Spars().Where(s => s.Template != null && spar.Template != null
                && s.Template.Ship == spar.Template.Ship && s.Template.Slot == spar.Template.Slot && s.Template.Name == spar.Template.Name).ToList();
            int number = same.FindIndex(s => s.Name == spar.Name);
            return same.Count > 1 ? name + " (" + (number + 1) + ")" : name;
        }

        private string SailName(SailSpec sail)
        {
            return $"{LayoutRules.Called(sail, Session.Catalog)}, {sail.ScaleY * 100f:0}%, at {sail.Height:0.0} m";
        }

        private static Vector3 Signed(Vector3 angles) =>
            new Vector3(Mathf.DeltaAngle(0f, angles.x), Mathf.DeltaAngle(0f, angles.y), Mathf.DeltaAngle(0f, angles.z));

        /// <summary>A labelled slider with fine steps at its ends. True if it was changed.</summary>
        private bool Number(string label, ref float value, float min, float max, float step, string unit)
        {
            float was = value;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110f));
            if (GUILayout.Button("-", GUILayout.Width(24f)))
                value = Mathf.Round(value / step - 1f) * step;
            // A stock part may be outside of what we would allow. The slider must not pull it in by itself.
            float slid = GUILayout.HorizontalSlider(was, Mathf.Min(min, was), Mathf.Max(max, was), GUILayout.MinWidth(80f));
            if (Mathf.Abs(slid - was) > step * 0.5f)
                value = Mathf.Round(slid / step) * step;
            if (GUILayout.Button("+", GUILayout.Width(24f)))
                value = Mathf.Round(value / step + 1f) * step;
            GUILayout.Label((step < 1f ? value.ToString("0.00") : value.ToString("0")) + " " + unit, GUILayout.Width(58f));
            GUILayout.EndHorizontal();
            value = Mathf.Clamp(value, Mathf.Min(min, was), Mathf.Max(max, was));
            return !Mathf.Approximately(value, was);
        }

        private void MakeStyles()
        {
            if (dark)
                return;
            dark = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            dark.SetPixel(0, 0, new Color(0.11f, 0.1f, 0.09f, 0.94f));
            dark.Apply();
            var plate = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            plate.SetPixel(0, 0, new Color(1f, 1f, 1f, 0.9f));
            plate.Apply();
            solid = new GUIStyle { normal = { background = dark } };
            wrapped = new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true };
            heading = new GUIStyle(wrapped) { wordWrap = false };
            solidText = new GUIStyle(GUI.skin.label) { normal = { background = dark, textColor = Color.white }, padding = new RectOffset(6, 6, 3, 3) };
            bad = new GUIStyle(wrapped) { normal = { textColor = new Color(1f, 0.55f, 0.45f) } };
            good = new GUIStyle(wrapped) { normal = { textColor = new Color(0.6f, 0.95f, 0.6f) } };
            tabs = new GUIStyle(GUI.skin.button) { padding = new RectOffset(5, 5, 3, 3) };
            small = new GUIStyle(GUI.skin.button) { fontSize = 11, padding = new RectOffset(5, 5, 3, 3) };
            var lit = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            lit.SetPixel(0, 0, new Color(1f, 1f, 1f, 0.12f));
            lit.Apply();
            badLine = new GUIStyle(bad) { hover = { background = lit, textColor = new Color(1f, 0.75f, 0.65f) } };
            noteLine = new GUIStyle(wrapped) { hover = { background = lit, textColor = Color.white } };
            handle = new GUIStyle(GUI.skin.label)
                { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { background = plate, textColor = Color.black } };
        }
    }
}
