using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Sells the shipbuilder's hammer at a shipyard: it lies on the table with the yard's papers. Not a ShopArea of the game's,
    /// as those need a shopkeeper who also buys, and other mods put their own goods in every one.
    /// </summary>
    public class HammerShop : MonoBehaviour
    {
        /// <summary>As the game's shops: seconds until there is another.</summary>
        private const float Restock = 120f;
        private const float Near = 150f, Leash = 5f;

        private ShipyardDocuments papers;
        private Transform place; // where the hammer lies, once found
        private ShipItem hammer;
        private float next, restock;
        private bool searching;
        private float pause = 1f;

        internal static HammerShop At(ShipyardDocuments papers)
        {
            var shop = papers.gameObject.AddComponent<HammerShop>();
            shop.papers = papers;
            return shop;
        }

        private void Update()
        {
            if (restock > 0f)
                restock -= Time.deltaTime;
            if (Time.time < next)
                return;
            next = Time.time + 0.5f;
            if (!GameState.playing || GameState.currentlyLoading || !papers || !papers.shipyard || !Camera.main)
                return;
            if (hammer)
            {
                if (hammer.held)
                {
                    if ((hammer.transform.position - place.position).magnitude > Leash)
                        hammer.ReturnToShopPos();
                    return;
                }
                bool open = !papers.keeper || papers.keeper.activeSelf;
                if (hammer.gameObject.activeSelf != open)
                    hammer.gameObject.SetActive(open);
                return;
            }
            if (restock > 0f || (Camera.main.transform.position - transform.position).magnitude > Near)
                return;
            if (!place)
            {
                if (!searching)
                    StartCoroutine(FindPlace());
                return;
            }
            GameObject made = Instantiate(PrefabsDirectory.instance.directory[BigHammer.Prefab], place.position, place.rotation);
            made.transform.SetParent(place, true);
            hammer = made.GetComponent<ShipItem>();
            BigHammer.Make(hammer).Shop = this;
        }

        // ---- Where it lies ----

        /// <summary>A free spot on the table, as near to the papers as can be. A little each frame, as there are thousands to try.</summary>
        private IEnumerator FindPlace()
        {
            const long each = 2; // ms
            searching = true;
            Collider own = GetComponent<Collider>();
            Collider table = null;
            blocker = null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            // With its handle over the edge only if it fits in no other way.
            foreach (bool over in new[] { false, true })
                foreach (HammerSpots.Spot spot in HammerSpots.InOrder())
                {
                    if (watch.ElapsedMilliseconds >= each)
                    {
                        yield return null;
                        watch.Restart();
                    }
                    // Anew each time: the world may have been shifted.
                    Vector3 middle = own ? own.bounds.center : transform.position;
                    if (!table)
                    {
                        if (!Under(middle + Vector3.up * 0.3f, 0.8f, out RaycastHit top))
                            goto none; // the colliders of a port can come some time after it
                        table = top.collider;
                        height = top.point.y - middle.y;
                    }
                    var at = new Vector3(middle.x + spot.X, middle.y + height, middle.z + spot.Z);
                    Quaternion lie = Quaternion.AngleAxis(Facing(table.transform) + spot.Turn, Vector3.up);
                    if (!Fits(ref at, lie, over, table, own))
                        continue;
                    place = new GameObject("shipbuilder's hammer for sale").transform;
                    // Its x is up, and its pivot is in the grip: put its middle here.
                    Quaternion turned = lie * Quaternion.Euler(0f, 0f, 90f);
                    place.SetPositionAndRotation(at + Vector3.up * (HammerSpots.Thick / 2f + 0.003f) - turned * HammerSpots.Middle, turned);
                    place.SetParent(transform.parent, true);
                    RigReport.Note($"{papers.shipyard.name}: hammer for sale on {table.name}");
                    searching = false;
                    yield break;
                }
            RigReport.Note($"{papers.shipyard.name}: no room for a hammer on {table.name}" + (blocker ? ", in the way is " + blocker.name : ""));
        none:
            // Something may stand there now. Less and less often.
            next = Time.time + pause;
            pause = Mathf.Min(pause * 2f, 60f);
            searching = false;
        }

        private float height; // of the table, from the papers
        private Collider blocker;

        /// <summary>Which way a table lies: its models have either axis up.</summary>
        private static float Facing(Transform table)
        {
            Vector3 side = new[] { table.right, table.up, table.forward }.OrderBy(a => Mathf.Abs(a.y)).First();
            return Mathf.Atan2(side.x, side.z) * Mathf.Rad2Deg;
        }

        /// <summary>Whether it can lie there, and how high. Tables are of planks, not quite level and with gaps between.</summary>
        private bool Fits(ref Vector3 at, Quaternion lie, bool over, Collider table, Collider papers)
        {
            const int wide = 2, along = 4;
            const float level = 0.03f, enough = 0.8f;
            if (Covers(papers, at) || !OnTable(at, table, out _))
                return false; // most spots, so quickly
            var heights = new List<float>();
            int asked = 0;
            for (int j = -along; j <= along; j++)
                for (int i = -wide; i <= wide; i++)
                {
                    Vector3 point = at + lie * new Vector3(i * HammerSpots.Wide * 0.23f, 0f, j * HammerSpots.Long * 0.115f);
                    if (Covers(papers, point))
                        return false;
                    if (over && j < HammerSpots.Overhang)
                        continue;
                    asked++;
                    if (OnTable(point, table, out float height))
                        heights.Add(height);
                    else if (asked - heights.Count > (1f - enough) * (2 * wide + 1) * (2 * along + 1))
                        return false;
                }
            float top = heights.Max();
            if (heights.Count(h => h > top - level) < enough * asked)
                return false;
            at.y = top;
            var half = new Vector3(HammerSpots.Wide / 2f, HammerSpots.Thick / 2f, HammerSpots.Long / 2f);
            Collider other = Physics.OverlapBox(at + Vector3.up * (half.y + 0.015f), half, lie, ~0, QueryTriggerInteraction.Ignore)
                .FirstOrDefault(c => c != table && c != papers);
            if (other)
                blocker = other;
            return !other;
        }

        /// <summary>The papers are only a trigger, and must stay in reach: that is how one enters the yard.</summary>
        private static bool Covers(Collider papers, Vector3 point)
        {
            if (!papers)
                return false;
            point.y = papers.bounds.center.y;
            return (papers.ClosestPoint(point) - point).sqrMagnitude < 0.03f * 0.03f;
        }

        /// <summary>What lies under a point. Triggers, as the papers and goods, don't count.</summary>
        private static bool Under(Vector3 from, float far, out RaycastHit hit) =>
            Physics.Raycast(from, Vector3.down, out hit, far, ~0, QueryTriggerInteraction.Ignore);

        private static bool OnTable(Vector3 point, Collider table, out float height)
        {
            bool on = Under(point + Vector3.up * 0.25f, 0.4f, out RaycastHit hit) && hit.collider == table && Mathf.Abs(hit.point.y - point.y) < 0.06f;
            height = hit.point.y;
            return on;
        }

        // ---- Selling ----

        private int Region => papers.shipyard.region;

        /// <summary>As a shopkeeper reckons: less for a Captain of good name.</summary>
        private int Price(ShipItem item)
        {
            int price = Mathf.RoundToInt(item.value - item.value * PlayerReputation.retailDiscounts[Region]);
            return CurrencyMarket.instance.GetBuyPriceInCurrency((Currency)Region, price, withConversionFee: false);
        }

        internal string PriceText(ShipItem item) => Price(item) + " " + PlayerGold.GetCurrencyName(Region);

        internal void Sell(ShipItem item)
        {
            int price = Price(item), money = Region;
            if (price > PlayerGold.currency[money])
            {
                NotificationUi.instance.ShowNotification("Not enough money");
                return;
            }
            item.GetComponent<BigHammer>().Shop = null;
            hammer = null;
            restock = Restock;
            PlayerGold.currency[money] -= price;
            UISoundPlayer.instance.PlayGoldSound();
            item.Sell();
            DayLogs.instance.dayLogs[money].LogTransaction(-price, item);
            MoneyNotification.instance.PlayNotif(-price, money);
        }

        /// <summary>Put down without paying, or carried off.</summary>
        internal void TakeBack(ShipItem item)
        {
            if (!item.held)
                return;
            item.held.DropItem();
            StartCoroutine(Back(item));
        }

        private IEnumerator Back(ShipItem item)
        {
            var touch = item.GetComponent<Collider>();
            touch.enabled = false;
            Vector3 from = item.transform.position;
            Quaternion turned = item.transform.rotation;
            for (float t = 0f; t < 1f && item; t += Time.deltaTime * 2f)
            {
                Put(item, Vector3.Lerp(from, place.position, t), Quaternion.Lerp(turned, place.rotation, t));
                yield return new WaitForEndOfFrame();
            }
            if (!item)
                yield break;
            Put(item, place.position, place.rotation);
            touch.enabled = true;
        }

        private static void Put(ShipItem item, Vector3 at, Quaternion turned)
        {
            item.transform.SetPositionAndRotation(at, turned);
            item.ResetRigidbody();
        }

        private void OnDestroy()
        {
            if (place)
                Destroy(place.gameObject); // and the hammer on it
        }
    }

    [HarmonyPatch(typeof(ShipyardDocuments), "Update")]
    internal static class HammerShopOpens
    {
        private static readonly HashSet<int> Seen = new HashSet<int>();

        private static void Postfix(ShipyardDocuments __instance)
        {
            if (Seen.Add(__instance.GetInstanceID()))
                HammerShop.At(__instance);
        }
    }

    [HarmonyPatch(typeof(ShipItem), nameof(ShipItem.GetSellPriceString))]
    internal static class BigHammerPrice
    {
        private static bool Prefix(ShipItem __instance, ref string __result)
        {
            HammerShop shop = BigHammerReturns.ShopOf(__instance);
            if (!shop)
                return true;
            __result = shop.PriceText(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(ShipItem), nameof(ShipItem.ReturnToShopPos))]
    internal static class BigHammerReturns
    {
        internal static HammerShop ShopOf(ShipItem item)
        {
            BigHammer big = !item.sold && item is ShipItemHammer ? item.GetComponent<BigHammer>() : null;
            return big ? big.Shop : null;
        }

        private static bool Prefix(ShipItem __instance)
        {
            HammerShop shop = ShopOf(__instance);
            if (!shop)
                return true;
            shop.TakeBack(__instance);
            return false;
        }
    }
}
