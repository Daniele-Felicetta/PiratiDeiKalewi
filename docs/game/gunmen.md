# The people who shoot: raiders, soldiers and the snipers of the towers

Asked on 2 December 2026: new enemies that are *people*, some in suits like the sand raiders of desert space films and some like cyberpunk
soldiers, who carry weapons (the existing ones) and shoot at you; in the standard game and in the desert, above all in the desert; and on some
towers, snipers who try to hit you from a sensible distance.

## Who they are

| In the code (`Enemy.EnemyType`) | Who | Health | Walks | Weapons (one each, the player's own) |
| --- | --- | --- | --- | --- |
| `Predone` | the dune raider: head wrapped in linen strips, brass goggles and breather, draped cowl and shoulder cape, bandoliers | 150 | 2.05–2.35 m/s | *Rosario* bolt rifle, *Predicatore* lever rifle, *Cappellano* shotgun |
| `Soldato` | the soldier: closed helmet with a lit visor, graphite suit with hard plates, power pack with lights | 220 | 2.25–2.55 m/s | *Malleus* assault rifle, *Vesper 9* submachine gun, *Orifiamma* bullpup |
| `PredoneCecchino` | a raider on a tower | 120 | on the post | *Rosario* or the *Sentinella* sniper rifle; the *Pietà* pistol up close |
| `SoldatoCecchino` | a soldier on a tower | 160 | on the post | the *Sentinella* or the *Lance 7*; the *Pietà* up close |

The health grows with the distance from the cathedral in the desert and with the wave in the standard game, as for the others. A shot to the
head counts double as for every enemy; a hit that does not kill spoils their aim. When one falls, the weapon leaves their hands and drops as
a thing of its own, and the body falls like the others' (the ragdoll of [feel-and-reflections.md](feel-and-reflections.md)).

## How they fight

Everything about the use of a weapon is numbers in `unity/PryingEyes/Assets/_PryingEyes/Rules/Combat` (engine-free, checked by
`tools/combatlab`):

- **A warning before every volley.** The rifle comes up with the sound of the bolt (0.45 to 0.8 s according to the weapon), only then the
  shots. Out of sight, behind cover or hit while taking aim, they lower it.
- **A cone, not a perfect aim.** Each weapon has its own cone; it is wider just after they find you (fading over about a second), while
  they walk, at night, after being hit, when you are on the move (any direction) and the faster you cross their view. For a second after a
  bullet has hit you the next ones at you go wide, whoever fires them. The aim follows what they see with 0.3 s of delay: keep moving, and
  above all change direction.
- **The dark hides you.** At night in the desert someone who shows no light (torch off, not on a bike or the plane, no shot without a
  silencer in the last two seconds) is made out only within 30 m, 16 m crouched (`NightSight`). Snipers too.
- **Turns.** Only two shooters at a time fire at the same player (one sniper); only one at night or when there are several players. The
  others hold their aim, so a group is a danger and not a firing squad.
- **Legs.** They come closer until their weapon reaches and sees, step back when you are too near, and otherwise stand or step aside. They
  stop to shoot.
- Walls stop their bullets; a bullet that passes within 2.5 m of your head is heard going by. In the desert nothing shoots into the sanctuary
  of the cathedral.

## In the desert

**Guards of the places.** Raiders from 150 m from the cathedral (danger 1.1), soldiers a little farther (1.25), among the other guards
(`SiteRt.PickType`). They rest and wake like everyone ([the-desert.md](the-desert.md)).

**Patrols on the sand** (`DesertDirector.SpawnPatrol`). Now and then the sand sends a patrol instead of a lone wanderer: 15% of the time near
the cathedral, 30–45% farther out (about a third less often at night); one man near the cathedral, up to two a little farther, up to three far
out; raiders mostly in the open, soldiers mostly in the dead towns, mixed near villages and holy places. They appear 62–95 m away and never
near the cathedral, stand guard by day (a quarter of the night ones come hunting from behind or the side), notice you from 55 m (45 at night)
rather than 30, and there are at most four at once on the sand (one more for every companion).

**Cover.** Each 32 m quarter of open sand with nothing to hide behind mostly gets a boulder or two (`DesertScatterGen.AddCover`; fewer on the
salt flats): from open sand the nearest one is about 15 m away.

**Snipers on the towers** (`Deserto/DesertSnipers.cs`, `Deserto/Enemy.Sniper.cs`). About two towers in three, and always the tall tower on the
horizon, have a sniper; far from the cathedral (danger 1.6) two. A sniper stands on the roof, on a stone step behind the battlements chosen so
that the sand can be seen from it, or on one of the balconies of the first five floors. They appear when a player comes within 190 m and leave
when everybody is farther than 225 m; one who is killed stays dead for the game.

- The long rifle shoots only from **18 to 150 m** (90 at night, and only at someone who shows a light or is within 30 m): never from so far
  that you could not see it coming. Off the shot it is held
  level, and up while crouched, so that it does not run through the stone of the battlements.
- **The warning:** a thin red line from the muzzle to you and a glint at the scope, the sound of the bolt and a faint ringing in your ears
  (the first time, a line of advice). The first aim takes 2.2 s, the next ones 1.7 s (0.8 s more at night); in the last 0.5 s the line stops
  following you, flickers, and the shot goes where it stopped: **step aside then and it misses.** Then they rest 3 to 4 s, crouched.
- Losing sight of you for a moment or being hit breaks the aim.
- A hit takes about 40 of your health: it hurts but does not kill a healthy player.
- Closer than 18 m they draw the pistol. If you stay hidden they move to another post of the same roof or balcony.

**What they leave.** A box of ammunition now and then (35%; a sniper always), and the cathedral's resources like every enemy: more wood and
steel than bones; a sniper more still (`Rules/Cathedral/Catalogo.cs`, `Bottino`).

## In the standard game

From the third wave (`RoundDirector.PickSurvivalType`, numbers in `GunmanMix`): 6% of the spawns, growing to at most 22%, two alive at once
(three from wave 6, four from wave 10), 65% soldiers. A person does not rise from the floor like the others: they arrive only where nobody is
looking; where someone looks, another enemy of the wave comes instead. The floors of a dungeon in the desert are the standard game and have
them too.

## Co-op

The host decides everything a gunman does. The guests see the body walk, take aim and fire, see the sniper's line and the flash and hear the
shots (`Coop/Enemy.Net.cs`, events `GunAim`, `GunLock`, `GunShot`, `GunLower`; protocol revision `pe-coop-48`). A guest's gunman carries the same
weapon as the host's, because `Gunmen.Weapon` picks it from the network id. A guest's torch, bike and last shot reach the host in
`PlayerNet`, so the dark hides guests as it hides the host. (The boulders of `AddCover` made the revision `pe-coop-50`.) `GunShot` carries where the first bullet ended, and the puppet draws its
tracer from its muzzle to there. For the checks, `Enemy.ShotsFired` counts the shots and `LastShotFrom` and `LastShotEnd` keep the line of the last one
(from the eyes to where the first bullet ended), on the host and on the puppet alike. The damage is the host's: it hurts the guest with `HurtPlayer`, and the guest's health comes back in `PlayerNet`.

## The models

Made by script like the survivors ([characters.md](characters.md)): `modelli/personaggi/gunmen.py` builds the two on the survivors' skeleton
(no skin, hair or eyes: textures `outfit`, `armor`, `glow`), `genera_personaggi.py -- build <id>` and `-- export <id>` (ids `predone`,
`soldato`) write the FBX and textures into `unity/PryingEyes/Assets/_PryingEyes/Models/Gunmen`, and
`PryingEyes.EditorTools.SurvivorImport` turns them into the prefabs of `Resources/Gunmen` (it also photographs them into
`hotel_build/survivors/`). In the game `SurvivorBody` poses them from code, like the survivors.

## The code

| File | What |
| --- | --- |
| `Rules/Combat/Gunmen.cs` | the weapons as they use them, health, pace, how many in the waves and on the sand |
| `Rules/Combat/Marksmanship.cs` | the cone, the delayed aim, bullet against body, the turns, where the legs go |
| `Rules/Combat/Sniping.cs` | the timing of a sniper's aim; which towers, how many, where |
| `Scripts/Enemy.Gunman.cs` | birth, seeing, walking, aiming, the volley and its effects, falling, the co-op picture |
| `Scripts/Deserto/Enemy.Sniper.cs` | the snipers on their posts, the red line and the glint |
| `Scripts/Deserto/DesertSnipers.cs` | the posts found on the built roofs and balconies, coming and going |
| `Scripts/SoundGunmen.cs` | the bullet going by, the ringing of the scope |

## How to check

```powershell
python tools/studio.py test combat
```

In the player (build into `Builds/Audit` first), the phase `armati` of the desert check, suite `desertarmati` in `tools/player_tests.json`;
`-desertshots` (graphics card) also takes photographs into `hotel_build/deserto/`:

```powershell
& unity\PryingEyes\Builds\Audit\PryingEyes.exe -batchmode -autotest -desertotest -desertonly armati -seed 1000 -noisola
```

In the standard game, `-survivalarmed` adds to the wave check a soldier and a raider put in a clear stretch of the floor, who must take aim, shoot
and hurt (suite `survivalarmed`; `-survivalshots` takes three photographs into `unity_logs/survivaltest/`):

```powershell
& unity\PryingEyes\Builds\Audit\PryingEyes.exe -batchmode -nographics -autotest -survivaltest -survivalarmed -seed 1000
```

In co-op over the network, two processes of the same build (scenario `s_armati`, flag `-cooparmati`, file `Coop/CoopTest.Armed.cs`; what each step
checks is in docs/multiplayer/README.md):

```powershell
.\tools\coop\run_all.ps1 -Only s
```

## What is verified

On 2 December 2026, on this machine, on the branch that added them:

- The rules (`python tools/studio.py test combat`): 79 of 79.
- In the desert (`-desertonly armati -seed 1000 -noisola`): 29 of 29. A raider and a soldier at about 15 m took 45 of the player's 150 in
  3.8 s (5 shots, the first damage after 0.98 s). Patrols came by themselves 61–64 m away. The sniper of the tall tower, 44 m above the
  sand, aimed from 65 m, fired after 2 s and took 42; a step aside as the line locked took nothing; at 178 m it stayed silent, at 11 m it
  drew the pistol, and once killed it did not come back. A raider and a soldier resting 40 m away in plain sight neither woke nor fired.
- The whole desert check without the island (`-desertotest -seed 1000 -noisola`): 172 of 172.
- In the standard game (`-survivaltest -survivalarmed -seed 1000`): 95 of 95. Gunmen arrived from the third wave, none before; a soldier
  and a raider put about 13 m away in the tower hall took aim, fired and hit.
- In co-op over the network (9 December 2026, seed 2961, no graphics card, two processes on one machine over loopback; **nobody played it by hand**): the
  scenario `s_armati` of `tools/coop/run_all.ps1` (`-Only s`) passed **33 of 33** on the guest and **23 of 23** on the host in 57 s, in five runs in a row. A
  raider with the shotgun and a soldier with the assault rifle, born 13 and 11 m from the guest on open sand, were puppets there with the same bodies and
  arms; the weapon came up 0.53 and 0.63 s before the first shot, every line of their shots passed within 0.7 m of the guest's chest (the check allows
  2.5 m), the guest was hurt with the direction shown, and the host saw its health drop. With the guest stepped back and the host walking up, the shots went
  to the host and the guest saw its health drop. The guest killed the raider (dead on the host, +100 points and the kill its own), the host killed the soldier
  (dead on the guest, not its kill), both dropped their weapons, and the guest had counted exactly the shots fired on the host (5 and 12). The landmark
  tower's sniper, 76 m above the sand, went up for the guest alone (131 m from the tower, the host 426 m): the sight came on and locked 0.37 s before the
  shot, after 1.67 s of aim, the shot passed 0.2 m from the guest's chest and hurt it, the guest killed the sniper (+100 points, its kill), and the tower
  did not put another up (`DesertMode.Taken` on the host). The weapon is picked by the network id (`Gunmen.Weapon`), so every run of this scenario gives
  the same two arms: the other four are not exercised over the network. The first run failed one check that was the test's own: it had sent the host back
  to where the desert starts, 120 m from the landmark, and the sniper went up for the host.
- Photographs from the player's eyes were looked at (`-desertshots`, `-survivalshots`).

Not verified: co-op between two machines, with three or four players or with the other four arms (the scenario runs two processes on one machine, and
every run gives the same two arms); the night; play by hand or with a controller; the cost in frames of many gunmen at once; a sniper on a balcony (the
checks and photographs used roofs).
