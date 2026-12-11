# The cathedral and the catacombs

Request of 17 November 2026: the game has two zones. **Your cathedral**, a ruin to rebuild, with a market of supplies and resources
in the square outside; and **the dungeons**, which are the procedural floors built so far, reached no longer by lift (it is not a tower
any more) but down into **catacombs**. The cathedral is built with resources taken from the enemies and the bosses of the catacombs:
simple ones (bones, wood, steel), rarer ones (embers, hearts, blood) and one exclusive to each boss (relics, darkness-imbued crystals,
faith-imbued crystals, gems). The use of points and what the cathedral gives back were left to design; the answers are below.

Request of 4 December 2026: *"when I build something in the cathedral everything goes dark; let's take the chance to make crafting and
buying in the cathedral more interesting, I give you a free hand"*. The answer is the window of the **Fabbrica** (the works seen from
above, the four merchants, a workshop with a hammer), a market that changes at every return, a ceremony for every finished work, and in
the desert everything taking effect on the spot; what was dark and why is [in the desert](#in-the-desert).

This page says how it plays, then the numbers, then the code and how it was verified. The rules of each catacomb level (waves, paid
areas, perks, shops) are those of [tower.md](tower.md); this page only lists what changes.

Since 18 November 2026 *Gioca* first asks how to play: **Standard** is everything on this page, **Il deserto** keeps this cathedral (the
store, the market, the works) as the base of an open desert, with an armoury and two more works: see [the-desert.md](the-desert.md).

## How it plays (alone)

1. *Gioca* starts in the **cathedral square** (*il sagrato*), at night, in front of the façade. Pale stone paving with bronze edges splits
   around the well and leads to the carved eye above the portal. The inlaid aisle continues through the narthex and the nave towards the
   altar. Iron lanterns mark the entrance and the market stalls have striped awnings and matching counter cloths. Nothing attacks there:
   no waves, no enemies.
2. Inside, each **work** (*opera*) of the cathedral has its place. Until it is built, the place is a **construction site**: scaffolding,
   stones and a sign. Looking at the sign shows the cost against what is in the store (`Legno 32/50 · Acciaio 30/30`) and the effect;
   `F` opens the [Fabbrica](#the-fabbrica) on that work, with the question *Costruire?* already up when the store covers it and its
   prerequisites stand. Saying yes rebuilds the cathedral with the work in place (a veil of gold; you stay where you were) and its
   [ceremony](#when-a-work-is-done) begins.
3. The **market** stalls in the square sell supplies for the next expedition and buy and sell resources, for **oboli** (coins): `F` on
   an object on a counter opens the merchants of the [Fabbrica](#the-fabbrica) with that offer chosen. The merchants also **work with
   your resources** ([the workshop](#the-workshop)).
4. Behind the apse, **the descent to the catacombs** has five gates, one per branch. An open gate takes you to the first level of its
   branch. A closed one is the construction site of the work that opens it.
5. In the catacombs every level plays like a floor of the Tower: waves, areas bought with points, perks, the mystery chest, the altar.
   Enemies drop **resources** on the floor; walking close pulls them into your **satchel** (*zaino*, top right).
6. You come back up in one of three ways, and everything in the satchel goes to the cathedral's store while your unspent points become
   oboli (once the expedition has [cleared a wave](#the-first-wave)):
   - by the **stair you came down**, between waves (during a wave it is haunted and refuses);
   - after the **boss** of the third level of the branch: its gate leads up, not down;
   - with the **return bell** (a work of the cathedral), once per expedition, from the pause menu, even in the middle of a wave.
7. **Dying** ends the expedition: you wake in the cathedral with half of the common resources (rounded down) and none of the rare ones.
   The rest stays as **your remains** on the first level of that branch, marked by a column of light; reach them on the next descent into
   the same branch and they go back into the satchel. Dying again before that loses them for good. Returning to the main menu during an
   expedition counts as dying, unless a player alone chooses **Salva e torna al menu** between two waves: the expedition is then suspended in a
   file of the character and resumed from *Gioca* ([saves-and-characters.md](saves-and-characters.md#a-suspended-expedition)).

## The branches

Each branch is three levels; the third holds its boss. The global floor number that scales difficulty is `branch × 3 + level`, so the
first branch has the difficulty of floors 1-3 of the old Tower, the second of floors 4-6, and so on (`Rules/Cathedral/Catalogo.cs`, `Rami`).

| Branch | Theme | Boss (third level) | Its resource | Opened by |
| --- | --- | --- | --- | --- |
| I. L'Ossario | Hotel and church | Il Cardinale | Reliquie | open from the start |
| II. Il Teatro sepolto | Theatre | Il Direttore | Cristalli d'oscurità | Il Cancello del Teatro (costs 1 Reliquia) |
| III. Il Sanatorio | Sanatorium | Il Primario | Cristalli di fede | Il Cancello del Sanatorio (1 Cristallo d'oscurità) |
| IV. Il Guardaroba del Conte | Guardaroba | Il Conte (the Cardinale in crimson and black) | Gemme | Il Cancello del Conte (1 Cristallo di fede) |
| L'Abisso | any, drawn per level | the four in turn, one every three levels | that boss's | Il Rosone (the last work) |

The Guardaroba uses its own props (`gu_*`). They reach the game through the kit saved in `Torre.unity`, which lists all 17 since the
scene was regenerated with `BuildPlayer.Torre` (how that works, and why the scene is committed again whenever a prop is added, is in
[guardaroba.md](guardaroba.md#how-the-props-reach-the-game)). `FloorDirector.ThemeOfFloor` keeps a safety net: if a scene without them is
loaded, the fourth branch draws one of the three complete themes instead of showing grey boxes.

**The boss.** On a third level, after the three waves that would open the gate, the next wave opens with the boss and half the usual
escort. The boss has at least the hit points of the Cardinale of the eighth waves, plus 25% per branch, and its name on the top bar. The gate
opens only when that wave is cleared; at that moment the boss's trophy is secured in the store (three of its resource the first time,
two after, plus 12-18 common and 3 rare resources), so it is kept even if you die before reaching the stair. In the Abyss the gate goes
on down.

**What else changed on a level.** The lift cabins are stone landings closed by an iron portcullis that rises (`ProcLift.BuildGate`):
the arrival one has the steps you came down, the exit one the dark shaft where the stair goes on, with a torch on the wall and an iron
lantern over the arch that lights when it opens. The banner names the branch and the level (*L'Ossario · livello II*), the guide arrow
says *cancello*, the HUD says *LIVELLO*. A **poor box** (*cassetta delle elemosine*) next to the arrival turns 500 points into 33 oboli
at once, safe even if you die (it opens once the expedition has [cleared a wave](#the-first-wave)).

## Resources

| Grade | Resources | Where they come from |
| --- | --- | --- |
| Common | Ossa (bones), Legno (wood), Acciaio (steel) | most enemies: monks and Veglie bones and wood, abbots and the Portachiavi steel |
| Rare | Brace (embers), Cuori (hearts), Sangue (blood) | 2.5-15% of kills: Veglie embers, abbots and chief physicians hearts, flying things and nurses blood |
| Boss | Reliquie, Cristalli d'oscurità, Cristalli di fede, Gemme | only the boss of their branch; never sold or bought |

Each enemy type has a table of common and one of rare drops (`Bottino`): for example a monk drops 1-2 bones or wood with 22% chance and a
rare resource with 2.5%; a statue drops 3-5 steel or bones with 75% and a rare one with 15%; the eighth-wave Cardinale always drops 6-10
common and 1-2 rare. Amounts grow by 15% per branch. **A knife kill doubles the chance of common drops.** In co-op every machine draws
its own drops for every kill and each player picks up their own.

## Points and oboli

Points stay what they were inside the catacombs (doors, wall weapons, the chest, perks, the altar, traps); every expedition starts again
from 500 plus the bonuses below. What changes is that **points are worth something when you come back**:

- climbing back alive, unspent points become **oboli** (Charon's coin), one every 10 points (every 6 with the Treasury);
- dying, they are lost (with the Confessional, one obolo every 20 points survives);
- the poor box on every level turns 500 points into 33 oboli at once, safe whatever happens next.

So every purchase down there is a choice between surviving the next wave and bringing something home. Oboli are spent at the market.

### The first wave

The starting points are a gift of the game, so an expedition from the cathedral only **counts** once it has cleared a wave
(`Listino.SpedizioneConta`). Before that:

- the poor box is closed, and the stair says that the points are worth something only after a wave;
- climbing back brings up the satchel and nothing else: no oboli from the points, no new round of the market, the lit candle stays lit,
  and the climb is neither counted nor worth experience (*Risalita anticipata*);
- dying gives nothing from the Confessional and leaves the market and the candle as they were; the death itself counts as usual.

A suspended expedition remembers whether it had cleared one (a key of `RunRecord.state`; one saved before this rule counts as one that
had). Without the rule, going down and straight back up turned the 500 starting points into 50 oboli (83 with the Treasury) and renewed
the market.

In the desert there are no waves and no way back up: the offertory of the market (and the poor box of a desert dungeon) only takes the
points above the starting ones, so a new game cannot turn its starting points into oboli.

## The Fabbrica

The window of the cathedral. It opens from the register on the lectern (the works), from a construction site or a walled gate (that
work), from an object on a market counter (that merchant, that offer). While it is open you stand still; it closes by itself when you
are hurt, die, pause or leave the cathedral, and `Esc` closes it before anything else. Mouse; keyboard (arrows or WASD, `Enter` or
`Space`, `Q`/`E` or `1`-`3` for the pages, `Esc` to close); controller (stick or d-pad, A, LB/RB, B). It uses the pages and the input of
the desert's `Select` menu. In split screen each seat has its own.

- **Le opere**: the cathedral drawn from above, every work a seal in its place that shows at a glance whether it stands, can be built,
  how much of its material is there or which works come first (threads from them). The card on the right has the cost against the
  store, the effect, what it needs and what it opens; **Costruisci** asks first (*Costruisci / Segui / Non ora*), **Segui** makes the
  work your **project**.
- **Le botteghe**: the four merchants, each with their commission of the round, their offers (the deal marked *AFFARE* with the old
  price struck through), *Vendi l'avanzo* and, in the desert, the offertory.
- **L'officina**: the jobs the merchants do with your resources and the tempers, each worked **with the hammer** or left to the master.

**A project to follow.** The HUD shows it under the satchel: what is still missing, counting the store and the satchel (*mancano 3
reliquie*), the work to build first when it is locked, *c'è tutto* with a toll the moment it becomes ready. Loot the project needs says
*serve al progetto* in the pick-up line.

## The market

Four stalls in the square, for **oboli**. Merchants never trade boss resources, and nothing sells for more than it costs to buy (the
lab checks it over 600 rounds, deals, commissions, jobs and the master's blow included).

| Stall | Offers (oboli; stock per round) |
| --- | --- |
| La bottega della speziale | Ampolla d'acqua santa 30 (3), Cero votivo 120 (1): start with the Rinascita book, Mappa del cartografo 20 (1): every level of the expedition fully mapped |
| Il banco dell'armaiolo | Mina del reliquiario 45 (2), Carillon 25 (2), Lettera di credito 60 (2): +500 points at the start |
| Il carro dell'ossaio | buys 10 Ossa / Legno / Acciaio for 25 / 30 / 40 (3 each); sells 10 of them for 8 / 10 / 12 |
| La tenda del cerusico | buys 1 Brace / Cuori / Sangue for 35 / 40 / 30 (2 each); sells 1 for 10 / 12 / 9 |

**The round** (*il giro*) starts again every time you come back from an expedition that [cleared a wave](#the-first-wave), alive or not
(in the desert, at every dawn):

- stock is full again;
- each merchant sells one of their things **at 60% of its price** (never the letter of credit: it is worth points, and points are worth
  oboli);
- each merchant has a **commission**, once per round: they look for a resource (20, 30 or 40 of a common one, 2 to 4 of a rare one) and
  pay **1.6 times** what they would pay buying it, and one time in three add a free supply.

**Vendi l'avanzo** (the cart and the surgeon, the two who buy) sells in one go everything in the store beyond what all the works still to
build need; it asks to be pressed twice.

Supplies are spent automatically at the start of the next expedition (in the desert they go straight into your equipment).

## The workshop

**Jobs** turn your resources into supplies or rarer resources:

| Job | Merchant | Ingredients | Gives | Per round |
| --- | --- | --- | --- | --- |
| Benedire un'ampolla | speziale | 1 blood, 6 bones | holy water flask | 3 |
| Colare un cero votivo | speziale | 2 hearts, 8 wood, 1 ember | votive candle | 1 |
| Disegnare la mappa | speziale | 6 wood, 6 bones | cartographer's map (not in the desert, where the map is always yours) | 1 |
| Forgiare una mina | armaiolo | 12 steel, 1 ember | reliquary mine | 3 |
| Montare un carillon | armaiolo | 8 wood, 6 steel | carillon | 3 |
| Ardere il legno in brace | ossaio | 25 wood | 1 ember | 2 |
| Distillare dalle ossa | cerusico | 30 bones | 1 blood | 2 |
| Ridestare un cuore | cerusico | 2 blood, 15 bones | 1 heart | 2 |

**Tempers** are improvements for ever, three grades each, effective at once and on top of the works and blessings:

| Temper | Each grade | Grade I | Grade II | Grade III | Grades II and III need |
| --- | --- | --- | --- | --- | --- |
| Le lame temprate (armaiolo) | +5% damage with every weapon | 40 steel, 3 embers | 80 steel, 7 embers | 140 steel, 12 embers, 3 hearts | La Forgia |
| Il cuoio del pellegrino (cerusico) | +10 maximum health | 30 wood, 30 bones, 2 hearts | 60 wood, 60 bones, 5 hearts | 100 wood, 100 bones, 9 hearts, 4 blood | L'Ossario |
| Il rosario del cercatore (speziale) | +10% resources from enemies | 40 bones, 3 blood | 80 bones, 6 blood | 130 bones, 9 blood, 4 hearts | Il Tesoro |

**The master's blow.** *Al lavoro* puts the piece on the anvil: a mark runs along a bar and you strike (`Enter`, `Space`, a click or A)
while it is on the gold, three times, with a narrower zone (19, 15.5 and 12% of the bar) and a faster mark each time. Three hits: one
piece more (a temper gives back a fifth of its materials); two: a fifth of the ingredients back (a tenth). Missing never costs anything:
the job is paid and done anyway. *Lascia fare al maestro* does it without the minigame and without the bonus. Backing out before the
first blow cancels; after it, the job ends with the blows struck.

## When a work is done

The cathedral is rebuilt behind a veil of gold and, before it is given back to you, the camera looks at the new work for 5.6 seconds
from the best place for it: a column of light where it rose, a warm light on what you are looking at (in the cathedral at night the
new work would otherwise be lost in the dark), golden dust, two tolls of the bell, its name and effect, the sites it opens (the first
by name, the others counted) or what the store can already build, and how many works stand. Any key or button skips it after 0.8 s;
you are safe while you watch. In the desert, where the crypt has no branch gates, the ceremony of a gate looks at the façade from the
churchyard. In split screen there is no ceremony (the stone is shared by seats that keep playing), and automated runs skip it unless
they ask for it.

## The works

Twenty works, each with a place in the cathedral (`Opere` in `Catalogo.cs`; the cathedral is `Rules/Plan/HubPlan.cs` and its furnishing
`Proc/RoomKits.Hub.cs`). The first four need only common resources (plus a little blood for the font); the rest need rare resources and
the trophies of the bosses, so the cathedral grows as you go deeper.

| Work | Place | Cost | Needs | What it gives |
| --- | --- | --- | --- | --- |
| Le Volte della navata | nave | 40 wood, 20 steel | | the nave gets its roof back (before: open to the night sky); +250 points at the start of every expedition |
| La Fonte battesimale | baptistery | 15 bones, 15 steel, 2 blood | | at least three holy waters on every level |
| La Sacrestia | sacristy | 30 wood, 25 steel | | a rack of three free weapons better than the pistol (grade 2; one of grade 3 with the Forge) to take down |
| L'Ossario | crypt | 60 bones, 10 wood | | dying keeps all common resources and half of the rare ones |
| L'Altare maggiore | presbytery | 30 bones, 20 wood, 3 hearts | Volte | before each expedition, light one of three candles: a blessing for the whole descent |
| L'Organo | nave | 50 wood, 30 steel, 4 embers | Volte | every wave cleared heals you fully and raises the shield to 100 |
| Il Confessionale | west aisle | 25 wood, 4 blood | Volte | dying, points still give one obolo every 20 |
| La Forgia | sacristy | 50 steel, 15 wood, 6 embers | Sacrestia | +15% damage with every weapon |
| Il Tesoro | sacristy | 30 steel, 30 bones, 2 hearts | Sacrestia | one obolo every 6 points instead of 10 |
| Il Cancello del Teatro | crypt | 30 steel, 30 bones, 1 relic | | opens branch II |
| Il Cancello del Sanatorio | crypt | 45 steel, 30 wood, 3 embers, 1 darkness crystal | Cancello del Teatro | opens branch III |
| Il Cancello del Conte | crypt | 60 steel, 5 blood, 1 faith crystal | Cancello del Sanatorio | opens branch IV |
| Il Campanile | bell tower | 40 steel, 30 wood, 5 embers, 1 relic | Volte | the return bell: once per expedition, from the pause menu |
| La Cappella della Pietra | east aisle | 40 bones, 4 hearts, 2 relics | Altare | start every expedition with Pelle di pietra (it takes a perk slot) |
| La Cappella delle Mani | east aisle | 40 wood, 4 embers, 2 darkness crystals | Altare | start with Mani svelte |
| La Vetrata del Cardinale | nave clerestory | 3 relics, 20 wood | Volte | +25% damage to bosses |
| La Vetrata del Direttore | nave clerestory | 3 darkness crystals, 20 steel | Volte | area doors cost 25% less |
| La Vetrata del Primario | nave clerestory | 3 faith crystals, 20 bones | Volte | +25 maximum health |
| La Vetrata del Conte | nave clerestory | 3 gems, 5 blood | Volte | perk books cost 40% less |
| Il Rosone | façade | 3 of each boss resource, 100 bones, 100 wood, 100 steel | the four windows | the cathedral is consecrated: the Abyss opens under the crypt |

The cathedral changes as it is built: the nave is a roofless ruin with a broken crown on its walls until the vaults; the four stained
glass windows of the bosses and the rose window exist as windows (with their coloured light) only once made; the bell tower is a stump;
pews lie overturned until the altar brings the congregation back, then stand in rows under two chandeliers. The **register** on the
lectern in the narthex opens the [Fabbrica](#the-fabbrica).

Until 4 December 2026 the windows above the arcades could not be seen from inside: the nave's wall was drawn over them, the boss
windows, the rose window over the entrance arch and the clear windows of the east side alike, because a column of a wall could have
only one opening. In the cathedral `MeshBuilder.WallFace` now cuts both (`stacked`, set from `Plan.hub`).

**Blessings** (the altar): three of six candles are offered after every return; the one lit lasts the next expedition (in the desert,
until dawn). *Furia* +20% damage, *Grazia* +30 maximum health, *Raccolto* resources ×1.5, *Provvidenza* power-ups drop twice as often,
*Decima* +25% points from kills, *Porte d'oro* doors cost 30% less.

## In the desert

The expedition in the [desert](the-desert.md) lasts the whole game, so nothing waits for a next descent:

- a work built applies **at once** to whoever built it: its prices and health (the new health arrives full), the perks of the two
  chapels, +250 points for the vaults, the font's flasks;
- a temper or a candle applies at once; a bought or crafted supply goes **straight into your equipment** (up to its limits), the letter
  of credit becomes 500 points, the votive candle the Rinascita when you do not have it;
- **at every dawn** the market starts a new round, the lit candle goes out and three new ones stand on the altar, the font refills and
  whatever supplies waited in the store come to you;
- each merchant has the **offertory**: 500 points become 33 oboli (the desert has no way back up to turn points into coins), taken only
  from the points [above the starting ones](#the-first-wave);
- the crypt has no branch gates (the branches are the dungeons on the sand, by distance): the three *Cancelli* and the *Rosone* can
  still be built, and their cards and ceremonies say what they really do there (the Teatro and Sanatorio gates only open the next
  gate's site, the Conte's changes nothing, the rose window consecrates the cathedral but the Abyss stays shut).

Until 4 December 2026 the candles did nothing in the desert, bought supplies were never used, the market never restocked, a work built
during a game only counted in the next one, and buying at a stall showed the oboli in place of the points. And **building made the screen
go black**: after the rebuild the game waited for the sand around the foot of the first day's stairs, not around the player, so with the
flying island elsewhere the black lasted until the 25-second limit. It now waits where the player is (`FloorDirector.DesertWaitReady`).

**Balance.** The economy lab simulates a methodical player who clears nine waves and the boss of the deepest useful branch, extracts,
then builds whatever the store covers and buys missing commons at the market: with the current tables the first works are affordable
after one expedition and the whole cathedral after about 15 (boss kills 5, 4, 3 and 3). Nobody has played it yet: these numbers are a
starting point, not a tuning.

## Co-op and split screen

The cathedral belongs to a character (one each, [saves-and-characters.md](saves-and-characters.md)), and works, the market and blessings are used when
playing alone. In online co-op and in split screen the game starts in the catacombs as before and goes down level after level across the
branches (floors 1-3 are the Ossario, 4-6 the Teatro, ...). Everything picked up, and the boss trophies, go straight into the store of the
character that picked them (each machine's own online, each seat's own in split screen), with no risk.
Doors keep everybody's price in co-op (the host checks purchases). The boss of a branch shows its health bar only on the host and on
clients for the Cardinale; resources are drawn per machine, so no new network messages were needed.

**The works in co-op and split screen** (the cathedral of the desert, 30 November 2026). Online every machine builds the cathedral of its own character, so a work is bought and
built on the machine of the player who pays for it, and a companion's works are not drawn on yours. In split screen the stone cathedral is **one for all the seats**, while each seat keeps its
own character, store and works: what a seat builds **stands for everyone**, and the seat that paid is the one that owns it. The two questions have two functions in `Fabbrica`:
`Costruita(id)` says that *this* character paid for the work (its bonuses, its perks, its save: the reward stays with the buyer) and `InPiedi(id)` says that the work stands in the stone (the plan
of the hall, the furnishing, the site that disappears, the lecterns and altars, and the prerequisites of the works that need it, through `WorkTree.Shared`). So a seat can build the altar on the vault another seat
raised, and nobody sees a site that has already been built. Until 30 November the stone was rebuilt from the works of the first seat alone: what any other seat bought was paid for, kept in its store and never shown
(and the work that needed it stayed locked), and every rebuild carried all the seats to where the buyer stood. Now the cathedral is rebuilt for everyone, each player stays where they were (a seat inside the stone is put back on its new
floor, a seat far away on the sand is not touched) and the buyer stays in front of the finished work. A work bought while the stone is already being rebuilt (another seat, or a second **F**) is
remembered (`FloorDirector.HubBuilt`) and the stone is rebuilt once more when the first rebuild ends; before, it stayed paid for and never built.

## Code map

| Piece | Where |
| --- | --- |
| Engine-independent rules (ledger, constructions, market, loot, expedition) | `unity/PryingEyes/Packages/com.pryingeyes.economy` (README) |
| The catalog: resources, branches, works, blessings, supplies, market, drop tables | `Rules/Cathedral/Catalogo.cs` (no `UnityEngine`: the lab compiles it) |
| Jobs, tempers, the master's blow, the round of the market, the followed project and the surplus | `Rules/Cathedral/Bottega.cs` (also compiled by the lab) |
| The window of the Fabbrica and its three pages | `Scripts/Cattedrale/HUD.Fabbrica.cs`, `.Opere.cs`, `.Botteghe.cs`, `.Officina.cs` |
| The ceremony of a finished work | `Scripts/Cattedrale/OperaCompiuta.cs` |
| What takes effect on the spot in the desert, the dawn, the supplies into the equipment | `Scripts/Proc/FloorDirector.Bottega.cs` |
| State, one per character, saved in the character's file (`persistentDataPath/characters/<id>.json`; the old `cattedrale.json` is imported once as the first character; `-profilo NAME` for another folder; automated runs use a test profile); suspending and resuming an expedition (`Riprendi`, `Sospendi`) | `Scripts/Cattedrale/Fabbrica.cs`, `Scripts/Characters/` |
| Modes: catacombs (default in the game; tests keep the Tower unless `-catacombe`/`-cattedrale`; `-torre` forces the Tower) and cathedral (alone) | `Scripts/Cattedrale/Catacombe.cs` |
| Drops on the floor, the satchel HUD | `Scripts/Cattedrale/RisorsaPickup.cs`, `HUD.Risorse.cs` |
| Construction sites, market objects, candles, gates, register | `Scripts/Cattedrale/HubInteract.cs` |
| The cathedral plan and furnishing | `Rules/Plan/HubPlan.cs`, `Scripts/Proc/RoomKits.Hub.cs` |
| Hub, expeditions, return, death, remains, poor box | `Scripts/Proc/FloorDirector.Catacombe.cs` |
| Gates instead of lifts | `Scripts/Proc/ProcLift.cs` (`BuildGate`) |
| The boss of a branch | `Scripts/Proc/RoundDirector.Survival.cs`, `Enemy.MakeBranchBoss` |
| Bonuses: damage, health, prices, kill points, drop chance, the organ | `Weapon.cs`, `PlayerPerks.cs`, `RoomAccessState.cs`, `Perks.cs`, `GameManager.cs`, `Drops.cs`, `RoundDirector.Survival.cs` |

## Verification

- `dotnet run -c Release --project tools/economylab` (also `python tools/studio.py test economy` and the CI gate): 94 checks, every
  guarantee of the package (atomic payments, overflow, cycles, stock, deterministic loot within 2% of the expected mean over 200,000
  rolls, extraction and loss policy), the catalog (every cost in known materials, every material obtainable, boss resources only from
  bosses, each branch gated by the previous boss, no market arbitrage, the death policy, the balance simulation above) and, since
  4 December 2026, the jobs of the workshop (never dearer than buying, nothing earned from nothing), the tempers, the master's blow,
  the rounds of the market, the followed project and the surplus, the names of the candles and the honest texts of the gates in the
  desert, and when the starting points may become coins. Passed on 5 December 2026.
- `PryingEyes.exe -batchmode -autotest -cattedraletest -nowaves -seed 1000 [-cattedraleshots]` (`Cattedrale/CattedraleTest.cs`):
  49 checks with the real controller and interactions on a test profile, passed on 17 November 2026 on a fresh build, with and without
  graphics. It starts in the cathedral (plan valid, ten rooms, square, roofless nave, 18 market offers, 5 gates, the sites, the register,
  no waves), buys holy water, builds the font and the vaults (the cathedral is rebuilt: the font in place, the nave roofed, the altar and
  organ sites appear), checks the Teatro gate is walled, goes down into the Ossario (catacomb plan, hotel theme, gates instead of lifts,
  750 starting points, holy water from the supply and the font), kills an enemy and picks up its drop into the satchel, uses the poor box,
  climbs the stair (satchel banked, points to oboli, pistol and no perks again), dies on a second descent (half the commons kept, the rest
  in the remains), picks the remains up on a third, then plays the third level: three waves, the Cardinale as the branch boss, the gate,
  the trophy already in the store, the gate leading up, the return. Finally the save is reloaded and compared. With `-cattedraleshots`
  it writes photos to `hotel_build/cattedrale/` (git-ignored).
- `python tools/check_suite.py` and the Python unit tests pass with the new package, lab and suite.
- With the characters (18 November 2026, 0.9): `-cattedraletest` is 72 checks, 72 passed. The 23 new ones are the suspended expedition (equipment, points,
  satchel, an area bought, the file consumed, no extra descent) and the abandoned one; what they check is in
  [saves-and-characters.md](saves-and-characters.md#verification).
- The fourth branch with the regenerated scene kit (17 November 2026, a full `BuildPlayer.Torre` build): `-catacombe -floor 10` builds the
  first level of the branch with the Guardaroba theme and the 17 `gu_*` props as models (`-perfprops`, seed 3068: all 17 photographed, none a
  grey box; photos in [guardaroba.md](guardaroba.md#verification)). A control player built from the old scene shows grey boxes when the
  theme is forced and, in the catacombs, falls back to another theme (the theatre on the first level). The strict navigation bot,
  `python tools/check_navigation.py --extra=-catacombe --floor 10 --floors 2`, walks the first two levels of the branch: 6 of 6 seeds
  (1000, 2961, 3046, 777, 114, 4242), 2 of 2 levels each, every level `tema=Guardaroba`, 0 warnings, 8 doors bought per level.
  `-cattedraletest` stayed 49/49 on that build. `-survivaltest` failed most runs (10 of 14), on the old scene as much as on the new
  one (a random Prova and the burst of an Appestato, not the kit); it is deterministic since, see
  ../engineering/testing.md.

- The Fabbrica (4 December 2026, a scripts build of that day, no graphics card): `-cattedraletest` 92 of 92
  (`python tools/studio.py test cattedraletest`); the 20 new checks are the window on a building site and on the stalls, the ceremony
  of the vaults, the workshop (the master's blow centred and missed, a temper, a commission, selling the surplus, a followed project
  in the HUD) and the new round of the market. One run of that day ended 91 of 92 on a race of the test itself (it waited 1.6 s for the
  boss's gate, which takes 1.65 s to rise); the test now waits for the gate to be open. The new `-desertotest -desertonly cantiere`
  (`Deserto/DesertTest.Cantiere.cs`, `python tools/studio.py test desertcantiere`) 53 of 53 in 35 s: the font built with the island
  900 m from the first day's stairs leaves the screen blind for 2.0 s (on the code before the fix the same step was blind for 26.9 s).
  The desert phases `cattedrale,opere,menu,cheats` (with `-noisola`) 99 of 99, `-splitdesertotest` with three seats 84 of 84, the online
  scenario of the cathedral (`coop-r-cattedrale`) 10 of 10 on the host and 12 of 12 on the guest.
- The second pass (5 December 2026: the windows above the arcades, the views and the light of the ceremonies, the texts of the desert
  and the pages of the window; a scripts build of that night): with a graphics card, `-cattedraletest -cattedraleshots` 94 of 94 and
  `-desertonly cantiere -desertshots` 54 of 54, and the photographs of the ceremonies of every work (`hotel_build/cattedrale/feste/`,
  `hotel_build/deserto/feste/`) and of the pages of the window were looked at. Without a window, on the same build: the desert phases
  `cattedrale,opere,menu,cheats` (with `-noisola`) 99 of 99, `-splitdesertotest` with three seats 84 of 84 and `coop-r-cattedrale`
  10 of 10 on the host and 12 of 12 on the guest.
- The [first wave](#the-first-wave) (5 December 2026, evening, a scripts build): with a graphics card, `-cattedraletest -cattedraleshots`
  100 of 100 (also headless with `python tools/studio.py test cattedraletest`) and `-desertonly cantiere -desertshots` 55 of 55; the
  photograph of the offertory refusing the starting points was looked at. The new checks: the poor box closed and the stair's warning
  before a wave, the suspended expedition remembering a cleared one, a death before a wave leaving the market as it was, the real waves
  of the third level counting, climbing straight back up with no coins and no new round, and the offertory leaving the starting points.

Not verified: a human playthrough (pace, prices, the balance of jobs, tempers and the market), the cathedral and the Fabbrica with a
physical controller, the LayoutDemo consumer (`EconomyDemo.cs` and its five checks in `DistrictDemo.cs` were written but that project
was not opened), and co-op and split screen with the catacombs (the code paths are shared with the waves and were not run).
