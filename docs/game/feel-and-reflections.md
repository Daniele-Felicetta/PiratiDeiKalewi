# Reflections, scoreboard, inspection and game feel

Added on 15 November 2026.

- **Room reflections** (`Scripts/Proc/RoomProbes.cs`): one box-projected reflection probe per room, sized to the room from
  floor to ceiling, rendered once right after the floor is built (one per frame, with the room's lights forced on through
  `LightPool.HoldPoint`) and then left static until a blackout ends: when the power comes back they are photographed again (`RoomProbes.Rebake`, called from `Proc/Power.cs`). Glossy surfaces (checkered marble, brass, glass, lacquered wood) now reflect
  their own room instead of the bright fallback environment, which flattened the marble halls. URP Forward+ probe blending,
  box projection and the probe atlas were already enabled in `HotelURP`. 128 px, 256 px for rooms over 400 m². Cost measured
  with the frame probe at 1080p on seed 2995 floor 3: 4.8 ms with and without probes; baking 9 probes takes about 120 ms
  during the arrival. `-noprobes` disables them for comparisons.
- **Scoreboard** (`Scripts/HUD.Score.cs`): hold Tab (F8 on the desert surface) for where you are, points, kills and headshot share, accuracy, trials
  completed, medals, deaths, time, equipment (holy water, carillons, mines), glass eyes found and, in co-op, the number of players. Where you are is one
  line shared with the pause screen (`HUD.PlaceLine`): the wave and the floor, *La cattedrale*, or in the desert the day and the hour. On the desert
  surface, where there are no wave trials and no glass eyes, those two rows count the dungeons won and the bosses down. While it is open the use
  prompt and the centre banner, which sit where it opens, step aside. New counters `GameManager.headshots` and `GameManager.deaths`.
- **Weapon inspection** (`Weapon.Inspect`, key I): 2.6 s, the weapon rises and turns to show its left side with a slow
  sway, then returns; firing, aiming, reloading, switching or the knife interrupt it.
- **Explosion shake** (`PlayerController.Shake`): flasks, carillons, Appestato bursts, barrels, chandeliers, mines and the Cardinal's fire ring kick the
  view and the field of view, stronger when closer (scaled by the motion comfort setting).
- **Corpses** (`Scripts/CorpseSink.cs`): monks and abbots finish their fall, then sink into the floor over 1.4 s with a puff of
  dust before being removed, instead of vanishing.
- **Walking sway** (0.11.0, `Weapon.UpdatePose`): the weapon and the shoulders that hold it move with the player's step
  (`PlayerController.bobPhase`, the phase that bobs the camera and times the footsteps), not with a clock of their own: the weapon
  falls and rises once per step, a quarter of a step behind the head, and sways sideways once every two steps. Before, it swayed
  at a rate of its own (about half of the head's at a walk, a third at a run), so the gun never agreed with the view or with the
  feet. Standing still the slow breathing sway remains; the motion comfort setting scales it as before.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -feeltest [-feelshots] -seed 1000 -floor 1`
(`Scripts/FeelTest.cs`, 12 checks: probes rendered for every room and the light pool released, scoreboard opens with the
right numbers and closes, inspection runs and ends, a killed monk sinks and disappears, and the weapon's sway rides the step: the bot
walks forward for 1.6 s and a least-squares fit of the weapon's height against 1, cosine and sine of twice the step phase must explain
more than 45% of it, with a negative cosine part (the weapon is lowest at the footfall) larger than the sine part; the run of
0.11.0 gave R2 0.77, with 4.0 mm on the cosine and 0.2 mm on the sine; the check is skipped when the motion comfort setting is below 0.3).
Photos in `unity_logs/rifiniture`.

## Ragdoll deaths

Added on 15 November 2026 (`Scripts/EnemyRagdoll.cs`, `Scripts/Enemy.Ragdoll.cs`).

- When a monk (any costume) or an abbot dies, the Animator stops and eleven bones become rigid bodies: pelvis, chest, head,
  upper arms, forearms, thighs and shins, with capsules sized from the bone to the next one and character joints toward the
  parent (knees bend only backwards, elbows only forwards, thighs up to 90 degrees forward). About 65 kg in all.
- The killing hit decides the fall. `Enemy.Damage` notes where the hit landed, where it came from (the shooter's eye) and how
  much damage arrived in that frame (shotgun pellets add up). The part closest to the hit gets the impulse (pistol about
  20 N*s, shotgun and sniper 45, capped at 3.5 m/s on the part) and the pelvis a quarter of it, so a headshot snaps the head
  back and the body follows. A running enemy keeps its velocity and falls forward. Takedowns push with 5 N*s and knife kills with 18 N*s; the Bell,
  fire traps and poison clouds just drop the body.
- Explosions push from their centre: barrels, the Appestato burst, thrown flasks, mines and chandeliers call `Enemy.NoteBlast(centre)` before
  damaging, and whoever dies in that frame flies away from it (5.5 m/s at the centre, less with distance, the same for every
  part so the body does not tear at the joints).
- The staff is a parentless bone in the monk rig (`genera_monaco.py`): it gets its own capsule (from the floor to 1.48 m along
  the bone) and body without a joint, so the monk lets go of it and it falls on its own.
- Ragdoll parts live on the Ignore Raycast layer: bullets and sight lines pass through corpses, so a body never shields the
  enemy behind it, and the player's controller ignores them. Parts of one body ignore each other.
- Bodies freeze after at most 2.8 s (earlier when they stop moving, the staff included: a body is not frozen while its staff is still
  falling, or the staff would hang in the air); the blood pool appears under the pelvis at that moment and
  `CorpseSink` lowers the frozen body into the floor as before, with its dust under the pelvis.
- At most 10 bodies move at once; beyond that (the Bell killing a whole horde) the old fall animation plays. Enemies killed
  while rising from the floor and the stone Statue keep the animation too. `-noragdoll` turns the feature off for comparisons.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -ragdolltest [-ragdollshots] -seed 1000 -floor 1`
(`Scripts/RagdollTest.cs`, 16 checks: chest shot pushes the body back, a headshot throws the head back more than the pelvis,
an explosion launches the body, parts stay attached and above the floor, the player is not blocked, a bullet through a corpse
hits the enemy behind it, bodies freeze, the staff of a lone monk lies on the floor (next to another monk it may rest against him, which is
fine), the corpse disappears, at most 10 ragdolls at once).
Photos in `unity_logs/ragdoll`.

## Vaulting, climbing and sliding

In the Desert, press Jump toward an obstacle 42–135 cm high, or approach its edge just after jumping while holding forward.
Standard play uses the regular jump.

- **Vault** when it is thin and there is stable floor behind it at the same height (within 35 cm), with room to stand.
  Faster approaches shorten the move. A vault carries speed through the landing.
- **Climb** onto a flat top with room for the body. The player stays crouched when headroom is low and lands slower than after a vault.
- The crouched capsule must fit along the entire route. A new obstruction interrupts the move and returns control at the last clear spot.
  The weapon lowers while one hand plants for a vault or both hands pull the body onto a ledge. The view pitches and rolls with the
  motion comfort setting. Hand contact and landing have separate sounds. The survivor seen from outside uses the same hand contact
  timing, folds the legs above the obstacle and settles on landing. Co-op peers receive the slide and the vault or mantle pose.
- **Slide** in Standard and the Desert by crouching at sprint speed. Crouch just before landing to begin a slide on contact.
  This also links a fast vault straight into a slide in the Desert, where a fast landing gives an extra window to crouch.
  Steering is gradual, drag builds over the slide,
  and downhill slopes carry speed further. The slide keeps contact with a walkable ramp going down or up, so it does not lift off
  a descent. A head-on impact ends the slide. Jump carries slide speed into the air. The camera
  lowers and recovers smoothly, with motion comfort scaling the extra dip, bank and field of view. The wider field of view of a
  sprint carries into the slide instead of dipping at entry. A surface-dependent scrape replaces
  regular footsteps, and outdoor terrain leaves a dust trail.

Use `python tools/studio.py test mantletest` for Standard or `python tools/studio.py test desertmantletest` for the Desert. Both
check slides against real colliders, including uphill and downhill ramps. With graphics enabled, the player's
`-mantletest -mantleshots` options save photos in `unity_logs/scavalco`. Add `-mantleclip` to capture the traversal at 60 fps
through FFmpeg, or `-mantleclip -mantleside` for the outside view of the survivor. Use `-seed 1000 -floor 1` in Standard or
`-seed 1000 -deserto` in the Desert.

## Grappling hook

Aim at a solid surface within 72 metres and press **Left Alt**, hold **R3**, or tap **Rampino**
on touch. Walls, ceilings, floors and moving geometry can all take the hook. The cable reels the player in with progressive
acceleration and brakes near the surface. Steer with the movement controls while reeling. Press the grapple control again
or jump to release and carry your momentum into the next move. A blocked cable retracts. The hook can be fired again
immediately, with unlimited uses. The harness-mounted winch leaves both hands free to aim, fire, reload or switch weapons
while the hook is in flight or the cable is pulling. On a controller, hold **R3** even while aiming with **LT**. A quick tap
of **R3** still leans right while aiming and uses the knife from the hip. Teammates see the gun, winch, cable and hook.
In the desert, aimed at the rope of the [flying island](flying-island.md) (a line with no collider), the hook flies to it and the winch
clamps on it: from there the rope is ridden, with the same pull and brake.

A contact only blocks the winch; it never gives the body speed. The controller can push the capsule out of the floor or a wall,
and reading that push back as velocity threw a grounded player upward when the frames were short (3.5 cm in a 0.7 ms frame is 50 m/s),
which also left the steering almost no authority. The upward speed that a contact leaves is now never more than the winch commanded
(28 November 2026).

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -grappletest [-grappleshots] -seed 1000 -floor 1`.

## Hit reactions

Added on 15 November 2026 (`Scripts/EnemyFlinch.cs`).

A hit that does not kill a monk (any costume) or the abbot pushes pelvis, chest and head away from the shot with a damped spring
on top of the animation (stiffness 120, damping 15: back in about half a second). The impulse grows with the damage (6 + 0.22 per
point, up to 16 degrees of hit), shotgun pellets in the same frame add up to a cap of 22, a body shot bends the chest and the head
follows at 60%, a headshot kicks the head about 3.5 times as hard as the chest (1.9 against 0.55), with a little random twist. It is applied in
`LateUpdate` after the Animator as a world rotation around the horizontal axis perpendicular to the shot; each bone remembers the
Animator pose, so when the Animator does not rewrite it in a frame the bend does not accumulate. The spring is integrated in 8 ms
sub-steps (one long frame would otherwise eat the impulse). Beyond 35 m from the camera it stops; the stone Statue does not react;
the abbot reacts at 70%. The killing hit disables it before the ragdoll takes the body. Measured: 4 degrees of chest for a
12-damage body hit, 9 degrees of head for a headshot, 12 for eight pellets at once.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -flinchtest [-flinchshots] -seed 1000 -floor 1`
(`Scripts/FlinchTest.cs`, 9 checks). Photos in `unity_logs/reazioni`.

## Light shafts

Added on 15 November 2026 (`Scripts/Proc/LightShafts.cs`).

Every window light built by `RoomKits.WindowLights` ("Luce della vetrata", "Chiarore del nartece", and now "Luce della
finestra" for the plain windows) gets a visible shaft: an additive trapezoid along the light axis, from the glass to the floor
(or 80% of the range), 0.75-0.95 m wide at the window and widening with a quarter of the spot cone, turned every frame around its
own axis to face the camera. Its texture is generated at runtime: soft gaussian edges, brighter near the glass and fading toward
the floor, with soft vertical streaks (the light between the leads). It takes the colour of its light (stained glass or moonlight),
follows its intensity and the light pool (far lights and their shafts switch off), and fades when the camera gets within about
2.7 m of the axis, so standing in a beam never shows a wall of fog. Inside each shaft a few dust motes drift slowly (a particle
system aligned with the axis, 7 per second, 5-8 s, growing in and out). At most 24 per floor; alpha 0.11 for stained glass and
0.07 for moonlight (the first tuning, 0.15, made the nave 37% brighter on average; now about 25%). `-noshafts` removes them.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -shafttest [-shaftshots] -seed 1000 -floor 1`
(`Scripts/ShaftTest.cs`, 9 checks: shafts exist, one is visible from the side, lit with its light, facing the camera, visible,
hidden when hidden, dust inside, faded near the axis). Photos with and without from the same point in `unity_logs/fasci`.

## Empty magazines

Added on 15 November 2026 (`Scripts/Weapon.MagDrop.cs`).

The magazine reload choreography now has four beats: the magazine comes out with the left hand (12-28% of the reload), the hand
takes it down to the belt out of view and comes back with a fresh one (28-50%), then inserts it (52-68%), followed by the charging
handle or bolt on empty reloads as before. On an empty reload, as soon as the magazine leaves the well a real-scale copy of it
moves into the world (world layer and lights, shadows on), falls with physics in front of the player's feet, bounces with a
metallic clatter (the heavy casing sound pitched down, louder on the first hit) and disappears after 15 s; at most ten lie on
the floor. The real magazine is hidden while the hand goes to the belt and reappears with the fresh one. Tactical reloads keep
the magazine (the hand stows it and comes back with another); tube-fed shotguns, revolvers and break-actions drop nothing.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -magtest [-magshots] -seed 1000 -floor 1`
(`Scripts/MagTest.cs`, 9 checks with the AR-9, the P9 pistol and the Breacher shotgun). Photos in `unity_logs/caricatori`.

## Medals

Added on 15 November 2026 (`Scripts/Medals.cs`, `Scripts/HUD.Medals.cs`).

Instant feats, rewarded with a gold medal at the top centre (name between two growing rules, points below, a scale pop, 1.9 s), a
two-note chime (`SoundGen.Medal`) and a few points, counted on the scoreboard ("Medaglie"). They complement the wave Trials
and are computed on the kills credited to this player (`GameManager.CreditKill`; in co-op each player has their own):

- chained kills less than 0.75 s apart: Doppietta +20, Tripletta +50, Quaterna +80, Strage (five or more) +120;
- Mira divina: five kills in a row to the head +100 (Occhio di Dio at ten, +250);
- Intoccabile: twenty-five kills without being hurt +150 (any hurt resets the streak);
- Ultimo respiro: a kill with health under 15% +50 (at most every 20 s);
- Fuoco purificatore: three kills or more in the same blast (same frame, explosion damage) +75;
- Lama santa: three knife kills within 5 s +60.

Counts reset with the run (`GameManager` and `FloorDirector` resets). The scoreboard equipment line now also lists mines.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -medaltest -seed 1000 -floor 1` (`Scripts/MedalTest.cs`,
11 checks: chain medals with their points and the banner, the chain restarting after a pause, the headshot streak, the blast
triple, the untouchable streak at exactly 25 after a hurt, the last-breath kill, the knife triple).

## Adaptive music

Added on 15 November 2026 (`Scripts/MusicDirector.cs`; hooks in `RoundDirector`, `ProcAmbience` and `GameManager`).

Procedural like every other sound: four clips computed on worker threads when the procedural scene starts (`SoundBank.WarmMusic`,
about a second of work in total, `Task.FromResult` on Web), attached to the director's sources as soon as each is ready. Between
waves there is only the ambience. While a wave fights (`RoundDirector.Fighting`, on hosts and clients alike) three layers play in
sync, 24 s loops (8 bars at 80 bpm, every partial an integer number of cycles in the loop, reverb and high-pass computed over two
passes so the tail of the loop falls back on its start):

- drums (32 kHz): low taiko on beats 1 and 3, frame drum on 2 and 4, ticks on the eighths with a little swing, a tom roll on bars
  4 and 8, a metal hit at the head of each phrase; 0.40 with few enemies, 0.80 at 14 alive, x0.4 when 3 or fewer remain;
- ostinato (22 kHz): staccato bowed D in eighths, down to B flat and A on bar 4 and through C on bar 8, doubled an octave below, over
  a D-A drone; 0.34 to 0.44;
- strings (22 kHz): a D, A, D, E flat, A cluster on two detuned desks with vibrato, measured tremolo on the high voices and slow
  alternating swells; 0.42 from 10 alive, 0.60 while the Cardinal lives.

Layers rise in 1.5-3 s and fall in 3.5-4 s (0.8 s when the player dies). A wave won with its reward (`MusicDirector.WaveCleared`,
also on clients through `CoopComplete`) plays an organ chord, D minor opening into D major with a soft chime. The music bus is
0.65 of the "Musica" setting (0.35 of that in the pause menu); the sources bypass the listener reverb and have high priority.
While it plays, `MusicDirector.Duck` lowers the ambient organ and theatre pad by up to 60%. `-nomusic` turns it off.

Measured on the exported clips (`-musicwav`, demo mixed with the same rules): about -22 LUFS per layer at full level, -21.8 LUFS
with few enemies, -18.3 with many, -17.6 with the Cardinal, -23.8 with the last ones, peak -1.4 dBFS; the ambient organ in a church
is -28.8 LUFS. Not yet listened to by a person.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -musictest [-musicwav] -seed 1000 -floor 1`
(`Scripts/MusicTest.cs`, 34 checks: clips from the threads, lengths, valid samples and seamless loop joins, levels between the
ambience and gunfire, then with the wave state forced: silent between waves, drums and ostinato with the fight and growing with the
enemies, strings with many enemies and louder with the Cardinal, drums stepping back for the last ones, fast drop on death, the
chord on a won wave and not on an aborted one, the ambient organ lowered, the Musica volume applied, the three layers aligned; last
a real wave turning the music on by itself). `-musicwav` writes the clips to `unity_logs/music`.

## Surface impacts

Added on 15 November 2026 (`Scripts/Armi/Surfaces.cs`, `Fx.Impact`, `Scripts/SoundImpatti.cs`).

Every bullet that hits the level now reacts to what it hits. `Surfaces.MaterialAt` finds the visible material at the hit: the
sub-mesh of the hit triangle on the merged room shells (floor, wall, dado and ceiling are one mesh), the renderer of the object or
its nearest part, or, for colliders without a renderer (the floor blocks), the visible surface at the same point. The name is read
as the generator asks for it (the ProcKit keys: `pav_parquet`, `mur_pietra`...) or else as the material and object are called,
against keyword lists in Italian and English (chosen so that they do not hide inside other words: `_osso` and not `osso`, which is
in `rosso`; `vetro` and not `vetr`, which is in `VelvetR`; `_oro$` only at the end). Eight families (the eighth, sand, was added on 18 November 2026 for the desert: it is
recognised by the material `DesertSand` and the blocks `Sabbia_x_z` of `DesertTerrain`, and no floor has it; its numbers are not in the census below):

| family | particles | hole | sound |
|---|---|---|---|
| Plaster | wide light dust, white crumbs | crater with chipped rim and dust halo | crumbling crack |
| Stone | grey chips, a spark now and then, rare ricochet | small crater with light chipped rim | sharp snap |
| Tile | white chips flying far | crater with radial cracks | ceramic tink |
| Wood | long light splinters, dark sawdust | torn fibres along the grain | knock of the board |
| Metal | dense sparks, a flash, a wisp of smoke, ricochets (25%) | dent with a bright ring and scorch | ring of the metal |
| Fabric | a puff in the cloth colour, floating fibres | small frayed hole | dull thump |
| Glass | glinting shards | star crack | crack and falling tinkle |
| Sand | a wide, slow cloud of sand-coloured dust, twelve grains that fly up and fall; no ricochet | a soft dimple with a lighter ring of loose sand, no crack | a muffled thud, the hiss of the grains |

Chips fly off the wall, fall, bounce twice on the floor found under the impact and rest there until they fade. Dust and chips are
Unlit and take the colour of the light at the point (`Surfaces.LightAt`: ambient, pool lights with inverse square and the URP range
window, the torch cone), so they no longer glow in dark rooms; blood mist does the same. Holes and blood stains stay Unlit (the
project's transparent Lit material preserves specular where alpha is zero and drew a light square around every hole) and are
re-tinted every 0.15 s by `Surfaces.LightColorAt` with the surface normal, so a torch sweeping over a wall lights its holes. One
impact sound every 45 ms at most and only within 45 m; ricochets add a short reflected tracer and a whine. Barrels, lamps and
chandeliers pass their own family (wood, glass, metal).

Census on seed 1000 floor 1 (224 rays from every room): plaster 25%, stone 38%, wood 23%, fabric 11%, metal 2%, recognised 100%.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -impacttest [-impactshots] -seed 1000 -floor 1`
(`Scripts/ImpactTest.cs`, 7 checks: kit keys and trap words, the floor census, one impact per family with its hole and sound, chips
resting about 4 mm above the floor, the light estimate under the strongest lamp against the darkest point, the real weapon firing at
a wall of every family). `-impactshots` writes close-ups to `unity_logs/impatti`, including `catalogo.png`, the seven holes side by
side on the most lit wall.

## In Godot: shots, impacts and blasts

Added on 14 December 2026 (`godot/GodotKit/MuzzleFlash.cs`, `godot/GodotKit/ImpactFx.cs`, `godot/GodotKit/ImpactFx.Recipes.cs`,
`godot/GodotKit/HitscanShooter.cs`, `godot/DesertPrototype/Scripts/DesertBootstrap.ShotSurfaces.cs`). The Godot game ports the Unity
effects above with Unity's numbers. Seen in the game so far (the frame-rate probe's pictures, 14 December 2026): the player's pistol
flash, a swivel gun's flash and smoke, black feathers off a frigatebird and the dust of the sand; the rest is not verified in the game.

- **Muzzle flash**: Unity's two crossed additive stars (`Weapon.BuildFlashStar`, a 64 px texture made once): one across the bore,
  rolled at random and scaled 0.82-1.15, and one along it, 2.1 by 0.9 of the size and rolled up to 8 degrees. The size is
  0.13 m times the weapon's `flash` for the player, at the weapon model's `muzzle` node and seen only by that player's camera, and
  0.17 m times `flash` times 0.85-1.15 for gunmen, with a light 40 cm ahead (energy 1.6 times `flash`, 3 for long rifles; 4.5 or 7 m;
  0.06 s). The tint goes from white towards the weapon's `flashColor` by 0.7. The stars show for two frames; suppressed weapons
  have none. The player's light of 55 ms stays as it was.
- **What a bullet strikes**: the world says it (`IDesertShotSurfaces.ShotSurfaceAt`): the ground kind the footsteps hear at the
  point, read for a floor, a wall or a ceiling. Stone, wood, metal and water are themselves and ice is glass; sand is sand on a
  floor and stone on a wall; meadow and forest are earth on a floor, stone and wood on a wall; carpet is cloth on a floor and plaster
  on a wall; every ceiling is plaster; vehicles are metal and players cloth. To Unity's eight families two are added: earth (the sand's
  cloud, darker, four puffs of 0.45 m, ten clods) and water (a spout of ten drops and a little spray, no hole).
- **The impact** (`ImpactFx.Surface`, Unity's recipes from `Armi/Fx.cs`): chips are lit boxes in the family's two colours that
  bounce on the floor found under the impact and lie there until they shrink away (plaster 6 of 1.2 cm, stone 8 of 1 cm, tile 9,
  wood 8 splinters stretched 3.5 times, sand 12 grains, glass 10 shards); dust is a lit soft puff that swells and thins (sand 5 puffs
  of 0.62 m over 1.5 s, plaster 5 of 0.42 m) and stays dark in the dark; sparks are additive streaks along their flight (metal 13 and
  a flash of 5 to 12 cm, stone 2, glass 5). Stone ricochets 6% of the time and metal 25%: a reflected streak and a whine. A
  shotgun's pellets strike at 0.6 of the size.
- **Holes**: Decals, 64 at most, the oldest reused; each lies 28 s and fades over the last 4, and fades out between 30 and 40 m from
  the camera. The texture of each family (96 px, Unity's `Fx.HoleTex`) is drawn once. Holes go only on what does not move (static
  bodies, CSG, GridMaps) and only on the world's render layer.
- **Creatures**: `EnemyRig.Impact` says what a bullet throws out of one: `Blood` (the default: drops that fall and a dark red
  mist), `Splinters` (pale wood, sawdust and the knock of the board), `Sparks` (brass sparks, a flash, dark smoke and the ring of
  metal), `Ichor` (teal jelly, bigger and slower drops) or `Feathers` (black feathers that float down and a puff of down). The
  bestiary sets it per species.
- **Sounds**: one synthesized strike per family (`AudioSynth.BuildSurfaceHitWav`, Unity's `SoundGen.SurfaceHit`; water is the
  splash), three variants each. At most one every 45 ms for each shooter and only within 45 m of the shot; the family's volume
  (0.22 cloth to 0.45 metal and glass) times 0.75 to 1 by the size, pitch 0.92-1.08, heard to 30 m. The ricochet's whine
  (`AudioSynth.BuildRicochetWav`) plays at 0.30 and carries 35 m.
- **Casings and magazines**: rigid bodies of real size by kind (radius and length: pistol 4.8 by 19 mm, rifle 5.7 by 45, big 10.5
  by 75, shell 10.2 by 70), 20 for each shooter, each lying 7 s. Each is heard once when it first touches something (`casing`,
  `casing_shell` for shells, pitch 1.2 times for pistols and 0.8 for big rounds, volume 0.3-0.4, heard to 14 m). The empty
  magazine of an empty reload (a dark box of 4 by 14 by 7 cm, not the weapon's own) lies 15 s, three for each shooter, and clatters
  once (the casing sound at pitch 0.55-0.63, volume 0.85).
- **Getting hurt** kicks the view of the player who was hit: 1.2 degrees up and up to 1.2 aside (Unity's `Hurt`), times the damage
  over 12, between 0.35 and 2, counted after the blow's 1.5 multiplier; it recovers at rate 10 and does not follow the motion comfort
  setting, as in Unity.
- **Blasts** of the holy water, the music box and the mine: a light of the device's colour (holy water 0.6/0.85/1, music box
  1/0.75/0.4, mine 1/0.55/0.3; energy 8, 10 m, out in 0.35 s), 48 soft embers of 16 cm, 36 sparks flung at up to 11 m/s, a ring
  that runs out to the blast's radius in 0.35 s, 12 dust clouds growing to 1.1-1.8 m over 1.2-1.8 s and 16 bits of grit. Every
  player within 12 m feels it (Unity's `Shake`): the view kicks 2.4 degrees up and up to 1.6 aside times (1 - distance / 12)
  squared times 1.2 times the motion comfort setting, and recovers at rate 8. The mine still hurts nobody. The spells' sparks, glow
  and ring are the same pieces.
- **Cost**: everything is pooled in one node, `ImpactFx`, under the current scene: five MultiMeshes drawn in one call each (chips
  384, sparks 256, dust 384, glows 384, tracers 96), rewritten only while something in them lives; 64 decals, 12 lights for the
  blasts and 8 rings; the gunmen share 8 flashes. Once warm, a shot allocates no node, mesh, material or texture (a family's hole
  texture is drawn the first time that family is struck).

Not ported: blood stains on walls, tracers that travel instead of flashing along the whole line, the magazine as a copy of the
weapon's own, holes that ride on what moves (an `AnimatableBody3D` gets none; a static body moved by a script keeps its holes
where they were struck), and the ricochet's thin streak (drawn at least 1.2 cm wide, like every tracer).

## In Godot: a blow, a leap and a fall

Added on 14 December 2026 (`godot/GodotKit/EnemyRig.Feel.cs`, `godot/DesertPrototype/Scripts/DesertEnemyDirector.Bodies.cs`). Not
Unity's ragdolls and springs (above), but what the Godot enemies do in their place:

- **The light of a hit** is laid over the body (an additive overlay, so what it is made of shows through), bright at the blow and
  fading in four steps over 0.16 s (0.85, 0.5, 0.27, 0.1), and it stays on the killing blow while the body falls. Before, the whole body
  turned white for 0.14 s and went back at once. A body already coated (ice) is turned white for the first half instead.
- **The flinch** goes the way the blow went: the top of the body is pushed along the shot, 0.26 rad at the blow for a body built in
  code, 0.12 on top of the hit clip for an animated one, easing back in about 0.17 s. Before, every blow tipped the body the same way, wherever it came from.
- **The leap** of the Frustatore (Prying Eyes' Flagellante): from 2.6-7.5 m, with its quarry in sight and on its level, it crouches for
  0.2 s, springs in an arc that comes down just within its reach (0.36-0.62 s in the air, 0.3-0.9 m up; a whoosh as it springs),
  lands heavy and swings as it lands. Before, it slid along the ground at 11 m/s for 0.32 s.
- **The fall**: a body thrown by its death topples the way the blow went (before, its turn was taken in the world's frame and not
  the body's, so it fell any way), as far as its kind lets it (a frigatebird stays level and lies on its belly with its wings spread).
  Where it meets the ground the ground's dust is thrown out round it (stone below ground, earth up on an island, sand on the sand), as
  much as the fall was hard, with a thud past 3.5 m/s; an animated body raises it when its fall has reached the ground (0.75 s).
- **Voices**: a kind may have a cry, heard as it wakes and as it dies (the frigatebird drums its pouch), and the sound of its body
  breaking as it dies (the living lantern's glass, the Sentinella's metal, the figurehead's wood or the statue's stone) (`Species.Cry`,
  `Species.Breaks`).

Checked by the self-check (`-autotest`): a hit lays its light on the body's meshes and none is left a third of a second later; a leaper
leaves the ground by more than 0.25 m and comes down; a frigatebird killed 4 m up comes down at more than 3 m/s (12 m/s measured).
