# Ship Builder 0.2.0 Alpha

Rigs you built with 0.1 carry over. **This is still an alpha: copy your saves before you try it.**

**New**

- **Prices, if you want them.** Everything you build is free, now sails too. Set `Charge for building` to true in the config to try prices:
  masts, stays, sails, crow's nests and moved fittings then cost money, at prices worked out from the game's own, and you get half back
  for what you take off. Tell us if a price seems wrong.
- **Shrouds** for every mast, with rungs to climb if you like. Masts over 8 m now need them, and get them by themselves. Masts you
  built in 0.1 are let off until you change them. The rule can be switched off (`Require shrouds`).
- **Crow's nests** on any mast. One that a mast already has goes along when you move it, also Shipyard Expansion's. Click one from the rungs to climb in, and from inside to get down.
- **Deck:** move the ship's own helm and bilge pumps.
- **Designs:** keep rigs as files, to use again or to share. An order you cancel is kept as "Unfinished".
- Camera buttons: Port, Starboard, Bow, Stern, Top, Focus.
- Click a problem to go to it. Many have a button that solves them.
- Masts are listed by size, and what the mouse is on in a list is shown in green on the ship.

**Fixed**

- With the mod of a sail taken out, that sail and the ones after it on its mast were lost at the next save. They now stay in the save
  until the mod is back.
- Dragging a mast took along every winch it passed.
- The Starling's own stays were refused, and her main mast couldn't be moved.
- With Shipwright and Transport installed, the rig was rebuilt twice a second in the shipyard.
- Bowsprits could end up on the ship twice.
- Going back to stock masts undid parts and paint you had already paid for in the same visit.
- The yard's own menu let you buy a sail for one of our masts, which then vanished. Sails for these masts come from our window now.

**Known limits**

- Ships whose masts are drawn as part of the hull (Swan's, Harun al-Rashid) can't be rebuilt.
- If you take the mod out, a ship you built has her stock masts back, without sails. Put it back in and your rig returns.

## Install or update

You need Sailwind 1.0.7 with BepInEx 5. Unzip `ShipBuilder.zip` into `BepInEx/plugins`, over the old one if you have it.

[Black Box](https://github.com/JohnGilb/SailwindBlackBox/releases) is optional, but please have it for the playtest: it makes the problem reports. Virtual Crew brings it along.

If something goes wrong, press **Report issue** in the window, or **Ctrl+F12** anywhere, before you leave the yard if you can. Attach the report to an [issue](https://github.com/JohnGilb/SailwindBoatBuilder/issues).

AI tools were used in the development of this mod.
