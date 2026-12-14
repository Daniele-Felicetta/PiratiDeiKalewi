# The Medusa

The flying jellyfish: a giant translucent bell with the flesh and the rips of a corpse, a green light burning inside it, a ring of
long fangs and dozens of porous tentacles that drip. The model was made on 17 November 2026 by a Blender script, from a reference
picture, for the Unity game of Prying Eyes, and came over unchanged: one skinned FBX and its textures. It has no animation clips:
code moves its bones every frame (`DesertJellyRig`, a port of the Unity game's `JellyRig`), and has its own effects.

This page covers the model, the textures, the animation, the effects, how to make it all again and what is checked. The enemy
itself (flight, windup, contact, hit flash, fall) is the flying enemy of `EnemyRig`, as for the other flying presences in
[tower.md](tower.md).

![The Medusa photographed in the Unity game, which the animation was ported from, left to right and top to bottom: at rest, gathering, thrusting, at the moment of contact (the red screen is the hit of the player), hit by a shot, and bursting](images/medusa-poses.jpg)

## What it is

| | |
| --- | --- |
| Kind | `"Medusa"` in `DesertBestiary`, a flyer, the model at 1.08 scale |
| Numbers | 140 hit points, speed 1.9, damage 15 to 19, 2.6 s between attacks (`Flyer(140, 1.9, 1.9, 15, 4, 2.6)`) |
| Attack | windup 0.55 s, contact at 0.71 s, back to normal at 1.13 s (`EnemyRig.LungeWindup`, `LungeContact`, `LungeDuration`) |
| Where | among the flyers of the catacombs from floor 2 up (`DesertDungeonController`) |
| Look | no costume in either edition: `DesertEnemyLooks` gives the kind `DesertJellyRig.Attach`, which puts the animation on it |

## The model

66,646 triangles and 240 bones in one skinned FBX (`godot/DesertPrototype/assets/Models/Medusa/medusa.fbx`), one mesh per
material, all weighted on the same skeleton. The bell is about 1.1 m across. Geometry, bones and weights come from
`modelli/medusa/genera_medusa.py` (Blender 4.5, headless, no add-ons); the geometry helpers are in `modelli/medusa/medusa_lib.py`,
and those shared with other generators in `modelli/blender_scene.py` and `modelli/blender_tentacles.py`.

| Mesh | What it is | Material in the FBX, and what the game makes of it |
| --- | --- | --- |
| `m_gel` | The bell: a lobed dome with holes and rips whose edges are fleshy lips, a torn and frilled rim, one dented flank. | `M_gel`: translucent, glossy, glowing through `gel_emiss` |
| `m_cappa` | A veil of lace laid over the bell. | `M_cappa`: translucent, both sides |
| `m_interno` | The inside of the bell, where the green light burns. | `M_interno`: translucent, both sides, glowing through `interno_emiss` |
| `m_carne` | Twelve ribs and twelve thinner veins on the bell, the neck, the lips, six oral arms (0.6 to 1.05 m), sixteen tentacles (1.15 to 1.9 m, seven or eight segments each, with swellings and helical filaments) and five bundles of three thin threads. | `M_carne` |
| `m_velo` | Lace ribbons wound round the arms and most tentacles, fourteen lace drapes hanging from the rim (0.3 to 0.7 m), and the tiny threads and drops at the tips and at the fangs. | `M_velo`: translucent, both sides |
| `m_denti` | The ring of fangs round the mouth. | `M_denti` |
| `m_luce` | The glowing organs inside the bell (five lobes, a ring channel, a central bulb), an ember at the bottom of the throat, and the luminous nodules strung along the tentacles. | `M_luce`: glowing through `luce_emiss` |

Bones: `radice`, `corpo`, `campana_{0..7}_{0..2}` (eight sectors of the bell, three bones each along the meridian), `collo_0/1`,
`bocca`, `fronte`, `labbro_i_k` (the petals of the mouth), `braccio_i_k` (six oral arms), `tent_j_k` (sixteen tentacles),
`drappo_k_0/1` (the fourteen drapes) and `filo_g_k` (the five thread bundles). A mesh and a bone never share a name (the
importer would merge them). The animation finds the bones by these names.

### Textures and materials

Twenty-four PNG files in `godot/DesertPrototype/assets/Textures/Medusa`, drawn by `modelli/medusa/genera_medusa_tex.py` (Python and
numpy only, about 40 s, about 15 MB): base colour, a normal map and a mask for every material (R metallic, G occlusion, A
smoothness), plus an emission map for the gel, the inside and the organs. The bell, the veil and the inside use a disc UV (the
centre of the dome is the centre of the texture), so the holes, the ribs and the organs are drawn once in texture space;
`holes.json`, written by the Blender build, tells the texture script where they are.

`DesertModelMaterials.Jellyfish` builds the materials from the textures by the FBX material names (table above): the gel, the veil,
the lace and the inside are alpha blended, and the gel, the inside and the organs glow green through their emission maps
(multiplied). The animation then raises and lowers that glow (below).

## How it moves

`DesertJellyRig` (`godot/DesertPrototype/Scripts/DesertJellyRig.cs`, with `.Glow.cs` and `.Fx.cs`) moves the bones every frame.
Like the Unity rig it works everything out from where the bones are, never from the FBX's local axes.

- **Hooked as the kind's look.** `EnemyRig` puts the model under its visual root and calls the kind's look on it, which for the
  Medusa is `DesertJellyRig.Attach`: it turns the model round if its `fronte` bone points away from the enemy's -Z (after the
  enemy's own half turn it would fly backwards; the Unity import turned it the same way) and adds the node `JellyRig` under the
  `Skeleton3D`. When it enters the tree it finds the bones, checks every chain and finds the `EnemyRig` above it. Without `corpo`
  and `bocca` the jellyfish stays still, with a warning; a sector or a rope whose bones are missing or out of chain is left out.
- **What drives it.** Each step it reads the enemy's public state: `Phase`, `Velocity`, `LungeTime` (the attack), `IsAwake`
  (hunting), `HitPulse` (its rising edge is a hit) and `IsDead`. The enemy does not say where a blow came from: the ropes are
  knocked away from the nearest player or camera. Without an enemy, `Drive` feeds the same values (for a preview).
- **The pulse.** The bell beats 0.5 to 1 time a second (faster when hunting, moving or hit): each of the eight sectors is three
  bones bent about its tangent, 7, 10 and 14 degrees at a full contraction, with a small lag from sector to sector, a fast power
  stroke (the first 26 % of the cycle) and a slow release. Which way closes the bell is probed from the bone positions at start-up.
  The body bobs with the beat, leans into the hunt and rolls into a sideways drift.
- **The mouth.** The twelve lip petals (two bones each) open with a slow wander, wider when hunting, on the gather, the thrust and
  a hit; the mouth bone wags a little.
- **Ropes.** Tentacles, oral arms, drapes and threads are Verlet ropes in the world: the first point is pinned to its bone, the
  segment lengths are kept, and a spring pulls the rope towards a wanted shape (the rest pose with two out-of-step sways, curled up
  and back in the gather, reaching forward in the thrust, hanging when dead). The spring is stiff at the root and loose at the tip,
  so they trail behind the body and whip when it stops or turns. One tentacle a step, in turn, casts a ray for the floor under its
  tip, and no tentacle goes under it.
- **Hit.** A shudder (a faster beat and a spasm of the bell), the mouth thrown open, the glow flaring, every rope kicked away from
  the blow and 12 glowing drops sprayed along the shot from the side it lands on.
- **Death.** It goes limp: the bell sags half closed, the mouth hangs open, the ropes lose their stiffness and fall under heavy
  gravity, and 40 drops and a green cloud burst out. The glow is capped at the moment of death and stays green (no yellow charge),
  so the spasm of the last hit does not turn the inside of the bell white; then it fades out. The enemy throws and tips the body.
- **Glow.** The organs, the inside and the gel glow acid green with the beat, brighter when hunting, and turn yellow-white as the
  blow charges. No jellyfish makes materials of its own: each surface wears one of a few shared copies of its material (the glow
  in tenths up to 2.8, the charge in four steps), changed only when the level does. The gel's glow is capped lower than the organs'.
  One `OmniLight3D` without shadows (`OrganLight`, 4.6 m, fading out from 28 m) follows the glow and goes off with it.
- **Ambient effects.** Within 24 m of a player or the camera, drops fall from the tentacle tips and luminous spores rise from the
  bell.
- **Cost.** Within 24 m of the nearest player or camera it steps every frame, then every second frame up to 40 m, every fourth up
  to 80 m and every eighth beyond, the far ones on different frames; a step never covers more than 0.08 s. One pass over the
  bones, parents first, turns them in the skeleton's space, and nothing is allocated per frame: the effects are made the first time
  they are needed and share their meshes and materials with every other jellyfish.

### The attack

The windup, the thrust and the recovery follow `EnemyRig.LungeTime`:

| Time | What the body does | What the effects do |
| --- | --- | --- |
| 0 to 0.55 s: gather | The bell flares open, the body rears back and trembles, the mouth opens, tentacles and arms curl up and back, and the glow rises to several times its resting level, turning from green to yellow-white. | Glowing motes from all round are sucked into the mouth. |
| 0.55 to 0.71 s: thrust | The bell contracts hard (the power stroke), the body pitches 64 degrees forward so the mouth leads, and every rope gets one lash forward and then reaches forward. | A jet of 26 slime drops out of the mouth. |
| 0.71 s: contact | Nothing more: the damage is the enemy's. | None of its own. |
| 0.71 to 1.13 s: recover | The thrust fades out, the bell relaxes, the tentacles fall back and the glow decays. | |

Left out of the Unity effects, to keep it light: the flash lights, the halo and the saliva of the gather, the sparks and clouds of
the jet, everything at the contact (droplets, sparks, fog, flash, the expanding ring, the stain behind the target) and the ring
and flash of the death.

## Making it again

```powershell
# 1. geometry, skeleton, weights, materials -> modelli/medusa/medusa.blend and holes.json
blender -b -P modelli/medusa/genera_medusa.py -- build
# previews (Cycles; MEDUSA_SAMPLES=32 for a quick one): riferimento lato sotto tre_quarti contratta intero bocca
blender -b -P modelli/medusa/genera_medusa.py -- render lato tre_quarti
# FBX -> modelli/medusa/export/medusa.fbx; copy it over godot/DesertPrototype/assets/Models/Medusa/medusa.fbx
blender -b -P modelli/medusa/genera_medusa.py -- export
# 2. the 24 textures straight into godot/DesertPrototype/assets/Textures/Medusa
#    (--solo gel,cappa for some; --anteprima sheet.png for a contact sheet)
python modelli/medusa/genera_medusa_tex.py
# 3. import settings for textures that have none yet
python tools/godot_kit.py fix-imports
```

The Godot editor imports a changed FBX or texture the next time it opens the project; the `.import` files are committed next to
them. `.blend` files, previews, the export folder and `holes.json` are derived and ignored by git; the FBX and the textures under
`godot/DesertPrototype/assets` are what the game uses.

## Where the code is

| Piece | File |
| --- | --- |
| Model, skeleton, weights | `modelli/medusa/genera_medusa.py`, `modelli/medusa/medusa_lib.py` |
| Textures | `modelli/medusa/genera_medusa_tex.py` |
| The kind (numbers, model, scale) | `godot/DesertPrototype/Scripts/DesertBestiary.cs` |
| Materials | `godot/DesertPrototype/Scripts/DesertModelMaterials.cs` (`Jellyfish`) |
| Animation | `godot/DesertPrototype/Scripts/DesertJellyRig.cs` |
| Glow and light | `godot/DesertPrototype/Scripts/DesertJellyRig.Glow.cs` |
| Effects | `godot/DesertPrototype/Scripts/DesertJellyRig.Fx.cs` |
| Hook | `godot/DesertPrototype/Scripts/DesertEnemyLooks.cs` and `DesertEnemyLooks.Pirates.cs` (`"Medusa" => DesertJellyRig.Attach`) |
| The enemy (flight, lunge, hit flash, death) | `godot/GodotKit/EnemyRig.cs` |
| Check | `godot/DesertPrototype/Scripts/DesertBootstrap.SelfCheck.World.cs` (`CheckBestiary`) |

## Verification

The game's self-check (`-autotest`, see [godot-kit.md](../engineering/godot-kit.md)), after its round of the bestiary, spawns a
dormant jellyfish 8 m ahead and requires that its rig found its bones, that the rim of its bell (`campana_0_2`, read back from the
skeleton) moves by more than 2 cm in one second, that no bone and no rope point is NaN or infinite, and that its `fronte` leads
along the enemy's -Z; it prints the rim's range and the cost of one step.

Last run (14 December 2026, the whole self-check passing, Debug build, which is not optimized): the rim between 0.448 and 0.522 m
in a second, 240 bones finite, one step 0.37 ms. A scratch preview (not kept) photographed it at rest, gathering, thrusting,
recovering and dead, and measured the tentacle tips trailing 0.12 m behind a drift of 1 m/s.

Not verified: the look in a real fight (the photos are of the preview, not of the catacombs), several jellyfish at once in split
screen, the cost in the exported build, and online co-op (no check plays it).

## Traps

- A mesh and a bone must not share a name, and the FBX is exported with `axis_forward='-Z'`, `axis_up='Y'`, no leaf bones and no
  baked animation.
- The skeleton keeps Blender's axes (Z up, `fronte` along +Y) and the enemy's visual root mirrors X, so the way from the skeleton to
  the world is a mirror: the rig turns the bones in the skeleton's space, moves the ropes in the world's, and takes the creature's
  up, forward and right from the enemy's axes brought into the skeleton.
- In a Debug build, Godot's C# quaternion operations that turn a vector, invert or slerp (and `Basis.LookingAt`, `Vector3.Rotated`)
  throw when their input is a few millionths off unit length, which long chains of turns reach. The rig uses its own `AxisAngle`,
  `Rot`, `Conj`, `Norm`, `FromTo` and `SlerpDir`.
- The enemy moves in the physics step with physics interpolation on: the rig reads the skeleton's interpolated transform, and what
  it places by hand in the world (the floor ray, the slime emitters) is top-level with interpolation off.
- The enemy's white hit flash puts its own material on every surface and then gives back what it found. The glow takes its base
  materials on the first step without a flash, and leaves the surfaces alone while a material that is not its own is on them.
- The emission of the gel is added over a translucent surface and then goes through the glow of the screen: kept low and capped,
  or the bell turns into a white block on the gather and the thrust.
- No flash light on the bell, inside it or against the camera: in the Unity game's photos they burnt the gel and the tentacles to
  white. The organ light is the only one.
