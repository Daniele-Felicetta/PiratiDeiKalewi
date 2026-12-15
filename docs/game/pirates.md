# Pirati dei Kalewi: the pirate edition

An alternative edition of Prying Eyes, with the same game and nothing religious or occult in it: island-ships, pirates and their gear
instead. This repository is that edition, made in Godot; Prying Eyes itself does not change.

## The story

The islands are giant, mysterious, and things grow on them. People use them as ships, but there is not enough fuel for one to move on its
own: a crew has to haul it. You choose your island, and it is you and your men.

## Running it

```powershell
python tools/godot_kit.py export-exe --pirati
```

The export preset `Pirati dei Kalewi` writes `godot/DesertPrototype/builds/pirati/PiratiDeiKalewi.exe`; it carries the feature `pirati`.
From the editor, or from any build, the argument `--pirati` asks for the edition too (`godot/DesertPrototype/Scripts/PirateEdition.cs`).

## How it is switched

`PryingEyes.Edition` (`godot/Rules/Editions/Edition.cs`, engine-free) answers once, at the first line told:

* a line the player reads goes through `Edition.T("...")` or `Edition.F($"...")`; the Godot kit's `Wording` uses the same switch;
* the pirate wording of each line is in `Rules/Editions/PirateText.cs`, keyed by the Prying Eyes line;
* anything else that differs asks `Edition.Pirate`.

`python tools/pirate_text.py report` lists the religious or occult lines that have no pirate version, `check` fails on any (the unit test
`tools/test_pirate_text.py` runs it), `wrap` wraps the lines that already have one. `tools/pirate_allow.txt` keeps the internal names that
stay as they are.

## Names

| Prying Eyes | Pirati dei Kalewi |
| --- | --- |
| The cathedral | L'Isola-Nave (the island-ship) |
| The catacombs | Grotte (the caves) |
| Oboli | Dobloni |
| Cardinale | Commodoro |
| The other creatures | the edition's own enemies, in their place ([corsairs.md](corsairs.md)) |
| Biblioteca (perk books) | Cambusa (bottles) |
| Altar of consecration | The ship's anvil |

The weapons, the places and the other lines are in `PirateText.cs`.

## The island-ship

The flying island is the ship, in place of the one that carried the cathedral:

* The building is planked as the upperworks of a ship: wooden boards, gun ports where the blind lancet windows were and stern-cabin windows
  on the front, railings for parapets and battlements, masts for the spire and turrets, lanterns on posts for pinnacles, a ship's wheel
  where the great eye watched (`Facades/FloorBuilder.Pirates.cs`, `FacadeKit.Cathedral`). Inside, plank walls and pale deck floors. Round
  ports in twos and threes are avoided: they read as eyes.
* Nothing is vaulted or pointed (`Rules/Plan/HubPlan.cs`). The barrel vaults are flat decks, so from outside the roofs are stepped decks
  with railings, and a mainmast stands on the great hall. Every arch is cut square and keeps the kind of window it is (its glass, its
  light). The front door is the door of the great cabin: red posts and lintel under a black board with the jack. Inside, doorways and
  windows are framed in timber and the beams of the deck run overhead.
* Its fittings: the captain's table for the altar, a painted galleon for the altarpiece, candles in bottles, a rum butt for the font, a
  common chest for the confessional, a wheel for the chandelier, a shanty stage for the organ, a helm for the pulpit, a strong room for
  the sarcophagus; the market sells bottles and kegs (`DesertPirateProps.Island.cs`).
* On the deck: three masts with their sails bellied towards the south, where the island is hauled, a bowsprit with its jib over the bow,
  and what grows on it (`DesertPirateIsland.cs`). The men at the ropes wear tricorns and kerchiefs. Where the island of Prying Eyes
  has an old graveyard, the ship keeps its stores: barrels, crates and mooring posts for the headstones, spare anchors for the
  crosses, snapped masts for the broken columns, cannons and strong rooms for the statues and tombs (`DesertPirateProps.Deck.cs`).

A captain chooses one of three islands (`Rules/Editions/PirateIslands.cs`), when the character is made or later with **Cambia isola** on the
characters screen:

| Island | What grows | Sails |
| --- | --- | --- |
| Isola delle Palme | palms, grass, flowers that glow | pale |
| Isola del Corallo | red coral trees, glowing flowers | red |
| Isola dei Funghi | tall mushrooms that glow, little caps | black |

The choice changes only what is seen: masts and trunks stand in the same places on all three. It is kept in the character's `extras`
([save-system.md](../engineering/save-system.md)). In network co-op the building stands on the sand, as in Prying Eyes, with no island.

## The other islands in the sky

Since 15 December 2026 the other islands in the sky are the pirates' island-ships, which sail the desert hauled by their men
([sky-ships.md](sky-ships.md)). The five anchored islands described below were the first tries. Their code is still there and
the desert lab still checks it, but the game no longer builds them (`DesertSkyIslandSystem.Build(..., anchored: true)` would).

Five smaller islands hang anchored over the sand around the start, off the way the island-ship sails, each with a rope from a davit down
to the ground (`Rules/Desert/DesertSkyIslands.cs`, checked by the desert lab; built by `DesertSkyIslandSystem*.cs`):

| Island | What is on it | Chest, coins |
| --- | --- | --- |
| Isola del Relitto | a wrecked ship; low and near, it can be glided to from home | grade 2 or better, 40 |
| Isola del Faro | a lighthouse whose beams turn at night | grade 3 or better, 60 |
| Isola del Teschio | a skull of rock and the Capitano senza porto, a boss; the highest and the farthest | grade 4 or better, 150 |
| Two growths | the palms, coral or mushrooms that the captain's own island does not grow | grade 2 or better, 25 |

* They are blue diamonds on the maps, and 25 seconds into a run a banner says so.
* Each has its crew, which comes out when a captain draws near up there. Every hand walks a beat of its own on the deck (at most 6 m
  round where it stands and 2 m inside the coast), and every hand is remembered: one that is killed, or that goes over the side, stays
  dead until the run ends, and so does the Skull's captain. Once none of the crew is left the island is taken and its coins go to the
  stores; only then is its hold put out round the chest (wood, steel and the rarer things, to carry off) and does the chest open, giving
  a weapon for nothing. Before, it says it is the crew's and opens once the island is yours.
* Swivel guns (*spingarde*) stand on their coasts, pointing out, either side of the one the rope hangs from (which faces the way the
  captains come): two on the Skull and the Lighthouse, one on the others
  (`Rules/Desert/DesertSkyIslands.Guns.cs`, `DesertSkyIslandSystem.Guns.cs`). Each has its gunner, a soldier on the Lighthouse and a
  raider on the others, who never leaves it. A manned gun turns on the nearest player standing 22 to 125 m away in its arc (not on its
  own deck, and with nothing in the way), lights its fuse (1.4 s of sparks and glow; the first time, a banner: *SPINGARDA!*) and fires
  a ball at 52 m/s that falls at 7.5 m/s², aimed where the target is going: 24 on a direct hit, 16 within 4.2 m of where it bursts.
  It reloads in 6 s. With its gunner dead it is silent for good.
* Beside each island a column of warm air rises from the sand, a whirl of dust at its foot and specks and streaks going up it
  (`Rules/Desert/DesertSkyIslands.Air.cs`, `DesertSkyIslandSystem.Air.cs`). A wingsuit that circles in it is carried up (within 14 m of
  its middle, at up to 11 m/s at its heart, as high as 30 m over the deck), so every island can be reached through the air, not only the wreck.
* Lines join the islands: the shortest set that links them all, each from a boom leaning out over the coast of the higher island down
  to a post on the deck of the lower. They are ridden as the ropes are, with the harness and its winch, either way. None crosses the
  way of the island-ship, passes by another island or comes within 10 m of the sand or of what stands on it.
* Masts, trunks, stems, the lighthouse and the wreck are solid; the camp lamps flicker.
* Down is by the rope, by a line, or by a jump with the wingsuit.
* From afar they and the island-ship cast their shadows on the sand (`desert_sand.gdshader`), so that they hang over the desert and do
  not look pasted on the sky.
* What was taken stays taken until the run ends.

## What looks different (Godot)

* Menus: not the hotel's brass on dark green but the desert at dusk: a sky going from indigo to the burning horizon, a low sun, streaks
  of cloud, far island-ships hanging on their ropes over three ranks of dunes (`PirateBackdrop`). The pages are patches of sailcloth
  (weave, sewn seams, a stitched hem, brass grommets with rope at the corners) written in tar-black ink with a signal-flag red, in
  Palatino; the chosen entry is a tarred plate with pale letters. The main page has a tall patch at the left, sealed in red wax with a K,
  and its picture is the player's island-ship with three masts under sail, a red pennant and lit stern windows, bobbing in the air while
  two crews on the dunes haul its ropes (`IslandShipPicture`); the motto and the tips are on a note pinned under it. The pause, leaving
  and falling have patches their own size. The guide, the tips and the headings speak of the crew and the log book
  (`DesertMenuArt.cs`, `DesertPirateMenuArt.cs`; the kit takes the colours and type from `MenuBranding.Palette` and what lies behind
  the pages from `MenuBranding.Backdrop`). `-menushots FOLDER` (with a window) photographs every page.
* Enemies: the edition's own seven come in place of the old creatures, each with its own body and way of fighting
  ([corsairs.md](corsairs.md)). Only the boss still wears the old body, dressed as the Commodoro with a bicorn, a white feather,
  epaulettes and a cutlass (`DesertEnemyLooks.Pirates.cs`). The old costumes (tricorns, bandanas, whips, the brass lantern, the
  frigatebird of `DesertCreatureModels.Frigate.cs`) remain in the code for the old kinds the self-check still tries, but no longer appear
  in play.
* Furniture: cargo, a lantern on a barrel, a sea chest and a cannon where the churches had pews, candelabra, kneelers and statues; the perk
  books are bottles on barrels; the dungeons' altar is an anvil (`DesertPirateProps.cs`). The closed rooms of the desert's buildings take
  the same pieces, with cargo for the choir stalls and a ship's wheel where the theatre's stage had its eye (`DesertRoomKits.cs`).
* Details: the mystery chest has a brass lock instead of an eye; the censer flamethrower loses the cross of its stock; the map marks a
  barrel and a ship instead of crosses (`DesertMapGen.cs`).
* Inside, the churches of the sand are forts and customs houses: their own stone, a deck underfoot, a wainscot of planks and timber
  overhead (`DesertInteriors.cs`).
* Buildings: a black flag on the church spires instead of the cross, a ship's wheel instead of the watching eye of theatres and towers
  and of the cross over the sanatorium tower (`Facades/FloorBuilder.Pirates.cs`), a skull and crossbones on the banners.
* The two grimoires are two sea charts, with four new icons; the stained glass shows a ship's wheel, a skull and a ship.

The painted art is made by `modelli/pirati/paint_plates.py` and `modelli/pirati/paint_glass.py` and committed in
`godot/DesertPrototype/PirateArt/`; the Prying Eyes export leaves that folder out (`export_presets.cfg`).

## Not done yet

* The churches of the desert keep their gothic shapes.
