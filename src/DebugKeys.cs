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
    /// Shortcuts for setting up a playtest: numpad 1 puts the player at the Gold Rock shipyard, 2 puts the small dhow in its
    /// berth, 3 gives 100,000 of its coins. They change the running game like any other play does, so a save keeps it. Off unless
    /// the player turns them on in the settings, which works at once.
    /// </summary>
    public class DebugKeys : MonoBehaviour
    {
        private const int GoldRockPort = 0, SmallDhow = 10, AlAnkh = 0, Coins = 100000;

        /// <summary>The island's buildings are only loaded once the player is near.</summary>
        private const float LoadPatience = 60f;

        private ConfigEntry<bool> allowed;
        private bool busy;

        /// <summary>
        /// The setting had another name while debug builds had it on. A new one, or it would stay on where it was saved.
        /// </summary>
        public static void Install(GameObject on, ConfigFile config) =>
            on.AddComponent<DebugKeys>().allowed = config.Bind("Playtest", "Debug hotkeys", false,
                "For testing only: these change the running game, and saving keeps it. Numpad 1: go to the Gold Rock shipyard. "
                + "Numpad 2: bring the small dhow there. Numpad 3: get 100,000 Al'Ankh Lions.");

        private void Update()
        {
            if (!allowed.Value || !GameState.playing || GameState.currentlyLoading)
                return;
            if (Input.GetKeyDown(KeyCode.Keypad3))
                GiveCoins();
            if (Input.GetKeyDown(KeyCode.Keypad1))
                Travel(PlayerToYard());
            if (Input.GetKeyDown(KeyCode.Keypad2))
                Travel(DhowToYard());
        }

        public static void GiveCoins()
        {
            PlayerGold.currency[AlAnkh] += Coins;
            UISoundPlayer.instance.PlayGoldSound();
            Say($"+{Coins:N0} {PlayerGold.GetCurrencyName(AlAnkh)}");
        }

        public void Travel(IEnumerator journey)
        {
            if (busy || GameState.recovering || GameState.sleeping || GameState.inBed || GameState.currentShipyard || GameState.inCursorMenu)
                return;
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

        private static IEnumerator DhowToYard()
        {
            Shipyard yard = Yard();
            if (!yard)
            {
                Say("Go to Gold Rock first (numpad 1)");
                yield break;
            }
            SaveableObject dhow = SaveLoadManager.instance.GetCurrentObjects().FirstOrDefault(o => o && o.sceneIndex == SmallDhow && o.GetComponent<BoatRefs>());
            if (!dhow)
            {
                Say("The small dhow isn't in this world");
                yield break;
            }
            while (GameState.loadingBoatLocalItems)
                yield return null;
            var ropes = dhow.GetComponent<BoatMooringRopes>();
            ropes.UnmoorAllRopes();
            ropes.GetAnchorController().ResetAnchor();
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            var body = dhow.GetComponent<Rigidbody>();
            Transform berth = yard.shipReleasePosition;
            dhow.transform.SetPositionAndRotation(berth.position, berth.rotation);
            body.position = berth.position;
            body.rotation = berth.rotation;
            if (!body.isKinematic)
                body.velocity = body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            var monitor = dhow.GetComponent<RigidbodySafetyMonitor>();
            if (monitor)
                monitor.ResetSafeState(); // or it takes the jump for a glitch and puts her back
            for (int i = 0; i < 10; i++)
                yield return new WaitForFixedUpdate();
            Say(yard.GetBoatsInTriggerCount() > 1 ? "The dhow is at the yard, but so is another ship:\nmove that one first" : "The dhow is at the yard");
        }

        private static Shipyard Yard() => FindObjectsOfType<ShipyardDocuments>().Select(d => d.shipyard).FirstOrDefault(y => y && y.region == AlAnkh
            && y.isActiveAndEnabled && y.transform.root.name.Contains("gold rock"));

        private static void Say(string text)
        {
            Debug.Log("[Ship Builder] " + text);
            NotificationUi.instance.ShowNotification(text);
        }
    }
}
