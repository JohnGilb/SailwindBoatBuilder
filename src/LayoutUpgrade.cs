using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Version 1 measured a mast by its own model, even a hidden one (see SparShape), so the feet of the Starling's masts were
    /// noted 18 m too high, and the ends of her stays in the wrong places.
    /// </summary>
    internal static class LayoutUpgrade
    {
        /// <summary>For a layout from a save, before it is built. Parts whose ship is missing are left as they are.</summary>
        public static void Apply(BoatRefs ship, ShipLayout layout)
        {
            if (layout.Version >= 2)
                return;
            layout.Version = ShipLayout.CurrentVersion;
            foreach (MastSpec mast in layout.Masts)
                if (Changed(mast, out _, out float longer))
                    LayoutEdits.Lengthen(layout, mast, longer);
            foreach (StaySpec stay in layout.Stays) // after the masts, which they may be made fast to
                if (stay.AsCame && Changed(stay, out Mast stock, out _) && stock.transform.IsChildOf(ship.transform))
                    StockRig.Fasten(ship.transform, stock, stay, layout);
        }

        private static bool Changed(SparSpec spar, out Mast stock, out float longer)
        {
            longer = 0f;
            stock = spar.Template?.Find();
            if (!stock || !SparShape.ReadModel(stock.gameObject, out SparShape before) || !SparShape.Read(stock.gameObject, out SparShape now))
                return false;
            longer = now.Length - before.Length;
            return Mathf.Abs(longer) > 0.001f;
        }
    }
}
