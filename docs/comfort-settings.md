# Remember comfortable settings

When a display looks right to you, press **Remember this light**. To read values back
and compare, open **More for this screen > Compare with the remembered light**. In the classic panel, use **Comfort settings** beside the brightness
estimate link. Read the current values, then choose **Remember as comfortable**.
Remembering saves a reference; it does not adjust the screen.

Each physical display has one explicitly remembered reference, keyed by its
stable identity. Ordinary slider changes still update Custom, but do not replace
this reference. **Restore remembered** requests its supported brightness,
contrast and LumenDeck warmth. **Restore previous** requests the observation from
immediately before the last change in this window. Previous is session-only;
close the window and that temporary comparison is gone. Restoring either one
retains the immediate pre-change observation for another comparison.

## LG picture modes

With LG OnScreen Control installed and running, compatible LG displays also
offer their currently enumerated hardware picture modes. Select a mode and choose
**Apply mode**. This is distinct from LumenDeck's Day, Evening, Night and Custom
presets. A hardware mode can change brightness, contrast and processing together;
read the observed result and compare the same document or image before saving it.
LG requests take several seconds each, so a complete operation can take a minute.

Restoration switches the hardware mode first, then reapplies the remembered
levels. A successful command reply alone is insufficient: mode, brightness and
contrast must read back, and the GPU ramp must match the requested warmth. This
is device-state verification, not a measurement of emitted light or perceived
sharpness. If a request partially succeeds, the window reports failure and keeps
Previous available. Do not assume the screen stayed unchanged after a failure.

The optional integration uses the installed vendor command interface. It does
not install, launch or update LG software automatically. Missing software,
unsupported responses and ambiguous identical monitor names prevent a complete
LG capture. Open OnScreen Control, reconnect if needed, and choose **Read current**.
Do not change monitor connections or run another adjustment tool during a change.
LG application-specific picture presets can compete with manual choices; leave
them disabled while making comparisons.

## What the reference does not include

Other makes can remember supported brightness, contrast and LumenDeck warmth.
Their hardware picture modes are not included. Other OSD settings, including
sharpness, gamma, RGB gain, response time and dynamic contrast, are not individually
saved for any make. Changing an OSD setting within the same mode can therefore
change the appearance of a later restoration. Keep a separate note for those
settings. The feature does not change Windows HDR, resolution or scaling.

Finish Night saver or blackout before opening the editor. Pending display writes
are allowed to settle; background presets, discovery and other adjustment
commands wait until the editor closes. The app cannot coordinate another process
or physical monitor buttons. A changed preference holds through the current
schedule period; the next scheduled period can request its configured preset.

## Design lesson

Do not turn a generic recommendation into an automatic correction. A smaller
brightness number or warmer tint is not inherently more comfortable. Preserve the
accepted reference, vary one controllable factor, observe linked changes, and
ask the person to judge the same content. The app supports that comparison rather
than claiming a universal ideal.

The control tests use stateful fake hardware to cover mode-dependent levels,
ordering, ignored writes, partial restoration, identity and persistence. Native
window tests cover temporary-state exclusion, exclusive adjustment ownership,
pending-operation closure, restore and failed saves. Real vendor qualification
is bounded to the recorded displays and routes, not every LG model or mode.
