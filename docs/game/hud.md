# The HUD

What is drawn over the game while you play: the health, the ammunition, the points, where you are and the few things that change what you do next. It is the same piece of code in
the standard game (the floors, the cathedral, the catacombs) and in the desert, one for each seat in a split screen. It was redone on 30 November 2026 after one complaint, that it was
"graphically uninteresting" and "shows too much that is of no use, in the standard game and in the desert". This page says what is on screen and when, what was taken away, how the
pictures are made and how the look is checked.

**Status (3 December 2026).** Compiled, and rendered and checked in the editor by `HudReview` (979 checks, 0 failed) in thirteen states and twenty-two pictures at 1280x720, 1920x1080 and 3440x1440; the
pictures of the desert by day were looked at again with the nearly white sky seen from the flying island behind them. Not tried: a session played by hand, a controller, co-op, and the split screen with
the new HUD (the code path is the same, `Seats.Enter`, but nobody photographed it). The in-player tests that read the HUD (`-uitest`, the stealth test) were edited to match and compile, and were
**not run**: `-uitest` changes the settings of the game in the registry.

## What it shows

Four things are always there. Everything else comes when it is needed and goes when it is not.

| Always | Where | What it is |
| --- | --- | --- |
| Health | bottom left | A brass medallion with the number in the middle. A ring in the groove empties as you are hurt; a pale red trail follows it half a second after a hit; a thin blue ring outside it is the shield (only while there is any); under 35 % the number and the ring go red and the ring breathes. Stone Skin makes the number go to 150, not the ring bigger. |
| Ammunition and weapon | bottom right | The magazine in a big number, the reserve beside it, a slim bar under them (one segment for each round up to 40 rounds, a plain bar for a drum, red when the magazine is low), the name of the weapon in the colour of its grade (gold, with *CONSACRATA*, when it is consecrated) and two diamonds for the two slots (the one in your hand is full). |
| Points | beside the medallion | A number with the word *PUNTI*. In the wave cycle the round sits above it with no label, in red, in a serif whose figures all stand on the line (Palatino: the Georgia of the other numerals has old-style figures, and its 3, 4, 5, 7 and 9 hung down onto *PUNTI*). |
| Where you are | top left | A brass glyph (a flame on the floors; in the desert a sun by day, a half sun at dawn and dusk, a moon at night), a word (*PIANO*, *LIVELLO*, *GIORNO*) and a Roman numeral, with a hairline under them. |

| Only when it matters | When |
| --- | --- |
| The objective | A short line under the chip. It is read at full strength for 14 seconds after it changes and then rests at half (in the desert by day at 85 %: at half it could not be read against the sky). In the desert the second line (what to look for) fades out after the same 14 seconds; what counts as a change is that line, because the clock in the first one changes every minute. What the arrow says the line does not say again: far from the flying island's rope its distance is the arrow's alone. In the desert the nearest place gives way to the nearest dungeon when the two do not fit; a line that is still too long takes two, stopping short of the arrow's label, and the second goes under it; pushed down so, it steps aside while the wave banner is there. In the desert by day one soft dark band from the edge of the screen backs the two lines, as strong as the day, and closes up on the first while the second fades. |
| Equipment | A dark pill with a brass edge for each thing you hold: holy water `Z`, music box `4`, mine `5`, with the key in small type, a bone-coloured symbol and the count. With a controller in the hands the key is its button instead: `RB` for the holy water, the d-pad with its lower arm lit for the music box, and the same with `▮` (held) for the mine. You hold none, there is none. |
| Perks | Only the ones you own, in a row above the medallion: no empty places. A perk you have just taken swells and settles. The Veil shows its key `H` and a dark dial that empties with its cooldown. |
| Spell and seal | The left hand's two icons above the equipment, with how to change them for 12 seconds when they first appear and for 5 seconds each time one changes. |
| The torch | The battery of five notches under the points only while the torch is on, being changed, or under 40 %; to its right the spares (`× 2`) and, when the ping is recharging, how long is left. |
| The last enemies | *ultime 3 presenze*, only for the last five of a wave of the standard game; before that the number is noise. Never in the desert. (The candle cycle, removed by T24 in December 2026, never showed it either: an exact count would have been a free clue.) |
| The way out | The arrow at the top centre (the lift of a floor, the gate of the catacombs, the cathedral in the desert) with its distance on a dark pill, so that it reads on white salt. |
| The map | The minimap in the top right corner (`N`), and under it, in the catacombs, the satchel or the warehouse on a dark plate. |
| The rest | The wave banner (with a soft dark band behind it as long as its words, faint in the rooms and strong in the glare of the desert, where its second line is cream instead of grey), the medal (now under the banner), the boss bar, the prompt, the toast, the trial of the wave, the reload line, the hit marker, the damage arrows and the red vignettes. Otherwise they are as they were. |

### What was taken away

Everything below was on the HUD before 30 November 2026 and is not now. None of it was a rule of the game, only a thing to read: if one is missed, it can come back.

- The line of key hints under the points (`T torcia`, `Y cambia`, `V`, `G coltello`): the keys are in the settings and the guide. The keys that matter stay where they are used (`Z`, `4` and `5` on the equipment pills, or the buttons of the controller, and `H` on the Veil).
- The line under the weapon name with its class and fire mode, and the line with the names of the two slots (`[1] ... [2] ...`): the weapon says what it is, and the diamonds say which slot is in your hand.
- The text *VITA 100 / 100* and *SCUDO*: the ring is the health and the blue ring is the shield.
- The empty places of the perks, the equipment at zero and the equipment names.
- The word *ROUND* over the number of the round.
- The count of the enemies when there are more than five.
- The desert's black outline on every letter and its band at the top: the corners have a soft shade that follows the sun (below).

## Where things are

Units are those of the canvas: 1280x720 at the reference, and `Expand` scales it so that it always fits (3440x1440 is 1720x720 units). Coordinates are from the corner they belong to.

| Piece | Place | Code |
| --- | --- | --- |
| The medallion | 156 units, 28 in from the left and the bottom | `HUD.Corners.cs` |
| Points, the round, the torch | to the right of the medallion: the points at x = 200, the round above them, the torch plate at y = 24 | `HUD.cs`, `Proc/HUD.Round.cs`, `Stealth/HUD.Stealth.cs` |
| Perks | 34-unit icons, 8 apart, from x = 28 at y = 196 | `Proc/HUD.Perks.cs` |
| Ammunition, reserve, magazine bar | bottom right, the bar 176 x 4 units at y = 24 | `HUD.cs`, `HUD.Corners.cs` |
| Weapon name, slot diamonds, equipment pills, spell and seal | stacked above the ammunition, at y = 112, 138, 158 and above | `HUD.cs`, `HUD.Corners.cs`, `HUD.Equip.cs`, `Magia/HUD.Magia.cs` |
| The chip, the objective | top left | `HUD.Skin.cs`, `HUD.cs` |
| The guide arrow, the banner, the medal, the boss bar | top centre; the banner's title at y = -112 and its line at -182, the medal under it at -216; the boss bar sits where the banner is written and waits for it to go | `Stealth/HUD.Stealth.cs`, `HUD.cs`, `HUD.Medals.cs`, `HUD.Boss.cs` |
| Minimap, satchel | top right | `Proc/Map/MapView.cs`, `Cattedrale/HUD.Risorse.cs`, `Deserto/HUD.DesertMap.cs` |
| Prompt, toast, trial, reload | centre and bottom centre | `HUD.cs`, `HUD.Equip.cs` |

### The safe frame

On a screen wider than 2:1 the corners move in: on a 21:9 monitor the health and the ammunition would otherwise sit at the far edges, a long way from where the eyes are. The pieces that live in a corner are
children of a rectangle, `Quadro` (`HUD.Skin.cs`), that is the screen when it is 2:1 or narrower and is inset on each side by `(width - 2 x height) / 2` (at most 30 % of the width) when it is wider:
140 units on 3440x1440. The layers of the whole screen are not in it: the red vignettes, the white flash, the fade, the damage arrows, the boss bar, the medal, the scoreboard and the map's big
sheet are children of the root (`AtRoot(...)` while the HUD is built). `HUD.FrameInset` says how far the frame is in; the minimap and the speedometer read it. The shades behind the corners stay in the
corners of the screen and reach that much further in, so that they are as dark under the writing as on 16:9 (until 2 December 2026 the objective on 21:9 sat on the bright part of its own shade).

`HUD.Part(path)` finds a piece of the HUD by its name wherever it is (`Part("Health")`, `Part("Compagno0/CompagnoStato0")`), and the in-player tests use it: `transform.Find` sees only the direct children
of the root, and most of the corners are one level down.

### The desert

Bright sand and white salt are what the cream letters of the HUD have to be read on, so the three shades behind the corners follow the sun (`HUD.UpdateShades`, once a frame while the
desert is on): the two at the bottom go from 55 % to 72 % opaque with the daylight, the one at the top left (the chip and the objective) from 20 % to 74 %; on the floors the top left one is clear and
the bottom ones are at 55 %. The same dark pill that holds the equipment holds the guide arrow's label and the satchel. On the flying island the upper half of the view is a sky that is nearly white,
and a half-black, blended in linear light, over it comes out pale grey. So with the daylight of the desert the arrow's pill goes from 50 % to 72 % opaque, and the satchel's plate, which has no shade
behind it, from 55 % to 86 % (both 50 % on the floors). There is no black outline on any letter: the first desert HUD gave every text one, and it smudged the small letters on the pale paper of the
store (see [the-desert.md](the-desert.md)).

The announcement in the middle of the sky and the objective run far past the dark part of the corner shade, so each has a soft band of its own, sized to its words (`HUD.Skin.cs`): the objective's one
only in the desert by day, the announcement's everywhere, from 28 % in the rooms to 82 % at noon. Until 3 December 2026 neither had one, and the arrival title *IL DESERTO* over the morning sky of the
flying island had a contrast of 1.0 against what was behind it: it could not be read.

## How it is drawn

No picture is imported. `HudArt.cs` paints each one once, in code, as a signed-distance picture (the edge is a few pixels of smooth ramp, so it stays sharp when the canvas scales it) and keeps it:
the medallion (a groove, a rim, four rivets, a shadow), the rings, the three corner shades, the two bands behind writing, the pill and its edge (nine-sliced: `Sprite.Create` with a border), the hairlines, the
segments of the magazine bar, the glyphs (holy water, bell, mine, sun, half sun, moon, flame, diamond, cross) and the d-pad with its lower arm lit. The text is `Bahnschrift` (the font of the menu and the track) and a serif for the
numerals; a text has the soft drop shadow it has always had.

One trap, found because the first shades were nearly invisible: **`Mathf.SmoothStep(from, to, t)` is not the `smoothstep(e0, e1, x)` of a shader.** Unity's one interpolates between two
values; the shader's one is a ramp between two edges. `HudArt.Smooth(e0, e1, x)` is the shader's, and a profile written with the other one comes out nearly flat.

A second: **a `<color=#rrggbb>` tag in a uGUI `Text` gives its letters an alpha of 255 whatever the alpha of the `Text` is** (measured: the generator gives 64 to the letters of a `Text` at alpha 0.25 and 255 to the
letters inside the tag). The desert's objective writes its second line inside such a tag (`FloorDirector.DesertObjective`), so that line would never have faded: `HUD.SetObjective` takes the colour tags away and
the colour is the one of the `Text`. A line that has to fade must not carry one.

And a third: Unity `Awake` does not run in edit mode, so a HUD built for a photograph has to call `EnsureBuilt` by hand, and time does not advance, so a fade that needs seconds needs its field set.
`HudReview` does both.

## Checking it

```powershell
Unity -batchmode -projectPath unity\PryingEyes -executeMethod PryingEyes.EditorTools.HudReview.Run [-hudBg dir] [-hudOut dir] [-hudOnly name]
```

`Editor/HudReview.cs` builds the HUD in an empty scene, puts it over a photograph of the game and photographs it (it needs graphics, so no `-nographics`; about 20 seconds; it exits by itself). The
backgrounds are PNGs named `hotel`, `navata`, `meadow`, `sand`, `salt` and `night` in the folder of `-hudBg`; without them a flat colour is used, which is enough for the checks and not for judging contrast.
The photographs go to `unity_logs/hud-review/` (or `-hudOut`) with `result.txt`. The states are the standard game calm, in a fight, in the same fight with a controller, with a banner, with the arrival on a floor and with the arrival of a boss, and the desert at noon, on salt, at dusk, at night, at the morning arrival, with the long objective of a dungeon far from the island and with the lines of the flying island;
each is checked at the sizes given for it (the salt is the brightest background there is, at noon, the worst case for the cream letters; dusk is a daylight of about 0.4). What is checked:

- **The information budget** of each state: what must be on screen (three perks, three kinds of equipment) and what must not (the words of the list above, a perk with none to show, a count of nine enemies, the equipment you do not hold).
- That **no text overflows its box**, that every piece stays **inside the screen** and inside the safe frame, and that **no two texts overlap**.
- That the medallion is clear of the edge of the frame, that the chip shows the right glyph (flame, sun, half sun, moon), that the top left shade is on in the desert and off on the floors, and that no letter has an outline.
- That each equipment pill names the key of the keyboard, or the button of the controller when one is in the hands, and that neither the writing nor the d-pad reaches into its symbol.
- That the second line of the desert's objective has no colour tag, is at full strength when it changes and is gone after the hold, and that the first line then rests at half strength by night and nearly whole by day.
- That the numeral of the round keeps clear of *PUNTI* for every round from 1 to 40, measured on the letters as drawn.
- That the announcement and the objective read against what is behind them, on the morning sky of the desert and in a dark room: a contrast of 3 or more between the letters and the mean of the area they fill, worked out on a picture taken without any writing.
- That the title of an announcement keeps at least 4 units clear of its second line, descenders and accented capitals included, and that the health bar of a boss waits for its announcement to go.

It cannot say that the HUD is pleasant: somebody has to look at the pictures. The backgrounds of the first review were cut from the photographs the desert runs leave in `hotel_build/` and the
floor runs leave in `unity_logs/`, with the old HUD patched out; any clean frame of the game does.

## Code

`HUD` is one partial class over about twenty files. The new ones are `HudArt.cs` (the pictures), `HUD.Skin.cs` (the palette, the frame, the shades, the chip and the objective) and `HUD.Corners.cs` (the medallion and the weapon panel);
`HUD.cs` keeps the build (`EnsureBuilt`), the update loop and the ammunition, weapon, banner and crosshair; `HUD.Equip.cs`, `Proc/HUD.Perks.cs`, `Proc/HUD.Round.cs`, `Proc/HUD.Punti.cs`, `Stealth/HUD.Stealth.cs`, `Magia/HUD.Magia.cs`,
`Cattedrale/HUD.Risorse.cs`, `Deserto/HUD.DesertMap.cs` and `Deserto/HUD.DesertSpeed.cs` are the parts that were already there and were changed to match. The tests that read the HUD are `PresentationTest.cs` and `Stealth/StealthTest.Fase3.cs`
(they use `Part` and `HealthMaxShown`).
