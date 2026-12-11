# Falling chandeliers

Added on 15 November 2026 (`Scripts/Proc/Chandeliers.cs`), an environmental trap for the wave cycle.

- **Which ones.** Every hanging `chi_lampadario` prop of the floor (the iron crowns of the church naves, the chandeliers of the
  gallery halls and of the halls with a fountain) whose bottom is at least 2.1 m above the floor below it. The model inside the
  prop has the same name, so only the outermost object counts (seed 1000 floor 1: 19 chandeliers).
- **Shooting them.** A sphere collider on the default layer makes them a target for bullets (`IShootable`, like the holy-oil
  barrels); 60 points of damage bring one down (two pistol shots).
- **The fall.** Its lights and the flames of its candles go out (the child lights and the lamp hanging at its centre are taken
  out of the light pool), the chain snaps (a third stays hanging from the ceiling; chandeliers without a chain get one at build time), it falls with gravity
  turning by 9-18 degrees around an axis fixed at build time (identical on every co-op machine), bounces a few centimetres and
  stays on the floor. Procedural sounds: `SoundGen.ChainSnap` and `SoundGen.ChandelierCrash` (heavy thump, ringing iron, a
  thinning rain of crystals, rolling debris), dust and sparks, a view shake.
- **Damage.** Enemies within 1.5 m plus 60% of the chandelier's half width (and 2.5 m of height) die and fly away from the impact
  point (`Enemy.NoteBlast`, see the ragdolls); bosses lose a quarter of their health. Kills pay as explosions, credited to the
  player who brought it down. Players within three quarters of that radius lose 60. Three kills or more show a toast.
- **Afterwards** it is an obstacle: a carving `NavMeshObstacle` (enemies walk around it, players can use it as cover). It
  cannot be hit again.
- **Co-op** (`Coop/CoopGame.Chandeliers.cs`, protocol `pe-coop-24`): a guest's hit goes to the host (`ChandelierHit`), the host
  drops it (with damage) and tells everyone (`ChandelierDrop`); late joiners get the fallen ones placed directly.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -lampadaritest [-lampadarishots] -seed 1000 -floor 1`
(`Scripts/LampadariTest.cs`, 16 checks: chandeliers exist, one is visible from afar with floor below, one 30-damage shot is not
enough and the second drops it, its light and candle flames go out and the chain snaps, it lands, the three monks below die and
pay, the one just outside the radius and the distant player are unharmed, it carves the navmesh and cannot be hit again). Photos
in `unity_logs/lampadari`. Not rerun: the co-op scenarios.

## Breakable lamps

Added on 15 November 2026 (`Scripts/Proc/BreakableLamps.cs`).

Every electric lamp that is a visible fixture breaks with one shot: table lamps (`Abatjour`), hanging bulbs (`Lampadina`),
electric wall lamps (`Applique`; the candle ones are not electric and do not break), floor lamps (`arr_lampada`), neon tubes
(`Neon`) and surgical lamps (`AstaScialitica`). They are found after the floor is built among the pool lights flagged electric
whose parent has one of those names; a small sphere collider on the lamp is the bullet target. Breaking it takes its light out of
the pool (`wanted = false`), stops its flicker (`LampFlicker`, `NeonFlicker`), turns off everything that glows on it (bulb,
shade, tube: see below), plays a procedural pop with glass shards (`SoundGen.BulbPop`) and throws sparks. During a fight lamps
go out one after another and the room really gets darker. Co-op (`Coop/CoopGame.Lamps.cs`, protocol `pe-coop-25`): guests send
`LampHit`, the host breaks the lamp and sends `LampBroken` to everyone, late joiners receive the broken ones silently.

Verification: `PryingEyes.exe -batchmode -autotest -nofire -noenemies -lamptest [-lampshots] -seed 1000 -floor 1`
(`Scripts/LampTest.cs`, 18 checks: the lamp materials emit, lamps exist, none is a candle and each has something that glows,
one is seen from close by, without power they glow faintly and with the power back they are full again (the far ones culled by
the pool too), a lit one shows its glow, is hit by a real bullet ray, its light goes out and leaves the pool, the target
disappears and nothing of it glows, a second shot does nothing, and with every lamp broken none glows). Photos `emergenza`,
`accesa` and `rotta` in `unity_logs/lampade`.

## What glows on a lamp

Fixed on 3 December 2026. Bulbs, shades, neon tubes and the ceiling panel of the lift show what their light is doing
(`Scripts/Proc/LampGlow.cs`): full with the power on, faint on emergency power, dark in the dip of a flicker, off when the lamp is
broken or switched off. `RoomKits.AddLight` gives every pooled light the kit's lit materials found under its lamp (matched by the
material itself, so a prop whose roles are called `A_paralume` or `A_lampadina` counts too) and `LightPool.LateUpdate` sets the
level after the power: at full the part has its own material, in between a dimmed copy shared by all the parts at that level (the
emission falls with the square of the light, and bulbs and shades turn amber as they dim, while tubes keep their colour), at
zero the kit's unlit twin (`lampadina_spenta`, `paralume_spento`, `neon_spento`). Lit parts without a light of their own (the
footlights of the stage, a mirror whose lamp is off) follow the power with the delay of the nearest electric lamp
(`LightPool.AdoptLooseGlows`). Candle flames are not electric: only a fallen or unlit chandelier hides them.

The hotel's lamp shade has an emission map (`Textures/Lampade/paralume_luce.png`, drawn by `modelli/hotel/genera_paralume.py`):
brightest level with the bulb, amber and dimmer towards the two rims, instead of one flat patch of light. The bedside night lamp
(`RoomKitsAlbergo.NightLamp`) was redrawn with it as a real abat-jour: a turned brass foot, a bulb and a pleated shade.

Until this fix none of these had glowed since 8 November 2026 (the shades and the lift's arrow never): the materials had an
emission colour but no `_EMISSION` keyword and the emissive flags at "None", which URP drops on save. `tools/test_lamp_materials.py`
now fails when a material with an emission loses the keyword.

