# Sailwind Ship Builder

A mod for [Sailwind](https://store.steampowered.com/app/1764530/Sailwind/) that lets you build a ship of your own from a bare
hull: put masts, stays and sails where you like, not only where the shipyard has a place for them.

**This is an alpha**, for playtesting: rigs may break between versions. Copy your saves before you try it.

AI Tools were used in the development of this mod.

## Install

You need Sailwind 1.0.7 with [BepInEx 5](https://github.com/BepInEx/BepInEx). Unzip `ShipBuilder.zip` from the
[releases](https://github.com/JohnGilb/SailwindBoatBuilder/releases) into `BepInEx/plugins`.

If you take the mod out, a ship you built has her stock masts back, without sails. Put it back in and your rig returns.

## Using it

In a shipyard, press **Build her freely** and start from the ship's present rig or a bare hull.

- **Masts:** add any mast from any ship. Drag it by its number, or set its place, lean, turn and size.
  Deck gear around its foot stays behind, as it only fits the ship it was made for. But if the mast has a fife rail there, tick
  **Fife rail** to have it, and set how high it sits and how far out from the mast. Winches you place on it are of the kind its own ship
  has there, such as coils of rope on belaying pins, and go along when you move it. A mast you move keeps the rail it has.
  It can stand on the top deck, or go down through the decks to the hull, as the builders' own masts often do.
- **Stays:** click where a stay begins and where it ends: a mast, the deck, the bow. Drag its ends to move them. The window says
  whether it can carry a sail.
- **Sails:** hang any sail the yard sells, and set its height, size and colour. Winches are fitted for you, unless you switch that off.
  A bowsprit takes square sails; have it fitted in the yard's own menu first.
- **Winches:** drag one by its number, or pick a line and click where its winch goes. Winches sit flush on a mast, and `Off the mast`
  (`Off the surface` elsewhere) moves one in or out by half a centimetre. Sheets move as a pair. A gaff's sheet goes through a
  pulley, marked with its line's number and a p, as in 2p: place and drag it in the same way. It only leads the rope, so the sail works
  the same wherever it is. When you move a mast, its pulleys on deck go along.
  If one of your masts comes from a ship with fife rails, you choose what each line gets: `Winch`, the usual kind, or `Rope loops`. Both go
  anywhere, on the rail, a mast or the deck. Choose before you click, or change a winch that is already there. `As it suits` gives a new one what the
  rail was made for.
- **With a hammer, anywhere:** hold one (any hammer will do), right click a winch of your ship, and right click where it should go. A green shape shows
  how it will sit. Right click the winch again to leave it where it is. Looking at a sheet's winch, press `.` to move it right
  opposite the one on the other side. This works on a stock rig too, without building her anew. The pulleys of sheets are moved in the same way. The anchor's winch stays where it is.
  Without the mod, the winches and pulleys of a stock rig are back in their old places.
- **The shipbuilder's hammer:** half as large again as a common one, and does all that one does. Every shipyard sells it, on the
  table with the yard's papers, by day. Without the mod it is a common hammer.
- **Shrouds:** masts over 8 m need them, and get them by themselves. Set how many and where, and whether they have rungs to climb.
  To put the foremost one on the railing, or anywhere else on the hull, press **Click where they go on the ship...** and click there: the
  others follow, and so does the other side. **Place them for me** goes back to the mod's own choice.
  If you don't want the rule, set `Require shrouds` to false in the mod's config.
- **Crow's nests** on any mast, at the height and size you like. Click one from the rungs to climb in, and from inside to get down.
- **Deck:** move the ship's own helm and bilge pumps, or add more helms, like hers or like another ship's, mods' ships too: anywhere someone can get at them, turned, tilted
  and at 40 to 200% of the size. All of them turn the same rudder, and the one you take hold of has it. The
  button shows a helm's gearing: at 7:1 the wheel turns 7° for each degree of rudder, which is finer and slower than 3:1.
  On a ship with a tiller you can then hide that, or keep it and steer with either.
  The brig's cargo racks and the medium junk's canvas cover can be moved too. The racks move as one,
  and cargo on them stays where it is, so take it off first. A cover keeps its height while you drag it.
- **Names:** give a mast, a stay or a sail a name of your own, in the field above its sliders. The window still says what it is made from.
  Virtual Crew shows your names for the sails (0.4.9 or newer), unless you gave them others there.
- **Designs:** keep a rig in a file, put it on again later, or give it to someone with the same ship. What you leave unconfirmed is
  kept there as "Unfinished". The files are in `BepInEx/config/ShipBuilder/designs`.
- The buttons Port, Starboard, Bow, Stern, Top and Focus take the camera there; the same one again goes back.
- Scroll to come right up to what the mouse is on. Hold the right button to move the view.
- The mast, stay, sail or fitting you have selected is outlined in blue-green on the ship. A winch is, along with the sail it works.
- The yard's own panel at the bottom tells the area and swing of the sail you have selected, as it does for a stock rig.
- What you are about to add is shown in green where it would go: masts and sails in a list, shrouds on their button, a stay from its
  first end to the mouse, and a winch, with its twin, under the mouse.
- Whatever keeps the rig from being finished is outlined in red. Click a problem to go to it; many have a button that solves them.
- The yard's **Confirm** keeps the rig. **Cancel**, or leaving, gives the ship back as she came in.

It works on all the game's own ships, and on ships of other mods whose masts are parts of their own, such as the Harun al-Rashid
and Lowland Craft's. The rigs of the Swan and the Cygnet are each made in one piece: start those from a bare hull, as their own masts
can't be copied or moved one by one. The bowsprit goes with the rig.

Building is free, sails included. If you'd like to try prices, set `Charge for building` to true in the mod's config: everything you
build is then on the yard's bill, at prices worked out from the game's own, and you get half back for what you take off.

## If something goes wrong

With [Black Box](https://github.com/JohnGilb/SailwindBlackBox) installed (Virtual Crew brings it along), press **Report issue** in the
window, or Ctrl+F12 anywhere. The report holds your rig and what you did in the editor. Attach it when you report a problem.

## Building from source

You need Sailwind 1.0.7 with [BepInEx 5](https://github.com/BepInEx/BepInEx). Give the game's folder if it isn't the default one:

```
dotnet build -c Release -p:SailwindDir="C:\path\to\Sailwind"
```

Then copy `bin/Release/ShipBuilder.dll` to `BepInEx/plugins/ShipBuilder/`. More in [docs/Development.md](docs/Development.md).

## License

[MIT](LICENSE)
