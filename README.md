# Pirati dei Kalewi

The pirate edition of Prying Eyes, made with Godot 4.7 (.NET): a first-person survival game on a procedural desert where the islands are
giant ships that a crew hauls, with nothing religious or occult in it. The story, the names and what looks different are in
[docs/game/pirates.md](docs/game/pirates.md).

## Build and play

Needed: Godot 4.7.2 .NET (with its export templates), the .NET 8 SDK and Python 3.10 or newer.

```powershell
python tools/godot_kit.py export-exe --pirati
```

The game is then `godot/DesertPrototype/builds/pirati/PiratiDeiKalewi.exe`. From the Godot editor, open
`godot/DesertPrototype/project.godot`; the argument `--pirati` selects the pirate edition.

## What is where

| Folder | What it holds |
| --- | --- |
| `godot/DesertPrototype` | The game: the Godot project, its scripts, shaders and assets (models, textures, data). |
| `godot/Rules` | The game's rules, with no engine: floors, desert, cathedral, combat, characters, track, wording. |
| `godot/Libraries` | Reusable engine-free libraries: layout, weapons, survival, economy, saves, racing. |
| `godot/GodotKit` | Reusable Godot code that knows no game. |
| `modelli` | The Blender and Python scripts that make the models and textures. |
| `tools` | The checks, the rule labs and the build helper. |
| `docs` | The pages, indexed in [docs/README.md](docs/README.md). |

## Check

```powershell
python tools/check.py
```
