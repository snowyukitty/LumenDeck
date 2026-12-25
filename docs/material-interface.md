# The desk window

The default window is a drawing of your desk. Each monitor stands where Windows
says it stands, glowing with the light LumenDeck asked it for. You change the
light by taking hold of the drawing.

[Day](assets/desk-day.png) · [Evening](assets/desk-evening.png) ·
[Night](assets/desk-night.png) · [Night saver](assets/desk-saver.png) ·
[Smallest window](assets/desk-compact.png) ·
[High contrast](assets/desk-contrast.png)

## Using it

- **Take hold of a screen.** Drag up or down for brightness, sideways for warmth.
  A click selects it; the sliders below then belong to that screen.
- **Pull the cord** to move the whole desk through Day, Evening and Night, with
  every moment between them. Each screen gets its own percentage for the same
  estimated light. Pulled past Night, the cord starts Night saver. Ending it brings
  back the light from before that pull, brightness and warmth. While the hand is past
  Night nothing is asked of the screens. That earlier light is only written down, never
  sent, so no screen gets brighter on the way in. A screen adjusted by hand while Night
  saver waits comes back to that newer value.
- **Back to my own levels** requests each screen's remembered Custom levels again.
- **Remember this light** stores the selected screen's level and tint as its
  [comfort reference](comfort-settings.md); later the same button goes back to it.
- **Turn this one black** covers one screen; click its glass to bring it back.
- **More for this screen** holds per-screen modes, contrast, comfort settings, the
  brightness estimate, the blackout shortcut and the monitor's other controls.
- **Settings** holds the room, moths, language, mode levels, schedule, the screen
  Night saver keeps lit, startup, help, Classic controls and Exit.
- Click a number, or press F2 or Enter on a slider, to type an exact value.

| Key | On a screen | On the cord |
| --- | --- | --- |
| Up / Down | Brightness, one step | Lighter or darker |
| Left / Right | Cooler or warmer, 50 K | — |
| Page Up / Page Down | — | Previous or next mode |
| Home / End | — | Day or Night |

Ctrl + Page Up / Page Down switches displays, F5 looks for screens again, F1 shows
the keys and Escape closes a sheet.

## What the picture claims

The light around a screen comes from its panel estimate. It is not a measurement.

| Drawn as | Meaning |
| --- | --- |
| Solid number | The monitor reported this value |
| Hollow number | Requested; the monitor has not said it back yet |
| Dotted outline, thin light | Still waiting after more than a second |
| Dashed outline | It did not answer, or answered something else. The number is the last value it reported |
| Woven glass, no light | This screen does not let a PC set its brightness |
| Dark glass | LumenDeck covered it |

A drag sends only the newest value, and the last value is always sent. One worker
writes to all monitors in turn, so a monitor that answers slowly also delays the
others.

## One screen too bright

Moths gather on a screen that is clearly brighter than the others. **Shoo** asks it
to match them; **I like it bright** leaves that screen alone from then on. With a
profile you entered the threshold is 1.3 times the others. With only a generic
estimate it is 1.6 times, every screen that is lit must have answered, and it stays
a question: the window says it is a guess, the button reads **Try dimming it**, and
the result is called matched by a guess. Below that it says nothing. Either way the
screen's first button then goes back to its earlier light. Brightness and warmth are
each undone only if Shoo changed them and nothing else has since, so a refused
brightness does not lose the way back for the warmth. While a screen is still answering, Shoo changes nothing and says so.
Turn off **Moths in the room** and the screen is marked with short rays
and the button reads **Even it out**.

## Sheets

Mode levels, the schedule, the brightness estimate, comfort settings, the monitor's
other controls, the blackout shortcut, the support report and About open beside the
desk. A sheet closes only after its change is saved. Leaving one with unsaved
changes asks once. A new scan does not take a draft of levels, times or an estimate
away. On the schedule, drag a dot round the ring or type the time.

## Languages, contrast and motion

The window, its sheets, warnings and tray menu speak English, Japanese and
Traditional Chinese. The first start follows the language of Windows; after that your
choice in Settings counts. The support report stays in English because the person who
receives it has to read it. The command line, the classic panel and message boxes
before the window opens are English too.

A Windows contrast theme replaces every colour of the room with the theme's own:
light becomes contour lines, dark screens are cross-hatched, unknown ones hatched
one way, and the modes on the schedule are numbered instead of coloured. The moths
and the cat keep their colours. When Windows animations are off, everything is at
once where it belongs. The text size set in Windows is followed up to 225 %; the
picture gives way to the words, and what does not fit scrolls.

Tab and a screen reader go the same way: title row, screens from left to right, the
moths' sentence, the cord and its modes, then the chosen screen. A sheet keeps Tab
inside until it is closed.

## Classic controls

**Settings > Classic controls** keeps the earlier panel as the preferred window,
and its **Settings > Desk window** returns. The panel has its own
[four themes](themes.md) and the complete optional monitor controls.

`DeskRoom`, `DeskMoths`, `DeskLanguage` and each display's `BrightIsFine` are saved
through the normal confirmed settings write. `MaterialFinish` and
`MaterialBackdrop` from 1.6.0 and earlier are kept in the file and no longer used,
so an older version still finds them.

## Boundary and verification

`LumenDeck.Material` references neither Core nor the hardware and settings code. It
receives immutable snapshots and sends commands to `MainForm.Material.cs` and
`MainForm.Desk.cs`, which resolve the stable display key and scan generation
first. While the classic panel is hidden its labels wait, so a drag does not pay
for them. The drawing runs only while something moves; a hidden or minimised window
has no timer and draws nothing.

Try the real app with invented monitors. This uses no monitor, setting or hot key
of the computer it runs on:

```powershell
dotnet run --project experiments/DeskRehearsal -c Release -- --desk three --state glare
```

Desks: `one`, `two`, `three`, `four`, `six`, `stacked`, `portrait`, `names`, `none`.
States: `calm`, `glare`, `guess`, `silent`, `stubborn`, `slow`, `cannot`, `busy`.
`--cables` checks what slow and silent monitors receive, and `--measure` reports
frame rate, idle cost and memory.

AppTests drives the same window with synthetic transport and isolated settings.
Narrator speech, a real contrast theme, movement between physical displays with
different scaling, and physical monitors still need a person.
