# Development

- `ShipLayout` is what gets saved: masts, stays, bowsprits, sails and winches, as JSON in the game's save.
- `StockRig` writes a ship's stock rig down as a layout.
- `SparShape` finds the model of a stock mast or stay and measures it: on the mast, below it, or listed with its part (the Harun's).
  A model without a renderer is never drawn, so the timber one sees below it counts too (Lowland Craft's masts). When a measure
  changes, raise `ShipLayout.CurrentVersion` and teach `LayoutUpgrade` the old one, or saved masts move.
- `WholeRig` is for ships whose rigs are each one part, all masts drawn together (the Swan, the Cygnet). Those are hidden whole, and our parts go
  on the ship herself, as her mod drops masts it doesn't know from her own model.
- `Rig` builds a layout on a ship and hides her stock rig. `Rig.Begin`, `Rig.Install` and `Remove` are the ways in and out.
- `BuiltMast` keeps winches by sail and lays them out the way the game reads them.
- `StayMath` works out where a stay runs, `StayMesh` makes its rope, and `StayEnds` finds what the mouse makes an end fast to.
- `WinchNeeds` counts the winches each mast needs, and `LayoutRules` says what makes a rig illegal. Both read the game through
  `IRigCatalog`, so the tests can do without it.
- `LayoutEdits` makes changes to a layout, and `WinchPlacer` fits the winches that are missing. Both read the ship through
  `IHull`, which `Hull` answers from the copy of her that people walk on.
- `EditSession` is a Captain at work in a yard, with undo; `EditorWindow` shows it. `YardPatches` hold back Confirm and keep the
  mouse to our window. `ExpansionLook` carries what Shipyard Expansion lets one change on a sail.
- `WinchSpots` finds where a winch goes when one points at the ship, and `CloserYardCamera` lets one get close enough to see it.
- `WinchSeat` says how far from a mast's axis a winch sits: the timber's surface at that height and side (`MastTimber` measures it with a
  collider, as the thickness in `MastInfo` is the mast's greatest, crow's nest and all), and how deep that winch is behind its origin.
- `WinchHammer` moves winches outside the yard, with a hammer in hand. `MovedWinches` puts them there: on a rig of ours it changes
  the layout, on a stock rig it moves the game's own winch and saves that by ship.
- `PulleySpots` finds where the pulley of a sheet goes, and takes it along with its mast. `Pulley` makes the block one sees, and hides the
  builders' own once nothing goes through it. Only pulleys that were moved (`PointSpec.Placed`) get one of ours.
- `BigHammer` makes a shipbuilder's hammer of the game's, marked by its amount, which is saved. `HammerShop` sells it on the table
  with a yard's papers (`ShipyardDocuments`), also in ports of other mods; `HammerSpots` has the places to try. Any hammer still
  moves winches; `WinchHammer.Use` and `Look` are where that would change.
- `Bill` compares the rig with the one she came in with, and adds the difference to the yard's order. `Designs` keeps layouts in files.
- `DeckFitting` moves the ship's own helms, pumps, cargo racks and covers; `FittingEdits` has their rules. Racks and covers are parts
  one orders, known by their names (`...rack`, `...cover`), and the game itself names their shape in the walked copy.
- `HelmSpec` is a helm that was added, `HelmEdits` finds its place and has its rules, and `HelmBuilder` copies it from one of the
  ship's own, or from another ship's (`HelmSpec.From`). Any ship can have any of them. A tiller is a wheel to the game but has no stand, so it isn't copied.
  The sanbuq's post goes far below her deck, so a copy for another ship is cut off there (`HelmEdits.Foot`).
  `DeckFitting.ToLend` lists those: one of each look, and of mods' ships only a wheel one can see on a stand of its own (`Mounts`, `KnownToLend`).
  `NoTiller` switches that off, as long as an added helm stands on her. `AddedHelm` on its wheel keeps the wheels from working against each other.
- `Ghost` is the green shape of what isn't there yet; `EditorWindow.ShowGhost` says what it is for.
- `DeckGear` takes fife rails and the like off copied masts, by name or by shape, from what is seen and what is walked into.
  `MeshParts` splits and cuts meshes for it.
- `RailFinder` knows a mast's fife rail by its name, or as a bar that the mast's own winches stand on. `RailParts` takes those pieces off a
  copied mast or puts them elsewhere on it, `RailSpec` (`MastSpec.Rail`) says where, and `RailFrame` converts between the ship and the rail as
  its own ship has it. Winches on it are copies of the stock ones there (`RailInfo.Places`). Null on a mast with `KeepFittings`: as
  built. The hammer moves winches on and off rails, but doesn't change their kind.
- `WinchKinds`: an ordinary winch or loops of rope, told apart by mesh names (`Of`), and where to copy one from (`Model`): the ship, her
  masts' rails, else any ship, the brig first. Nothing extra is saved, as a `WinchSpec` already says which stock winch it copies.
- A part's `Name` is its identity and never changes: stays, saves, logs and Virtual Crew go by it. `Label` is the player's name, only to be
  shown. `CrewNames` offers the sails' labels to Virtual Crew (`CrewSails.AddNames`, API 1.4).
- `ShroudEdits` finds where shrouds go and which masts need them, `ShroudBuilder` makes them. `CrowsNest` has the nests.
- `StarlingClimb` tells the Starling's mod about the copies of her ratlines, by reflection, as she has a climb of her own. Without it the
  copies have the game's.
- `RigReport` puts the layouts and what is wrong with them in Black Box's problem reports. `BlackBoxClient` is a copy of the file
  in that mod's repository: change it there and copy it over.
- `Records` ties layouts to the game's customization records and to the save.
- `RigPatches` holds the hooks.
- `Proof` has fixed rigs for the kakam.

## Building

The build doesn't copy anything into the game.
Build with `dotnet build`; `-p:BuildName=<name>` gives the DLL another name, so that several builds can be loaded into one
harness session. To load it at start: `vc-harness launch --plugin "ShipBuilder=<folder with the DLL>"`.

`dotnet test Tests` checks the rules, without the game running.

Debug builds can replace a running one: build with `-p:BuildName=ShipBuilderL2`, load the file in the game and call
`HotReload.TakeOver` with the assembly in charge.

## Playtest keys

| Key | Does |
|---|---|
| Numpad 1 | Puts you at the desk of the Gold Rock shipyard, from anywhere |
| Numpad 2 | Frees the mouse and lists every ship in the world. The one you pick is brought to the yard's berth, and bought if she isn't yours (what you can't pay is a gift). A ship already there is put out to sea, 1.5 km off |
| Numpad 3 | Gives you 100,000 Al'Ankh Lions |

They really change the running game, so a save keeps it. They are off until one switches on `Debug hotkeys` under `Playtest` in `BepInEx/config/com.zorkinian.shipbuilder.cfg`.
