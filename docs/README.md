# Documentation

The [project README](../README.md) says what the game is and how to run it.

## Engineering (`engineering/`)

| Page | What it covers |
| --- | --- |
| [godot-kit.md](engineering/godot-kit.md) | The reusable Godot 4 .NET kit, the game's project, the command line and the checks. |
| [save-system.md](engineering/save-system.md) | The save library and the rules for saves: the files on disk, what happens when one is read, how to change what a save holds without breaking old ones. |
| [defects-plan.md](engineering/defects-plan.md) | What was checked, the leads found (a null warning, a failing shader) and the steps to audit the game for defects. |
| [track-models.md](engineering/track-models.md) | The rider and the bikes drawn in Blender: the generators and the export. |

## The game (`game/`)

[pirates.md](game/pirates.md) says what this edition is. The other pages describe the design of the game it comes from, Prying Eyes, and
were written for its Unity version: their rules, numbers and looks are the reference for the work here; the scripts, tests and tools they
name are not part of this repository.

| Page | What it covers |
| --- | --- |
| [cathedral-and-catacombs.md](game/cathedral-and-catacombs.md) | The two zones: the cathedral to rebuild (works, market, blessings) and the catacombs below (branches, bosses, resources, satchel, extraction, death and remains, oboli). |
| [the-desert.md](game/the-desert.md) | The second way to play, chosen in the menu: an open, procedural desert with a day and night sky, buildings and towers made of the rooms of the floors, catacombs, bosses on the last floor, the cathedral as the base (armoury at twice the price, perk books and consecration as works), co-op, minimap and the way home, the motorbike, what is found where, how the world, the sand, the navmesh and the places are made, the decisions left to the developer, the checks. |
| [flying-island.md](game/flying-island.md) | The cathedral of the desert as a flying island, 170 m over the sand: it moves only when hired men pull it with ropes from the ground (each man costs points and materials; none at the start), the bell and its board, the lever, the rope that always reaches the ground and is ridden like the grappling hook, the hangar and the runway for the bikes and the plane, the lift that takes a vehicle down and up and the slide that is the way down for a bike or a person, the numbers, the decisions that were left to the developer, the code and what is verified. |
| [track-mode.md](game/track-mode.md) | The third way to play, chosen in the menu: a motorcycle race on a circuit drawn from a seed, with a physics model that leans, slides, wheelies and falls, a garage of nine bikes with a showroom, twelve named circuits with ghosts and records, computer riders on a racing line, a green, yellow and red driving line on the road with a braking sign on the dashboard, rider aids, nine licence tests, a championship of three cups, an optional career with money (bikes to buy and tune, prizes for races, medals and cups), a television replay, a map with a dot per rider and co-op for up to four people (the host's race, poses at twenty a second, the host's word on the results), how it is checked (the rules lab, the in-game tests, two processes) and what is not verified. |
| [pirates.md](game/pirates.md) | Pirati dei Kalewi, the pirate edition of the Godot version: the story of the island-ships, how to export it, how one switch changes words and looks, the island and its three choices, the names, the other islands in the sky (their crews, swivel guns, columns of rising air and the lines between them), what looks different (the frigatebird among it) and what is not done yet. |
| [saves-and-characters.md](game/saves-and-characters.md) | The characters a player makes and chooses (name, look, levels, counters, one cathedral each), how they are chosen in split screen and online, the expedition that can be suspended and resumed, old saves that are upgraded, the test profile, the checks. |
| [tower.md](game/tower.md) | The Tower: procedural floors and themes, the wave cycle (default) and the candle cycle (legacy), points, perks, shops, shrines, power-ups, themed enemies, controls, code map. The floors are now the levels of the catacombs. |
| [weapons.md](game/weapons.md) | The 28 weapons in 5 grades, per-weapon numbers, gunplay, sights, and the Blender to Unity pipeline. |
| [guardaroba.md](game/guardaroba.md) | The fourth theme (wardrobes, vampires, scissors, lava): its 17 new props, materials, how to make and photograph them again, how they reach the game (the kit saved in `Torre.unity`), where the rooms place them, traps and what is verified. |
| [textures.md](game/textures.md) | The wall, column and floor textures redone on 17 November 2026: the two checkerboard marble floors that alternate room by room, the stone column mesh, the luminance kept, how to make them again and check them. |
| [props-phase5.md](game/props-phase5.md) | Sixteen hotel and church props rebuilt in detail (chair, table, wardrobe, desk, shelf, pew, sarcophagus, hooded statue, range cooker, floor lamp, altar, font, choir stall and more): what each is, the modelling tools, the three levels of detail and how Unity groups them, how to make them again and what is verified. |
| [asset-audit.md](game/asset-audit.md) | Follow-up to the November asset audit, including the missing room-kit models, prop and material changes, before and after geometry counts, and decisions about replacements and variants. |
| [medusa.md](game/medusa.md) | The flying jellyfish: the Blender model (66,000 triangles, 240 bones), its textures, the code that animates it, the effects of its attack, how to make it again and what is checked. |
| [horde-variants.md](game/horde-variants.md) | The plague bearer, flagellant, statue and cardinal; blood. |
| [sky-ships.md](game/sky-ships.md) | The pirates' island-ships: they come without end, hauled over the sand by men who can be killed, follow their course and hunt a captain for a while; their three floors (deck, hold dug in the rock, gun deck hung under it) and the stairwell; broadsides, bombs and boarders; boarding by the stern rope and taking them; code and checks. |
| [corsairs.md](game/corsairs.md) | Pirati dei Kalewi's own enemies in place of the old ones: who replaces whom, the dune shark, the harpooner, the grenadier, the powder keg, the boarders, the drowned that get up again and the lookout parrot, their rules, bodies and checks. |
| [gunmen.md](game/gunmen.md) | The people who shoot: sand raiders and soldiers in powered suits in the desert (guards and patrols) and in the waves, the snipers of the towers (warning, range, how to dodge them), their weapons, models, co-op and checks. |
| [equipment-and-trials.md](game/equipment-and-trials.md) | Holy water and the music box, the trial of each wave, the glass eyes, the reliquary mine. |
| [door-traps.md](game/door-traps.md) | Fire and lightning levers on bought doorways. |
| [barrels-and-rising.md](game/barrels-and-rising.md) | Holy oil barrels, and enemies rising from the floor. |
| [chandeliers.md](game/chandeliers.md) | Chandeliers that fall when shot, and breakable lamps. |
| [power.md](game/power.md) | Floor power: emergency lights, the switchboard and its lever. |
| [map.md](game/map.md) | The map: a hand-inked dossier (minimap and big sheet), what each mark means, how a floor is revealed, the painter and its lab, the checks. |
| [cathedrals-and-annexes.md](game/cathedrals-and-annexes.md) | Cathedral halls and annexes of the survival layout. |
| [arms-and-magic.md](game/arms-and-magic.md) | The biomechanical arms and articulated left hand, the spells and weapon seals of the second hand, the secret book room and its two 19-node grimoires. |
| [characters.md](game/characters.md) | The four survivors (Custode, Dottoressa, Reporter, Cacciatrice): who is who, how the code animates them (legs, gait, weapon in hand, fingers), how Blender makes them and how to make one more, where they show (co-op partners, split screen, your own body). |
| [third-person.md](game/third-person.md) | The third-person view (setting *Prospettiva*): the camera behind the shoulder, why shots still land on the crosshair, how it is rendered, its check and what is not verified. |
| [feel-and-reflections.md](game/feel-and-reflections.md) | Room reflections, scoreboard, inspection, ragdolls, vaulting, hit reactions, light shafts, empty magazines, medals, adaptive music, surface impacts; in Godot, shots, impacts and blasts, and how an enemy takes a blow, leaps and falls. |
| [hud.md](game/hud.md) | The HUD: what is always on screen (the health medallion, the ammunition and weapon, the points, where you are) and what comes only when it matters, what was taken away on 30 November 2026, the safe frame of wide screens, the corner shades that follow the sun in the desert, how the pictures are painted in code and `HudReview`, the editor check that photographs it. |
| [display-and-menu.md](game/display-and-menu.md) | The hotel-register main menu, the five settings tabs (display, image, audio, controls, game), the guide, the tips and the pause screen. |
| [menu-music.md](game/menu-music.md) | The main-menu theme (a generated waltz for music box and organ) and the menu tones: how they are made, when they play, their loudness, what was measured and what was not listened to. |
| [controller.md](game/controller.md) | The XInput controller: how the game finds it, the mapping, menu navigation with it, the on-screen hints, the checks and what is not verified. |
