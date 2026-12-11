# The flying island

Request of 29 November 2026, for [the desert](the-desert.md): the cathedral is a giant flying island. It moves forward only if men pull it with ropes from the ground; every man
costs materials and points, and nobody is there at the start. The island hangs far higher than the towers, and the way back up from the sand is a rope that is always attached and always
reaches the ground.

Second request, 30 November 2026, after the first one had been played: the island is a little lower; the rope glitches a lot when one climbs it; it is not clear how to buy the men who pull the island; and
the bikes and the plane should live on the island, with a way to take them up (a lift) and a way to go down (a slide, which is risky: it has to be thought through and done well).

Third request, 2 December 2026: on the rope one has to do buggy parkour; use it as if it were a wire, taking the grappling hook as the model. Since then the rope is not climbed: it is ridden.

Fourth request, 2 December 2026: improve the island more; find bugs and what was done in a hurry or not done well, add a critical and creative view of one's own; the cathedral and the way the vehicles are handled may change too. What that round found and changed is in [the fourth round](#the-fourth-round-2-december-2026).

Fifth request, 2 December 2026: go on with improvements, bug fixes and refactoring. What that round found and changed is in [the fifth round](#the-fifth-round-2-december-2026).

Sixth request, 3 December 2026: make the island better, it looks very fake; and the bikes are parked one in front of the other. What that round found and changed is in [the sixth round](#the-sixth-round-3-december-2026).

On 4 December 2026 what still looked made up in the photographs was taken up: the front of the cathedral, the headlights of the bikes and the inside of the hangar; see [the front, the headlights and the hangar](#the-front-the-headlights-and-the-hangar-4-december-2026).

On 9 December 2026 the island was taken into co-op over the network (it had been left out on purpose), and three ways down were asked for: leaving the island by riding a bike off its edge, leaving the plane while it flies, and leaping off a bike whenever one wants. What that round changed is in [In network co-op](#in-network-co-op) and [the island in co-op and the jumps](#the-island-in-co-op-and-the-jumps-9-december-2026).

This page says how it plays, what is decided, the code and how to check it. Everything the requests did not say (how many men, what they cost, how fast the island goes, what the island looks like,
what happens to the garage and to the dungeons, how the lift and the slide work) was left to the developer: the list of decisions is below, so that each one can be changed.

## How it plays

1. **The start.** You wake on the churchyard of the cathedral, at 07:00, as always, but the cathedral stands on a rock that hangs **170 m over the sand** (it was 208 m until 30 November): the tallest tower is 76 m, the tallest butte 95 m,
   and the point of the rock is 124 m over the flat sand at the start and always more than 15 m over everything along the whole way. Nobody pulls it: **the island does not move** until the first man is hired.
   There are no stairs: the plinth and the twelve steps of the cathedral on the sand are not built (they come back with `-noisola`).
2. **The bell** (a timber gallows on the forecourt, F) **hires a man.** A **board** stands beside the gallows, a few steps to the west and facing north (the side one comes from, walking down from the cathedral), with a lantern over it that is lit at night: it says what the bell is for ("hire the men who pull the island: it does not move by itself,
   the more men pull the ropes the faster it goes"), and its last lines are alive: how many men pull, how fast the island goes, how far it has gone, what the next man costs. The first one costs 400 points and 6 wood and 4 iron; each one after that costs more.
   The line that F shows says what the next man costs against what you have, what is missing and where it comes from (points are won by killing; the materials fall from the enemies and are sold by the market of the churchyard), or what the island will do with him.
   The objective line at the top says the same in a sentence. A hired man walks out ahead of the island, on the sand, and pulls it with **his own rope**, tied to a cleat on the south edge of the rock (twelve cleats, six on each side of the climbing rope).
   He leans into it, the rope over his shoulder and both hands on it; far away he is a plain figure in the same stoop, within 130 m of a player a real survivor's body (`SurvivorBody`) that hauls and walks at the island's speed. He cannot be hurt and he does not block anybody: it is a sight, not a fight.
3. **The lever** (stone stand with a timber handle, F) **stops the men and lets them go again.** The island slows gently (a man hired is not a jolt) and stays where it is. With nobody hired there is nobody to stop: its line and the answer to F say so and send one to the bell.
4. **The rope.** At the end of a stone **jetty** that leaves the south edge of the plateau, a davit holds a pulley, and from it hangs a rope that **always reaches the ground**: it is let out or taken in as
   the sand under it rises and falls, and over a lake it stops at the water. It is not climbed: it is **a line one hooks onto**, as with the grappling hook. **F** where you look at it (up or down along it), or the **grapple's key aimed at it** from up to 72 m
   (the hook flies to it and the winch of the harness pulls you over, no faster than the grapple does), clamps the winch on the rope, and from there it **goes by itself**, with the pull, the top speed (20 m/s) and the brake of the grapple's reel: **from the island down, from anywhere else up**
   (about 9 s for the 177 m; from the island the winch first brings you beside the rope, past the end of the jetty, and only then lets you down). The weapon stays in your hands: you can aim, fire and reload and look all round (the body hangs beside the rope, which runs in front on the left as you took it, and does not swing round with the look). **W/S** (the stick)
   choose the way, and it stays chosen; **C held holds still** (B on the pad, which switches); **Space or the grapple's key let go** with a small hop that keeps some of the speed upwards (a long fall is a long fall: it kills as everywhere). At the top, with
   the feet level with the jetty, you are swung onto it; at the bottom you are set down on your feet. The rope sways a little and trails behind the island when it goes, and you go with it; a seat beside yours sees you hang from it with the winch and the strap.
5. **The way home.** From the sand, the golden arrow at the top centre points at the foot of the rope (`DesertHome`) and says how far it is, and so do the minimap and the Select map; only within 90 m of it, where the arrow is off, the objective line says it in words
   (*la corda dell'isola a 40 m, a destra*). On the island you are home, and the arrow is off.
   Both paper maps (the minimap and the Map page of Select) draw **the island itself, where it is now**: a card with the plateau, the cathedral, the jetty and the golden knot of its rope, with a soft shadow, a little fainter for one who is on the sand so that the sand under it can still be read.
   The cathedral and its golden circle are no longer painted on the sand at the start. On the Select map the legend and the line of the distance say *Corda* (or *Isola: ci sei sopra*), and the minimap marks the foot of the rope with a golden dot while it is in the window.
   The island is a sanctuary: nothing hunts on it and nothing that flies stays over it, and while you are more than 45 m over the ground the desert stops sending wanderers to look for you.
   The old safe circle round the place where the cathedral stood is gone from the sand: nothing is held back from there any more.
6. **The hangar and the runway.** The garage is up here now. East of the cathedral, on the strip between its wall and the east edge, a tin roof on steel posts covers a **bay for every bike** (ten side by side, 1.75 m apart, with a name board over the nose of each, and the night lamps of the old garage on the sand);
   the first bike stands in the westmost bay with its muzzle to the south, with nothing in front of it, a bike that is bought is born in the next bay with its name on the board, and the plane is born on the **runway**, a strip along the edge, 70 m from the end of the rock.
   In split screen every seat has a shelter of its own, one behind the other to the north, with an open lane of 5 m in front of each row.
   Everything parked belongs to the island and goes where it goes. A bike ridden at the edge **goes off it and falls**, from 14 km/h on; at the pace of a manoeuvre, and in reverse, the edge stops it 1.4 m short (it brakes at 7 m/s2), so that parking by the rim does not tip a bike over. The platform of the lift and the mouth of the slide are the ways off with the wheels on something; a bike headed for the docked platform is still braked on its way, at any speed, and stops on the deck.
   A plane does not climb off the ground: it rolls along the runway and leaves the rock at its end, flying level. In the air within 500 m of the island it may climb to 40 m over the deck (higher than the ceiling it keeps over the sand), so that it can **come back and land on the runway** from the south.
   A person on foot is not stopped: the island has always had an edge one can jump from. The Use key leaps off a moving bike up here as it does anywhere.
   At the south-west corner of the roof, on a stone post with a lantern, is a **brass bell** (RICHIAMA I MEZZI): F rings back to its place every bike and plane of yours that nobody rides and that was left elsewhere, down on the sand too (the island may have gone on without it); the line that F shows says how many.
7. **The lift** (the way up for the bikes and the plane, and a way down with them). A steel platform hangs on **four cables** from a gantry that runs on a rail along the east edge, and docks at the east edge, level with the deck, where a bike rides onto it along a lane
   (the west leaf is down like a bridge; the platform stops the bike softly before its far gate: no bump). It is called from **a lever at each end of the platform** (on its south rail), from the **pedestal on the apron** (when the platform is down, or docked further along the edge: it brings it back) and from the **bell-pull at the foot of the rope** (on the sand).
   Asking for it stops the island (the men let go and the brakes of the gantry hold it: from 4.4 m/s it is still in four seconds and nine metres). When the island is still the platform looks along its rail for a place where the sand under it is flat enough,
   with no water and no building, runs there, and goes down at 11 m/s at most and 2.4 m/s2 (about 25 s from the top), with whatever stands on it, bike and rider included. On the sand its four legs come down, the east leaf lies down as the top of a **ramp** and a telescopic piece reaches the sand: the bike rides down.
   To come back the bike rides up the ramp onto the deck and a lever (or the pedestal on the apron from above, or by itself after 90 s with nobody near) takes the platform up (about 20 s): the island goes on when it is up. The platform **never comes down on somebody who stands under it** (it hovers over him and says so),
   and **never rises while somebody or a bike is on its ramp**; a bike left on the sand where it comes down is put aside.
8. **The slide** (the way down for a bike or a person, in about half a minute). On the apron, next to the east edge, a lever with a sign (LEVA SCIVOLO): pulled, it stops the island, and when the island is still a **chute** comes out of the rim, piece by piece (about 10 s), with an arch over its mouth and a barrier arm across it
   that is down while the chute moves and goes up when it is all out. The chute is a ramp of 4.4 m with walls, 24 degrees steep, 200 to 400 m long, planned from the sand under it when it is let down: it goes on until it meets the sand and its foot is buried in it, so that the deck runs into the sand with no step.
   A bike rides in under the arch and down the whole chute at 49 km/h at most (it is braked before the rim if it comes faster, never harder than the brakes, so there is never a crash); a person walks or runs down it. At the foot the bike goes on over the sand.
   The chute stays out as long as somebody is on it or within 40 m of its mouth; with nobody for 25 s (or with the lever again) the barrier comes down, a bike left on it is taken to the sand at its foot, and it goes back piece by piece; and the island goes on. It never goes back with somebody on it, and it comes out again if somebody gets on while it goes back.
   If it cannot be let down where the island is (a lake, a building or a steep wall of sand where it would end) the lever says why and asks to move the island on, or to use the lift or the rope. **The lift and the slide are never out together**: each blocks the other, and says so.
9. **From the saddle.** With a bike standing on the ground (under 1.5 m/s), F works the lever or the bell of the island you look at **without getting off**: the levers of the lift (ride on, look at the nearer one, F), the pedestal, the lever of the slide, the brake, the bells. Looking at none, F gets off as always.
   When F would work something, its line takes the place of the riding hint, so one knows which of the two it will do. The rope is not taken from the saddle.

### The men, what they cost and how fast the island goes

Points are taken from the player's score; materials from the cathedral's store (`Fabbrica.Banca`). From the sixth man a rare resource is asked as well, in turn blood, embers and hearts.

| Men | Points | Wood | Iron | Rare | Speed (m/s) | One km takes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 400 | 6 | 4 | - | 0.5 | 33 min |
| 2 | 600 | 8 | 6 | - | 1.0 | 17 min |
| 3 | 800 | 10 | 8 | - | 1.5 | 11 min |
| 4 | 1,000 | 12 | 10 | - | 2.0 | 8 min |
| 5 | 1,200 | 14 | 12 | - | 2.3 | 7 min |
| 6 | 1,400 | 16 | 14 | 1 blood | 2.6 | 6 min |
| 7 | 1,600 | 18 | 16 | 1 embers | 2.9 | 6 min |
| 8 | 1,800 | 20 | 18 | 1 hearts | 3.2 | 5 min |
| 9 | 2,000 | 22 | 20 | 2 blood | 3.5 | 5 min |
| 10 | 2,200 | 24 | 22 | 2 embers | 3.8 | 4 min |
| 11 | 2,400 | 26 | 24 | 2 hearts | 4.1 | 4 min |
| 12 | 2,600 | 28 | 26 | 3 blood | 4.4 | 4 min |

All twelve men cost 18,000 points, 204 wood, 180 iron and 12 rare resources. Twelve men go at 4.4 m/s, slower than a sprint (5.9 m/s), so that a walker always catches up with the end of the rope.
The speed follows the number of men with an acceleration of 0.18 m/s2 (and a braking of 0.27): it takes 24 s to go from a stop to the top speed. The island goes due south, the way the churchyard faces, in a straight line, and
stops after 17 km (the world has a radius of 18 km). While the platform of the lift is away from its dock or the slide is out, the island holds still instead, with a braking of 1.2 m/s2 (`DesertIsland.HoldBrake`).

## In network co-op

Until 9 December 2026 the island was left out of co-op over the network on purpose (it moves, and its place, its men, the lift, the slide and the players on it would have to be kept in step: a task of its own), and a game with a guest had the old cathedral on the sand.
Now the island is in it, with the rule of the rest of the co-op: **the host decides, every machine builds the same world from the seed, and what moves is sent over the wire**.

- **Who has it.** The host: the desert has the island unless the host was started with `-noisola`. The welcome message tells the guest (protocol `pe-coop-49`: one more flag at its end), and the guest builds the same island and is its *follower* (`DesertIslandBody.Follower`): it does not advance it, it follows it.
- **What the host sends** (`IslandState`, `Scripts/Deserto/DesertIslandNet.cs`): the place on the path, the speed, the number of men, the brake, the state of the lift (going down or up, how far, where on its rail) and of the slide (out, coming out, going back), and once the two plans that the host worked out from the sand (where the platform lands and how its ramp lies, where the chute goes), so that both sides agree without working them out again from sand that each built for itself.
  It sends at once when something discrete changes, ten times a second while the island, the lift or the slide moves, once a second when nothing does, and to a guest that joins late as soon as its world is ready.
- **What the guest does with it.** The island moves along the path at the host's speed and is pulled to the host's place a little at a time (it jumps only if it is more than 12 m off); the lift and the slide go through the same handlers as on the host (landed, docked, the slide begun and ended), so the doors, the legs, the sounds, the bikes moved aside and the news are the same, and the body of the guest is carried by the island as on the host.
- **Who decides.** What a guest uses (the bell and the men, the brake, the console, the call and the bell of the lift, the lever of the slide) is asked of the host (`IslandUse`): the host does what it would have done for itself, with the place of that player for its checks (the companions count for "someone under the platform", "someone on the chute", "someone near the ropes"), and sends the line and the sound back (`IslandNote`).
  A man is paid first by the guest, with its own points and materials (the host does not know them), and the host confirms or the guest is given back what it paid (the island is full). The rope and the recall bell stay on the machine of whoever uses them.
- **Not shared.** The bikes and the plane: each machine has its own, parked in the same bays of the hangar, as with the garage on the sand (a parked bike is not shared, a ridden one is seen as a puppet). A guest can leave the host's machine's island behind (a rope to the sand, the slide) as on the host.
- Code: `Scripts/Deserto/DesertIslandNet.cs` (the snapshot), `DesertIslandBody.Net.cs` (the follower, and the host's side of the uses), `Scripts/Coop/CoopGame.Island.cs` (sending and receiving); check: `run_all.ps1 -Only u` (scenario `u_isola`, in testing); protocol and flags in the co-op page.

## Decisions that were left to the developer

Said here so they can be changed. Each number is a constant of `Rules/Desert/DesertIsland.cs`, `DesertIslandYard.cs`, `DesertLift.cs` or `DesertSlide.cs`.

- **170 m high, 46 m of rock under the plateau** (30 November: it was 208 m and 74 m, "a little lower" was asked, and the rope is that much shorter to climb). The tallest tower is 76 m; the rock must clear it, and the tallest dune (33 m) and the roof banners, along the whole straight path, for the seeds that the lab checks, by `MinClearance` = 15 m.
  The relief of the underside was drawn for a rock of 74 m and scales with the thickness, so that the lower island is as lumpy as the first.
- **The island goes in a straight line, south.** A path that bends would have meant a steering wheel; the request said only "forward". The men's lines bend round the places on the sand (`DesertIsland.Shift`), the island does not.
- **The speed per man (0.5 m/s each for the first four, then 0.3)** is a guess at what feels slow with one man and quick with all of them. **The price (400 points + 200 per man; wood 6 + 2 and iron 4 + 2 per man; a rare resource from the sixth man)** too.
  The tower and catacomb loot gives wood and iron, and the points come from killing: the first four men are within reach of a first hour, the last six are a long game.
- **Men are scenery.** They cannot be shot at, hurt or blocked; they only walk. Making the men a target (so that enemies cut the rope) is the obvious next step and would be a game of its own.
- **The cathedral is built at the origin, as always, and then carried up** (`DesertIslandBody.Dock`). All the cathedral's code works in plan coordinates (the plan's x and z are the world's), and rewriting it for a moving frame would have
  touched hundreds of lines. So the island's frame is the plan's, the world is the island's position plus the plan, and anything that has to place something in plan coordinates later (the Library that renews itself) brings the cathedral back to the origin for the length of one call and puts it up again.
- **A work built in the cathedral rebuilds it** (as always), and **while it is rebuilt the island waits** and the player keeps their place on it. The rock does not go: the deck is never missing under the player's feet.
  Until 4 December 2026 the screen then stayed black for up to 25 seconds when the island was far from the first day's stairs
  ([cathedral-and-catacombs.md](cathedral-and-catacombs.md#in-the-desert)); `-desertonly cantiere` builds with the island 900 m away.
  In split screen the rebuild is for every seat: each one is put back where it was (the bounds of the cathedral are in the island's frame, `FloorInstance.frame`, so a seat on the sand below is not inside them and is not touched), and a work built by any seat stands for all
  (`Fabbrica.InPiedi`, in [cathedral-and-catacombs.md](cathedral-and-catacombs.md)).
- **The garage is on the island, and what is parked is carried by it.** A parked bike is a child of the island (of the platform, when it stands on the lift), and the bay it goes back to at a rebirth is kept in the island's frame (`DesertBike.frame`, `home`). A ridden bike belongs to the world
  again, because the body of the rider moves it and a parent that moves would fight him; the island carries the rider (the same carrying as on foot), not the bike. The old shed on the sand stays for `-noisola`.
- **A bike goes off the rim as soon as it is ridden at it.** The edge brakes it only under `DesertIslandYard.EdgeCrawl` (4 m/s, 14 km/h, the speed from which Use leaps off a bike) and in reverse (`DesertIslandYard.LimitAtEdge`, called by the ride physics every frame for a grounded bike that is over the island); the platform of the lift and the mouth of the slide are the open places, and only while they are ready (the leaf is down, the barrier is up). A bike headed for the docked platform (`DesertLift.HeadsForDock`) is braked on the way at any speed: without it the bike came onto the deck at 51 km/h and stopped half a metre past its margin, against the far gate.
  From 14 km/h on (`DesertIslandYard.GoesOffEdge`) a bike is not braked: it goes off the rim and falls, turbo or no turbo, and the line of the prompt says so when the rim is within 45 m straight ahead (*oltre il bordo si vola giù*). On the deck of the lift and on the chute their own rules stay.
  In the air Use leaps off the bike (below) and the jump key held opens the wingsuit; the bike falls by itself (`DesertBike.BeginFall`) and is parked where it comes down, and the recall bell brings it back. A bike that lands under its rider takes the damage of the ride (`(fall speed - 15) x 4`, 60 points at most: the fall of a ridden bike is capped at 30 m/s), so leaping off in the air is also the way to land without it.
  The alternative, a fence, would have shut the jetty and the lift too and would not have stopped a leap. A person on foot may still jump off, and so may a plane (it is meant to).
- **The lift lands where the sand is good, not under the dock.** The platform runs along its rail (between z -8 and 78, never within 8 m of the slide) to a place where the sand under it has less than 3 m of relief, no water and no building, and a ramp of 20 degrees reaches the sand within 14 m; it docks there again afterwards and returns to its lane when nobody is near.
  The sand under the landing is kept built (`DesertTerrain.Pins`, as the sand round a companion in co-op), so that the legs, the platform and the ramp have a collider although nobody is near.
- **The slide is a real surface and not a scripted fall.** A bike or a person rides or walks on it like on any ground: the deck, the walls and the foot have colliders, boxes on the straight line between two cross-sections of the chute (every 1.5 m where it bends, every 12 m where it is straight), so that the deck a rider feels is the one he sees, to a centimetre.
  The chute is made when it is let down (it follows the sand under it, in one of five directions: due east first, then 15 and 30 degrees to each side) and thrown away when it goes back; it is a static body of the world, not a part of the island, and the island holds still while it is out.
- **The walls are higher than they look.** The wall that is seen is 1.15 m; over it an invisible barrier goes on to 4.5 m, because a jump (a double one too) gets over 1.15 m and the chute drops away under a jump, so nobody leaves it by mistake (the fall is 100 m or more).
  The leap off a moving bike (Use at 14 km/h or more: 1.5 m up with the speed of the bike) used to be **refused** on the island, on the platform of the lift and on the slide (`DesertIslandBody.NoLeapAt`): over a chute that falls away at 24 degrees that arc is up to 5 m over the deck, higher than the barrier
  (the first version of the test sent a rider at the wall at several angles and five leaps in eight went over it), and on the plateau it could throw a rider off the rock. Since 9 December 2026 **it is allowed everywhere**: a rider leaves a bike whenever he wants, and that includes leaving the chute or the rock, and whoever clears the barrier does it on purpose. Under 14 km/h Use is still the ordinary step off.
- **The speed on the slide is held to 49 km/h** (15 m/s along the 24 degrees of the slope, 13.7 m/s over the ground, what the speedometer shows): a bike that comes at the chute faster is braked in a funnel that starts 30 m before the rim at 8 m/s2 (and on the chute at 14 m/s2 at most), which is under what a crash costs (a speed drop of more than 8 m/s within 0.14 s),
  so a rider is slowed, never hurt. A bike pushed uphill is held to the same.
- **A dungeon puts the island away** with its men (`Suspend`) as it puts the sand away, and it is back, where it was, when you come out; the chute goes with it. A death anywhere brings you back to the churchyard of the island, wherever the island is now.
  The desert is made anew on the way out, so **a won dungeon gives the vehicles back where they were left** (`DesertBikes.Remember` / `Restore`: what was not in its bay is parked there again, the island or its platform carrying what stands on them); after a death everything is in its bay, as at every rebirth.
- **Nothing is held back where the cathedral stood.** The circle of 42 m round the church without enemies, and the empty ground inside it, belonged to a church on the sand: with the island that is ordinary sand (wanderers are still born at least 40 m from a player).
- **The recall bell is free and instant**, and only on the island (on the sand one walks to the old shed). It never takes a bike from under a rider, nor another seat's. Before it, a bike or the plane left behind came back only by dying.
- **The plane comes back only near the island.** Over the sand the ceiling of the flight stays; within 500 m (on the flat) of the middle of the plateau a plane in the air may climb to 40 m over the deck (`DesertFlight.CeilingAt`). A plane rolling on the deck never lifts off it.
- **The posts reach 0.9 m further from the saddle** than for a walker (a rider sits further from them than one who stands at them), and only a bike that stands takes them: moving, F is for getting off.
- **Co-op over the network has the island** (since 9 December 2026, protocol `pe-coop-49`): the host decides whether the game has it and runs it, and a guest follows it; see [In network co-op](#in-network-co-op). The old cathedral on the sand stays for `-noisola`. Split screen on one PC has the island.
- **The legacy.** Every phase of `DesertTest` written before the island expects the cathedral on the sand and runs with `-noisola` (`tools/player_tests.json` says so), and so do the co-op scenarios written before the island that depend on the cathedral or the garage on the sand (`k_deserto_esce`, `l_deserto_ucciso`, `m_moto`, `q_moto_comprata`, `r_cattedrale` and `t_libeccio`; the host decides, the guest follows); the island has its own phases: `isola`, `corda`, `hangar`, `ascensore` and `scivolo`, and its own co-op scenario, `u_isola`.

## What it looks like

- **The cathedral is dressed stone** (4 December; before, its walls were flat blocks with a photograph on them, its turrets square boxes under smooth pyramids, its merlons all alike and the eye over the portal a flat drawing). Every face is laid stone by stone in courses of limestone 54 cm high (the courses a climber holds on to), in five tones, with mortar in the joints and long and short corner stones
  that alternate; a moulded plinth at the foot. The windows have dressed jambs, voussoirs under a hood mould, a sill and, the wide ones, stone tracery; the buttresses step back in two stages with a weathered set-off and a little gable; between them blind lancets of dark leaded glass; on top a cornice on corbels and a parapet, the coping of a gable with a pinnacle, or, where a wall is ruined, loose stones of different heights.
  The vaults are covered in lead with its rolls every 62 cm and the tower has an eight-sided spire of slate between four pinnacles. **The churchyard** wall is coursed inside and out, with a pointed coping, gabled merlons of different sizes (a few broken) and piers; at its corners stand square turrets of masonry with blind lancets, a corbelled cornice, a parapet, four pinnacles and a slate spire.
  **The front** rises over the lower roofs with blind lancets and little arcades on colonnettes, string courses and corbels, buttresses in three stages beside the portal; **the portal** has four orders of stones stepping out round the arch, two colonnettes on each side, and a steep gable with crockets, a finial and two pinnacled piers, in whose face the **great eye** is carved in high relief: a stepped almond frame, a swelling ball, a grooved iris of verdigris in a ring of bronze round a hollow pupil, heavy lids and five bronze rays. The piers and the jambs of the portal are solid.
- **The rock** is built from the seed of the world (`DesertIslandGen`): a flat deck with the outline of a rounded rectangle (115 x 138 m), a broken lip under its edge and an underside like **a mountain turned upside down**: thin near the edge, with a few great masses
  hanging from it down to a tip 46 m under the deck, broken into the ledges of its layers and hung with spurs and teeth. It is the same mesh that is seen and walked on; its normals are smooth where the rock bends and sharp where it breaks (over 30 degrees).
  Its colour is baked in the vertices (sandstone under the lip, terracotta in the middle, a dark grey-brown towards the tip, thick layers with thin ones inside, olive moss under the edge of the deck) with the hollows shaded darker, since the light under it comes
  from everywhere and would not show them; the shader adds patches a few metres across and, on the faces that do not look up, beds a hand to a metre thick and upright cracks drawn per pixel (`_Cliff`). On the faces that look down the layers fade out (seen from below they drew rings, like the lines of a map) and the rock is broken into blocks of a few metres, each lying a little its own way, with joints that show here and fade there. A photograph of solid stone from the cathedral's kit is laid on the three planes of the rock, of the floating lumps and of what lies on the deck (`_RockPhoto`): from near it is stone and not a flat colour.
- **The edge is torn.** The rounded rectangle of the deck is broken by slabs of its own ground that go on past it, ragged (their tops drawn by the ground's shader, a hair over the deck where they cross the edge), and by ledges lower down, both up to about a metre out (one walks on them), by big uneven bulges of rock under the lip and by buttresses down the walls (`DesertIslandGen.Rim`, `Buttresses`), and broken stones are wedged along the very lip, some half over it, so that no side is a ruled line; none of it where the ropes, the jetty, the lift, the slide, the runway or a stream of sand go. There the paving is only chipped: short, thin broken pieces of it go at most 27 cm past the edge, a hair under the deck and short of the platform of the lift (`LipChips`, `ISLAND_PAVED_EDGE_IS_CHIPPED`).
- **Round it** thirty-four loose rocks hang in the air, bobbing slowly, and five threads of sand pour over the rim and break into dust on the way down (`IslandSandFall.shader`).
- **Its shadow lies on the sand.** Near, the real shadows of the sun; from farther than they reach, a shadow computed by the shaders of the sand and of the props (`IslandShadow.hlsl`), with a ragged edge, that takes away only the light of the sun.
- **Roots and lanterns.** Roots torn out of the earth of the edge hang round it and move a little in the wind, and iron lanterns hang under it on chains: dull amber by day, lit at night with a light of their own, so that from the sand at night the island is a place and not a lump.
  The same iron lantern (`IslandMesh.Lantern`) stands on the pillars of the jetty, over the board of the bell, at the foot of the rope, on the posts of the lift and the corners of its platform and behind the recall bell.
- **The deck** is not a grid of slabs from edge to edge any more: a map of the ground made from the seed (`DesertIslandScenery.Map`, drawn by `IslandGround.shader`) lays old flagstones on the churchyard, the forecourt, the docks and the shelters, earth trodden hard on the ways people and bikes take (with the ruts of the wheels on the runway), cracked rock with the grit of a photograph of gravel near the edge, dry grass where there were gardens, and dry earth with gravel and leaf litter elsewhere. The jetty is paved with slabs. The twelve cleats are iron bollards with a bar across the top, each with a small roller on the post at the edge.
- **What lies on it** (`DesertIslandScenery.Scatter`): west of the church an old graveyard (leaning headstones, crosses, tombs, broken columns, two statues), dead trees, boulders along the rim, stones, bushes and some fifteen hundred tufts of dry grass and pebbles. The big things are solid; the grass is not. They are merged into a mesh for each square of 48 m, with a coarser one from far away.
- **From the ground the island is a dark mass in the sky**: the sun cannot reach what looks down, and the standard fog of the desert (a layer of dust on the ground) would turn it into a pale cut-out. So the island keeps 40% of the low fog and is lit from
  below by the sand, more on the faces turned to the side of the sun (`_FogMul` 0.4, `_Bounce` 0.42): it comes out as warm brown rock with relief, still hazy from far away.
- **The men** are three labourers of the sand ([characters.md](characters.md#the-men-of-the-island)): an old man with a long grey beard under a wound indigo headcloth, a burly one with a heavy moustache,
  a red sweat band, a leather jerkin and bare forearms, a young one under a wide straw hat with a bedroll across his back; the twelve are four of each. All wear a hauling harness with a thick pad of leather
  on the right shoulder, where the rope runs. Near (within 160 m of a player) each is an animated body; beyond, a figure of the same colours, in his stride or standing easy. Each turns as his rope pulls.
- **How they work.** While the island goes they lean into their ropes, the rope over the shoulder and in both hands; on the call (*hooo… HUP*) each gathers himself on the first sound and throws his weight
  on the second, none quite in time with the next, and glances at a player who comes near. **A man just hired runs out to his post** from the island's side instead of appearing there (34 m). **While the island
  stands braked** they let the ropes slack, so that the last metres lie on the sand and rise from there in an even curve, stand easy and shift their weight, wipe their brow, drink from the water skin; two in
  five sit down after a while, forearms on their knees and the rope beside them (others at the next stop); one on his feet waves to a player who comes within 9 m. **At night** each carries a lit lantern at the
  back of his hip (set down beside him when he sits), so that from the island the crew is a string of lights ahead, and its flame lights the sand within 40 m of a player. None of it changes the speed or the
  price of a man: the men are scenery.
- **The ropes** have a shader of their own (`IslandRope.shader`): a rope is a line, and a lit line is black when one looks towards the sun. Up close (a rider's face is at arm's length from it) the rope has twisted strands, 7 cm to a turn, and looks round; from a distance the strands are finer than a pixel and fade out.
  Every point of a rope is as wide as the eye that is nearest to that point can still make out (0.32% of the distance, about three pixels, never under 5 cm and never over 1.1 m): a rope of 5 cm beside the rider and half a metre across 150 m below, both a thread to the eye.
  The men's twelve are old dark hemp, finer than that far away (nobody has to find them), and hang in a belly of up to 7.5 m, each a little differently, breathing with the pull: straight and light, they were lines drawn with a ruler on the sky.
- **On the rope** the winch of the harness (the grapple's, smaller) is clamped on it at the belt with a thin strap, out of the way until one looks down; taken from afar with the grapple's key, the strap is the cable that pulls the rider over.
- **The headlights of the bikes** (4 December; before, white ovals even parked at noon) are glass over a reflector (`Resources/Shaders/Headlight.shader`): the glass shows the sky and the sand, more towards its edge, the concave reflector behind it shows them upside down and darker, with the fine flutes of an old lamp, and the lamp itself is lit only when the bike is ridden at night or under a roof. The lens of the home bike is a shallow dome. The bikes of the track mode and the window of the store keep the lamps they had.
- **The hangar** is a roof of old corrugated tin (its ridges seen from below too, with a strip of yellowed translucent sheet in every span that lets the day in: it glows and lights what is under it as much as the sun outside, less in a storm of sand, not at all at night) on rafters and purlins over rusty posts, high at the open front and falling to the back, on the old flagstones, with the bays marked by iron strips let into them and a name board hung over the nose of each bike (on posts at the height of the eye they were a fence in front of the bikes; the posts of the roof stand between the bays, never in front of a nose); its lamps are lit at night. **The recall bell** is a big brass counter bell on a stone post, with RICHIAMA I MEZZI on two faces. **The runway** is earth trodden hard, 7.2 m wide, marked with whitewashed stones down both sides and across its north end, with a windsock.
- **The lift** is a platform of old planks held by iron straps, with rails and faded hazard kick plates, hanging from four cables from a gantry with a trolley, a lantern and a red light that can be seen from the sand; the iron of it is rusted (the matter `IslandMesh.Rust` of `DesertProp.shader`: patches of rust and streaks of it running down). At each end of the deck, on the south rail, a console with a lever and the word ASCENSORE. The apron it docks at is old paving, and whitewashed stones mark the lane that leads to it from the runway. At night lamps light the deck and the head of the lane.
- **The slide** is a deck of rusted iron with a worn dashed centre line, a hazard line along each wall and hazard stripes on the wall tops, lamps every 6 m, girders and cross-beams under it; at its mouth an arch of stone with the name SCIVOLO on both faces and two lamps, and a striped barrier arm; while it comes out or goes back a bar with two red lamps runs ahead of the pieces, with the sound of its winches.
- The photographs of the phases (`-desertonly isola -desertshots`, and the same with `corda`, `hangar`, `ascensore` and `scivolo`, in `hotel_build/deserto/`) are the way to look at it: the jetty and the rope, the island from far by day and at sunset, from under it, the rope seen from its foot by day and at night,
  the jetty and the cathedral, the gallows and the lever, the bell and its board, the men on the sand, the twelve ropes, the hangar by day and at night, the runway, the lift on the sand, the slide. `-desertonly vedute -desertshots` fills the hangar and the ropes and photographs everything from the places where a player stands (`vedute_*`), with few checks: it is for looking.

## What it sounds like

All of it is made by code, like the other sounds of the game (`SoundIsola.cs`); the rumble and the groans of the rock follow the volume of the ambience, the rest that of the effects.

- **The rock.** While the island goes it rumbles from under the deck, faint with one man and full with twelve, coming and going over a few seconds; it **groans** as the ropes take the weight, once more as it settles, and now and then on the way.
- **The ropes and the men.** The ropes **creak** at their cleats (the nearest ones to a player). The man nearest to a player **calls the pull** (*hooo… HUP*), and from four men on others answer him: faint from the island, high over them, loud beside them. Whoever walks near them hears their **steps** in the sand, or the splash of them in a lake.
- **The rope one rides.** The winch of the harness hums low while it holds and whines higher the faster it runs; letting go, being set down on the sand and being swung onto the jetty have a sound of their own.
- **The lift and the slide** keep the sounds they had (doors, creaks, the toll, the hum of a motor), and the loops of the island start again after a dungeon.

## The code

`unity/PryingEyes/Assets/_PryingEyes/`:

| File | What it does |
| --- | --- |
| `Rules/Desert/DesertIslandScenery.cs` | What the deck is made of and what lies on it, pure: the map of the ground, the ways, the graveyard, trees, boulders and tufts (`Scatter`), the loose rocks round it and where the sand pours off (`Floating`, `Falls`). |
| `Scripts/Deserto/DesertIslandBody.Scenery.cs`, `Resources/Shaders/IslandGround.shader`, `IslandSandFall.shader`, `IslandShadow.hlsl` | The things on the deck (merged by squares), the loose rocks, the falling sand and the far shadow of the island; the shader of the ground reads the map. |
| `Rules/Desert/DesertIsland.cs`, `DesertIslandGen.cs` | The pure rules, checked by `tools/desertlab`: the numbers above, the path (and the braking when the lift or the slide holds the island), the cost, the places of the ropes and of the men, the rope (length, sway, the speed of the ride: `LineSpeed`, the grapple's reel, `GrappleReel.cs`), what the island carries and where it is a sanctuary; the shape of the rock (the deck, the lip and the long tapering body) as plain arrays. |
| `Rules/Desert/DesertIslandYard.cs` | The hangar (bays and roof), the runway, and the rule that stops a bike at the edge (`LimitAtEdge`: it can still stop before the margin, with the open places of the lift and the slide left out). |
| `Rules/Desert/Ashlar.cs` | The dressed stone of the cathedral as numbers: the courses and blocks of a face of any shape, round the holes of its openings, with the corner stones; checked by `tools/desertlab`. |
| `Scripts/Proc/FloorBuilder.Masonry.cs`, `FloorBuilder.Gothic.cs`, `FacadeKit.cs` (`Cathedral`) | The cathedral of the desert: the stones as meshes and the mouldings, then the walls, the roofs, the churchyard, the front, the portal, the eye, the turrets and the crown of the wall. |
| `Resources/Shaders/Headlight.shader` | The glass of the headlights of the bikes of the desert. |
| `Rules/Desert/DesertLift.cs` | The lift as numbers: the dock and the rail, the deck (what a bike may do on it: `LimitOnDeck`), the ride (`Advance`: gentle, at most 11 m/s and 2.4 m/s2, stopping on the mark), and where it can land and how long the ramp is (`Ground`). |
| `Rules/Desert/DesertSlide.cs` | The slide as numbers: the shape (`Drop`: apron, crest, straight), the choice of a direction and a length from the ground (`Choose`, `Try`), the cross-sections (`Sections`), the funnel and the speed limit (`LimitAlong`). |
| `Scripts/Deserto/DesertIslandBody.cs` | The root that moves (a kinematic body with the colliders of the rock, the jetty and, once docked, the whole cathedral), the carrying of every player on it, docking the cathedral, hiring, the edge of the plateau for a bike (`RideEdgeLimited`). |
| `Scripts/Deserto/DesertIslandBody.Rock.cs`, `IslandMesh.cs` | The rock (a mesh that is seen and walked on), the jetty, the davit and the twelve cleats; a small mesh builder for what is fixed on it. |
| `Resources/Shaders/DesertProp.shader` | The shader of the things of the desert, with properties that only the island turns on (their defaults leave every other prop as it was, and the island phase checks it): `_DetailScale` stretches the grain (patches, layers, the distance at which the fine grain fades) so that a cliff of a hundred metres has patches of a few metres; `_Paving` turns the vertex alpha from the wind into the amount of paving, drawn as slabs of 1.8 x 1.2 m in courses that break joint, lighter or darker one from the next, with joints that fade out when they are thinner than a pixel; `_FogFloor` and `_FogMul` say how much of the low fog the island keeps over the sand; `_Bounce` lights the faces that look down with the light of the sand, more those turned to the side of the sun; `_Cliff` draws beds and cracks per pixel on the faces that do not look up and breaks into blocks those that look down; `_NightGlow` makes the light of its own shine only at night (the glass of the lanterns); `_RockPhoto` with `_RockBase`, `_RockNormal` and `_RockTile` lays a photograph of stone on the three planes of the object. |
| `Scripts/Deserto/DesertIslandBody.Under.cs` | The roots torn out of the edge and the iron lanterns on chains under the rock, lit at night. |
| `Scripts/Deserto/DesertIslandBody.Rope.cs`, `Resources/Shaders/IslandRope.shader` | The rope: its length that follows the ground, its sway, what F takes where one looks (`RopeInSight`) and the grapple's sight on it (`RopeAimed`), its width at every point (`RopeWidthFor`). The ropes (this one and the men's) are lines, and a lit line comes out black when one looks towards the sun: their shader gives them a colour of their own, darker at night, the strands, and the desert's low fog. |
| `Scripts/Deserto/DesertIslandBody.Men.cs` | The men on the sand and their ropes: where they walk, the far figures (the three men, two strides and standing easy), the bodies near, the line of each rope. |
| `Scripts/Deserto/DesertIslandBody.Haulers.cs` | What the men do besides walking: the heave on the call (`HeaveAt`), the arrival of a man just hired, the rest while braked (the rope let slack on the sand, sitting, the gestures, the wave, where the head turns), the lanterns at night and the water skin. |
| `Scripts/Survivors/SurvivorBody.Haul.cs` | The body of one of the three men (`CreateHauler`, `Resources/Haulers`) and the hauling pose: `SurvivorInput.haul` with `haulTug`, `haulEase`, `haulSit`, `haulGesture` and `lookAt`, and the points where the rope runs over the shoulder and through the hands. |
| `Scripts/Deserto/DesertIslandBody.Posts.cs` | The bell and its board, the lever and the grip of the rope, and the consoles, the pedestal, the bell-pull, the lever of the slide and the recall bell (`IslandPost`, an `IInteract`, one kind for each; `UsableFromSaddle` says which a rider takes); the objective lines. |
| `Scripts/Deserto/DesertIslandBody.People.cs` | Who is about the island and who is told what: the players of the machine (every seat of a split screen), how near they and their eyes are, and a line to whoever acts, to everybody or to one seat. |
| `Scripts/Deserto/DesertIslandBody.Sound.cs`, `SoundIsola.cs` | When the island is heard (the rumble, the groans, the creaks, the calls and the steps of the men; the loops that start again after a dungeon) and the generators of its sounds, with the winch of the rope. |
| `Scripts/Deserto/DesertMapTiles.cs` (`DesertIslandCard`), `Rules/Desert/DesertMapGen.cs` (`PaintIsland`) | The island on the paper maps: the card laid where it is, over tiles painted without the cathedral on the sand. |
| `Scripts/Deserto/DesertIslandBody.Hangar.cs` | The hangar and the runway: the roof, the bays, the name boards, the lamps, and the recall bell (what it calls home: `DesertBikes.CountStrayed` and `ReturnHome`). |
| `Scripts/Deserto/DesertIslandBody.Lift.cs`, `.LiftBuild.cs` | How the lift works (one trip, the calls, the island held, the safety, the bikes moved aside from where it lands) and what it is made of (platform, cables, gantry and rail, legs, the two leaves, the ramp, the two consoles, the pedestal and the bell-pull, the lamps). |
| `Scripts/Deserto/DesertIslandBody.Slide.cs`, `.SlideBuild.cs` | How the slide works (the lever, the plan, the chute coming out and going back, the barrier, the speed on it, the idle time) and what it is made of (the lever, the pieces with their colliders, the arch, the barrier arm, the head bar). |
| `Scripts/Deserto/DesertBike.cs`, `DesertBikes.cs`, `DesertGarage.cs` | A bike has the frame of its bay (the island's or the world's), `AttachToCarrier` makes a parked bike a child of whatever carries that place, and the garage puts the bays and the planes on the island. |
| `Scripts/PlayerController.Rope.cs` | The ride on the rope: the controller is switched off, the winch takes the body beside the rope (pulling it over from where it was), the keys, letting go, the swing onto the jetty and the winch clamped on the rope (`GrappleVisual.DrawClamped`). `CarryBy` moves a player with the island or with the platform. |
| `Scripts/PlayerController.Grapple.cs`, `GrappleVisual.cs` | The grapple's key aimed at the rope: the hook flies to it and the player is on it. |
| `Scripts/PlayerController.Ride.cs` | The ride: the edge of the island for a grounded bike, the speed of the slide, the hint for the plane on the runway, the posts used from the saddle, the way back of the plane over the deck. |

Changes elsewhere: `FloorDirector.Catacombe.cs` (`GoToHub` builds the cathedral at the origin and docks it; the spawn is on the island), `FloorDirector.Desert.cs` (the island is created with the desert, the objective line, the fall guard keeps no place on the island),
`FloorDirector.Dungeon.cs` (`Suspend` / `Resume`), `FloorBuilder.cs` (`FloorInstance.frame`: `RoomAt` and `CeilingAt` know the offset), `WallBuy.cs` (the armoury panels are captured to go up with the cathedral), `HubInteract.cs` (the points of use follow the island),
`DesertCathedral.cs` (`BuildIsland`: no plinth and no stairs; the braziers and banners are on the island; the library renews under `WithHubAtOrigin`), `DesertDirector.cs` (sanctuary, navmesh blockers, the wanderers pause), `DesertHome.cs`, `HUD.DesertMap.cs` and `HUD.DesertHub.Map.cs`
(home is the island or the foot of the rope; the garage is marked in the hangar), `LightShafts.cs` (the dust motes live in the island's space), `SeatAvatar.cs` (a companion on the rope hangs with the weapon, as on the grapple), `PlayerController.cs`, `.Mantle.cs`, `.Parkour.cs` and `.Slide.cs`, `DesertTerrain.cs` (`Pins`:
places where the sand is kept built although nobody is near: the landing of the lift and the foot of the slide), `Interact.cs` (a thing parked on the island is chosen by the collider that is hit, not by the body that holds it; from the saddle only some things are offered, from a little farther), `DesertSky.cs` (the sun lights the arms, the weapon in the hand and the survivors' bodies too: [characters.md](characters.md)),
`HUD.cs` and `HUD.Skin.cs` (the objective in two lines: [hud.md](hud.md)), `DesertScatter.cs` (strips of sand kept clear under the lift and at the foot of the chute) and `WallBuy.cs` with `FloorDirector.Catacombe.cs` (only the cathedral's own panels go up with it).

## How to check

```powershell
dotnet run --project tools/desertlab -c Release                      # the pure rules of the island, the lift and the slide, no Unity
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -desertonly isola      # the island in the real game: the start, the rope both ways, the men (their prices, their arrival, their rest, gestures, waves and lanterns), the speeds, the lever, a work built while it goes, the Library
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -desertonly corda      # the ride as the rider sees it: F wherever one looks along the rope, up and down by itself, the keys, the grapple's key aimed at it, jumps of the camera, how much of the view the rope takes
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -desertonly hangar     # the bays, the bikes bought, the plane and its way back, the edge (a bike creeping at it stops before it, on the throttle alone it goes off, from every side), Use at speed leaps, Use in the air leaps and the bike falls by itself, the plane left in the air with Use held (a tap lands it), a rider carried by the island, the recall bell on foot and from the saddle
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -desertonly ascensore  # a bike onto the platform, down, the ramp, up again, the safety, and down and up without getting off
& $exe -batchmode -autotest -desertotest -seed 1000 -desertonly vedute -desertshots    # photographs from the player's places (with the graphics card, not while another game runs)
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -desertonly scivolo    # the lever, the chute out, its shape with rays, a bike at 79 km/h down it, a person, eight tries of Use at speed (each one leaps), the chute back
& $exe -batchmode -autotest -desertotest -seed 1000 -desertonly isolacosti             # what a frame costs from the player's places, by day and night, with a full hangar and twelve men (with the graphics card)
& $exe -batchmode -nographics -autotest -desertotest -seed 1000 -noisola               # the older phases, with the cathedral on the sand
.\tools\coop\run_all.ps1 -Only u                                                      # the island in network co-op: two processes on one machine, the host runs it and the guest follows (men, brake, lift, slide)
```

`tools/player_tests.json` lists them all (`desertisola`, `desertcorda`, `deserthangar`, `desertascensore`, `desertscivolo`, `desertisolacosti` and `desertotest`). `isola` also writes the island's sounds as WAV files in `unity_logs/isola_suoni/`, to be listened to outside the game.

## Verified on the day

On 30 November 2026, on the build of the branch, seed 1000, without a window (`-batchmode -nographics`), one run for each line:

| What | How | Result |
| --- | --- | --- |
| The island: the start, the board and the prompts of the bell, the rope both ways, the men and their prices, the speeds, the lever, a work built while it goes, the Library | `-desertonly isola` | 77 of 77 (78 with the photographs) |
| The climb as the climber sees it: jumps of the camera, how much of the view the rope takes, with the island still and at 4.4 m/s | `-desertonly corda` | 21 of 21 (twice) |
| The hangar, the runway, the edge, the plane, a rider carried by the island, Use at speed (since 9 December it leaps, see the last round) | `-desertonly hangar` | 35 of 35 (then) |
| The lift: the three calls, down with a bike, the ramp, up again, the safety | `-desertonly ascensore` | 44 of 44 |
| The slide: the lever, the chute out, its shape by rays, a bike at 79 km/h, a person, eight tries of Use at speed (refused then, leaps since 9 December), the chute back | `-desertonly scivolo` | 36 of 36 (then) |
| Everything written before the island, with the cathedral on the sand | `-desertotest -noisola` | 154 of 154 |
| A dungeon puts the island away and brings it back | `-desertonly dungeon` | 59 of 59 |
| Split screen on one PC: two and four seats on the island, two with `-noisola` | `run_split.ps1 -Desert` | 73 of 73, 77 of 77, 70 of 70 |
| Co-op over the network (the cathedral on the sand): the desert, the bike, the bike bought, the works | `run_all.ps1 -Only j,m,q,r` | all green; `q` once failed (the bike had stopped when the check looked) and passed twice more here and twice on the build of `preview` |
| The mantle in the desert | `desertmantletest` | 23 of 23 |
| The rules, no Unity: 206 checks, 33 of them about the island, the hangar, the lift and the slide | `python tools/studio.py test desert` | all pass |

What the lab says about the real ground, over four worlds along the whole 17 km: the rock is never nearer than 16 m to the sand, a butte or a tower (the rule is 15 m); the rope is between 123 and 177 m long and always reaches the ground; a chute can be let down in 99.6% of
the 1,136 places checked every 60 m (81.5% straight east; 198 to 392 m long, never ending in water, on a building or on sand that rises more than 28 degrees), the lift finds a flat landing in 98.3%, and either of the two in 97.9%; the longest stretch of the path
with no landing for the lift is 180 m (41 s of the island at full speed), and there the lift says so and asks to move the island on, or to go down by the slide or the rope.

What the runs found on the way, and what was done:

- **The first slide test sent a rider at the wall after Use at speed, at eight angles, and five of the eight leaps went over a barrier of 4.5 m.** The leap was refused up there instead (a barrier that stops it would be 10 m high); on 9 December 2026 it was allowed again, on purpose: see the decisions.
- **The check of the sideways speed of the eye on the rope counted the last tenth of a second of the grab as hanging** (1.7 to 2.15 m/s at 3 m under the pulley, over the limit of 2 in one run in three, with no jump of the camera: the longest step was 2.4 cm). A window of 50 ms now belongs to one state, and hanging is measured at 0.5 m/s at most.
- **The first photograph of the board, hung on the gallows, showed the bell in front of it**, hiding part of the text (the bell is three quarters of a metre across and hangs a hand's breadth in front of the board). The board now stands on its own beside the gallows.
- **The split-screen test looked for the words of the old objective line** and teleported the seats to the height of the sand for the photographs of the bikes, under an island that is 170 m up: both are changed, and the objective line, with four seats, is checked for the first time on the island.

### The rope as a line (2 December 2026)

The third request was measured first, with the new `corda` phase on the build before the change: 13 of 38 checks failed. Climbing used the hands of the parkour, which changed their hold ten to twenty-nine times a second; the body swung 68 cm round the rope with the look; Space let go and in the same frame jumped again in the air; the 177 m were climbed by holding W for half a minute; and F did not answer when one looked up or down along the rope.

Reading the new change before the commit found one more fault, in a case no check covered: hooked with the grapple's key from across the island, the rider began to go down while still being pulled towards the jetty, and was pulled faster than the grapple does (the pull was cut to 1.2 s).
Now the pull is never faster than the grapple's, from the island the ride starts only beside the rope, and `corda` checks it from the forecourt, 30 m away.

On the build of the branch, seed 1000:

| What | How | Result |
| --- | --- | --- |
| The ride: F wherever one looks, down and up by itself in under 10 s with the weapon in hand, the keys, Space and the hook key, the grapple's key aimed at it from 13 m on the sand and from 30 m on the forecourt, the island at 4.4 m/s | `-desertonly corda`, without a window and with the photographs | 39 of 39 both ways |
| The island, the lift, the hangar and the slide | `-desertonly isola`, `ascensore`, `hangar`, `scivolo` | 77 of 77, 44 of 44, 35 of 35, 36 of 36 |
| The grappling hook itself | `-grappletest` | 20 of 20 |
| Split screen, two seats on the island | `run_split.ps1 -Players 2 -Desert` | 73 of 73 |
| The rules, no Unity (the line pulls like the grapple's winch: `ISLAND_LINE_PULLS_LIKE_THE_GRAPPLE`) | `python tools/studio.py test desert` | all pass |

One run of `ascensore` on the same build gave 42 of 44: just after a frame of 0.16 s the scripted rider, coming back from the sand, missed the ramp (the second failure follows from the first). It passed when run again, as it had twice before the last fix; the lift's code did not change.

The photographs (`corda_*` in `hotel_build/deserto/`) show the rope in front on the left when it is taken, the sights clear, the winch at the belt when one looks down, in the third person a survivor who hangs beside the rope and, hooked from the forecourt, the thin cable that pulls one along the jetty. Nobody has ridden it by hand, and no pad was held.

### The fourth round (2 December 2026)

Asked: improve the island, find bugs and what was done in a hurry or not done well, with a critical and creative view. The island was photographed from the places where a player stands (`-desertonly vedute`) and its paths were walked again by script.
What was found, and what was done:

- **The sun of the desert did not light the arms, the weapon in the hand or the bodies of the survivors**: in full day they were black, on the island and everywhere in the desert (a plain light lights the world alone, and these are on light layers of their own).
  The sun now lights them too, as the lamps of the floors do. This changes how the hands and the weapons look across the whole desert.
- **The men looked unfinished**: from far each was a stretched capsule with no shadow, from near a body that walked with its arms at its sides, and the rope was tied at the belt, so nothing said they pulled. They now lean into the rope, over the right shoulder and through both hands, and the four survivors take turns.
- **Each man's rope had one width for its 200 m**, taken at its middle: the end beside the player was a beam. Every point now has the width the nearest eye needs, like the rope one rides.
- **The rock looked soft**, like dough: every face was averaged into its neighbours, and the underside was a shallow bowl with a few thin tongues. It is now a mountain turned upside down with ledges and spurs; edges sharper than 40 degrees stay sharp, beds and cracks are drawn per pixel, and the sand lights more the side of the sun.
- **Under the island there was nothing** and at night it was a hole in the sky: roots, and lanterns on chains that are lit at night.
- **The lamps were glowing yellow cubes**, and those of the jetty were buried inside the timber of the davit: they are iron lanterns now, on top of the timber, and the one of the bell-pull at the foot of the rope too. **The knobs of the levers were cubes**: they are rounded.
- **The name boards of the hangar stood on posts at the height of the eye** and made a fence in front of the bikes: they hang from the roof. **The sign of the slide broke the word** as SCI VOLO: LEVA SCIVOLO.
- **The chute was planned again at every frame** while somebody stood in its mouth, although the island holds still then: it is planned once. **A bike on the pad in front of the rim was thrown down to the sand** when the chute went back: it stays on the island.
- **The lift came down through a bike left on the sand** where it lands: it is put aside. **A platform docked further along the edge could not be called**: the pedestal brings it back.
- **Bushes grew up through the lift's platform on the sand**, and a rock or a tree could stand at the foot of the chute, where a bike arrives at up to 49 km/h: while the lift or the chute is down, the sand under them and ahead of them is kept clear (nothing drawn, nothing to bump into, no camp fire), and it comes back when they leave.
- **A weapon panel hung in the sky 40 m east of the island** (a small dark square, seen in the photographs from the lift): a place of the sand built while the cathedral was being made made its panel in that moment, and it was carried up with the cathedral, off its own wall. The list of panels to carry up is now closed before the build pauses.
- **A plane that had left the runway could never come back**, the ceiling over the sand being far below the deck: near the island a plane in the air may climb over it. **A bike or the plane left behind came back only by dying**: the recall bell.
- **Every lever needed getting off the bike**: F works them from the saddle. From a bike that has just ridden onto the platform the only lever was behind the rider's back (the head turns 100 degrees at most), so there is a lever at each end.
- **The long objective line of the desert wrote its second line over the first** and ran into the label of the guide arrow; on a screen wider than 2:1 the shades behind the corners stayed at the edges while the writings moved in. Up on the island, against a sky that is nearly white, the plate of the warehouse under
  the minimap was pale grey, the pill under the guide arrow washed out and the objective at rest hard to read: by day the three are stronger ([hud.md](hud.md)).
- **The island's own line said "uomini alle corde" twice** with every man hired, offered *leva: ferma* when the island was already stopped, and wrote the speed with a point: *leva: riparte* then, and a comma as on the board.
- **Far from the island the distance of the rope was written twice**, in the objective line and under the golden arrow: from 90 m on, only the arrow says it. And the first line ran on to a second one when it named both a place and a dungeon: the nearest place now gives way to the dungeon sooner, counting the name of the biome too.
- **The test photographs put the corners of the HUD where the run without a window has them** (its screen is 2556 x 919), not where the picture of 1600 x 900 does: `GameManager.CamShot` now fits the safe frame to the picture.

On the build of the branch, seed 1000, on 2 December:

| What | How | Result |
| --- | --- | --- |
| The island, the lift and the slide, with new checks: only the cathedral's own panels go up with it (those made on the sand while it is rebuilt stay there), nothing of the sand comes through the lift or stands at the foot of the chute, and the sand comes back | `-desertonly isola`, `ascensore`, `scivolo` | 82 of 82, 53 of 53, 40 of 40 |
| The rope; the hangar with the recall bell, F from the saddle and the plane that comes back and lands | `-desertonly corda`, `hangar` | 39 of 39, 41 of 41 |
| A dungeon puts the island away and brings it back; everything written before the island, with the cathedral on the sand | `-desertonly dungeon`, `-desertotest -noisola` | 59 of 59, 154 of 154 |
| The grappling hook itself | `-grappletest` | 20 of 20 |
| Split screen on one PC, two and four seats on the island (the far seat is told the way by the arrow alone) | `run_split.ps1 -Players N -Desert` | 73 of 73, 77 of 77 |
| Co-op over the network (the cathedral on the sand): the desert, the bike, the bike bought, the works | `run_all.ps1 -Only j,m,q,r` | all green |
| The HUD in eight states and fifteen pictures | `HudReview` (needs the graphics) | 666 checks, 0 failed |
| The rules, no Unity: 211 checks, new ones for the plane's way back to the island, the paved deck, the ledges and spurs under the rock, the roots and the lanterns | `python tools/studio.py test desert` | all pass |
| The photographs from the player's places, looked at one by one (53) | `-desertonly vedute -desertshots` | 11 of 11 |

### The fifth round (2 December 2026)

Asked: go on with improvements, bug fixes and refactoring. What was found, and what was done:

- **The island was mute.** It is heard now: [what it sounds like](#what-it-sounds-like).
- **A won dungeon gave the desert back without the bikes and the plane that had been left out** (the desert is thrown away on the way in and made anew on the way out): they are parked where they were, and the one ridden last is still the one the map marks.
- **After a dungeon the motor of the lift was silent** (putting an object aside stops its sounds): every loop of the island is started again.
- **In split screen the news of the lift and the slide** (it has landed, it is back up, it cannot be done) **reached the first player alone**: every seat reads it, and the line of the landing tells whoever is below to ride up the ramp.
- **The third line of the longer prompts was cut off** (the bell, the levers): the box holds four.
- **The paper maps still drew the cathedral on the sand**, with its stair and its circle: they draw the island where it is, with the foot of its rope. **The circle without enemies was still there too, unseen**, round a church that is not on the sand.
- **Pulling the brake lever with nobody hired did nothing, in silence.** It says why.
- **Who is about the island and who is told what** was written four times, in as many files, in slightly different ways: it is in one file now (`DesertIslandBody.People.cs`).
- **What a frame costs** was measured for the first time from the places where a player stands, with a full hangar and twelve men (`-desertonly isolacosti`): 6.4 to 8.8 ms at 1920x1080 on the developer's PC, far under the 33 ms of thirty frames a second; no change was needed.

On the build of the branch, on 2 December, seed 1000 (co-op with its own default seed):

| What | How | Result |
| --- | --- | --- |
| The island (with new checks: the sounds made, measured and heard to start and stop; the maps; the silent lever), the rope, the hangar, the lift, the slide | `-desertonly isola`, `corda`, `hangar`, `ascensore`, `scivolo` | 99 of 99, 39 of 39, 41 of 41, 53 of 53, 40 of 40 |
| A dungeon puts the island away and brings it back, with the vehicles left out and the motor of the lift | `-desertonly dungeon` | 64 of 64 |
| What a frame costs from the player's places (graphics card) | `-desertonly isolacosti` | 20 of 20 |
| Everything written before the island, with the cathedral on the sand | `-desertotest -noisola` | 154 of 154 |
| The photographs from the player's places, the two maps looked at | `-desertonly vedute -desertshots` | 11 of 11 |
| The grappling hook itself | `-grappletest` | 20 of 20 |
| Split screen on one PC, two and four seats on the island (the news of the lift read on every screen) | `run_split.ps1 -Players N -Desert` | 79 of 79, 83 of 83 |
| Co-op over the network (the cathedral on the sand): the desert, the bike, the bike bought, the works | `run_all.ps1 -Only j,m,q,r` | all green |
| The rules, no Unity: 219 checks, new ones for the card of the island on the paper | `python tools/studio.py test desert` | all pass |
| The HUD in its states and pictures, with the longest lines of the island (graphics) | `HudReview` | 778 checks, 0 failed |

### The sixth round (3 December 2026)

Asked: make the island better, it looks very fake; and the bikes are parked one in front of the other. The island was photographed again from the places where a player stands and looked at for what made it read as a model on a table:

- **The outline was a ruled rounded rectangle** ending in a razor edge, over a smooth clay underside: it has a torn rim of ledges, bulges and buttresses now.
- **The deck was one grid of slabs from edge to edge, and empty.** The ground is made of what a place would be made of (flagstones where one walks to a door, trodden earth on the ways, rock at the edge, dry grass in the old gardens) and there is something on it: the graveyard west of the church, dead trees, boulders, stones, bushes and tufts.
- **Nothing round it and no shadow under it**: loose rocks hang beside it, sand pours off its rim, and its shadow lies on the sand even from far.
- **The runway was dark asphalt with zebra stripes, the apron of the lift the same, the hangar a grey slab with painted bays**: all are earth, old stone, iron and whitewashed stones now.
- **The gantry of the lift was a heavy black frame and its platform a dark plate with road markings**: rusted iron and old planks; the slide is rusted iron too.
- **The ropes of the men were twelve lines drawn with a ruler on the sky**: darker, finer from far and hanging in a belly.
- **The bikes** stood in bays that followed each other along the way they faced, so every one stood behind another: the ten bays are side by side now, every bike facing the open front, with a shelter for every seat of a split screen.

The new build was photographed from the same places, and what still looked made up was done again:

- **The ground at the edge looked like melted plastic**: dark wavy lines (the cracks followed the lines of a noise) and oval bubbles for pebbles. The rock is plates with narrow joints and a few angular chips now.
- **From below the island looked like a painted rug, or a map with its contour lines**, with the outline of a rounded rectangle: the layers fade on the faces that look down, which are broken into blocks of rock, there are fewer ledges, more and bigger spurs, much bigger bulges under the lip and sharper edges. The blocks first came out as even cells, like the skin of a giraffe: their joints are bent and fade here and there.
- **The boulders looked like potatoes of clay and the broken columns of the graveyard like sausages with an egg beside them**: the boulders keep their sharpest edges and wear a photograph of stone (with the edges alone they looked like the blocks of a toy), and the columns are fluted shafts on square plinths, broken off on a slant, with a drum of theirs in the dust.
- **The whitewashed stones of the runway came out dark grey** (the shader darkened them as things half in the shade of the ground); **the roof of the hangar was a flat sheet of plastic from below**: it has the ridges of the tin, rafters, purlins and rust.

And once more after the next photographs:

- **The cracks of the ground still looked like worms or veins**: a dark groove with its sides lit read as a raised tube, and sand drawn along the joints as a golden thread. They are thin jagged lines with hardly any relief now, broken off, and where the sand fills them they are gone. On the flagstones both the shader and the photograph of the flagstones itself (the floors of the cathedral too, `modelli/hotel/genera_texture_chiesa.py`) drew cracks where a noise took one value, which made rings and loops like the contour lines of a map: they are cracks that start at a joint and wander now.
- **From the deck the edge was still a ruled line**: the ledges lie under it and the edge itself hides them. Ragged slabs of the same ground go on past it all round the free sides (`ISLAND_EDGE_IS_BROKEN_AT_THE_LEVEL_OF_THE_DECK`); the first ones, plain rock a little under the deck, looked like sheets of cardboard.
- **Under the middle the gullies drew a star**, all running into the tip: they turn from place to place now.
- **The stones and boulders looked like folded paper**, cut in great flat planes: their surface is broken with noise. **The kerb of the lift** was one smooth bar, a stripe painted on the ground, and cut in lengths a row of planks: it is gone, the paving ends on the earth.
- **From very near the rocky ground was smooth**, and the outlines of its slabs plain polygons: it wears the grit of the gravel photograph and the slabs break at three scales.
- **Where nothing may jut the edge was still ruled**, above all the paved landing of the lift, a sheet of paper ending in the air: its paving is chipped, thin (the first chips, thick and cut deep from point to point, hung under the lip like a row of dark tiles seen from the platform of the lift).
- **The pebbles of the deck were smooth dark pellets**: the shadow of contact of the desert's shader is measured from the origin of a mesh, 40 cm high, and what lies on the deck is joined in the island's frame, a few centimetres over it, so a pebble was wholly in it. On the island it is measured from the deck and is a fifth as
  high (`_Ground` and `_Contact` of `DesertProp.shader`; the rest of the desert is as before), and the pebbles and the whitewashed stones wear the photograph of stone too.

On the build of the branch, seed 1000, on 3 and 4 December (the rope, the hangar, the lift, the slide, the older phases and the split screen on the build before the pebbles' change, which only shades them and the whitewashed stones):

| What | How | Result |
| --- | --- | --- |
| The island, with the graphics card, which also checks that the desert's own materials feel nothing of the island's | `-desertonly isola` | 100 of 100 |
| The rope, the hangar (the ten bays side by side, no bike with another before it), the lift, the slide | `-desertonly corda`, `hangar`, `ascensore`, `scivolo` | 39 of 39, 42 of 42, 53 of 53, 40 of 40 |
| What a frame costs from the player's places, by day and night, 1920x1080 on the developer's PC: 7.0 to 11.6 ms (the limit is 33; the most from the sand under the island by night) | `-desertonly isolacosti` | 20 of 20 |
| Everything written before the island, with the cathedral on the sand | `-desertotest -noisola` | 172 of 172 |
| Split screen on one PC, two and four seats on the island | `run_split.ps1 -Players N -Desert` | 79 of 79, 83 of 83 |
| The rules, no Unity: 233 checks, new ones for the ground, what lies on it, the torn rim, the chipped paving, the floating rocks and the falling sand, and the bays side by side | `python tools/studio.py test desert` | all pass |
| The photographs from the player's places, looked at (67) | `-desertonly vedute -desertshots` | 11 of 11 |

### The men at the ropes (4 December 2026)

Asked: improve how the men who haul the rope are made and how they behave. They were photographed first from where a player stands. Near, they were copies of the four survivors in jeans; far off, a crude figure; a man just hired appeared at
his post from one frame to the next; stopped, they stood like statues; at night they could not be seen; nobody noticed a player. What was done is above ([what it looks like](#what-it-looks-like)) and in [characters.md](characters.md#the-men-of-the-island).
The new faults found on the posed previews before anything went into the game (legs welded into one cloth, black patches on the burly man's shins, skin through the shirt, a hole in the old man's headcloth) are in the traps there.
Two more showed in the photographs of the game and were put right: a seated man hovered a hand above the sand, as on a stool nobody could see; and a slack rope, drawn with its points far apart where it bent, looked from 150 m like
bent wire. A rope has 30 points now instead of 22; when it is slack `SlackOnSand` slides them to where it bends and brings it down to the sand in a curve with no corner at its upper end, and `isola` checks that the rope lies on the
sand behind every man and that no turn in it is sharper than 20 degrees (4 degrees on the run below).

On the build of the branch, seed 1000:

| What | How | Result |
| --- | --- | --- |
| The island, with new checks: a man just hired runs to his post; they heave on the call; a man near is one of the three; braked they let the rope slack (on the sand, in a curve), sit, wipe their brow or drink, wave to who comes near; let go, they get up and take it again; the twelve are three different people; each carries a lit lantern at night and none by day | `-desertonly isola -desertshots` | 112 of 112 |
| The photographs from the player's places, the men before and after compared | `-desertonly vedute -desertshots` | 11 of 11 |
| What a frame costs from the player's places, twelve men at the ropes (graphics card) | `-desertonly isolacosti` | 20 of 20: 6.5 to 9.7 ms at 1920x1080; among the men 7.3 ms |
| A dungeon puts the island away and brings it back, with its new men | `-desertonly dungeon` | 64 of 64 |
| Split screen on one PC, two players in the desert (without graphics) | `run_split.ps1 -Players 2 -Desert` | 79 of 79 |
| The three men made in Blender and imported into the game | `modelli/personaggi/`, `SurvivorImport.RunAndShot` | three prefabs, about 38,000 to 40,000 triangles each |

### The front, the headlights and the hangar (4 December 2026)

Asked: what still looked like a toy in the photographs of the island, seen from where a player stands. What made it read that way, and what was done:

- **The front of the cathedral was flat blocks with a photograph on them**, with square towers under smooth pyramids, merlons all alike and a great eye drawn flat over the portal. It is built stone by stone now ([what it looks like](#what-it-looks-like)). The walls a player walks on and climbs are the ones the plan builds, as before; the new piers and the jambs of the portal have colliders of their own.
- **The headlights of the bikes were white ovals**: the lens glowed even when a bike was parked at noon. It is glass over a reflector, dark until the bike is ridden in the dark.
- **Under the roof of the hangar it was too dark to see the bikes**: the roof has no collider, so under it the eye keeps the exposure of the day, and the shade of the tin was a black cave. A strip of translucent sheet in every span lets the day in, with the light that comes down from it, and the tin seen from below is lighter.
- **A triangle of wall was missing to the right of the portal**, found when the sky showed through the joints of the new stones: a rounding error in the profile of the walls of the open rooms (`FloorBuilder.OpenTop`) gave the slice of wall before a step the height of the next one, so its top ran down in a diagonal and one saw into the tower. It is closed.
  At the corners of the buttresses and piers the sky also showed, a pixel at a time, through the joints: the mortar behind the corner stones is closed on all its sides now, and almost flush with their faces.

**What changes outside the island**: the same dressed cathedral stands on the sand with `-noisola` and in co-op over the network (its plinth and stairs in the same limestone). The closed triangle of wall is in the cathedral of the normal game too, whose churchyard had the same hole (the same profile builds the walls of the open terraces of the Guardaroba floors). The towers, the houses and the other places of the desert, the facades of the normal game and the lamps of the track mode are as they were.

On the build of the branch, seed 1000:

| What | How | Result |
| --- | --- | --- |
| The photographs from the player's places, looked at: the front, the hangar and the headlights compared with the ones taken before the change | `-desertonly vedute -desertshots` | 11 of 11 |
| The island, with the graphics card | `-desertonly isola -desertshots` | 112 of 112 |
| The hangar | `-desertonly hangar` | 42 of 42 |
| What a frame costs from the player's places, 1920x1080 on the developer's PC: 5.4 to 10.2 ms (the limit is 33) | `-desertonly isolacosti` | 20 of 20 |
| Everything written before the island, with the new cathedral on the sand | `-desertotest -noisola` | 172 of 172 |
| The mantle in the desert (the cathedral on the sand) | `desertmantletest` | 23 of 23 |
| The cathedral of the normal game, and the photograph of its churchyard: where the older photographs have the slanted top of the wall there is a step | `-cattedraletest -cattedraleshots -nowaves` | 72 of 72 |
| The rules, no Unity: 239 checks, six new ones for the courses of stone | `python tools/studio.py test desert` | all pass |

### The island in co-op and the jumps (9 December 2026)

Asked on 9 December 2026, after the question *is the island not in co-op?* (it was not, on purpose): put it there, and make it possible to throw oneself off with the bike, to throw oneself out of the plane while it flies, and to leap off a bike whenever one wants.

- **The island is in network co-op** (protocol `pe-coop-49`): the host runs it, a guest follows it and asks the host for what it uses; the whole design is in [In network co-op](#in-network-co-op). The scenario `u_isola` runs it with one guest. The scenarios of the desert written before the island, which wait for the cathedral or the garage on the sand, failed at their first run once the host had the island (`k`, `l`, `m`, `q`, `r` and `t`): the host is now started with `-noisola` for them, and the guest follows it; `j` and `s` pass with the island.
- **A bike goes off the rim on purpose and never by mistake**: with the turbo held, the throttle open and 50 km/h or more (`DesertIslandYard.LaunchesOffEdge`) the edge does not brake it; without any one of the three it does, as before. The test rides at 59 km/h without the turbo and stops 1.59 m from the edge, then at 80 km/h with it and goes off, 1.5 m under the plateau in the next frames. From 45 m ahead the hint of the ride says *turbo a tutto gas dal bordo: ti lanci*. **This rule lasted one day** (the next bullet).
- **The same evening: nobody could get off.** *Però non si può cadere dall'isola con la moto*, said the player who had just updated. The three things at once were not found, and the speed could not even be had near the rim: the edge itself held the bike under it, so that from a standstill it took 28 m of straight run with the turbo already held (computed from the numbers of the ride), and the east edge is 15 to 30 m from the bays. Now speed alone does it (above). `-desertonly hangar` puts the ridden bike 10 m short of the rim on every side of the rock and gives it throttle without turbo; with the old rule it stayed on the rock every time.
- **Use leaps off a bike in the air**, at any speed, with 4.5 m/s upwards on top of the climb or the fall that the bike had (`BikeJump.AirLaunch`); on the wheels it leaps from 14 km/h, wherever the rider is. The bike falls by itself (`DesertBike.BeginFall`, under the gravity of the body, 40 m/s at most) and is parked where it comes down; the one of the test, thrown from the plateau at 80 km/h, landed on the sand 120 m from the rim and the pilot landed alive. On the island the test leaps at 18 km/h on the plateau, and on the chute eight times out of eight, from 3.8 to 4.7 m over the deck: **some of the leaps clear the barrier of 4.5 m, and that is allowed now**.
- **A plane in the air is left with Use held for 0.6 s** (`BikeJump.BailHold`); a tap lands it, as it always did. The test presses the key for a fifth of a second (the landing is asked, nobody leaps) and then holds it (the pilot is out after 0.60 s, falling, and the plane falls empty and is parked where it lands). The hint of the plane says *tieni F: lanciati* and, while the key is held, fills a bar.
- **Gone**: the refusal of the leap on the island, on the lift and on the slide (`DesertIslandBody.NoLeapAt`, the second decision of the walls above) and the toast *Tocca terra per saltare dalla moto* that stopped a leap in the air.

| What | How | Result |
| --- | --- | --- |
| The hangar: the edge without and with the turbo, the leap on the island, the leap in the air and the bike that falls, the plane left in the air (a tap lands, a hold leaps), the plane's way back | `-desertonly hangar` | 50 of 50 |
| The lift, with a bike and the lever from the saddle | `-desertonly ascensore` | 53 of 53 |
| The slide, with eight leaps off the chute | `-desertonly scivolo` | 40 of 40 |
| The island and the rope, as before | `-desertonly isola`, `corda` | 113 of 113, 39 of 39 |
| The island in network co-op, one guest, over loopback | `run_all.ps1 -Only u` | 22 on the host and 30 on the guest, 122 s |
| The scenarios of the desert with the island | `run_all.ps1 -Only j,s` | host and guest: 15 and 18, 23 and 33 |
| The scenarios of the desert on the sand (`-noisola` on the host) | `run_all.ps1 -Only k,l,m,q,r,t` | checks on the host and on the guest: 16 and 10, 16 and 10, 17 and 19, 18 and 20, 10 and 12, 19 and 21 |
| All twenty scenarios in one run, 24 min 15 s | `run_all.ps1` | all pass |
| Everything written before the island, with the cathedral on the sand | `-desertotest -noisola` | 176 of 176 |
| The leap off a moving bike on the sand, by the one rule for every bike | `-desertonly motosalto -noisola` | 28 of 28 |
| The rules, no Unity: 257 checks, six of them new | `python tools/studio.py test desert` | all pass |

### Not verified

- **The men in motion.** Their walk, their heaves on the call, their rest, gestures and waves were checked by the test with numbers and in stills; nobody has watched them move on a monitor, and nobody has judged by hand whether the tempo of the crew feels alive.
  In split screen the code takes the nearest of all the players for the looks and the waves, but no check with two seats looks at the men themselves.
- **Two things seen on the men and left**: the front of the old man's tunic stands out stiffly when a leg comes up high (posed previews), and the burly man's cropped hair can shine like a cap in the sun.
- **The new ways down were driven by script, not by hand**: how it feels to ride off the rim (whether 14 km/h is the right pace under which the edge still holds, and whether one now falls by mistake), whether 0.6 s is the right hold for the plane, how the fall and the wingsuit feel from 170 m, and the pad (X is held for 0.3 s to be Use, and then 0.6 s more to leave the plane) were not tried.
- **Nobody has played it by hand.** Every run above drives the game by script (the same code as a player's, not a player's hands): how the climb feels, how heavy the island is to set going, how long the first hour of hiring takes, whether 18,000 points for the twelve men is a goal or a wall,
  and how the lift and above all the slide feel to ride are guesses. The slide in particular was checked with rays, with numbers and with a scripted rider at 49 km/h, but a person on the controller may find it too fast, too slow, too long or the walls too high or too low.
- **The numbers are guesses** (the height, the price, the speeds, the 17 km, the 24 degrees and the 49 km/h of the slide, the 25 s of the lift); they are checked to be coherent (the rock clears the towers, a walker catches up with the rope, a bike is never braked harder than a crash costs), not to be fun.
- **How the island sounds** (the fifth round). The sounds were made by code and measured on their samples (levels, spectrum, the seams of the loops), and `isola` checks that they start and stop; **nobody has listened to them**, neither alone nor in the game. Whether the rumble is too much, the calls too repetitive or the creaks believable is a guess.
- **A real game controller** on the rope, the lift and the slide: the keys and the pad share the same code, but no pad was held.
- **Three seats** on the island (four were run on 30 November, by the step of the works: all four on foot, born on the churchyard, and the island taking them with it), and the island moving with a seat riding a bike or on a rope; the test has the seats on foot. The lift and the slide are looked after for every seat (`Seats.Players`), but only one player was on them in the tests.
- **Co-op over the network** (9 December 2026): the island was run with one guest on loopback (`u_isola`, below). Not run: three or four players on the island, a guest that joins in the middle of a trip of the lift or of the slide (the snapshot it gets then was reasoned, not run), a real network with latency and lost packets, one player in a dungeon while the island is out, and riding a bike off the rim, or leaving the plane, on a machine whose companion watches.
- **The wiki** (`wiki/`, opened from the menu) still describes the cathedral standing on the sand, with the bike at the foot of its stair: it was not updated.
- **The flagstones' new cracks** are also on the floors of the cathedral and of the hotel in the other modes, which were not photographed there. Co-op was not run again in the sixth round (it has no island, and in the bike's and the garage's code only the sizes of the boxes of the bays and a comment changed).
- **What still looks made up**, seen in the photographs and left as it was: the well on the churchyard before the portal (plain dark blocks with a bare frame and a black ball over them), the lines painted on the slide, the smooth trunks of the dead trees; and from straight below the outline of the island is still the rounded
  rectangle of its deck, which the buildings and the runway need.
- **The dressed stone, the headlights and the light of the hangar** (4 December) were looked at only in stills, from the player's places: nobody climbed the new front by hand (its courses are the ones the climber holds on to, and the walls of the plan did not change), the glass of the headlights was not seen sliding past the eye,
  and co-op over the network (where the new cathedral still stood on the sand on that day) was not run.
- The photographs (the rope, the hangar and the runway on 30 November; the board, the lift and the slide on 1 December; the views of the fourth round on 2 December) were looked at as stills: the sway of the rope, the dust motes over the deck, the cables of the lift, the chute coming out, the men hauling and the lanterns
  under the rock were not watched in motion.
- **The plane's way back** was flown by the test only on the last stretch (put in the air south of the runway, pointing at it): flying the whole way round and lining up by hand was not tried.
- **The sun on the hands and the weapons** was looked at in a few photographs of the desert; a weapon that looked right while it was black may look too bright in full day.
