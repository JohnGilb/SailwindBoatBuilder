using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Version 1 measured a mast by its own model, even a hidden one (see SparShape), so the feet of the Starling's masts were
    /// noted 18 m too high, and the ends of her stays in the wrong places. Version 2 didn't see the timber below a model that is
    /// never drawn, so the feet of Lowland Craft's masts were noted where they go through the deck, 2 m too high.
    /// </summary>
    public static class LayoutUpgrade
    {
        /// <summary>For a layout from a save, before it is built. Parts whose ship is missing wait until she is back.</summary>
        public static void Apply(BoatRefs ship, ShipLayout layout)
        {
            DropDoubles(layout);
            NoteMeasures(layout);
            foreach (MastSpec mast in layout.Masts)
                if (Changed(mast, out _, out float longer))
                    LayoutEdits.Lengthen(layout, mast, longer);
            foreach (StaySpec stay in layout.Stays) // after the masts, which they may be made fast to
                if (Changed(stay, out Mast stock, out _) && stay.AsCame && stock.transform.IsChildOf(ship.transform))
                    StockRig.Fasten(ship.transform, stock, stay, layout);
            foreach (SparSpec spar in layout.Spars())
                if (spar.Template?.Find())
                    spar.MeasuredAs = 0;
        }

        /// <summary>Marks the parts of an older layout with the version that measured them, which is not always the layout's own.</summary>
        public static void NoteMeasures(ShipLayout layout)
        {
            if (layout.Version < ShipLayout.CurrentVersion)
                foreach (SparSpec spar in layout.Spars().Where(s => s.MeasuredAs == 0))
                    spar.MeasuredAs = spar.OldMeasure ? 1 : layout.Version;
            foreach (SparSpec spar in layout.Spars())
                spar.OldMeasure = false;
            layout.Version = ShipLayout.CurrentVersion;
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
            stock = spar.MeasuredAs > 0 ? spar.Template?.Find() : null;
            if (!stock || !Before(stock.gameObject, spar.MeasuredAs, out SparShape before) || !SparShape.Read(stock.gameObject, out SparShape now))
                return false;
            longer = now.Length - before.Length;
            return Mathf.Abs(longer) > 0.001f;
        }

        private static bool Before(GameObject spar, int version, out SparShape shape) =>
            version == 1 ? SparShape.ReadModel(spar, out shape) : SparShape.ReadWithoutTimber(spar, out shape);
    }
}
