# Defects plan

What is known to be worth improving, what was verified and what is still to audit. Written on 11 December 2026.

> The code audit has **not** been done: the parallel auditors failed at once on an exhausted quota. This page holds only what was checked
> by hand. There are no confirmed gameplay defects yet. `python tools/check.py` now passes in full (12 of 12) with .NET 10 and
> `DOTNET_ROLL_FORWARD=Major`, since the labs target net8.0.

## What was checked

| Check | Result |
| --- | --- |
| `python tools/godot_kit.py check` (project boundaries) | ok |
| `python tools/pirate_text.py check` (pirate wording) | ok |
| Python unit tests (32) | 31 ok, 1 failed: `test_plan_fingerprint` |
| Build of `godot/DesertPrototype/DesertPrototype.csproj`, offline | ok, 0 errors, 1 warning |
| The nine .NET labs (admission, combat, desert, economy, magic, saves, survival, track, weapons) | ok, with `DOTNET_ROLL_FORWARD=Major` |

The failed test and the labs failed for the environment, not the game: the machine had no network, so the package
`Microsoft.NETCore.App.Host.linux-x64 8.0.34` could not be resolved, and only SDK 10 was installed. They must be run again with
`python tools/check.py` on a machine with the .NET 8 SDK and a network.

## Leads

Both code leads were checked and are **not defects**:

1. **Warning CS8625** at `godot/DesertPrototype/Scripts/DesertSiteBuilder.cs` (`RoomBoxFromPlan`): `RoomSurfaces surfaces = null` is an optional
   parameter in a project with nullable references disabled. The warning is harmless and nothing can throw. Not a defect.
2. **"ERROR: shader failed"** in the output of the Python tests is a string made up by `tools/test_godot_kit.py` (line 231) to check how
   the build helper reports Godot errors. No shader fails. Not a defect.
3. **Churches of the desert keep their gothic shapes.** Already listed as "Not done yet" in [pirates.md](../game/pirates.md); a known gap,
   not a hidden bug.

## Defects found

Each entry: where, what happens, why, effect on the player, severity. Found by reading the code; none of them was reproduced in the game.

### D1. A trip can lose its loot if the bank is full (Low) - FIXED

* **Fixed:** `Extract()` and `Fail()` now deposit into the bank first and empty `Carried` only after the deposit succeeded; if the bank
  refuses, the exception is thrown and the trip is exactly as it was. Four new checks in `tools/economylab/Program.cs`
  (`EXPEDITION_EXTRACT_FULL_BANK_*`, `EXPEDITION_FAIL_FULL_BANK_*`) cover both. The economy lab passes. Run against the old
  `Expedition.cs`, three of the four fail (the other, `EXTRACT_FULL_BANK_THROWS`, already passed), so the fix is what makes them pass.
* **Original finding, where:** `godot/Libraries/Economy/Expedition.cs`, `Extract()` and `Fail()` (before the fix).
* **What:** both empty the carried ledger first (`Carried.TakeAll()`) and only then deposit into the bank (`Bank.Deposit(...)`). `Ledger.Deposit`
  throws an `OverflowException` before moving anything when a balance would pass `int.MaxValue`. When that happens the loot has already left
  `Carried`, never reaches the bank, and `Active` stays `true`.
* **Why:** the order is wrong. The ledger promises "a deposit that would overflow changes nothing", but the trip as a whole does not keep
  that promise.
* **Effect:** a player who already holds about two billion of one resource loses the carried loot of that resource on extraction or on
  death, and the expedition stays open. Hard to reach in play, so Low.
* **Fix (done for D1, see above).**

### D2. The last-resort placement of a sky island checks nothing (Low, latent) - PARTLY FIXED

* **Done:** before the unchecked last resort, `Place()` now tries two more stages with a wider search (`WideTurns`: bearings up to ±90°,
  `WideFarther`: up to 220 m farther), at 45 m and at 90 m higher. Only a world where all of them fail still reaches the unchecked `Put`.
  The islands of every world that already found a place are not moved.
* **Not done:** the last resort itself is still unchecked, and no seed that needs it is known, so the new stages are not proved to be
  needed. The desert lab passes in full after the change (120 islands, `SKY_ISLANDS_ROPES_REACH_DRY_OPEN_GROUND`: 0 feet in a lake or
  against a building), which says the fallback is not reached by those worlds. To close it: run `tools/desertlab` over many more seeds
  than 8 and see whether any island still ends up unchecked.
* **Original finding, where:** `godot/Rules/Desert/DesertSkyIslands.cs`, `Place()` lines 85-89.
* **What:** an island is placed by `Settle`, which tries 55 positions and accepts the first one that `Clear` approves (off the way of the
  player's island, 130 m from the others, high enough over the sand and over what stands on it, and with the foot of its rope on dry
  ground with no building within 7 m). If that fails it tries again 45 m higher. If that fails too, `Put(isle, bearing, far, floor + 90f)`
  puts it at the plan's own position without calling `Clear` at all.
* **Why:** the comment says "higher up there is always room", which is true of the vertical clearance only. The other conditions do not
  depend on height: the rope foot can still be in a lake (`DesertWorld.LakeAt`) or beside a building (`SitesNear`), and the island can sit
  on the route of the player's island or near another island.
* **Effect:** on a seed where all 110 tries fail, a rope would hang over water or inside a building, so the island could not be reached
  on foot, or it would block the island-ship. I did not find such a seed: it is not known whether one exists.
* **Why it is not caught:** `SkyIslands` in `tools/desertlab/IslandChecks.cs` runs 8 seeds (3 in quick mode) times three growths,
  and only checks the result, so the fallback is exercised only if one of those seeds happens to need it.
* **Fix:** in the fallback, keep the last position that failed only for height, or keep trying other bearings at the higher floor, and
  make `Place` report (or the lab fail) when an island ended up unchecked. Run the lab over many more seeds once to see whether the
  fallback is ever used.

## Improvements to consider

Not defects: things that could be better. Each says what was checked and what is only an idea. I looked at code, data and the other pages,
not at the game running, so every point about how something *looks* needs a look at the game before work starts.

### Models

* **M1. Weapon models are the originals; only the names are pirate.** `PirateText.cs` renames 20 of the 30 weapons (`ROSARIO` becomes
  `GOMENA`, `SALTERIO` `SARTIAME`, `GLORIA` `CORSARO`, `SERAFINO-18` `PAPPAGALLO-18`, and so on), but the 30 meshes in
  `godot/DesertPrototype/assets/Models/Armi/` are the ones of Prying Eyes (`bolt_rosario`, `lmg_salterio`, `br_gloria`,
  `mp_serafino`...). The only weapon model the edition touches is the censer, to take the cross off its stock
  (`DesertModelMaterials.cs` line 24). Checked: the file names and the code. Not checked: how each one looks; the shapes may carry
  religious details (a cross, a rosary, an angel) under a nautical name. Idea: look at all 30 in the weapon photo test, list the ones
  that still read as religious, and give them a pirate silhouette or a material variant, as was done for the censer.
* **M2. `PUPILLA`, the eye-rifle, has no pirate name or look.** It is the grade 5 weapon: a rifle "with an eye in place of the muzzle"
  ([weapons.md](../game/weapons.md)). `pirates.md` says eyes are avoided on purpose (round ports in twos and threes, the wheel where the
  eye watched), yet this weapon is neither renamed nor remade. Ten weapons have no pirate name in all (`TARANTOLA`, `BREACHER-12`,
  `LANCE-7`, `MARTELLO-12`, `SENTINELLA`, `CAMPANA-249`, `SPORA`, `PUPILLA`, `RONDA-9`, `ARGINE .45`). Most are neutral words, so that
  may be fine; `PUPILLA` (an eye) and `CAMPANA-249` (a church bell, though a ship has one too) are the two to decide.
* **M3. The flying eyeball enemy is the Prying Eyes one - DONE (14 December 2026).** The eye of Prying Eyes is, in the pirate edition, a
  frigatebird, the Fregata, built in code with the same flight numbers (`DesertCreatureModels.Frigate.cs`, `DesertBestiary`; see
  [pirates.md](../game/pirates.md)). The jellyfish stays, with its own model and the rig that animates it ([medusa.md](../game/medusa.md)).
* **M4. The crew are the monk body with a hat.** `Buccaneer`, `Captain`, `Commodore`, `Flogger` and `Scurvy` strip the monk's accessories
  and add a tricorn, a cutlass, a sash and a coat colour; the body and the animations are the monk's ("same bodies and animations"). The
  hooded silhouette is what a player reads from afar, so the five kinds may be harder to tell apart than they are in Prying Eyes. Idea:
  a short test that photographs the five at 30 m and 60 m side by side, then give the worst pair a different body shape or posture.
* **M5. Known leftovers.** The churches keep their gothic shapes ([pirates.md](../game/pirates.md)), and [flying-island.md](../game/flying-island.md)
  lists "what still looks made up": the well in the churchyard, the lines on the slide, the smooth trunks of the dead trees. All were
  left on purpose and are still there.

### Gameplay

* **G1. The pirate edition changes how things look, not how they play.** The island-ship that a crew hauls is the one real change in the
  verbs (it moves only when hired men pull it). Weapons, enemies, perks and the loop are the same numbers under new names. Idea, to
  decide with the maintainer: one or two mechanics that use the sea theme, such as the wind or the crew size changing the speed of the
  island, boarding the sky islands from the ship, or a cannon that only the island carries. Partly done on 14 December 2026: the islands
  in the sky have swivel guns that fire on whoever comes near, columns of rising air that carry the wingsuit up to every island, lines
  between the islands that are ridden like the ropes, and crews that stay dead ([pirates.md](../game/pirates.md)).
* **G2. Pace and balance were never played by a person.** The docs say so in several places: prices, jobs and the market of the cathedral
  ([cathedral-and-catacombs.md](../game/cathedral-and-catacombs.md), "Not verified: a human playthrough"), the new ways down from the
  island (how riding off the rim and the wingsuit feel from 170 m: [flying-island.md](../game/flying-island.md), "Not verified"), the
  plane's whole way back, the map with a second player in split screen or co-op ([map.md](../game/map.md)), and the controller
  ([controller.md](../game/controller.md)). Idea: one scripted playthrough checklist for each, played by the maintainer, with notes on
  what felt slow, cheap or unfair.
* **G3. Online co-op is not played by any check.** Said in [medusa.md](../game/medusa.md) ("online co-op (no check plays it)"), and
  track mode was run only between two processes on one PC, never over a real network ([track-mode.md](../game/track-mode.md)). Idea:
  two instances on one machine, one hosting, joined by the other, with the same checklist as G2.
* **G4. Saves while playing with others.** A suspended expedition can only be saved when playing alone, never in split screen or online
  ([saves-and-characters.md](../game/saves-and-characters.md), line 91). A long co-op session cannot be paused and resumed.

## Read and found sound

Read in full, no defect found; do not read again unless the code changes.

* `godot/Libraries/Saves/SaveStore.cs`: atomic write, `.bak`, quarantine, nothing deleted, a save of a newer game is never overwritten.
* `godot/Libraries/Economy/` (`Ledger`, `Market`, `Bundle`, `LootTable`): payments and purchases are atomic, inputs are validated.
* `godot/Libraries/Survival/WaveSchedule.cs` and `godot/Rules/Characters/Leveling.cs`: the level is always derived from the experience;
  the inverse formula is corrected by two loops, so it is exact.
* Every `Asin`/`Acos` in `godot/` has its argument clamped, or a bound that keeps it in range (`DesertClock.Evaluate` uses 0.94 of the sine).
  `FloorBuilder.Theatre.cs` line 968 is fine as long as the tower radius is above 0.33 m; not checked against the radius values.
* `godot/GodotKit/CoopSession.cs`: lengths clamped, values checked finite, positions clamped to the world.
* `godot/Rules/Admission/` (`SessionRoster`, `SessionAdmission`): seats, capacity and the join token are validated; a peer can only act
  for its own seats.
* `godot/Rules/Track/Career.cs`: prices, purses, tuning shares (they add up to the 41 % the comment says) and the forgiving parser of the
  career book are consistent.
* Every delayed `CreateTimer(...).Timeout` that frees a node (`EnemyRig`, `HitscanShooter`, `DesertEnemyDirector`, `DesertMagicController`,
  `VehicleBikeRig`) checks `IsInstanceValid` first, and every `LookAt` has a guard against a zero-length direction, except possibly the
  laser of `SniperRig.UpdateLaserAndGlint` when the ray hits at the muzzle itself: at worst one error line in the log, not counted as a
  defect.
* The numbers of the sky islands (chest grades 2/3/4, coins 40/60/150/25) match [pirates.md](../game/pirates.md).
* No `TODO`, `FIXME` or stub in `godot/` or `tools/`; the only empty `catch` (`SaveStore.cs` line 256) is deliberate, while removing a
  temporary file after a failed write.


## Steps

1. Run `python tools/check.py` with the .NET 8 SDK and a network, and record the real failures of the labs.
2. Reproduce the shader error: find the shader, read Godot's full message, fix it.
3. Fix the warning at `DesertSiteBuilder.RoomBoxFromPlan`.
4. Audit the code, one area at a time, looking only for concrete bugs with file, line and player-visible effect:
   * lifecycle, saves and economy;
   * combat, enemies and magic;
   * flying island, vehicles and physics;
   * co-op, input and HUD;
   * world, shaders and audio;
   * pirate edition, wording and export.
5. For each confirmed defect, make the smallest fix and run `python tools/check.py`. Logic that needs no engine goes in `godot/Rules` with
   its check in a lab under `tools/`; a change to what a save holds bumps the version and adds one tested migration
   ([save-system.md](save-system.md)).
