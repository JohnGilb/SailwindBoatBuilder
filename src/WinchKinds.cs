using System;
using System.Collections.Generic;
using System.Linq;

namespace ShipBuilder
{
    public enum WinchKind
    {
        /// <summary>A drum that turns, as on most ships.</summary>
        Winch,
        /// <summary>Only a coil of rope, as on belaying pins.</summary>
        Loops
    }

    /// <summary>Ordinary winches or loops of rope: which one a line has, and where to copy the other from.</summary>
    public static class WinchKinds
    {
        /// <param name="meshes">The names of what one sees of it. Many winches have a coil too, and some coils light up in the shape of a winch.</param>
        public static WinchKind Of(IEnumerable<string> meshes)
        {
            List<string> names = meshes.Select(m => m.ToLowerInvariant()).Where(m => !m.Contains("glow")).ToList();
            return names.Any(m => m.Contains("coil")) && !names.Any(m => m.Contains("winch")) ? WinchKind.Loops : WinchKind.Winch;
        }

        public static string NameOf(WinchKind kind) => kind == WinchKind.Loops ? "Rope loops" : "Winch";

        /// <summary>What belongs on this rail.</summary>
        public static WinchKind Of(RailInfo rail, IRigCatalog catalog) => rail.Places.Count == 0 ? WinchKind.Loops : catalog.KindOf(rail.Places[0]);

        /// <summary>Some mast of hers has a fife rail on its own ship, so that there is something to choose.</summary>
        public static bool IsChoice(ShipLayout layout, IRigCatalog catalog) => layout.Masts.Any(m => catalog.Mast(m.Template)?.Rail != null);

        /// <summary>One of this kind to copy for a line: her own if she has any, else one from her masts' rails, else another ship's. Null if there is none.</summary>
        /// <param name="hers">Her own winches, by line.</param>
        public static WinchSpec Model(WinchKind kind, WinchSpec.List line, ShipLayout layout, IRigCatalog catalog, Func<WinchSpec.List, IEnumerable<WinchSpec>> hers)
        {
            // Winches of halyards and of sheets look different, but all coils are alike.
            var lines = new List<WinchSpec.List> { line };
            if (line != WinchSpec.List.Halyard)
                lines.AddRange(new[] { WinchSpec.List.Middle, WinchSpec.List.Starboard });
            if (kind == WinchKind.Loops)
                lines.AddRange(new[] { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Starboard });
            return lines.Distinct().SelectMany(hers).FirstOrDefault(w => catalog.KindOf(w) == kind)
                ?? layout.Masts.Select(m => catalog.Mast(m.Template)?.Rail).Where(r => r != null).SelectMany(r => r.Places).FirstOrDefault(w => catalog.KindOf(w) == kind)
                ?? catalog.Elsewhere(kind, line);
        }

        /// <summary>That winch, or one of another kind, right where it is.</summary>
        /// <param name="model">Of the kind that it should be.</param>
        public static WinchSpec Changed(ShipLayout layout, IRigCatalog catalog, WinchSpec winch, WinchSpec model)
        {
            if (RailEdits.Under(layout, catalog, winch.Position) is MastSpec railed)
            {
                RailFrame rail = RailFrame.Of(railed, catalog.Mast(railed.Template));
                float along = rail.Along(winch.Position);
                return RailEdits.On(rail, catalog, model, along, Of(rail.Rail, catalog) == catalog.KindOf(model));
            }
            WinchSpec changed = model.At(winch.Position, winch.Angles);
            if (!(WinchSpots.MastUnder(layout, catalog, winch) is MastSpec mast))
                return changed;
            WinchSpots.Around(mast, winch, out float degrees, out float up);
            return WinchSeat.On(mast, catalog, changed, degrees, up, WinchSeat.Off(mast, catalog, winch), true);
        }
    }
}
