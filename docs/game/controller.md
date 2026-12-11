# Controller (gamepad)

Added on 15 November 2026, after release 0.6.0. In 0.6.0 a controller worked only in a split screen and the menus ignored most of it.
Now an XInput controller plays the normal game, the online co-op and the split screen, and drives every menu.

Only **XInput** controllers are read (Xbox 360, One, Series and compatible; `xinput1_4.dll`, `xinput1_3.dll` as a fallback). A PlayStation or
Switch controller needs an XInput wrapper such as Steam Input or DS4Windows (not verified). Windows only.

## How the game finds the controller

- **Normal game and online co-op**: the game looks at the four XInput slots twice a second and adopts the first controller on which a
  button is pressed, a trigger is pulled or a stick is pushed past 55%. A controller that is only plugged in, or one whose stick does not
  return to the centre, therefore moves nobody. If the controller is gone for more than two seconds the slot is let go and the search
  starts again (another controller can take over). Nothing is read while the game window has no focus.
- **Split screen** (one game, split-screen.md): the slots are given out when the game starts
  (player 2 gets the first connected controller, and so on, and the missing ones the first free slots). Player 1 keeps the keyboard and the
  mouse and adopts the first free controller on which a button is pressed, or takes one at once if the panel says *controller*. Every
  controller drives the menus and can pause and resume for everyone.
- The on-screen hints name the keys of the device you used last: `RB` instead of `F`, the controller line in the guide and the pause menu,
  the footer of the menus. A key press or a mouse click switches them back to the keyboard names; touching the controller switches them again.
- Automated runs do not search (`-batchmode`, `-autotest` and the like) unless `-padauto` is given, so a controller on the desk does not
  disturb a test.

## Playing

The mapping was reviewed on 16 November 2026 for comfort, on the pattern of wave shooters: no two-button chords; a button that does two
things does the first when tapped (on release, under 0.3 s: `PadControls.Mapper.HoldTime`) and the second when held (once, as soon as
0.3 s pass). Before, LB was a second layer (LB + a button), the left-hand magic needed LB + RB, use and buy sat on RB, the holy water on
the D-pad (the thumb left the right stick to throw it) and crouching meant holding B (the same thumb, so you could not look around while
crouched).

| Control | Action (held: second action) |
| --- | --- |
| Left stick | Move; pressed: run on/off (it also stops when you stop, aim or fire) |
| Right stick | Look; pressed: knife |
| RT / LT | Fire / aim |
| L3 / R3 while aiming | Lean left / right (`Q` / `E`): a press leans, a second one or letting go of the aim straightens |
| A | Jump (it also stands you up) |
| B | Crouch on/off (`C`); jumping or running stands you up |
| X | Reload (`R`); held: use, buy, pick up (`F`; the prompts say *tieni X*); kept held for 3 s next to a downed teammate: revive them (since 0.7.2) |
| Y | Change weapon; held: fire mode (`B`) |
| LB | Left hand: spell when tapped, seal on the weapon when held (`3`) |
| RB | Holy water (`Z`) |
| D-pad up | Torch (`T`); held: replace the battery (`Y`) |
| D-pad down | Music box (`4`); held: reliquary mine (`5`) |
| D-pad left | Next seal (`7`); held: veil (`H`) |
| D-pad right | Next spell (`6`); held: ping the doors (`V`) |
| Back | Tap for the map (`M`) or the surface Select menu (`M` or `Tab`). Hold for the scoreboard (`F8` on the desert surface, `Tab` elsewhere). |
| Start | Pause |

**The Select menu of the desert** (since 0.11.0, [the-desert.md](the-desert.md#the-select-menu)): a tap of Back opens the panel with its six pages (Map, Books, Spells, Bozzo Moto Store, Camera, Cheat) over the game. Inside it the
D-pad or the left stick moves (held, it repeats), A confirms (buys, picks, presses), **LB / RB** turn to the previous and next page, **B or Back closes it** (Start still pauses). The mapper gives it three more edges for that,
`Mapper.Prev`, `Next` and `Back` (the rising edges of LB, RB and Back), which `SuppressGameplay` leaves alone as it does `Confirm` and `Cancel`: while the panel is open the gameplay actions are cleared, so LB does not cast a spell
and RB does not throw holy water. The tap of Back that closes the panel ends with a release, and a release is a tap: for 0.55 s after closing the panel does not open again. Not tried with a real controller.

**The Libeccio aircraft** in the desert uses the left stick for throttle, steering and descent or ground braking. Hold **A** to take off or climb. Hold **X** near the plane to board, or while flying to descend and get out on the ground. [The Libeccio aircraft](the-desert.md#the-libeccio-aircraft)

On 17 November 2026 the seal and the doors changed places. The seal (the enhancement of the weapon in hand) was *D-pad right held*, which
nobody found, while the D-pad left seemed to do nothing (the ping needs doors still to buy, the veil needs its perk). The seal is now a plain
tap on the D-pad left, in the same order as the two icons of the HUD (seal on the left, spell on the right: `CAMBIA: ← sigillo · magia →`),
the ping took the held right, and the veil stays on the held left. The controller page of **Come si gioca** and one tip of the main menu went
on naming the old places until 2 December 2026.

Crouching and leaning are switches in the controller translator (`Mapper.Crouching`): a menu opened in between does not change them (B
going back in a menu does not crouch, L3 does not start running), they are restored by `SuppressGameplay`.

The sticks have dead zones (7849 and 8689 of 32767), the triggers switch on at half a stroke and off at 30%; look speed follows a curve, so
small movements are fine and a full push turns fast (3.2 rad/s at most horizontally at sensitivity 1). The controller goes through the same
`TouchControls` actions as the touch buttons (`TouchControls.Held`, `Down`, `Move`), so every action has exactly one code path.
**While a menu is open the controller gives no game commands** (A on *Gioca* or *Riprendi* does not jump, the triggers do not fire, the
sticks do not move you); only Start, which the menu uses, gets through.

## In the menus

| Control | Action |
| --- | --- |
| D-pad or left stick | Move the selection (one axis at a time; the stick switches on at 60% and off at 40%, so it does not flutter) |
| A | Confirm. On a slider nothing; on a text field it starts typing |
| B | Back. In the pause menu it resumes. In the game B is *crouch* and never opens the pause |
| Start | Open or close the pause, or go back, like Esc |
| D-pad left / right on a slider | Lower / raise it by 10% of its range |
| A, B or the D-pad in a text field being edited | Stop editing (the D-pad also moves on) |

- A brass frame marks the selected item whenever you navigate with the controller or the keyboard.
- Going back lands on the button that opened the screen, not on the first one.
- The five tabs of the settings (Schermo, Immagine, Audio, Comandi, Gioco) are chosen with left and right (selecting one opens it) and down
  leads to the first row of the open tab; up and down walk the rows, left and right on a row change its value, and the last row leads to
  **Indietro** and **Ripristina scheda**. The guide's three tabs open the same way, and down leads to **Indietro**.
- After a click in empty space nothing is selected; the first controller or keyboard command then only selects a button, and the next one moves.
- Selecting a text field does not start typing (a mouse click, Enter or A does), so the controller cannot get stuck in a field.
- The mouse pointer is hidden while you navigate with the controller or the keyboard, and the buttons ignore a resting pointer; moving the mouse
  brings it back.
- The display confirmation (*L'immagine è nitida?*) takes A to keep and B to restore (read in the code, not run with the controller: it changes the
  real screen mode).

The pause menu lists the controller's buttons when the controller is the device in use, and in a split screen also whenever a controller is
connected: somebody else may be holding it.

## How it works

Unity's own UI input reads the left stick and A through its joystick axes (no D-pad, no B), and reading XInput as well would press a button
twice. `PadMenuInput` replaces the input of the uGUI `StandaloneInputModule` (a `BaseInput` override) for the keyboard, the mouse pointer and
the controller together, reading the controller from `PadControls`. It also hides the pointer while navigating (it reports a position off the
screen) and selects a button when nothing is selected. `PadEventSystem` only lets the tests with a real window that has no focus (`-padtest
-padshots`) keep the UI listening. In a split screen each player has a controller *channel* (`PadControls.Channel`); the menus read all of them
at once.
`PadControls.EnableAuto` is called by `GameManager.Awake`; `Mapper` holds the translation from the raw XInput state, including the menu
direction, confirm and back; `GameMenu.Pad.cs` has the frame, the hints and the selection rules.

Code (`Assets/_PryingEyes/Scripts/`): `PadControls.cs`, `PadMenuInput.cs`, `GameMenu.Pad.cs`, `GameMenu.cs`, `GameMenu.Design.cs`,
`GameMenu.Display.cs`, `GameMenu.Split.cs`, `TouchControls.cs`, `PadMenuTest.cs`.

## Verification

- `-padtest -nowaves` (no `-autotest`: the menu must exist), 73 checks passed on 15 November 2026: the XInput to menu translation (D-pad and
  stick with hysteresis, one axis, A and B as single presses, gameplay blocked while a menu is open); the automatic search with a fake XInput
  (`PadControls.TestPoll`): a plugged-in idle controller is not taken, the first press is, it is let go after two seconds, another slot takes
  over; the real menu driven with a fake state (`PadControls.Inject`): selection with D-pad and stick, the frame on the selection, settings tabs,
  sliders adjusted left and right, back to the button of origin, the guide, the co-op text field (no trap), the first command with nothing
  selected; and in the game: A on *Gioca* does not jump, Start opens the pause, B resumes it, B in the game does not pause, A on *Riprendi* does
  not jump, A in the game jumps.
- `-padtest -padshots FOLDER` (a real window, with `-menureview` so the saved display is not applied) saves screenshots of the menus driven the
  same way: the frame, the hints, the guide, the pause. Used on 15 November 2026 to review the frame and the pause sheet; the registry
  `Screenmanager` values were restored afterwards.
- On 16 November 2026, after the split screen became one game in one window: `-splittest` 63 of 63; `-seatstest` (each player's controller walks,
  fires and jumps on its own, Start on any controller pauses and resumes everyone) 55 to 57 of 57 for 2 to 4 players; `MenuReview.Run` 665 checks.
- The mapping of 16 November 2026 is checked by the pure part of `-splittest` (each button and its held action once, no tap after a hold,
  crouch on and off, jump and run standing you up, lean only while aiming, R3 not the knife while aiming).
- On 17 November 2026, with the five-tab settings (0.8.0), `-padtest -nowaves` on the player built from commit `696b16f` passed **83 of 83**
  (batch mode, exit 0): selecting a tab with the D-pad opens it and writes its hint, down enters the first row, left and right move a slider
  or step a choice row (*Suoni dell'interfaccia*), down from the last row reaches *Indietro* and right from it *Ripristina scheda*, the guide opens on
  *Obiettivo* and names the controller's keys; the test puts back the volume and the interface sounds it changed.
- On 18 November 2026, with the desert's mode panel: `-padtest -nowaves` passed **89 of 89** on the player built from the working tree of the desert branch
  (exit 0). Two things changed in the test. *Gioca* now opens **Come vuoi giocare?**: A on it, the focus on the mode played last time, right and
  left between **Il deserto** and **Standard**, the frame following, B back to *Gioca*, and A on **Standard** starting the usual game without a jump
  (the test puts the remembered mode back). And the main menu has **Personaggi** since 0.9, which the steps had not counted: before the update the
  run failed 49 of 89, from the first step that counted the buttons down to *Impostazioni* (four presses from *Cooperativa*, not three) onwards.
- On 24 November 2026 the main menu got a **Wiki** button, between *Come si gioca* and *Impostazioni* (`GameMenu.Design.cs`), and on the player built from
  `preview` `-padtest -nowaves` stopped passing: the steps counted presses (four from *Cooperativa* to *Impostazioni*), four now landed on *Wiki*, they went on
  pressing, and an A on *Esci* closed the player. 12 of the 53 checks it reached failed and it quit before it printed a result, the same with and without a
  graphics card. The steps now name the button they want (`Reach(label, direction)` presses the D-pad until the selection is on it) instead of counting how
  many lie between, so a new button does not move them. On the player built from `bda01b5` with that change, `-padtest -nowaves` passed **89 of 89** (exit 0,
  `result.json` valid) with the card (`-batchmode`) and without graphics (`-batchmode -nographics`): the same 89 checks in the same order, so the test needs no card.
- **Not verified**: a physical controller (none was available; the real XInput read answers without errors and the rest runs on fake
  states), the feel of the new mapping in a real game, PlayStation and Switch controllers through a wrapper, several controllers in the normal game (the first one pressed wins),
  Steam Input, controller hot-plug during a real game, and the look of the menus at resolutions other than 1024x720.
