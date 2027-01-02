using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// What a rig costs, by what has changed since she came in. In the game's own units, before the port's exchange rate.
    /// Winches, shrouds and rungs come with the sail or mast they are for.
    /// </summary>
    public static class Bill
    {
        /// <summary>What the yard gives for a part it takes away.</summary>
        public const float Refund = 0.5f;
        /// <summary>Making a stay fast, for each unit of its price.</summary>
        private const float Rigging = 0.25f;

        /// <summary>By the config. Unless it is on, building is free.</summary>
        internal static Func<bool> Charged = () => false;

        public struct Item
        {
            public string Text;
            /// <summary>Negative if the yard pays.</summary>
            public float Price;
        }

        /// <param name="stayRate">The price of one metre of stay on this ship.</param>
        /// <param name="moving">The price of moving a helm or a pump on her.</param>
        /// <param name="nameOf">The name of the fitting with this key, or null if she doesn't have it. Some are parts one orders.</param>
        /// <param name="sailsOnly">For a ship on her stock masts, which are on the yard's own bill.</param>
        public static List<Item> For(ShipLayout came, ShipLayout now, IRigCatalog catalog, float stayRate, float moving, 
            Func<string, string> nameOf = null, bool sailsOnly = false)
        {
            var bill = new List<Item>();
            if (sailsOnly)
            {
                Sails();
                return bill;
            }
            foreach (KeyValuePair<MastSpec, MastSpec> pair in Pairs(came.Masts, now.Masts))
            {
                MastSpec old = pair.Key, mast = pair.Value;
                MastInfo stock = catalog.Mast((mast ?? old).Template);
                if (stock == null)
                    continue;
                float Price(MastSpec of) => of == null ? 0f : stock.Price * of.Scale * of.Scale / (stock.Scale * stock.Scale);
                float labour = stock.Labour * (mast ?? old).Scale / stock.Scale;
                if (old == null)
                    Add(stock.Name, Price(mast) + labour);
                else if (mast == null)
                    Add("take off " + stock.Name, labour - Price(old) * Refund);
                else if (Mathf.Abs(mast.Scale - old.Scale) > 0.001f)
                    Add("resize " + stock.Name, Difference(Price(mast) - Price(old)) + labour);
                else if ((mast.Foot - old.Foot).magnitude > 0.01f || Vector3.Distance(mast.Lean, old.Lean) > 0.1f)
                    Add("move " + stock.Name, labour);
            }
            foreach (KeyValuePair<MastSpec, MastSpec> pair in Pairs(came.Masts, now.Masts))
            {
                NestSpec On(MastSpec mast, ShipLayout layout) => mast == null ? null : NestSpec.On(mast, layout, catalog);
                NestSpec old = On(pair.Key, came), nest = On(pair.Value, now);
                if (nest == null && old != null)
                    Add("take off crow's nest", -old.Price * Refund);
                else if (nest != null && (old == null || Mathf.Abs(old.Size - nest.Size) > 0.001f))
                    Add("crow's nest", nest.Price + nest.Labour - (old?.Price ?? 0f) * Refund);
            }
            foreach (KeyValuePair<MastSpec, MastSpec> pair in Pairs(came.Masts, now.Masts))
            {
                RailSpec On(MastSpec mast) => mast == null ? null : RailSpec.On(mast, catalog.Mast(mast.Template));
                RailSpec old = On(pair.Key), rail = On(pair.Value);
                float size = (pair.Value ?? pair.Key).Scale / Mathf.Max(0.01f, pair.Key?.Scale ?? 1f); // one that grows with its mast is in the price of that
                if (old == null && rail != null)
                    Add("fife rail", RailSpec.Price + RailSpec.Labour);
                else if (old != null && rail == null)
                    Add("take off fife rail", -RailSpec.Price * Refund);
                else if (old != null && (Mathf.Abs(old.Up * size - rail.Up) > 0.01f || Mathf.Abs(old.Out * size - rail.Out) > 0.01f))
                    Add("move fife rail", RailSpec.Labour);
            }
            float Length(ShipLayout layout, StaySpec stay) => stay != null && StayMath.Ends(layout, stay, out Vector3 upper, out Vector3 lower) ? (upper - lower).magnitude : 0f;
            foreach (KeyValuePair<StaySpec, StaySpec> pair in Pairs(came.Stays, now.Stays))
            {
                float was = Length(came, pair.Key), length = Length(now, pair.Value);
                if (pair.Key == null)
                    Add($"stay, {length:0} m", length * stayRate * (1f + Rigging));
                else if (pair.Value == null)
                    Add($"take off stay, {was:0} m", was * stayRate * (Rigging - Refund));
                else if (Mathf.Abs(length - was) > 0.5f) // one that only went along with its mast is in the price of that
                    Add($"stay, {was:0} m -> {length:0} m", Difference((length - was) * stayRate) + length * stayRate * Rigging);
            }
            Sails();
            foreach (string what in came.Fittings.Concat(now.Fittings).Select(f => f.What).Distinct())
            {
                FittingSpec old = came.Fittings.FirstOrDefault(f => f.What == what), fitting = now.Fittings.FirstOrDefault(f => f.What == what);
                if (old == null || fitting == null || (old.At - fitting.At).magnitude > 0.01f || Mathf.Abs(old.Turn - fitting.Turn) > 0.1f)
                {
                    string name = nameOf == null ? "deck fitting" : nameOf(what);
                    if (name != null)
                        Add("move " + name.ToLower(), moving);
                }
            }
            foreach (string name in came.Helms.Concat(now.Helms).Select(h => h.Name).Distinct())
            {
                HelmSpec old = came.Helms.FirstOrDefault(h => h.Name == name), helm = now.Helms.FirstOrDefault(h => h.Name == name);
                if (old == null)
                    Add("helm", helm.Price + moving);
                else if (helm == null)
                    Add("take off helm", moving - old.Price * Refund);
                else if (Mathf.Abs(old.Scale - helm.Scale) > 0.001f)
                    Add("resize helm", Difference(helm.Price - old.Price) + moving);
                else if ((old.At - helm.At).magnitude > 0.01f || Mathf.Abs(old.Turn - helm.Turn) > 0.1f || Vector3.Distance(old.Lean, helm.Lean) > 0.1f)
                    Add("move helm", moving);
            }
            if (came.IsTillerOff != now.IsTillerOff)
                Add(now.IsTillerOff ? "take off tiller" : "put tiller back", moving);
            return bill;

            void Sails()
            {
                List<SailSpec> old = came.Spars().SelectMany(s => s.Sails).ToList(), fresh = now.Spars().SelectMany(s => s.Sails).ToList();
                float Price(SailSpec sail)
                {
                    SailInfo info = catalog.Sail(sail.Prefab);
                    if (info == null)
                        return 0f;
                    float size = (info.Square ? (sail.ScaleY + sail.ScaleZ) / 2f : sail.ScaleY) / info.Scale;
                    return info.Price * size * size;
                }
                string Name(SailSpec sail) => catalog.Sail(sail.Prefab)?.Name;
                // Whichever mast they hang on now. Those of the same size first, so that the others are the ones that were changed.
                foreach (SailSpec sail in fresh.OrderBy(s => old.Any(o => o.Prefab == s.Prefab && Mathf.Abs(Price(o) - Price(s)) < 0.5f) ? 0 : 1).ToList())
                {
                    SailSpec same = old.Where(o => o.Prefab == sail.Prefab).OrderBy(o => Mathf.Abs(Price(o) - Price(sail))).FirstOrDefault();
                    if (same == null)
                        Add(Name(sail), Price(sail));
                    else
                        Add("resize " + Name(sail), Difference(Price(sail) - Price(same)));
                    old.Remove(same);
                }
                foreach (SailSpec gone in old)
                    Add("take off " + Name(gone), -Price(gone) * Refund);
            }

            float Difference(float more) => more > 0f ? more : more * Refund;

            void Add(string text, float price)
            {
                if (Mathf.Abs(price) >= 0.5f)
                    bill.Add(new Item { Text = text, Price = price });
            }
        }

        /// <summary>
        /// Each part as it was and as it is. By name, and what is left by the part it was made from, as a design or a rig that is
        /// copied afresh may give the same mast another name.
        /// </summary>
        private static IEnumerable<KeyValuePair<T, T>> Pairs<T>(List<T> came, List<T> now) where T : SparSpec
        {
            var old = new List<T>(came);
            var fresh = new List<T>();
            foreach (T spar in now)
            {
                T same = old.FirstOrDefault(o => o.Name == spar.Name && (spar is StaySpec || Alike(o, spar))); // a moved stay may get a template or lose it
                if (same == null)
                {
                    fresh.Add(spar);
                    continue;
                }
                old.Remove(same);
                yield return new KeyValuePair<T, T>(same, spar);
            }
            foreach (T spar in fresh)
            {
                T same = old.FirstOrDefault(o => Alike(o, spar));
                old.Remove(same);
                yield return new KeyValuePair<T, T>(same, spar);
            }
            foreach (T gone in old)
                yield return new KeyValuePair<T, T>(gone, null);
        }

        private static bool Alike(SparSpec a, SparSpec b) => a.Template == null || b.Template == null ? a.Template == b.Template
            : a.Template.Ship == b.Template.Ship && a.Template.Slot == b.Template.Slot && a.Template.Name == b.Template.Name;

        // ---- In the yard ----

        /// <summary>
        /// Her stock rig when we first turned it into one of ours, by the yard's note of how she came in. That is a new one with every
        /// visit and every confirmed order.
        /// </summary>
        private static readonly ConditionalWeakTable<SaveBoatCustomizationData, ShipLayout> Stock = new ConditionalWeakTable<SaveBoatCustomizationData, ShipLayout>();

        // What the yard owed for sails taken off her stock rig, before we began.
        private static List<ShipyardRefund> owed;
        private static int owedCount;

        /// <summary>
        /// The yard's own menu pays for a sail of ours that is taken off, also for one that was never paid. On our rigs sails are on our
        /// bill, so only what was owed before stays.
        /// </summary>
        internal static void DropRefunds(Shipyard yard, SaveBoatCustomizationData original, List<ShipyardRefund> refunds)
        {
            if (!yard.GetCurrentBoat() || !yard.GetCurrentBoat().GetComponent<Rig>() && (Came(original) == null || !Charged()))
                return;
            int kept = refunds == owed ? owedCount : 0;
            if (refunds.Count > kept)
                refunds.RemoveRange(kept, refunds.Count - kept);
        }

        /// <summary>Her stock rig is about to become one of ours. That is what she came with, unless she had one of ours before.</summary>
        internal static void NoteStock(BoatRefs ship, ShipLayout layout)
        {
            Shipyard yard = GameState.currentShipyard;
            if (!yard || yard.GetCurrentBoat() != ship.gameObject)
                return;
            var original = Traverse.Create(yard).Field("originalData").GetValue<SaveBoatCustomizationData>();
            if (original == null || Came(original) != null)
                return; // she went back to stock masts and starts again. What she came with stays the same.
            owed = yard.GetCurrentRefunds();
            owedCount = owed.Count;
            Stock.Add(original, ShipLayout.FromJson(layout.ToJson())); // the rig goes on changing its own
        }

        /// <summary>The rig she came in with, or null if that was a stock one which wasn't changed yet.</summary>
        private static ShipLayout Came(SaveBoatCustomizationData original)
        {
            if (original == null)
                return null;
            if (!Stock.TryGetValue(original, out ShipLayout came) && (came = Records.LayoutOf(original)) != null)
                Stock.Add(original, came); // the yard adds up its order many times a second while a sail is moved
            return came;
        }

        private static SaveBoatCustomizationData catalogOf;
        private static GameCatalog catalog;

        /// <summary>One for each order: it measures every sail it is asked about.</summary>
        private static GameCatalog Catalog(SaveBoatCustomizationData original)
        {
            if (catalog == null || catalogOf != original)
                catalog = new GameCatalog();
            catalogOf = original;
            return catalog;
        }

        /// <summary>
        /// What the yard asks for exchanging masts and stays that are hidden while a rig of ours is on. She doesn't get them, so she
        /// doesn't pay. If she ever goes back to stock masts, our bill has them.
        /// </summary>
        /// <param name="nests">Of that, for crow's nests of masts that were moved.</param>
        internal static int ForHidden(Shipyard yard, out int nests)
        {
            nests = 0;
            BoatRefs ship = yard.GetCurrentBoat().GetComponent<BoatRefs>();
            var rig = ship.GetComponent<Rig>();
            if (!rig)
                return 0;
            int[] ordered = yard.partsInstaller.GetCurrentOrder().orderedOptions;
            List<BoatPart> parts = ship.GetComponent<BoatCustomParts>().availableParts;
            int sum = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                BoatPart part = parts[i];
                if (part.activeOption == ordered[i])
                    continue;
                BoatPartOption old = part.partOptions[part.activeOption], next = part.partOptions[ordered[i]];
                int asked = Asked(old.basePrice, next.basePrice, old.installCost + next.installCost, yard.GetCurrencyRate());
                if (part.partOptions.Any(o => o && o.GetComponent<Mast>() && rig.Hides(o.GetComponent<Mast>())))
                {
                    sum += asked;
                    continue;
                }
                if (part.partOptions.Any(rig.HidesFitting))
                {
                    sum += asked;
                    continue;
                }
                bool oldHidden = rig.HidesNest(old), nextHidden = rig.HidesNest(next);
                if (oldHidden || nextHidden)
                    nests += asked - Asked(oldHidden ? 0 : old.basePrice, nextHidden ? 0 : next.basePrice,
                        (oldHidden ? 0 : old.installCost) + (nextHidden ? 0 : next.installCost), yard.GetCurrencyRate());
            }
            return sum + nests;
        }

        /// <summary>What the yard asks for one part in place of another.</summary>
        public static int Asked(int old, int next, int labour, float rate) =>
            Mathf.RoundToInt(((old == next ? 0f : next - old * 0.25f) + labour) * rate);

        /// <summary>
        /// The yard asks a fee for any order. While building is free, it is waived if there is nothing on the order of the yard's own.
        /// </summary>
        /// <param name="total">What the order comes to by now.</param>
        internal static int FeeForOurs(Shipyard yard, SaveBoatCustomizationData original, int total, bool charged)
        {
            int fee = Mathf.RoundToInt(yard.GetShipyardFee() * yard.GetCurrencyRate());
            return !charged && total == fee && (yard.GetCurrentBoat().GetComponent<Rig>() || Came(original) != null) ? fee : 0;
        }

        internal static List<Item> For(Shipyard yard, SaveBoatCustomizationData original)
        {
            BoatRefs ship = yard.GetCurrentBoat().GetComponent<BoatRefs>();
            var rig = ship.GetComponent<Rig>();
            ShipLayout came = Came(original);
            if (came == null)
                return new List<Item>();
            // One who sold masts, on an earlier order, buys them back.
            bool backToStock = !rig && Records.LayoutOf(original) == null;
            // Sails from the yard's own menu, which can only hang on stock masts, are on its own bill until they are paid.
            ShipLayout now = rig ? rig.Layout : StockRig.Capture(ship, true);
            return For(came, now, Catalog(original), StayRate(ship), yard.GetShipyardFee(),
                key => DeckFitting.Of(ship).Where(f => f.Key == key && f.IsFitted).Select(f => DeckFitting.NameOf(ship, f)).FirstOrDefault(), backToStock);
        }

        /// <summary>By her stock stays, as a large ship's cost more.</summary>
        private static float StayRate(BoatRefs ship)
        {
            const float usual = 50f;
            List<float> rates = ship.GetComponentsInChildren<Mast>(true).Where(m => m.onlyStaysails && !m.GetComponent<BuiltMast>() && m.GetComponent<BoatPartOption>())
                .Select(m => m.GetComponent<BoatPartOption>().basePrice / Mathf.Max(1f, m.mastHeight * m.transform.lossyScale.z)).Where(r => r > 0f).OrderBy(r => r).ToList();
            return rates.Count > 0 ? rates[rates.Count / 2] : usual;
        }
    }

    /// <summary>The game adds up its order and shows it. Ours comes after that.</summary>
    [HarmonyPatch(typeof(Shipyard), nameof(Shipyard.UpdateOrder), typeof(bool))]
    internal static class AddOurBill
    {
        private static void Prefix(Shipyard __instance, SaveBoatCustomizationData ___originalData, List<ShipyardRefund> ___currentRefunds)
        {
            if (___currentRefunds != null)
                Bill.DropRefunds(__instance, ___originalData, ___currentRefunds);
        }

        private static void Postfix(Shipyard __instance, SaveBoatCustomizationData ___originalData, bool ___shipyardFeeAlreadyCharged, ref int ___currentOrderTotal)
        {
            if (!__instance.GetCurrentBoat())
                return;
            List<Bill.Item> bill;
            int hidden, nests, fee;
            try
            {
                hidden = Bill.ForHidden(__instance, out nests);
                bill = Bill.Charged() ? Bill.For(__instance, ___originalData) : new List<Bill.Item>();
                fee = Bill.Charged() ? 0 : Bill.FeeForOurs(__instance, ___originalData, ___currentOrderTotal - hidden, ___shipyardFeeAlreadyCharged);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ship Builder] can't price the rig: " + e.Message); // then it is free, rather than no order at all
                return;
            }
            if (bill.Count == 0 && hidden == 0 && fee == 0)
                return;
            ShipyardUIOrderText paper = ShipyardUI.instance.shipyardOrderText;
            paper.AddLine(" ");
            foreach (Bill.Item item in bill)
            {
                int price = Mathf.RoundToInt(item.Price * __instance.GetCurrencyRate());
                ___currentOrderTotal += price;
                paper.AddLine(price < 0 ? -price + " refund: " + item.Text : price + ": " + item.Text);
            }
            if (hidden != 0)
            {
                ___currentOrderTotal -= hidden;
                Off(hidden - nests, "stock masts aren't fitted now");
                Off(nests, "its mast was moved.");
                if (nests != 0)
                    paper.AddLine("Add nests in Ship Builder");
            }
            if (fee != 0)
            {
                ___currentOrderTotal -= fee;
                paper.AddLine(fee + " off: building is free");
            }
            string currency = PlayerGold.GetCurrencyName(__instance.region);
            paper.SetTotalLine(___currentOrderTotal < 0 ? $"TOTAL: {-___currentOrderTotal} {currency} refund" : $"TOTAL: {___currentOrderTotal} {currency}");
            paper.DisplayCurrentText();

            void Off(int amount, string why)
            {
                if (amount != 0)
                    paper.AddLine((amount > 0 ? amount + " off: " : -amount + " more: ") + why);
            }
        }
    }
}
