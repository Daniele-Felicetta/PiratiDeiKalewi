# The corsairs: Pirati dei Kalewi's own enemies

In the pirate edition the monks, abbots and other creatures of Prying Eyes no longer come. Each time the game asks for one, one of seven
enemies of the edition's own comes instead. Each has a body built in code and a way of fighting of its own. The rules that need no engine
are in `godot/Rules/Combat/Corsairs.cs`, checked by `tools/combatlab` (suite `corsairs`). Prying Eyes is unchanged.

## Who comes instead of whom

`Corsairs.Recast` picks the replacement when an old kind is asked for. "On the sand" means open sand underfoot: not a deck, the floor of a
building or a cave.

| Asked for | Comes |
| --- | --- |
| Monaco | Naufrago 45%, Arrembatore 35%, Squalo 20% on the sand; off it Naufrago 55%, Arrembatore 45% |
| Abate, Portachiavi, Primario | Arrembatore 60%, Arpioniere 40% |
| Infermiere, Statua | Arpioniere |
| Direttore, Sentinella | Granatiere |
| Appestato | Barilotto |
| Flagellante | Squalo on the sand, Arrembatore off it |
| Maschera, Occhio, Veglia, Medusa | Pappagallo |

The boss (Cardinale, shown as the Commodoro), the gunmen and the tower snipers stay as they are.

The recast happens in `DesertEnemyDirector.SpawnEnemy`, so every way in goes through it: the wanderers of the sand, the guards of places
and sky islands, the catacomb waves, summons and reinforcements. On the sand an Arrembatore often arrives as a boarding party, and a
Naufrago comes with one or two more.

## The seven

| Kind (shown as) | How it fights | How to beat it |
| --- | --- | --- |
| Squalo (Squalo delle dune) | Swims under the sand, where only its fin and a spray show and only a blast reaches it. It circles its quarry, charges, breaches and bites. Then it lies on the sand for 1.7 s, open to every shot, and dives again. A quarry up on a rock or a roof cannot be reached: the shark circles below and now and then comes up to look. | Climb, or step aside from the charge and shoot it while it lies on the sand. |
| Arpioniere | From 4.5 to 20 m it draws its harpoon back for 0.9 s (the ratchet of its reel is the warning) and throws it straight. A player struck takes 12 and is hauled up to 4.6 m towards the harpooner, torn off any wall, rope, grapple or glide (not in the water, not on a bike). Close in it jabs with the harpoon. | Step aside while the harpoon flies: the throw goes where you stood when it was released. |
| Granatiere | Keeps between 7 and 20 m, strafing, and backs off from a close quarry. It swings a lit bomb back and lobs it where its quarry is going. The bomb bounces and goes off 2.1 s after the throw: 40 down to 10 within 3.8 m, and much more to its own crew. | Run when the bomb lands; draw it near the others. |
| Barilotto (Barilotto di polvere) | A fast boy with a powder keg on his shoulders. 3 m from his quarry he lights it, and 0.85 s later it blows: 58 down to 14 within 4.5 m. Killed first, the keg goes off where he falls, and its blast tears through the crew around him. | Shoot him early, ideally next to his mates. |
| Arrembatore | Two axes, two strikes a swing. On the sand a boarding party of two or three slides down ropes from the sky round the player, ahead and to the sides. Landing on a player hurts. | Keep moving between the strikes. |
| Naufrago (Naufrago delle sabbie) | Bones that sleep under the sand and climb out when woken. Brought down by a shot to the body, they fall into a heap and stand up again 5 s later with half their health, at most twice. | A shot to the skull, a blast, a blade or a spell puts them down for good, and so does any blow on the heap. |
| Pappagallo (Pappagallo vedetta) | Circles high (8 m out, 4.5 m up). The first time it sees its quarry it cries out and wakes everything within 50 m, at most once every 12 s. Now and then it dives to peck. | Shoot it down quickly: it is frail. |

An eighth kind, the Alatore (hauler), comes only with a pirate island-ship and never replaces an old kind. He hauls the ship
on a rope, drops it to fight with a knife when hurt or approached, and takes it up again later ([sky-ships.md](sky-ships.md)).

## Where things are

* Rules: `godot/Rules/Combat/Corsairs.cs`. It holds the recast, the bombs' arc (`LobTime`, `LobVelocity`), the blasts (`Falloff`), the
  harpoon's haul (`HaulFor`) and when the bones get up (`GetsUp`).
* How they move: `godot/GodotKit/EnemyRig.Tricks.cs`, with `EnemyBehaviorKind` values `Burrower`, `Harpooner`, `Lobber`, `Bomber`,
  `Boarder`, `Reviver` and `Lookout`. The kit names no game. The game hears the tricks through callbacks (`OnHarpoon`, `OnLob`,
  `OnBlast`, `OnBreach`, `OnFallApart`, `OnTouchDown`).
* What the tricks do in the world: `DesertEnemyDirector.Corsairs.cs` (the recast, blasts, the harpoon's haul, bombs, boarding parties)
  and `DesertCorsairHazards.cs` (`DesertHarpoon`, `DesertBomb`). The haul uses `DesertTarget.Yank` and `PlayerRig.Yank`.
* Numbers: `DesertBestiary.Corsair`. Names: `PirateText.cs`. Loot: `Bottino` in `godot/Rules/Cathedral/Catalogo.cs`.
* Bodies: `DesertCreatureModels.Corsairs.cs` holds the five people. They share one jointed body (`SailorBody`) that walks by the enemy's
  velocity, including retreat and strafing. The two-joint leg solve controls foot travel and keeps the ankles level through the
  weight-bearing part of a step. Fitted shoulders, faces with modelled contours, and hinged coat tails give the crew more natural
  silhouettes. Strike poses follow the rig's strike timer. Boarding adds a landing crouch, the harpooner
  braces against the returning line, the grenadier follows through after release, and the drowned folds into a heap before it rises.
  `DesertCreatureModels.Beasts.cs` drives the shark's breach, dive and thrash, and the parrot's bank, glide, wing fold and recovery.
  Procedural joints update on the rig's physics tick, which lets Godot interpolate the whole pose at render time. Short blends carry
  the current posture into the next action, including alternating axe strikes, leaving the boarding rope and falling out of flight.
* Materials: the GPT Image albedo swatches in `godot/DesertPrototype/assets/Models/Corsairs` supply weathered cotton, skin, oilskin,
  harness leather, iron, bone, timber, shark skin and scarlet feathers for the procedural meshes.
* Sound: `CorsairAudio.cs` builds cached spatial cues from layered tones and filtered noise. The enemy director plays them at the
  corresponding actions, including the harpoon ratchet, the fuse, bomb bounces, boarding, the bones falling and rising, and the
  macaw's alarm. The bomb and keg have separate blast sounds.
* Checks:
  * `tools/combatlab`.
  * `-autotest` (`DesertBootstrap.SelfCheck.Corsairs.cs`): the old kinds are recast, every head can be hit, and each trick works. The
    older checks turn the recast off (`DesertEnemyDirector.Recasting`) to try the old kinds as they are.
* Photos: `-enemyshots FOLDER` (with a window) photographs each one fighting and a close portrait of each.
