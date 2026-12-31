using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>The editor: a window beside the yard's own, and a handle on each mast.</summary>
    public class EditorWindow : MonoBehaviour
    {
        private const float Width = 372f;

        /// <summary>The mouse is on our window or handles, so the yard should leave it alone.</summary>
        public static bool HasMouse { get; private set; }

        public EditSession Session { get; private set; }
        public bool Open;

        private enum Tab { Masts, Sails }

        private Tab tab;
        private string mastName, sparName; // selected
        private int sailIndex = -1;
        private bool addingMast, addingSail;
        private SailCategory category = SailCategory.gaff;
        private List<MastTemplate> templates;
        private List<string> yardErrors = new List<string>();
        private float nextErrors;
        private int seen;
        private readonly Outlines outlines = new Outlines();
        private string dragging;
        private Vector2 scroll, listScroll;
        private Rect window, launcher;
        private GUIStyle solid, wrapped, bad, good, handle;
        private Texture2D dark;

        private float Scale => Mathf.Max(1f, Screen.height / 900f);
        private Vector2 Mouse => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale;

        private void OnDestroy() => outlines.Clear();

#if DEBUG
        internal void Resume(EditSession session) { Session = session; Open = true; tab = Tab.Sails; }
#endif

        private void Update()
        {
            Shipyard yard = GameState.currentShipyard;
            GameObject boat = yard ? yard.GetCurrentBoat() : null;
            if (!boat || !Open)
                outlines.Clear();
            if (!boat)
            {
                Session = null;
                Open = HasMouse = false;
                return;
            }
            if (Open && (Session == null || Session.Yard != yard || Session.Ship.gameObject != boat))
                Session = new EditSession(yard);
            HasMouse = dragging != null || (Open ? window : launcher).Contains(Mouse) || Open && HandleAt(Mouse) != null;
            if (!Open)
                return;
            Session.Update();
            if (!Session.Started)
            {
                outlines.Clear();
                return;
            }
            Drag();
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.Z))
                Session.Undo();
            if (Input.GetKey(KeyCode.LeftControl) && Input.GetKeyDown(KeyCode.Y))
                Session.Redo();
            if (Time.unscaledTime > nextErrors || seen != Session.Generation)
            {
                nextErrors = Time.unscaledTime + 0.5f;
                seen = Session.Generation;
                outlines.Show(Session.Ship, Session.Conflicts());
                yardErrors = Session.SailErrors(NameOf).ToList();
            }
        }

        // ---- Handles on the masts ----

        private void Drag()
        {
            if (Input.GetMouseButtonDown(0) && !window.Contains(Mouse))
            {
                dragging = HandleAt(Mouse)?.Name;
                if (dragging != null)
                {
                    mastName = dragging;
                    tab = Tab.Masts;
                    addingMast = false;
                    dragStart = Mouse;
                }
            }
            if (dragging == null)
                return;
            MastSpec mast = Session.Work.Masts.FirstOrDefault(m => m.Name == dragging);
            if (!Input.GetMouseButton(0) || mast == null)
                dragging = null;
            else if (moved || (Mouse - dragStart).magnitude > 4f) // a click only selects
            {
                moved = true;
                Session.Drag(mast, Camera.main.ScreenPointToRay(Input.mousePosition), !Input.GetKey(KeyCode.LeftShift));
            }
            if (dragging == null)
                moved = false;
        }

        private Vector2 dragStart;
        private bool moved;

        private MastSpec HandleAt(Vector2 mouse) =>
            tab != Tab.Masts || Session?.Work == null ? null : Session.Work.Masts.FirstOrDefault(m => HandleOf(m, out Rect at) && at.Contains(mouse));

        private bool HandleOf(MastSpec mast, out Rect at)
        {
            at = default(Rect);
            Camera camera = Camera.main;
            if (!camera)
                return false;
            Vector3 screen = camera.WorldToScreenPoint(Session.Ship.transform.TransformPoint(mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * 2.5f)));
            if (screen.z < 0f)
                return false;
            at = new Rect(screen.x / Scale - 14f, (Screen.height - screen.y) / Scale - 14f, 28f, 28f);
            return true;
        }

        // ---- Window ----

        private void OnGUI()
        {
            Shipyard yard = GameState.currentShipyard;
            if (!yard || !yard.GetCurrentBoat())
                return;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            GUI.depth = -10;
            MakeStyles();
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
            if (Session.Started && tab == Tab.Masts)
                for (int i = 0; i < Session.Work.Masts.Count; i++)
                    if (HandleOf(Session.Work.Masts[i], out Rect at))
                    {
                        GUI.color = Session.Work.Masts[i].Name == mastName ? Color.yellow : Color.white;
                        GUI.Label(at, (i + 1).ToString(), handle);
                        GUI.color = Color.white;
                    }
            window = new Rect(right - Width - 8f, 40f, Width, Screen.height / Scale - 80f);
            GUI.Box(window, GUIContent.none, solid);
            GUILayout.BeginArea(new Rect(window.x + 10f, window.y + 8f, window.width - 20f, window.height - 16f));
            Contents();
            GUILayout.EndArea();
        }

        private void Contents()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Ship Builder: " + MastTemplate.NameOf(Session.Ship) + "</b>", wrapped);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Hide", GUILayout.Width(56f)))
                Open = false;
            GUILayout.EndHorizontal();

            if (Session.Failure != null)
                GUILayout.Label(Session.Failure, bad);
            if (!Session.Started)
            {
                StartPage();
                return;
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Toggle(tab == Tab.Masts, "Masts", GUI.skin.button)) tab = Tab.Masts;
            if (GUILayout.Toggle(tab == Tab.Sails, "Sails", GUI.skin.button)) tab = Tab.Sails;
            GUI.enabled = Session.CanUndo;
            if (GUILayout.Button("Undo", GUILayout.Width(60f))) Session.Undo();
            GUI.enabled = Session.CanRedo;
            if (GUILayout.Button("Redo", GUILayout.Width(60f))) Session.Redo();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
            if (tab == Tab.Masts)
                Masts();
            else
                Sails();
            GUILayout.EndScrollView();
            Footer();
        }

        private void StartPage()
        {
            GUILayout.Label("Place masts, sails and winches where you like. Her present rig is copied to start from, and the yard's own menus for "
                            + "masts, stays and sails no longer count for her.\n\nThe yard's Confirm keeps what you build. Its Cancel, or leaving without "
                            + "confirming, gives her back as she came in.", wrapped);
            string obstacle = Session.Obstacle();
            if (obstacle != null)
                GUILayout.Label("Not now: " + obstacle + ".", bad);
            GUI.enabled = obstacle == null;
            if (GUILayout.Button("Start from her present rig", GUILayout.Height(30f)))
                Session.Start();
            if (GUILayout.Button("Start from a bare hull", GUILayout.Height(30f)))
            {
                Session.Start();
                if (Session.Started)
                    Strip();
            }
            GUI.enabled = true;
        }

        private void Strip()
        {
            Session.Work.Masts.Clear();
            Session.Work.Stays.Clear();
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
                if (GUILayout.Toggle(work.Masts[i].Name == mastName, $"{i + 1}. {NameOf(work.Masts[i])}", GUI.skin.button))
                    mastName = work.Masts[i].Name;
            if (GUILayout.Button("Add a mast..."))
            {
                templates = templates ?? MastTemplate.All();
                addingMast = true;
                listScroll = Vector2.zero;
            }
            MastSpec mast = work.Masts.FirstOrDefault(m => m.Name == mastName);
            if (mast != null)
                MastFields(mast);
            else
                GUILayout.Label(work.Masts.Count > 0 ? "Pick a mast here, or drag it by its number on the ship." : "She has no masts.", wrapped);

            if (work.Stays.Count > 0)
            {
                GUILayout.Space(8f);
                GUILayout.Label("<b>Stays</b> (they follow their masts; new ones come later)", wrapped);
                foreach (StaySpec stay in work.Stays.ToList())
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(NameOf(stay), wrapped);
                    if (GUILayout.Button("Take off", GUILayout.Width(76f)))
                    {
                        LayoutEdits.Remove(work, stay);
                        Session.Touch();
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.Space(8f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Strip her bare")) Strip();
            if (GUILayout.Button("Back to stock masts")) Session.GiveBackStock();
            GUILayout.EndHorizontal();
        }

        private void MastFields(MastSpec mast)
        {
            GUILayout.Space(6f);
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
            if (GUILayout.Button("On deck"))
                Session.Place(mast, new Vector3(mast.Foot.x, WinchPlacer.Deck(Session.Hull, mast.Foot + Vector3.down * 3f), mast.Foot.z), mast.Lean, mast.Turn, mast.Scale);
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
            if (mast.KeepFittings && GUILayout.Button("Take off its shrouds"))
            {
                mast.KeepFittings = false;
                Session.Touch();
            }
            if (GUILayout.Button("Take this mast off" + (mast.Sails.Count > 0 ? ", with its sails" : "")))
            {
                LayoutEdits.Remove(Session.Work, mast);
                Session.Touch();
            }
        }

        private void MastMenu()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("<b>Which mast?</b>", wrapped);
            if (GUILayout.Button("Back", GUILayout.Width(56f)))
                addingMast = false;
            GUILayout.EndHorizontal();
            listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(420f));
            string ship = null;
            foreach (MastTemplate template in templates)
            {
                if (template.Ship != ship)
                    GUILayout.Label("<b>" + (ship = template.Ship) + "</b>", wrapped);
                if (GUILayout.Button($"{template.Name}, {template.Length:0} m"))
                {
                    Vector3 foot = LayoutEdits.FreeSpot(Session.Work, Session.Hull, Session.Stern, Session.Bow);
                    MastSpec mast = LayoutEdits.AddMast(Session.Work, template.Ref, foot);
                    mast.Scale = template.Scale;
                    mastName = mast.Name;
                    addingMast = false;
                    Session.Touch();
                }
            }
            GUILayout.EndScrollView();
        }

        // ---- Sails ----

        private void Sails()
        {
            ShipLayout work = Session.Work;
            List<SparSpec> spars = work.Spars().ToList();
            SparSpec spar = spars.FirstOrDefault(s => s.Name == sparName);
            foreach (SparSpec each in spars)
                if (GUILayout.Toggle(each == spar, $"{NameOf(each)}: {(each.Sails.Count == 0 ? "bare" : each.Sails.Count == 1 ? "1 sail" : each.Sails.Count + " sails")}", GUI.skin.button)
                    && each != spar)
                {
                    sparName = each.Name;
                    spar = each;
                    sailIndex = each.Sails.Count - 1;
                    addingSail = false;
                }
            if (spar == null)
            {
                GUILayout.Label("Pick a mast or stay.", wrapped);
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
            if (GUILayout.Button("Add a sail..."))
            {
                addingSail = true;
                listScroll = Vector2.zero;
            }
            if (sailIndex >= 0 && sailIndex < spar.Sails.Count)
                SailFields(spar, spar.Sails[sailIndex]);

            GUILayout.Space(8f);
            GUILayout.Label("<b>Winches</b>", wrapped);
            foreach (KeyValuePair<MastSpec, List<Need>> mast in WinchNeeds.ByMast(work, Session.Catalog).Where(m => m.Value.Count > 0))
                GUILayout.Label($"{NameOf(mast.Key)}: {mast.Value.Count(n => n.Met)} of {mast.Value.Count} fitted", mast.Value.All(n => n.Met) ? wrapped : bad);
            Session.FitWinches = GUILayout.Toggle(Session.FitWinches, " Fit winches for me");
            GUILayout.BeginHorizontal();
            if (!Session.FitWinches && GUILayout.Button("Place the rest")) Session.PlaceRest();
            if (GUILayout.Button("Place them all afresh")) Session.RefitWinches();
            GUILayout.EndHorizontal();
        }

        private void SailFields(SparSpec spar, SailSpec sail)
        {
            GUILayout.Space(6f);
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
            List<Sail> sails = Session.Yard.sailPrefabs.Select(p => p.GetComponent<Sail>()).Where(s => !s.obsolete && s.category == SailCategory.staysail == stay).ToList();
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
            listScroll = GUILayout.BeginScrollView(listScroll, GUILayout.Height(340f));
            foreach (Sail prefab in sails.Where(s => s.category == category))
                if (GUILayout.Button(prefab.sailName))
                {
                    SailSpec sail = LayoutEdits.AddSail(Session.Work, spar, prefab.prefabIndex, Session.Yard.availableSailColors[0], Session.Catalog);
                    // They are listed from the lowest up once she is rebuilt.
                    sailIndex = spar.Sails.Count(s => s != sail && s.Height <= sail.Height);
                    addingSail = false;
                    Session.Touch();
                }
            GUILayout.EndScrollView();
        }

        // ---- Foot of the window ----

        private void Footer()
        {
            GUILayout.Space(4f);
            List<string> errors = Session.Problems.Where(p => p.Error).Select(Text).Concat(yardErrors).Distinct().ToList();
            foreach (string error in errors.Take(6))
                GUILayout.Label(error, bad);
            if (errors.Count > 6)
                GUILayout.Label($"and {errors.Count - 6} more", bad);
            foreach (Problem advice in Session.Problems.Where(p => !p.Error).Take(2))
                GUILayout.Label("Note: " + Text(advice), wrapped);
            GUILayout.Label(errors.Count == 0 ? "Her rig is sound. The yard's Confirm keeps it." : "Confirm waits until these are settled.",
                errors.Count == 0 ? good : wrapped);
        }

        private string Text(Problem problem) => (problem.Spar != null ? NameOf(problem.Spar) + ": " : "") + problem.Text;

        // ---- Small things ----

        private string NameOf(SparSpec spar)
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
            GameObject[] all = PrefabsDirectory.instance.sails;
            string name = sail.Prefab >= 0 && sail.Prefab < all.Length && all[sail.Prefab] ? all[sail.Prefab].GetComponent<Sail>().sailName : "sail " + sail.Prefab;
            return $"{name}, {sail.ScaleY * 100f:0}%, at {sail.Height:0.0} m";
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
            bad = new GUIStyle(wrapped) { normal = { textColor = new Color(1f, 0.55f, 0.45f) } };
            good = new GUIStyle(wrapped) { normal = { textColor = new Color(0.6f, 0.95f, 0.6f) } };
            handle = new GUIStyle(GUI.skin.label)
                { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { background = plate, textColor = Color.black } };
        }
    }
}
