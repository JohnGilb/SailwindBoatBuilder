using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>The playtest's list of every ship in the world that can go into a shipyard, with the mouse free to pick one.</summary>
    public class ShipMenu : MonoBehaviour
    {
        private const float Width = 380f, Line = 30f;

        public Action<SaveableObject> Chosen;

        public bool Open { get; private set; }

        private List<SaveableObject> ships;
        private Vector2 scroll;
        private GUIStyle back, label, button;

        /// <summary>
        /// Those for sale and the player's own, near or far: the game switches the far ones off. Ship's boats have no price and go
        /// with their ship.
        /// </summary>
        public static IEnumerable<SaveableObject> Ships() => SaveLoadManager.instance.GetCurrentObjects().Where(o => o && o.GetComponent<BoatRefs>()
            && o.GetComponent<SaveableBoatCustomization>() && o.GetComponent<PurchasableBoat>() is PurchasableBoat sale && !sale.isHouse && sale.price > 0);

        public static string NameOf(SaveableObject ship) => MastTemplate.NameOf(ship.GetComponent<BoatRefs>()).Replace('_', ' ');

        public void Show()
        {
            ships = Ships().OrderBy(s => !s.extraSetting).ThenBy(NameOf).ToList();
            scroll = Vector2.zero;
            Open = true;
            MouseLook.ToggleMouseLookAndCursor(newState: false);
        }

        public void Close()
        {
            if (!Open)
                return;
            Open = false;
            // The game's own menu frees the mouse too, and locks it itself when it closes.
            if (GameState.playing && GameState.inCursorMenu && !GameState.wasInSettingsMenu && !GameState.currentShipyard)
                MouseLook.ToggleMouseLookAndCursor(newState: true);
        }

        public void Choose(SaveableObject ship)
        {
            Close();
            if (ship)
                Chosen(ship);
        }

        private void OnDestroy() => Close();

        private void LateUpdate()
        {
            if (!Open)
                return;
            if (!GameState.playing || GameState.currentlyLoading || GameState.wasInSettingsMenu || GameState.currentShipyard || GameState.sleeping || GameState.recovering)
                Close();
            else if (Cursor.lockState == CursorLockMode.Locked) // another of the game's menus has closed
                MouseLook.ToggleMouseLookAndCursor(newState: false);
        }

        private void OnGUI()
        {
            if (!Open)
                return;
            MakeStyles();
            Matrix4x4 before = GUI.matrix;
            float scale = Mathf.Max(1f, Screen.height / 900f), high = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float list = Mathf.Min(ships.Count * Line, high - 180f);
            var window = new Rect((Screen.width / scale - Width) / 2f, (high - list - 110f) / 2f, Width, list + 110f);
            GUI.Box(window, GUIContent.none, back);
            GUI.Label(new Rect(window.x + 12f, window.y + 8f, Width - 24f, 44f), "<b>Bring a ship to the Gold Rock shipyard</b>\nAny ship lying there is put out to sea.", label);

            SaveableObject chosen = null;
            scroll = GUI.BeginScrollView(new Rect(window.x + 12f, window.y + 58f, Width - 24f, list), scroll, new Rect(0f, 0f, Width - 44f, ships.Count * Line));
            for (int i = 0; i < ships.Count; i++)
            {
                SaveableObject ship = ships[i];
                if (!ship)
                    continue;
                string owned = ship.extraSetting ? "yours" : ship.GetComponent<PurchasableBoat>().price + " gold";
                if (GUI.Button(new Rect(0f, i * Line, Width - 44f, Line - 3f), $"{NameOf(ship)}  <color=#c8b98a>{owned}</color>", button))
                    chosen = ship;
            }
            GUI.EndScrollView();
            bool cancel = GUI.Button(new Rect(window.x + 12f, window.yMax - 40f, Width - 24f, 28f), "Cancel", button);
            GUI.matrix = before;
            if (chosen)
                Choose(chosen);
            else if (cancel)
                Close();
        }

        private void MakeStyles()
        {
            if (back != null && back.normal.background)
                return;
            var dark = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            dark.SetPixel(0, 0, new Color(0.11f, 0.1f, 0.09f, 0.94f));
            dark.Apply();
            back = new GUIStyle { normal = { background = dark } };
            label = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
            button = new GUIStyle(GUI.skin.button) { richText = true };
        }
    }
}
