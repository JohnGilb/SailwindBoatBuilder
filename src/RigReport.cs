using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BlackBoxReports;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Our part of a problem report, in mods/com.zorkinian.shipbuilder/. Black Box writes the report; without it nothing here
    /// does anything.
    ///  - layouts.json: the layout of every ship with a rig of ours, as it would be saved, to build her again from;
    ///  - layout-in-editor.json: what is being worked on in a shipyard, if anything. It may be ahead of the ship;
    ///  - rigs.txt: the same ships and that work to read, with what is wrong with them;
    ///  - activity.txt: what happened in the editor.
    /// All but the hull checks in rigs.txt are also in the record of each session.
    /// </summary>
    public class RigReport : MonoBehaviour
    {
        private static BlackBoxClient.Buffer activity;
        private static BlackBoxClient.Mod box;

        private EditorWindow window;
        private int reportFrame = -1;

        // What was last noted.
        private EditSession session;
        private bool open, started;
        private int generation;
        private List<Problem> problems;
        private string failure, noted;

        /// <summary>Once at start, and again by a hot-reloaded copy, whose files then replace the old ones.</summary>
        public static void Install(GameObject on, ConfigFile config)
        {
            var report = on.AddComponent<RigReport>();
            box = BlackBoxClient.Register(Plugin.Id);
            activity = box.Buffer("activity.txt", 0.5, timestamps: true);
            box.IncludeConfig(config);
            box.OnReport(report.Begin);
            box.AddSummary(report.Headline);
            box.AddFile("layouts.json", Layouts, inSessions: true);
            box.AddFile("layout-in-editor.json", () => report.Session?.Work?.ToJson(), inSessions: true);
            box.AddFile("rigs.txt", report.Rigs, inSessions: true);
        }

        /// <summary>Opens Black Box's window. Null if it did, otherwise what to tell the player.</summary>
        public static string OpenWindow()
        {
            if (box == null || !box.Installed)
                return "Reports are made by the mod Black Box, which isn't installed: github.com/JohnGilb/SailwindBlackBox";
            return box.OpenWindow() ? null : "Black Box couldn't open its window. Try its key, Ctrl+F12 unless you changed it.";
        }

        /// <summary>A line in activity.txt.</summary>
        public static void Note(string text) => activity?.Write(text);

        /// <summary>The game may be quitting, and the window gone.</summary>
        private EditSession Session
        {
            get
            {
                if (!window && this)
                    window = GetComponent<EditorWindow>();
                return window ? window.Session : null;
            }
        }

        private void Begin(string note)
        {
            reportFrame = Time.frameCount;
            Note("reported" + (string.IsNullOrEmpty(note) ? "" : ": " + note));
        }

        // ---- What happens in the editor ----

        private void LateUpdate()
        {
            try
            {
                Watch();
            }
            catch (Exception e)
            {
                enabled = false; // or it would fail again in every frame
                Note("stopped watching the editor: " + e);
            }
        }

        private void Watch()
        {
            EditSession now = Session;
            if (now != session)
            {
                Note(now != null ? "in the yard with " + NameOf(now.Ship) : "left the yard");
                session = now;
                open = started = false;
                generation = now?.Generation ?? 0;
                problems = now?.Problems;
                failure = noted = null;
            }
            if (now == null)
                return;
            if (window.Open != open)
                Note((open = window.Open) ? "editor opened" : "editor closed");
            if (!ReferenceEquals(now.Failure, failure) && now.Failure != null) // the same again is a new text
                Note("FAILED. " + now.Failure);
            failure = now.Failure;
            if (now.Started == started && now.Generation == generation && ReferenceEquals(now.Problems, problems))
                return;
            started = now.Started;
            generation = now.Generation;
            problems = now.Problems;
            string state = now.Work == null ? "she has her stock rig" : "rig now: " + Count(now.Work)
                + (problems.Count > 0 ? "; " + string.Join("; ", problems.Select(p => p.ToString()).ToArray()) : "");
            if (state != noted) // a sail's swing being measured, say, changes nothing here
                Note(noted = state);
        }

        // ---- The files ----

        private static Rig[] All() => Resources.FindObjectsOfTypeAll<Rig>();

        private static string Layouts()
        {
            string[] ships = All().Select(rig =>
            {
                string layout = null, error = null;
                try
                {
                    layout = rig.Snapshot();
                }
                catch (Exception e)
                {
                    error = e.ToString();
                    try
                    {
                        layout = rig.Layout.ToJson(); // as it was last read or built
                    }
                    catch (Exception)
                    {
                        // The first error tells more.
                    }
                }
                return Entry(SceneIndex(rig), NameOf(rig), error, layout);
            }).ToArray();
            return ships.Length == 0 ? null : "{\"ships\":[\n" + string.Join(",\n", ships) + "\n]}\n";
        }

        /// <param name="layout">JSON, which goes in as it is.</param>
        private static string Entry(int scene, string name, string error, string layout) =>
            "{\"scene\":" + scene + ",\"name\":" + Quote(name) + (error == null ? "" : ",\"error\":" + Quote(error))
            + ",\"layout\":" + (layout ?? "null") + "}";

        private static string Quote(string text)
        {
            var quoted = new StringBuilder("\"");
            foreach (char c in text)
                if (c == '"' || c == '\\')
                    quoted.Append('\\').Append(c);
                else if (c < ' ')
                    quoted.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    quoted.Append(c);
            return quoted.Append('"').ToString();
        }

        private string Rigs()
        {
            Rig[] rigs = All();
            EditSession current = Session;
            if (rigs.Length == 0 && current == null)
                return null;
            var text = new StringBuilder();
            text.AppendLine("Masts and stays: slot, name, the stock one it copies: its sails, as prefab number and whether each")
                .AppendLine("has a winch (- if not) for its Halyard, Middle, Port and Starboard sheet. Measures are in layouts.json.").AppendLine();
            bool full = Time.frameCount == reportFrame;
            foreach (Rig rig in rigs)
            {
                text.AppendLine("== " + NameOf(rig) + " ==");
                Try(text, () => Describe(text, rig, full));
            }
            if (current != null)
            {
                text.AppendLine("== In the yard: " + NameOf(current.Ship) + " ==");
                Try(text, () => Describe(text, current));
            }
            return text.ToString();
        }

        /// <summary>One broken ship must not cost us the others.</summary>
        private static void Try(StringBuilder text, Action describe)
        {
            try
            {
                describe();
            }
            catch (Exception e)
            {
                text.AppendLine("couldn't go on: " + e);
            }
            text.AppendLine();
        }

        /// <param name="full">Check her against her hull too. It takes many raycasts, too slow for every save.</param>
        private static void Describe(StringBuilder text, Rig rig, bool full)
        {
            ShipLayout layout = ShipLayout.FromJson(rig.Snapshot());
            text.AppendLine(Count(layout) + (layout.FromStock ? ", as on her stock rig" : ""));
            text.AppendLine(layout.Outline());
            string[] missing = layout.Spars().Select(s => s.Name).Except(rig.Masts.Where(m => m).Select(m => m.name)).ToArray();
            if (missing.Length > 0)
                text.AppendLine("in the layout but not built: " + string.Join(", ", missing));
            if (layout.FromStock)
            {
                text.AppendLine("problems: not checked, as the game passed her stock rig");
                return;
            }
            BoatRefs ship = rig.GetComponent<BoatRefs>();
            // Far ships are switched off, and rays would find no hull at all.
            bool near = full && ship.gameObject.activeInHierarchy
                && Rig.WalkedCopy(ship).gameObject.activeInHierarchy;
            string limits = near ? "" : full ? " (not checked against her hull, as she is far away)" : " (not checked against her hull)";
            List(text, "problems" + limits,
                EditSession.Check(layout, new GameCatalog(), near ? new Hull(ship) : null).Select(p => p.ToString()));
        }

        private static void Describe(StringBuilder text, EditSession session)
        {
            if (session.Failure != null)
                text.AppendLine("FAILED. " + session.Failure);
            if (session.Work == null)
            {
                text.AppendLine("she has her stock rig");
                text.AppendLine("in the way of a start: " + (session.Obstacle() ?? "nothing") + ", from her present rig: " + (session.CopyObstacle() ?? "nothing"));
                return;
            }
            text.AppendLine(Count(session.Work));
            text.AppendLine(session.Work.Outline());
            List(text, "problems", session.Problems.Select(p => p.ToString()));
            List(text, "the yard's errors", session.SailErrors(spar => spar.Name).Select(p => p.Text));
        }

        private static void List(StringBuilder text, string title, IEnumerable<string> lines)
        {
            text.AppendLine(title + ":");
            bool any = false;
            foreach (string line in lines)
            {
                text.AppendLine("  " + line);
                any = true;
            }
            if (!any)
                text.AppendLine("  none");
        }

        private string Headline()
        {
            string[] ships = All().Select(rig =>
            {
                try
                {
                    return NameOf(rig) + ": " + Count(rig.Layout);
                }
                catch (Exception e)
                {
                    return NameOf(rig) + ": " + e.Message;
                }
            }).ToArray();
            string text = "rebuilt ships: " + (ships.Length == 0 ? "none" : string.Join("; ", ships));
            EditSession current = Session;
            if (current == null)
                return text;
            return text + "\neditor " + (window.Open ? "open" : "closed") + ", in the yard: " + NameOf(current.Ship)
                + (current.Started ? ", " + current.Problems.Count(p => p.Error) + " errors" : ", stock rig")
                + (current.Failure == null ? "" : "\nFAILED. " + current.Failure);
        }

        // ---- Small things, which never fail ----

        private static string Count(ShipLayout layout) =>
            $"{layout.Masts.Count} masts, {layout.Stays.Count} stays, {layout.Bowsprits.Count} bowsprits, {layout.Spars().Sum(s => s.Sails.Count)} sails";

        private static int SceneIndex(Component ship)
        {
            var saved = ship ? ship.GetComponent<SaveableObject>() : null;
            return saved ? saved.sceneIndex : -1;
        }

        private static string NameOf(Component ship)
        {
            var refs = ship ? ship.GetComponent<BoatRefs>() : null;
            if (refs && SceneIndex(ship) >= 0)
                return $"{MastTemplate.NameOf(refs)} ({SceneIndex(ship)}, {ship.name})";
            return ship ? ship.name : "a ship that is gone";
        }
    }
}
