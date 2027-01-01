using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Shortcuts for setting up a playtest: numpad 1 puts the player at the Gold Rock shipyard, 2 opens a menu
    /// of every ship in the world and puts the chosen one in its berth (ShipMenu.cs), 3 gives 100,000 of its coins. They change the running game like any other play does, so a save keeps it. Off unless
    /// the player turns them on in the settings, which works at once.
    /// </summary>
    public class DebugKeys : MonoBehaviour
    {
        private const int GoldRockPort = 0, AlAnkh = 0, Gold = 3, Coins = 100000;

        /// <summary>How far from its berth the yard's last ship is put, and how far apart they lie there. The game keeps ships still beyond 1000 m.</summary>
        private const float Roads = 1500f, Apart = 120f;

        /// <summary>The island's buildings are only loaded once the player is near.</summary>
        private const float LoadPatience = 60f;

        private ConfigEntry<bool> allowed;
        private ShipMenu menu;
        private bool busy;

        /// <summary>
        /// The setting had another name while debug builds had it on. A new one, or it would stay on where it was saved.
        /// </summary>
        public static void Install(GameObject on, ConfigFile config)
        {
            var keys = on.AddComponent<DebugKeys>();
            keys.menu = on.AddComponent<ShipMenu>();
            keys.menu.Chosen = ship => keys.Travel(ShipToYard(ship));
            keys.allowed = config.Bind("Playtest", "Debug hotkeys", false,
                "For testing only: these change the running game, and saving keeps it. Numpad 1: go to the Gold Rock shipyard. "
                + "Numpad 2: pick any ship to have there, bought for you if she isn't yours. Numpad 3: get 100,000 Al'Ankh Lions.");
        }

        private void Update()
        {
            if (!allowed.Value || !GameState.playing || GameState.currentlyLoading)
                return;
            if (Input.GetKeyDown(KeyCode.Keypad3))
                GiveCoins();
            if (Input.GetKeyDown(KeyCode.Keypad1))
                Travel(PlayerToYard());
            if (Input.GetKeyDown(KeyCode.Keypad2))
                ToggleMenu();
        }

        public void ToggleMenu()
        {
            if (menu.Open)
                menu.Close();
            else if (CanTravel)
                menu.Show();
        }

        private bool CanTravel => !busy && !GameState.recovering && !GameState.sleeping && !GameState.inBed && !GameState.currentShipyard && !GameState.inCursorMenu;

        public static void GiveCoins()
        {
            PlayerGold.currency[AlAnkh] += Coins;
            UISoundPlayer.instance.PlayGoldSound();
            Say($"+{Coins:N0} {PlayerGold.GetCurrencyName(AlAnkh)}");
        }

        public void Travel(IEnumerator journey)
        {
            if (CanTravel)
                StartCoroutine(Run(journey));
        }

        private IEnumerator Run(IEnumerator journey)
        {
            busy = true;
            // The world is kept centred on the player, in slow steps unless the game is recovering them.
            GameState.recovering = true;
            while (true)
            {
                object next;
                try
                {
                    if (!journey.MoveNext())
                        break;
                    next = journey.Current;
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    Say("That didn't work: see the log");
                    break;
                }
                yield return next;
            }
            (journey as IDisposable)?.Dispose(); // its finally blocks, if it failed on the way
            Refs.charController.enabled = true;
            GameState.recovering = false;
            busy = false;
        }

        private static IEnumerator PlayerToYard()
        {
            var embarker = FindObjectOfType<PlayerEmbarkerNew>();
            if (GameState.currentBoat && embarker)
                AccessTools.Method(typeof(PlayerEmbarkerNew), "PlayerDisembark").Invoke(embarker, null);
            Refs.charController.enabled = false; // or they would fall while the island loads

            if (!Yard())
                PutPlayer(Recovery.GetPort(GoldRockPort).transform.position + Vector3.up, embarker);
            float patience = Time.realtimeSinceStartup + LoadPatience;
            while ((!Yard() || GameState.loadingScenes > 0) && Time.realtimeSinceStartup < patience)
                yield return null;
            if (!Yard())
            {
                Say("Gold Rock's shipyard didn't load");
                yield break;
            }
            for (int i = 0; i < 60; i++) // some floors come a moment after their buildings
                yield return new WaitForFixedUpdate();

            ShipyardDocuments desk = Resources.FindObjectsOfTypeAll<ShipyardDocuments>().First(d => d.shipyard == Yard());
            Vector3 stand = Beside(desk.transform.position);
            PutPlayer(stand, embarker);
            Vector3 way = desk.transform.position - stand;
            Refs.charController.transform.rotation = Refs.observerMirror.transform.rotation = Quaternion.LookRotation(new Vector3(way.x, 0f, way.z));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
        }

        private static void PutPlayer(Vector3 at, PlayerEmbarkerNew embarker)
        {
            Refs.charController.transform.position = at;
            Refs.observerMirror.transform.position = at;
            if (embarker)
                embarker.transform.position = at;
            Physics.SyncTransforms();
        }

        /// <summary>A free spot to stand near the desk, with it in reach, or else right above it.</summary>
        private static Vector3 Beside(Vector3 desk)
        {
            CharacterController body = Refs.charController;
            foreach (float away in new[] { 1.3f, 1.6f, 2f, 2.5f })
                for (int turn = 0; turn < 12; turn++)
                {
                    Vector3 over = desk + Quaternion.Euler(0f, turn * 30f, 0f) * Vector3.forward * away + Vector3.up * 0.6f;
                    if (Physics.Linecast(desk + Vector3.up * 0.6f, over, ~0, QueryTriggerInteraction.Ignore)
                        || !Physics.Raycast(over, Vector3.down, out RaycastHit floor, 2.5f, ~0, QueryTriggerInteraction.Ignore) || floor.normal.y < 0.8f)
                        continue;
                    Vector3 middle = floor.point + Vector3.up * (body.height / 2f + 0.1f);
                    Vector3 half = Vector3.up * Mathf.Max(0f, body.height / 2f - body.radius);
                    if (!Physics.CheckCapsule(middle - half, middle + half, body.radius, ~0, QueryTriggerInteraction.Ignore))
                        return middle;
                }
            return desk + Vector3.up * 1.5f;
        }

        private static IEnumerator ShipToYard(SaveableObject ship)
        {
            if (!Yard() || Aboard(ship) || InBerth(Yard()).Any(Aboard))
            {
                IEnumerator ashore = PlayerToYard();
                while (ashore.MoveNext())
                    yield return ashore.Current;
            }
            Shipyard yard = Yard();
            if (!yard || !ship)
                yield break;
            string name = ShipMenu.NameOf(ship);
            // Or the game would switch her off again before she is here.
            BoatHorizonPerformanceSwitcher switcher = Resources.FindObjectsOfTypeAll<BoatHorizonPerformanceSwitcher>()
                .FirstOrDefault(s => s.gameObject.scene.IsValid() && s.horizons.Any(h => h && h.transform.parent == ship.transform));
            bool switching = switcher && switcher.enabled;
            try
            {
                if (switching)
                    switcher.enabled = false;
                if (!ship.gameObject.activeSelf)
                {
                    // The game's own way, which other mods look out for. She makes fast where she lies as she first wakes, so that comes before the move.
                    if (switcher)
                        AccessTools.Method(typeof(BoatHorizonPerformanceSwitcher), "SetHidden").Invoke(switcher,
                            new object[] { switcher.horizons.First(h => h && h.transform.parent == ship.transform), true });
                    else
                        ship.gameObject.SetActive(true);
                    for (int i = 0; i < 5; i++)
                        yield return new WaitForFixedUpdate();
                    yield return null;
                }
                while (GameState.loadingBoatLocalItems)
                    yield return null;

                foreach (SaveableObject other in InBerth(yard).Where(o => o != ship).ToList())
                {
                    CastOff(other);
                    yield return new WaitForFixedUpdate();
                    yield return new WaitForFixedUpdate();
                    Put(other, InRoads(yard, other), yard.shipReleasePosition.rotation);
                    InTrigger(yard).Remove(other.gameObject);
                    Say($"{ShipMenu.NameOf(other)} was in the berth:\nput out to sea, {Roads / 1000f:0.0} km off");
                }
                CastOff(ship);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Put(ship, yard.shipReleasePosition.position, yard.shipReleasePosition.rotation);
                for (int i = 0; i < 10; i++)
                    yield return new WaitForFixedUpdate();
                string paid = Buy(ship);
                Say(yard.GetBoatsInTriggerCount() > 1 ? $"{name} is at the yard, but so is another ship:\nmove that one first" : $"{name} is at the yard{paid}");
            }
            finally
            {
                if (switching && switcher)
                    switcher.enabled = true;
            }
        }

        /// <summary>At her price, as at her own dock. What the player can't pay is a gift.</summary>
        private static string Buy(SaveableObject ship)
        {
            var sale = ship.GetComponent<PurchasableBoat>();
            if (!sale || ship.extraSetting)
                return "";
            int paid = Mathf.Clamp(PlayerGold.currency[Gold], 0, sale.price);
            PlayerGold.currency[Gold] += sale.price - paid;
            var refs = ship.GetComponent<BoatRefs>();
            Mast[] masts = refs.masts;
            try
            {
                refs.masts = masts.Where(m => m).ToArray(); // Shipyard Expansion leaves gaps, where the game's own way fails
                sale.PurchaseBoat();
            }
            catch (NullReferenceException) when (!ship.extraSetting) // she has no sale sign to take down
            {
                PlayerGold.currency[Gold] -= sale.price;
                ship.extraSetting = true;
            }
            finally
            {
                refs.masts = masts;
            }
            return $",\nbought for {paid} gold";
        }

        private static void CastOff(SaveableObject ship)
        {
            var ropes = ship.GetComponent<BoatMooringRopes>();
            if (!ropes)
                return;
            ropes.UnmoorAllRopes();
            RopeControllerAnchor anchor = ropes.GetAnchorController();
            if (anchor)
                anchor.ResetAnchor();
        }

        private static void Put(SaveableObject ship, Vector3 at, Quaternion turn)
        {
            var body = ship.GetComponent<Rigidbody>();
            ship.transform.SetPositionAndRotation(at, turn);
            body.position = at;
            body.rotation = turn;
            if (!body.isKinematic)
                body.velocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            var monitor = ship.GetComponent<RigidbodySafetyMonitor>();
            if (monitor)
                monitor.ResetSafeState(); // or it takes the jump for a glitch and puts her back
        }

        /// <summary>A free spot off the yard, to seaward.</summary>
        private static Vector3 InRoads(Shipyard yard, SaveableObject ship)
        {
            Vector3 berth = yard.shipReleasePosition.position, seaward = berth - yard.transform.position;
            seaward.y = 0f;
            seaward = seaward.magnitude < 1f ? Vector3.forward : seaward.normalized;
            Vector3 along = Vector3.Cross(Vector3.up, seaward);
            List<Vector3> taken = ShipMenu.Ships().Where(s => s != ship).Select(s => s.transform.position).ToList();
            for (int place = 0; ; place++)
            {
                Vector3 spot = berth + seaward * Roads + along * place * Apart;
                if (taken.All(t => new Vector2(t.x - spot.x, t.z - spot.z).magnitude > Apart * 0.9f))
                    return spot;
            }
        }

        private static List<GameObject> InTrigger(Shipyard yard) => (List<GameObject>)AccessTools.Field(typeof(Shipyard), "boatsInTrigger").GetValue(yard);

        private static IEnumerable<SaveableObject> InBerth(Shipyard yard) =>
            InTrigger(yard).Where(b => b).Select(b => b.GetComponent<SaveableObject>()).Where(s => s);

        private static bool Aboard(SaveableObject ship) => GameState.currentBoat && GameState.currentBoat.IsChildOf(ship.transform);

        private static Shipyard Yard() => FindObjectsOfType<ShipyardDocuments>().Select(d => d.shipyard).FirstOrDefault(y => y && y.region == AlAnkh
            && y.isActiveAndEnabled && y.transform.root.name.Contains("gold rock"));

        private static void Say(string text)
        {
            Debug.Log("[Ship Builder] " + text);
            NotificationUi.instance.ShowNotification(text);
        }
    }
}
