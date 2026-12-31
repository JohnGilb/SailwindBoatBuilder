using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ShipBuilder
{
    /// <summary>
    /// Rigs kept outside the saves, to use again or to give to someone else: one file each, in a folder for each kind of ship
    /// under BepInEx/config/ShipBuilder/designs.
    /// </summary>
    public static class Designs
    {
        /// <summary>What was on the ship when an order was cancelled, or the yard left without confirming.</summary>
        public const string Unfinished = "Unfinished";

        private const int LongestName = 40;

        /// <param name="root">BepInEx's config folder.</param>
        public static string Folder(string root, int ship, string shipName) =>
            Path.Combine(Path.Combine(Path.Combine(root, "ShipBuilder"), "designs"), ship + " " + Clean(shipName));

        /// <summary>By name, but the unfinished one first.</summary>
        public static List<string> In(string folder) => !Directory.Exists(folder) ? new List<string>()
            : Directory.GetFiles(folder, "*.json").Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n == Unfinished ? 0 : 1).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>A name that can be a file's. Empty if nothing is left of it.</summary>
        public static string Clean(string name)
        {
            char[] bad = Path.GetInvalidFileNameChars();
            string clean = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim(' ', '.');
            return clean.Length > LongestName ? clean.Substring(0, LongestName).TrimEnd(' ', '.') : clean;
        }

        public static void Save(string folder, string name, string layout)
        {
            Directory.CreateDirectory(folder);
            string file = File(folder, Clean(name)), fresh = file + ".new";
            System.IO.File.WriteAllText(fresh, layout, new UTF8Encoding(false)); // so that a failure leaves the old one as it was
            if (System.IO.File.Exists(file))
                System.IO.File.Delete(file);
            System.IO.File.Move(fresh, file);
        }

        /// <summary>
        /// Ready to go on a ship: parts that are on her now under the same name keep their places in the game's list, as other mods keep
        /// what they know of a sail by those, and the others get new ones.
        /// </summary>
        public static ShipLayout Read(string folder, string name, ShipLayout now)
        {
            ShipLayout layout = ShipLayout.FromJson(System.IO.File.ReadAllText(File(folder, name)));
            layout.FromStock = false;
            foreach (SparSpec spar in layout.Spars())
                spar.Slot = now?.Spars().FirstOrDefault(s => s.Name == spar.Name && s.GetType() == spar.GetType())?.Slot ?? -1;
            return layout;
        }

        public static void Delete(string folder, string name) => System.IO.File.Delete(File(folder, name));

        /// <param name="name">As the file is called: others may have named it.</param>
        private static string File(string folder, string name) => Path.Combine(folder, name + ".json");
    }
}
