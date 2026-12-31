using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Version 1 measured a mast by its own model, even a hidden one (see SparShape), so the feet of the Starling's masts were
    /// noted 18 m too high, and the ends of her stays in the wrong places.
    /// </summary>
    public static class LayoutUpgrade
    {
        /// <summary>For a layout from a save, before it is built. Parts whose ship is missing wait until she is back.</summary>
        public static void Apply(BoatRefs ship, ShipLayout layout)
        {
            DropDoubles(layout);
            if (layout.Version < 2)
                foreach (SparSpec spar in layout.Spars())
                    spar.OldMeasure = true;
            layout.Version = ShipLayout.CurrentVersion;
            foreach (MastSpec mast in layout.Masts)
                if (Changed(mast, out _, out float longer))
                    LayoutEdits.Lengthen(layout, mast, longer);
            foreach (StaySpec stay in layout.Stays) // after the masts, which they may be made fast to
                if (Changed(stay, out Mast stock, out _) && stay.AsCame && stock.transform.IsChildOf(ship.transform))
                    StockRig.Fasten(ship.transform, stock, stay, layout);
            foreach (SparSpec spar in layout.Spars())
                spar.OldMeasure = spar.OldMeasure && !(spar.Template?.Find());
        }

        /// <summary>
        /// In 0.1.0 a bowsprit could get into a layout twice, when another mod kept a copy of the ship. One that has sails is kept.
        /// </summary>
        public static void DropDoubles(ShipLayout layout)
        {
            foreach (IGrouping<string, SpritSpec> same in layout.Bowsprits.GroupBy(b => b.Template.Ship + "/" + b.Template.Slot + "/" + b.Template.Name).ToList())
                foreach (SpritSpec extra in same.OrderBy(b => b.Sails.Count > 0 ? 0 : 1).Skip(1).Where(b => b.Sails.Count == 0))
                    layout.Bowsprits.Remove(extra);
        }

        private static bool Changed(SparSpec spar, out Mast stock, out float longer)
        {
            longer = 0f;
            stock = spar.OldMeasure ? spar.Template?.Find() : null;
            if (!stock || !SparShape.ReadModel(stock.gameObject, out SparShape before) || !SparShape.Read(stock.gameObject, out SparShape now))
                return false;
            longer = now.Length - before.Length;
            return Mathf.Abs(longer) > 0.001f;
        }
    }
}
