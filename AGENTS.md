# Working agreements (any agent)

This repository is **Pirati dei Kalewi**, the pirate edition of Prying Eyes, and holds the Godot game only. The map of the documentation
is `docs/README.md`.

1. **No Unity.** There is no `unity/` folder and none comes back (`tools/godot_kit.py check` fails on it). The code came from the Prying
   Eyes repository, where the Unity game still lives, but this repository is a project of its own: it started from that repository's
   `claude/pirati` branch and carries none of its history, so there is no merge from there (git refuses: unrelated histories). Copy over
   the files you need instead; whatever lands under `unity/` is moved to its place here or dropped.
2. **Rules** (`godot/Rules`): the game's logic that needs no engine; no Godot types. New logic of this kind goes there, with its checks in
   a lab under `tools/`.
3. **Libraries** (`godot/Libraries`): reusable, no engine, no game names.
4. **Kit** (`godot/GodotKit`): Godot code that knows no game.
5. **Assets** (`godot/DesertPrototype/assets`) are the originals, committed with their `.import` files. After adding a texture run
   `python tools/godot_kit.py fix-imports`.
6. **Before committing** run `python tools/check.py`. Stage the exact paths you changed.
7. **Words the player reads** go through `Edition.T` / `Edition.F`, with the pirate wording in `godot/Rules/Editions/PirateText.cs`
   (`docs/game/pirates.md`).
8. **Saves** survive every version (`docs/engineering/save-system.md`): a change of shape or meaning bumps the version and adds one tested
   migration. Automated runs never touch the player's characters.
9. Do not push or publish this repository unless the maintainer says so.
10. The maintainer writes in Italian; reply to them in Italian. Keep code, identifiers and docs in English.
11. Documentation: one topic per page, in English, listed in `docs/README.md`, paths relative to the repository root (never this
    machine's). A change that alters what a page says updates the page in the same commit.
