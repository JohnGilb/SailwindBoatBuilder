# Ship Builder 0.2.1 Alpha

Fixes only. Rigs you built with 0.1 or 0.2 carry over. **This is still an alpha: copy your saves before you try it.**

**Fixed**

- The Starling couldn't be rebuilt with her topmast or her brig rig fitted. Both work now, and those masts can go on other ships too.
- A crow's nest ordered in the yard's own menu, on a ship with a built rig:
  - On a mast you hadn't moved, it only showed up (or went away) at a later change. It now does so at once.
  - On a mast you had moved, you paid for it and never saw it. It is no longer charged. Add nests for those masts in Ship Builder's window.
- A crow's nest you had taken off in the yard's menu could come back when you moved its mast.
- A mast or fitting dragged across a step in the deck and back could end up on the wrong deck.

**Known limits**

- Ships whose masts are drawn as part of the hull (Swan's, Harun al-Rashid) can't be rebuilt.
- If you take the mod out, a ship you built has her stock masts back, without sails. Put it back in and your rig returns.

What's new since 0.1 is in the [0.2.0 notes](https://github.com/JohnGilb/SailwindBoatBuilder/releases/tag/0.2.0).

## Install or update

You need Sailwind 1.0.7 with BepInEx 5. Unzip `ShipBuilder.zip` into `BepInEx/plugins`, over the old one if you have it.

[Black Box](https://github.com/JohnGilb/SailwindBlackBox/releases) is optional, but please have it for the playtest: it makes the problem reports. Virtual Crew brings it along.

If something goes wrong, press **Report issue** in the window, or **Ctrl+F12** anywhere, before you leave the yard if you can. Attach the report to an [issue](https://github.com/JohnGilb/SailwindBoatBuilder/issues).

AI tools were used in the development of this mod.
