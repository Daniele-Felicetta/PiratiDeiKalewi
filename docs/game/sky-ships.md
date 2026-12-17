# The pirates' island-ships

Request of 15 December 2026, for Pirati dei Kalewi: the flying islands are real flying ships. Nobody knows what holds them up, and
the only way to move one is men hauling it from below. Pirates sail their own island-ships across the desert: they follow their
course and try to attack the player. An island has at least one floor inside it and another floor built underneath. Asked of the
maintainer: the ships never run out, because new ones keep appearing in the desert before the player notices them. The five islands
anchored in the sky were only tests, so they are no longer built. The men who haul a ship can be killed. Ships attack with
broadsides, boarders, bombs and short chases. A ship can be boarded from below and taken.

The rules that need no engine are in `godot/Rules/Desert/DesertSkyShips.cs`, `.Voyage.cs` and `.Rock.cs`, checked by
`tools/desertlab` (suite `ships`, or `--ships` alone). The game side is in `DesertSkyIslandSystem.Ships.cs` (sailing, haulers, crew,
raids) and `DesertSkyIslandSystem.ShipLooks.cs` (what a ship is made of).

## How it plays

* **Coming and going.** The first ship comes after 18 s, then one every 55 to 95 s, up to three at once. A ship starts 340 m from a
  standing captain, behind or to the side of where they look, with at least 200 m to the rest of the standing party. Its course passes
  18 to 60 m from that captain when the way is clear. Near the player's island it instead aims to pass 180 m from the island's centre.
  Ships give way to a hull ahead. A ship is gone once it is 720 m from everybody, unless someone is aboard. A new run sweeps all the
  ships away. Distant ships draw their haulers' ropes with two segments; close ships use eight. Dynamic desert wind (`DesertWind`)
  boosts sails; the player's deck cannons (`IslandCannonNode`, with aiming barrel and ballistic arc preview) fire round shot or chain
  shot (`DesertShipBattle`) to slow, burn (visible fire and smoke below 35% hull) and sink enemy hulls. Sinking a ship crashes it into
  the sand and drops its unlocked weapon chest and hold cargo as salvage on the dunes. Night storms can summon a *Galea della Tempesta*
  (double doubloons before dawn), and after three ships are taken or sunk the Commodore's *Ammiraglia* appears (1.25× scale) with a
  naval trophy (`PirateEvents`).
* **Hauling.** Six haulers (*alatori*) walk on the sand ahead of the bow in two files. Each pulls his own rope, made fast to a
  cleat at the bow, at about forty-five degrees. Each man hauling adds 0.58 m/s: six make 3.5 m/s, slower than a captain's run.
  Near a captain (125 m) each hauler is an enemy, and far from everyone he is a figure again. If he is hurt or a captain comes
  within 7 m, he drops the rope and fights with his knife. He takes it up again once his quarry has been 26 m away for 4 s. A
  hauler who is fighting or dead pulls nothing, and with none left on the ropes the ship stops.
* **The course.** A ship turns at 5° a second. Its course bends around what stands on the sand ahead, so its haulers walk around
  buildings. Its height follows the sand and the buildings under it, keeping 12 m of air under the hull's belly; it rises at
  1.6 m/s and sinks at 0.8.
* **The hunt.** A ship sights a captain within 240 m and hunts them for 45 s, steering for where they are going. It
  then returns to its course and hunts nobody for another 50 s. The first time, a banner (*NAVE PIRATA!*) says who it is and how to
  stop it.
* **Attacks**, once its crew is out (a captain within 170 m):
  * The broadside: four swivel guns on the hull, two to a side. Their fire is staggered so two guns do not strike on the same frame
    (1.8 s fuse, 7.5 s reload).
  * Bombs: the two grenadiers on the deck throw over the rail at a captain below within 45 m, every 6.5 to 9.5 s (and fight normally
    when a captain boards the deck). A bomb from above flies long enough to be tossed out rather than hurled down, and its fuse always
    leaves 0.8 s after it lands.
  * Boarders: when a captain is within 30 m of the hull (and fewer than three haulers are fighting), two boarders slide down ropes from
    its sides, at most four from a ship, every 28 to 40 s.
* **Boarding.** A rope hangs from a davit over the stern of the hull to the sand and trails behind as the ship sails, with a generous
  grab reach and cone. It is taken like any island rope (F, or the grapple) and puts the rider on the gun deck. A visible warm-air
  dust wake trails 28 m behind the stern so a wingsuit can climb straight onto the deck. From the gun deck the stairwell leads up past
  the hold to the deck. A ship carries whoever stands on it or in it as it sails and turns.
* **Taking it.** Eleven crew are aboard: the captain (a named boss with 650 health) and two grenadiers on the deck, two boarders
  and a powder monkey in the hold, and a harpooner and four gunners on the gun deck. Each one killed stays dead. While aboard, the HUD
  shows remaining crew per floor (deck, hold, gun deck); while nearby on the ground, it shows remaining haulers and hull health. Three
  shootable powder casks (two on the gun deck, one in the hold) can be detonated to blast nearby crew and damage the hull. With the
  crew gone the ship is taken: 90 doubloons go to the stores, the chest in the hold opens (a weapon of grade 3 or better), and three
  loads lie beside it to carry off. A taken ship stops.

## The three floors

In the ship's frame (y up from the deck, -z the bow):

| Floor | Where | What is there |
| --- | --- | --- |
| Deck | the top of the rock, about 39 × 47 m | two masts with black sails bellied towards the bow, the haulers' six cleats, a wheel at the stern, two lamps by the hatch |
| Hold | dug into the rock, floor at -5.20, 12 × 8.8 m, 3.2 m high | plank floor and walls, beams on two posts, casks and crates, two bright lamps, an explosive powder cask, the chest |
| Gun deck | a timber hull hung under the rock, deck at -10.4, 8.0 × 24.5 m with a pointed bow | bulwarks open at the four guns, the stern davit and its rope, two explosive powder casks, two bright lamps; posts and chains hang it from the rock |

The **stairwell** (4.2 × 8.0 m, z 2.2 to 10.2) goes from a hatch in the deck to the gun deck. It has four wide flights of 2.60 m at
29.5°, turning at landings at each end, with a spine wall between them and a lamp over every landing. The hold opens off the
bow landing at the end of the second flight, and the gun deck off the bottom one. A coaming surrounds the hatch, open at the bow
side, and a rail guards the pit beside the first flight.

**The rock** is the player's island shrunk to 0.34 of its size, in four designs from the world's seed. It is worked so that it holds
the floors (`DesertSkyShips.Carve`):

* Under the hold, the underside is let down into a keel, so the hold never shows through it.
* Over the hull it is cut flat into a sole at -7.4, leaving 3.0 m over the gun deck and clear air for the guns.
* The stairwell's two holes are cut exactly, with every triangle of the deck and of the underside clipped back to the well's edge.

Roots and lanterns hang under the rock only where it was left alone.

The crew walk all three floors on a navigation mesh baked once for each design. It moves and turns with the ship.

## Code

* Rules: `DesertSkyShips.cs` holds the floors, guns, crew, haulers, cleats and loot. `.Voyage.cs` holds the course, turning,
  detour, height and pace. `.Rock.cs` holds the shrinking (shared with the old islands), the keel, sole and holes, and the queries
  the lab uses.
* `DesertSkyIslandSystem.Ships.cs`:
  * `SkyShip`, a `SkyIsle` that sails. Its rope hangs from the hull and it is "on deck" on any of its floors.
  * Spawning, sailing and carrying.
  * The haulers, both figures and bodies, with their ropes.
  * Manning, the hunt, raids, taking and sinking.
* `DesertSkyIslandSystem.ShipLooks.cs` builds the stairwell, hold, hull and deck works, and caches each design.
* `SkyIsle` now has a frame that turns (`WorldOf` / `LocalOf`), and its rope trails behind as the island moves.
* Director (`DesertEnemyDirector.Ships.cs`):
  * A guard spawned at once.
  * `CarryHolding`, which moves a place's guards and finds with it.
  * Grenadiers whose bombs leave from the rail (`ThrowFrom`).
  * Haulers, and boarders dropped from the hull.
* Kit: `EnemyBehaviorKind.Hauler`, `EnemyRig.Throw`, `EnemyRig.Carry`.
* Body: `HaulerBody` in `DesertCreatureModels.Corsairs.cs`.
* Checks:
  * `tools/desertlab` (`ShipChecks.cs`).
  * `tools/combatlab` (bombs from above; haulers come only with ships).
  * `-autotest` (`DesertBootstrap.SelfCheck.Ships.cs`): a ship sails and keeps its air, its crew comes out, its broadside strikes,
    its floors are joined for the crew, the hatch opens, it carries the player, it stops without haulers, it is taken and it goes.
* Photos: `-shipshots FOLDER` (with a window) shows the ship from afar, the side, the bow, under it, among the haulers, on the deck,
  down the hatch and the stairs, and in the hold and the gun deck.

## Not done yet

* Nobody has played it yet: the pace of the ships, how often they come, and the damage they do are guesses.
* The anchored islands' code (`DesertSkyIslands.Place`, the columns of rising air, the lines between islands) is still there, and
  the desert lab still checks it, but the game no longer builds it.
* A taken ship cannot be sailed by the player.
* In network co-op the ships are not shared.
