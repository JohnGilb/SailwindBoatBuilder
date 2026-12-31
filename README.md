# Sailwind Ship Builder

A mod for [Sailwind](https://store.steampowered.com/app/1764530/Sailwind/) that lets you build a ship of your own from a bare
hull: put masts, stays and sails where you like, not only where the shipyard has a place for them.

**Early days:** there is no release yet, and saves may break between versions. Keep a backup of yours.

AI Tools were used in the development of this mod.

## Using it

In a shipyard, press **Build her freely** and start from the ship's present rig or a bare hull.

- **Masts:** add any mast from any ship. Drag it by its number, or set its place, lean, turn and size.
- **Stays:** click where a stay begins and where it ends: a mast, the deck, the bow. Drag its ends to move them. The window says
  whether it can carry a sail.
- **Sails:** hang any sail the yard sells, and set its height, size and colour. Winches are fitted for you.
- Whatever keeps the rig from being finished is outlined in red.
- The yard's **Confirm** keeps the rig. **Cancel**, or leaving, gives the ship back as she came in.

Not there yet: placing winches by hand, a price for what you build, and ships with a sail on the bowsprit.

## Building from source

You need Sailwind 1.0.7 with [BepInEx 5](https://github.com/BepInEx/BepInEx). Give the game's folder if it isn't the default one:

```
dotnet build -c Release -p:SailwindDir="C:\path\to\Sailwind"
```

Then copy `bin/Release/ShipBuilder.dll` to `BepInEx/plugins/ShipBuilder/`. More in [docs/Development.md](docs/Development.md).

## License

[MIT](LICENSE)
