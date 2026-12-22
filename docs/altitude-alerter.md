# Altitude Alerter

Architecture and design notes · v0.1 · Proposed bench prototype  
Suggested GitHub repository `altitude-alerter`

> Experimental, standalone barometric altitude reminder for bench and simulator evaluation. No connection to aircraft systems. No flight validation or approval. Do not rely on it for navigation, separation, terrain clearance, altitude compliance or autopilot operation.

## The problem

A pilot can select vertical speed on some older autopilots without being able to preselect a stopping altitude. A radio call can draw attention away just as the airplane approaches an assignment. The most useful moment for a reminder comes **before reaching the target**. A second job is to draw attention to a subsequent excursion, including a continuous climb or descent straight through the target.

V1 remembers one selected altitude, shows an adjustable estimate alongside it, and announces approach, entry and deviation in both directions. It cannot sense pilot intent, aircraft vertical mode, trim, terrain or whether the aircraft has leveled off. The green indication means only that the estimated altitude entered the target band.

### Scope decisions

- Use the pilot's two readouts, two physical knobs, USB power and automatic following at startup. No separate ARM action.
- Adopt the revised 500 / 100 / 150 ft thresholds and audio patterns as **test settings**. The earlier proposal used 100 ft for both entry and departure.
- Use the target encoder switch for silence and resynchronization. The distinction between these actions needs a simulator trial with the intended user.
- Defer vertical-speed prediction, barometric setting menus, persistent targets, touch input, wireless links, intercom wiring, aircraft installation and autopilot integration.

## Walkthrough

With the estimate adjusted to 8,000 ft, turn the target knob 20 clicks clockwise to 10,000 ft. At a steady 800 ft/min the nominal sequence is as follows. Times assume instantaneous target selection and ideal input without lag.

| Elapsed | Estimate | Target panel | Sound |
| --- | ---: | --- | --- |
| Before selection | 8,000 | 8,000 · SYNC | Silent |
| 0 s | 8,000 | 10,000 · SELECTED | Silent |
| 112.5 s | 9,500 | 10,000 · APPROACH | 880 Hz then 660 Hz once |
| 142.5 s | 9,900 | 10,000 · IN BAND | 880 Hz once |
| 150 s | 10,000 | 10,000 · IN BAND | Silent |
| Just after 161.25 s if still climbing | >10,150 | 10,000 · HIGH | Repeating urgent pulses |

The first cue gives 37.5 seconds to target at this rate. The green cue occurs **7.5 seconds before** passing through the target. The urgent alert begins more than 11 seconds after passing through it. No state should say LEVEL, HOLD or ALT ENGAGED. A bench trial should specifically test whether green plus a beep gives false reassurance during a fly-through.

## Front panel

Use the 320 × 240 display in landscape. Keep two stable rows with the corresponding knob beside each row. Allocate about 100 px per row and 40 px for status. Prototype five large tabular digits plus a sign, thousands separator and small ft label. Keep digits readable throughout flashing by pulsing the border or label.

| Control | Rotation | Press |
| --- | --- | --- |
| Upper · ESTIMATE | Adjust offset by 20 ft per detent, including while tracking a target | Unassigned in v1 |
| Lower · TARGET | Select in 100 ft increments | Short release silences the active deviation. Hold 1.5 s to abandon target and return to SYNC. |

In SYNC the lower number follows the upper, including trim changes. On the first target detent choose the next strictly higher or lower multiple of 100 in the requested direction. From 8,040 ft the first clockwise click gives 8,100 and the first counterclockwise click gives 8,000. From exactly 8,000 the choices are 8,100 and 7,900. Base this first step on the visible value. Subsequent clicks move the selection by exactly 100. No acceleration or wraparound. Define and test explicit limits before hardware trials.

**Target editing is a separate interaction.** Display the candidate immediately with EDIT. Commit automatically after 500 ms without a detent. Evaluate only the final selection for new cues. Otherwise a 20-click turn can trigger the arrival beep on the first click. Keep an existing target monitored during editing, with its value and any active warning in the status strip. Replacing it explicitly starts a fresh alert cycle. Returning to the original value before commit preserves the old cycle. Test slow turns and pauses because the timeout can misinterpret a pause as intent.

Short release never erases a target. Show MUTED while the visual warning persists. Show hold progress for SYNC, consume the long press and suppress its release event. Returning to SYNC cancels edits, clears all target alerts and visibly removes protection. This split follows the revised workflow. The original one-button silence-and-sync behavior would discard the assignment.

## Alert logic

Let e = estimated altitude − selected altitude and d = |e|, in ft. Use unrounded estimates throughout. Positive e means HIGH. Apply the following rules on valid samples, with fault handling taking priority.

| State | Display and audio | Transition |
| --- | --- | --- |
| SYNC | Neutral, both values track, silent | Committed target begins a new cycle |
| SELECTED | Solid amber | At d ≤ 500 enter APPROACH. At d ≤ 100 go directly to IN BAND |
| APPROACH | Pulsing amber border, double chime once | At d ≤ 100 enter IN BAND. If d > 500 return to SELECTED without resetting the chime latch |
| IN BAND | Solid green at d ≤ 100, one entry beep | At 100 < d ≤ 150 show steady amber EDGE with signed error. At d > 150 enter deviation |
| HIGH / LOW | Pulsing red border, direction text, urgent pulses | Remain until d ≤ 100, new target or SYNC. Short press mutes this excursion only |
| INVALID | Explicit fault text, suppress normal cues and invalidate estimate | Require healthy data and deliberate resync before a new selection |

EDGE retains the acquired state. On recovery from deviation clear mute and rearm deviation monitoring. Do not repeat the arrival beep for oscillations around the threshold. Fire approach and arrival at most once each per committed target. A new target already inside 500 ft gets the corresponding cue immediately after commit. Inside 100 ft play only arrival and consume both cues. Never queue a lower-priority sound behind an urgent one.

For consecutive valid samples crossing from one side of the full ±100 ft band to the other, latch passage even if no sample landed inside. If already beyond 150 ft on the far side, issue deviation immediately and skip the arrival sound. A sign reversal during an active deviation clears mute and updates direction. Never infer passage across missing data, a calibration step or a target edit. Treat a trim change as a measurement correction, retain the target, show TRIM and reevaluate the corrected position. Test large corrections separately.

**Known gap.** Turning away before entering ±100 ft produces no deviation alarm under these rules. The same is true if the pilot never selects a target. Make SYNC and SELECTED unmistakable. Consider a separate missed-approach-to-target warning only after reviewing simulator traces.

## Signal path

On power-up discard previous settings, show STARTING, acquire a healthy pair and initialize trim to zero. Start with standard pressure (1013.25 hPa, approximately 29.92 inHg). Mark the estimate STD until adjusted. An offset is an approximation to matching the aircraft altimeter at one point. Updating trim must never shift a selected target or zero the sensor comparison.

## What the two sensors can tell us

The instrument measures pressure at its enclosure. It has no connection to aircraft static plumbing, avionics or controls. Both sensors see essentially the same air. A vent change, slipstream through a window, pressure drift along a route, or a blocked enclosure can move both readings together. Agreement only tests consistency between channels. It cannot establish altitude accuracy. The [FAA Instrument Flying Handbook](https://www.faa.gov/sites/faa.gov/files/pilots/FAA-H-8083-15B.pdf) discusses cabin pressure effects under alternate static sources.

**A useful scale for testing** is 1 hPa ≈ 27 ft near sea level. A 100 ft excursion there corresponds to about 365 Pa. A pressure step of that size caused entirely by airflow looks just like an altitude change to this instrument. The most informative negative test is to reproduce that step on both channels and observe a plausible alert with no disagreement.

### Measurement model

Use pressure in Pa, monotonic time in ms and display units in ft. For a first tropospheric standard-atmosphere approximation use

```text
H(p) = 145442.2 * (1 - (p / 101325)^0.190263)    [ft]
d_i(t) = H(filtered_p_i(t)) - H(reference_p_i)
residual(t) = d_581(t) - d_280(t)
```

Here ^ denotes exponentiation. Use pow in C++. A pressure drop gives a positive displacement. This estimates a change in standard pressure altitude. It does not compensate for actual atmospheric temperature or recover geometric height. Keep the two reference pressures separate to remove initial offset. Log the original offset too, since referencing can conceal a bad sensor. Never continuously move the reference to reduce the residual.

Use estimated_ft = H(filtered_p_581) + trim_ft. The paired displacements serve only the diagnostic comparison. Establish their references during healthy startup. Use the BMP280 as a consistency check. Compare samples from matching times and with similar effective filter delays. A one-second timing mismatch during a 600 ft/min ramp produces 10 ft of apparent disagreement. Characterize that effect before choosing a disagreement threshold. Avoid automatic failover in v1.

## Hardware and bring-up

| Part | Proposed interface | Verify on the actual build |
| --- | --- | --- |
| RP2040 board | USB power and USB serial | Board variant, exposed pins, regulator budget with backlight and audio active |
| [Gravity BMP581](https://www.amazon.com/dp/B0H8S983PM) | I²C0, primary | Confirm SEN0665 marking, bus mode, identity, units, data-ready behavior and conversion cadence |
| [BMP280 breakout](https://www.amazon.com/dp/B0FDWN2LVS) | I²C1, monitor | Identify one board from the six, verify chip ID 0x58 and compensation coefficients, label it for repeatability |
| [DIANN ILI9341](https://www.amazon.com/dp/B0H2YL6YLW) | SPI, landscape 320 × 240, no touch | Check header, supply path, logic levels, LED current limiting, rotation and inversion |
| Two Bourns PEC11R-4220F-S0024 | Six GPIO inputs total | Check switch pinout, count one event per detent and test rotation during presses |
| [5 V passive piezo module](https://www.amazon.com/dp/B0DHGP95K4), pads VCC / I/O / GND | Dedicated PWM output, separate from SPI clock. Powered from 3.3 V by default | Verify trigger polarity, idle level, current and loudness at 3.3 V before connection |

If the Gravity board is SEN0665, begin with the [DFRobot I²C example](https://wiki.dfrobot.com/sen0665/docs/23432) and its BMP58X and RTU dependencies. Check the [module register map](https://wiki.dfrobot.com/sen0665/docs/23438) for firmware and identity. Probe 0x47 and 0x46. Verify RP2040 compatibility early. The [Bosch BMP280](https://www.bosch-sensortec.com/media/boschsensortec/downloads/datasheets/bst-bmp280-ds001.pdf) uses 0x76 or 0x77. Separate buses simplify fault injection and recovery. A shared bus is feasible if the board is pin constrained.

Keep GPIO and pull-ups at 3.3 V. Verify module voltages before connecting. Mount both ports in a common vented volume away from backlight heat, regulator heat and direct drafts. Compare enclosure-open and enclosure-closed step responses. Avoid air jets on the sensor ports.

### Pin plan (Waveshare RP2040-Zero)

Each group sits on the board edge that faces its module in the enclosure, so the point-to-point wires stay short. Check every pin against the silkscreen on the actual board before soldering.

| Function | Pins | Board edge, facing |
| --- | --- | --- |
| BMP581, I²C0 | GP0 SDA, GP1 SCL | GP0–GP8 edge, toward the sensor bay |
| BMP280, I²C1 | GP2 SDA, GP3 SCL | GP0–GP8 edge |
| Right encoder | GP4 A, GP5 B, GP6 switch | GP0–GP8 edge |
| Piezo PWM | GP7 (PWM slice 3, separate from the SPI clock on slice 5) | GP0–GP8 edge |
| TFT, SPI1 | GP10 SCK, GP11 MOSI, GP12 MISO, GP13 CS, GP9 DC | GP9–GP13 edge, toward the TFT |
| TFT control | GP14 RESET, GP15 LED (PWM-capable for dimming) | power edge |
| Left encoder | GP26 A, GP27 B, GP28 switch | power edge, toward the left encoder |
| Power | 5V (TFT only), 3V3 (sensors and piezo), GND | power edge |
| Spare | GP8, GP29 | |

GP15 may drive the TFT LED pin only if the module has its own backlight transistor. Measure the LED pin current first; above 8 mA, connect LED to 3V3 instead and leave GP15 unused. With VCC at 5 V, the TFT's 3.3 V bypass jumper (J1 on the common board design) must be open.

The encoder common (C) and one switch pin go to GND at the encoder, so each encoder needs four wires. Use internal pull-ups for encoder and switch inputs, and verify that the I²C pull-ups on both sensor boards go to 3.3 V. The Gravity BMP581 pulls its I²C lines up to its own supply input, so never power it from 5 V.

Wire colors: red is 3.3 V, white is 5 V, black is GND, and blue, yellow and green are signals. The RP2040-Zero has one GND pad and one 3V3 pad, so each gets a single pigtail to insulated, soldered splices (two for GND, one for 3V3). The wire list, schematic and solder order are in [wiring.md](wiring.md).

Wiring is point-to-point 26 AWG silicone wire, coiled loosely inside the case without anchors. The BMP581 connects through its Gravity PH2.0 cable, so it can be unplugged. The BMP280 is soldered directly and has a short slack loop so the lid can be opened.

## Firmware boundaries

Start with single-core C++ and an Arduino-compatible RP2040 core for driver bring-up. Keep the measurement and alert logic independent of Arduino so the same code runs against recorded data on a desktop.

| Component | Responsibility |
| --- | --- |
| Acquisition | Bound each transaction, timestamp samples, report source health and recovery attempts |
| Estimator | Validate pressures, filter each channel, manage paired references and compute estimated altitude and residual |
| Controller | Consume timestamped estimates and knob events, own all transitions and emit one coherent view of state |
| Outputs | Paint changed screen regions, schedule annunciation without delays and send optional USB diagnostics |
| Replay | Feed synthetic or recorded events through the controller with a virtual clock and compare transition times |

Aim initially for 10 fresh pairs/s and 10 display updates/s. Measure what the modules deliver. Successful polling alone cannot prove a new conversion occurred. Use conversion status or a verified forced-conversion cycle where available. Equal consecutive values can be legitimate. Document any undetectable frozen-output case. Bound driver retries and ensure a missing USB reader cannot stall monitoring.

Start with a first-order filter per channel, using alpha = 1 − exp(−Δt/τ) and τ = 0.5 s. Initialize from the first valid sample. Account for any sensor-side filtering. Invalidate on excessive gaps before processing alert timers. Record actual latency from injected threshold crossing to screen and audio output.

Suggested repository layout uses `firmware/` for device code, `core/` for portable logic, `tests/traces/` for synthetic inputs, `tools/` for Python capture and analysis, and `docs/` for design notes and bench results. Publish synthetic traces by default. Keep personal identifiers and flight details out of public logs.

## Sound and fault behavior

Use one of the available 5 V passive buzzer modules. Inspect the driver circuit before assigning GPIO. Supply the module from 3.3 V by default: many of these modules switch on a low input through a PNP transistor, which a 3.3 V GPIO cannot turn off when the module runs from 5 V, and which can put more than 3.3 V on the GPIO. Use 5 V only if the driver is confirmed to be a low-side NPN and the signal input never rises above 3.3 V, or behind a suitable transistor buffer. Keep the buzzer inactive during reset. No connection to headset or intercom.

Start with two 150 ms tones separated by 100 ms for approach, one 150 ms tone for arrival and alternating 200 ms on/off pulses at 1,320 Hz for deviation. Verify pitch, output and audibility on the actual module. Compare against representative background sound and headset attenuation in a simulator. A PWM waveform alone gives no evidence that the user can hear it. Include a bench output test independent of the pressure sensors.

Initial bench fault policy assumes verified 10 Hz conversions. Reject invalid readings, flag missing fresh data after 500 ms, and test a provisional residual limit of 50 ft sustained for 2 s. Revisit these settings after measuring noise, lag and cadence. If either channel fails, show DATA INVALID with the reason, blank the estimate, retain the old selection as inactive text and cancel pending cues. Give a distinct fault indication even when deviation audio was muted. After 3 s of healthy paired readings require a deliberate long press to return to SYNC. Never silently resume monitoring or erase disagreement by continuously re-zeroing. Recheck trim after recovery.

## Verification plan

Log monotonic timestamps, both pressures, freshness evidence, trim, estimate, committed and candidate targets, residual, state, mute, input events and cue timestamps. Use separate tests for ideal controller inputs and end-to-end filtered pressure traces.

| Test | Expected result |
| --- | --- |
| Boot at 101325 Pa, turn upper knob twice clockwise | Estimate and synced target move from 0 to +40 ft |
| Dial 8,000 to 10,000 continuously | No intermediate chimes. Exactly one target commit |
| Reverse direction and descend from 4,400 to 2,400 at 800 ft/min | Approach at 2,900, entry at 2,500, LOW below 2,250 if descent continues |
| Hold at 2,400, drift to 2,550 then 2,551 | EDGE at exactly 150 ft error, HIGH at 151 |
| Mute HIGH, recover to +120, then +100, then +151 | Red stays muted at +120, clears at +100, sounds again at +151 |
| Select a target 300 ft away, then one 80 ft away | First gives approach, second gives arrival alone |
| Oscillate around 500 and 100 ft | No repeated approach or arrival sounds for the same assignment |
| Disconnect either board, stall USB, restart device | Fault on lost data, no USB blocking, restart in SYNC after checks |
| Apply a pressure step to both simulated inputs, then only one | Common change can mimic motion. Differential change should reveal disagreement |
| Change target during a descent or active alert | Old target remains active until commit, then only the new assignment drives cues |

### Build order

1. **Replay the flight task first.** Use the TFT, encoders and piezo with synthetic altitude driven by USB. Demo a level-off, an uninterrupted climb, a descent and an amended assignment. Check whether the pilot can distinguish SYNC, silence and target replacement without a manual.
2. **Characterize the pressure channels.** Log stationary drift, a stairwell run, thermal warm-up and vent sensitivity. Compare timestamps, raw offsets, residuals and end-to-end cue delay. At 800 ft/min every second of delay costs about 13.3 ft of lead.
3. **Integrate and repeat.** Repeat the traces through the estimator and test the enclosed assembly. Publish measured results and limitations alongside the firmware. Bench acceptance alone does not establish suitability for flight.

### Decisions for the first pilot review

- Does the green indication imply more than intended during a continuous fly-through? Try a neutral band marker with prominent signed error alongside the green version.
- Does a 500 ms pause feel natural during target entry, or would pressing to commit be clearer?
- Is a second approach chime desirable after moving well away and returning to the same target?
- Can the piezo be heard and distinguished from other sounds without becoming distracting?
