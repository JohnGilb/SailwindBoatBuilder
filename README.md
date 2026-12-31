# Sailwind Ship Builder

Build a ship of your own from a bare hull: masts, stays, sails and winches placed freely.

At an early stage. In a shipyard, press **Build her freely**, then start from the ship's present rig or a bare hull:

- **Masts:** add any mast from any ship, drag it by its number on the ship, or set its place, lean, turn and size.
- **Sails:** hang any sail the yard sells, then set its height, size and colour.
- Winches are fitted for you, and undo takes back any change.
- The yard's **Confirm** keeps the rig once it is legal. **Cancel**, or leaving, gives the ship back as she came in.

New stays, placing winches by hand and the bill are still to come: for now, what you build is free. The design, with test
results, is in `D:\Repos\SailwindVirtualCrew\docs\ShipBuilder.md`.

In the yard all sails are shown set, at full size, and whatever keeps the rig from being finished is outlined in red
(`src/Outlines.cs`).

Debug builds can replace a running one: build with `-p:BuildName=ShipBuilderL2`, load the file in the game and call
`HotReload.TakeOver` with the assembly in charge.

## Playtest keys

| Key | Does |
|---|---|
| Numpad 1 | Puts you at the desk of the Gold Rock shipyard, from anywhere |
| Numpad 2 | Brings the small dhow to its berth (go there first, so that the yard is loaded) |
| Numpad 3 | Gives you 100,000 Al'Ankh Lions |

They really change the running game, so a save keeps it. Debug builds have them on, release builds off; the setting is
`Playtest keys` in `BepInEx/config/com.zorkinian.shipbuilder.cfg`.

## Code

- `ShipLayout` is what gets saved: masts, stays, sails and winches, as JSON in the game's save.
- `StockRig` writes a ship's stock rig down as a layout.
- `Rig` builds a layout on a ship and hides her stock rig. `Rig.Convert`, `Rig.Install` and `Remove` are the ways in and out.
- `BuiltMast` keeps winches by sail and lays them out the way the game reads them.
- `StayMath` works out where a stay runs, and `StayMesh` makes its rope.
- `WinchNeeds` counts the winches each mast needs, and `LayoutRules` says what makes a rig illegal. Both read the game through
  `IRigCatalog`, so the tests can do without it.
- `LayoutEdits` makes changes to a layout, and `WinchPlacer` fits the winches that are missing. Both read the ship through
  `IHull`, which `Hull` answers from the copy of her that people walk on.
- `EditSession` is a Captain at work in a yard, with undo; `EditorWindow` shows it. `YardPatches` hold back Confirm and keep the
  mouse to our window. `ExpansionLook` carries what Shipyard Expansion lets one change on a sail.
- `Records` ties layouts to the game's customization records and to the save.
- `RigPatches` holds the hooks.
- `Proof` has fixed rigs for the kakam.

A ship with a sail on her bowsprit can't be converted yet. The build doesn't copy anything into the game.
Build with `dotnet build`; `-p:BuildName=<name>` gives the DLL another name, so that several builds can be loaded into one
harness session. To load it at start: `vc-harness launch --plugin "ShipBuilder=<folder with the DLL>"`.

`dotnet test Tests` checks the rules, without the game running.
