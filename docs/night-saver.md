# Night saver: entry, low brightness and recovery

The frequent action stays first in the toolbar, with the tray as a second entry.
The active label is **End Night saver** and uses the existing accent style. This
names the mode being ended without confusing it with the **Night** reading preset
or Windows sleep. The button reserves its longer label at the current DPI; changing
state does not move adjacent commands.

**Settings > Night saver > Screen that stays lit** (**Desk actions > Keep working on**
in the classic panel) selects the retained display. The remembered
choice wins; otherwise the primary display is selected, then the first available
display. The selector is locked during a session. Opening Night saver does not
expand that section. Its target is visible in the expanded options and its selected
display is named in button/tray help.

The default work display target is `min + floor((max - min) * 0.05)`, using its reported
brightness range. Examples: 0-100 requests 5, 0-255 requests 12, and 20-220 requests
30. Already lower values are left alone. This cap is deliberately separate
from the Night preset's estimated luminance and editable reading preferences.
A hardware setting is not measured light: no absolute luminance or darkness is
promised, and no additional gamma or work-screen overlay is introduced.

The desk window offers **Settings > Night saver > How bright it stays**, the classic
panel **Desk actions > Work brightness**. Choose 0-5% for the selected work display.
The cap is stored by stable display identity as `NightBrightnessPercent`; missing
values retain 5%. Values outside the range are bounded when used. Saving does not
adjust hardware; the next session uses the new cap. The choice is locked during
an active session or settings save, and a failed save retains the previous cap.
At 0%, the target is the reported hardware minimum, including nonzero raw floors.
It does not mean zero emitted light, disable HDR, or change contrast or gamma.

Original raw brightness is persisted before dimming. It is the last request while that
is pending or confirmed, and the last level the display reported once a request failed.
A caller with an earlier light, such as the cord, hands it over as data; only the dim
level is ever sent. A display with no known level is not dimmed. If a record cannot be
saved after a pull of the cord, that display is asked for its earlier light again. Ending or exiting restores
that original; disconnected or failed restores remain owed. Interrupted sessions
recover on discovery. A manual slider, preset or Custom request takes over and
ending Night saver leaves that newer choice intact. Automatic preset and Custom
requests skip the dimmed work display, including warmth, and retain its recovery
snapshot. A consumed schedule period is not replayed when Night saver ends.
Displays blanked separately retain their own restore ownership.

Start status says the brightness was **requested**, since worker writes are
asynchronous. Existing card observations distinguish confirmation and failure.
Unsupported work displays stay unchanged and produce a warning; failed snapshot
saves refuse the dim. Single-display behavior is unchanged: the command is disabled.

Regression evidence covers persisted-before-write ordering, never-brighten behavior,
nonzero floors and 0-255 ranges, refresh, manual takeover, automatic schedule
protection, exit/restart recovery and failed/disconnected restoration. Native UI
checks cover collapsed start/end visibility, stable toolbar height/width, tray
parity, minimum windows, screenshot-sized controls and mixed-DPI round trips.
These synthetic checks do not replace physical-panel darkness acceptance.
