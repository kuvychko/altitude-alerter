# CLAUDE.md

Guidance for Claude Code in this repository.

## Project

Altitude Alerter is a standalone barometric altitude reminder: an RP2040-Zero, a BMP581 (primary), a BMP280 (consistency monitor), a 320×240 ILI9341 TFT, two PEC11R encoders and a passive piezo, on USB power. It is an experimental bench and simulator prototype only, with no aircraft connection and no flight approval. Keep that disclaimer in user-facing docs, and never word anything as if the device is fit for flight use.

The spec is `docs/altitude-alerter.md`. Read it before changing behavior. When a design decision changes, update the spec in the same change.

## Public repo rules

This repository is public.

- Never commit personal names, email addresses, aircraft tail numbers, home or airfield locations, flight logs, or real flight traces. The owner's name in `LICENSE` and git authorship is the only exception.
- Publish synthetic traces only (`tests/traces/`). Real captures stay in the git-ignored `captures/` folder.
- Never commit proprietary binaries: the SolidWorks interop DLLs, vendor SDKs or datasheet PDFs. Link to them instead.
- Before any push, grep the diff for identifiers and secrets.

## Layout

| Path | Contents |
| --- | --- |
| `docs/` | Spec, measurements, bench results |
| `cad/` | Enclosure: `SwBuild/` generator (C#), `params.json`, exports in `out/` (CERN-OHL-P-2.0) |
| `wiring/` | `wires.csv` (source of truth for wiring) and the KiCad project, PDF and pad picture generated from it |
| `core/` | Portable C++ logic. No Arduino headers, so it builds and runs on the desktop against traces |
| `firmware/` | Arduino-core RP2040 device code: drivers and glue only |
| `tools/` | Python (run with `uv`): `wiring.py` generator and checker, capture and analysis tools |
| `tests/traces/` | Synthetic input traces |

Licenses: MIT for everything except `cad/`, which is CERN-OHL-P-2.0.

## Design invariants (from the spec)

- State names are SYNC, SELECTED, APPROACH, IN BAND, EDGE, HIGH/LOW and INVALID. Never add LEVEL, HOLD or ALT ENGAGED; the device cannot know any of those.
- The 500 / 100 / 150 ft thresholds are test settings. Keep them configurable, not hard-coded literals scattered through the code.
- Use unrounded estimates in the alert logic. Never infer passage across missing data, a trim step or a target edit.
- There is no automatic sensor failover in v1. Never continuously re-zero to hide disagreement between sensors.
- Monitoring must never block on USB serial.

## Enclosure (CAD)

- The tool is SOLIDWORKS 3DEXPERIENCE R2026x (Makers edition), driven over COM by the .NET 9 console project `cad/SwBuild`. It references the interop DLLs from the local install through the MSBuild property `SwApiDir`; they are not copied or committed.
- SolidWorks API rules learned the hard way (keep them):
  - Run SolidWorks with **CommandManager turned off**. In 2027 SP0, its tab layout code (`swCMBar::SetAnalysisPreparationTabVisibility`) crashes SolidWorks whenever an API call opens or closes a sketch. The SolidWorks journal (`%APPDATA%\SolidWorks\SOLIDWORKS <year>\swxJRNL.swj`, or `.BAK` after a crash) records the stack trace.
  - Don't rely on plane names or orientation: this template's "Front Plane" is YZ. Use `Sw.PlaneNormalTo`, and write all sketch geometry in model coordinates through `Sw.ModelSketch`.
  - Never select by screen coordinates (`SelectByID2` with x/y/z): it depends on graphics and fails while updates are suppressed. Select topology by geometry (`EdgesAlong`, `OuterPlanarFace`, ...).
  - Build inside `Sw.Quiet` with `AddToDB` sketching, and check each generated part with a volume or bounding-box assertion.
  - The design frame is X right *as seen from the front*, Y up, Z into the case (front face Z=0). It's left-handed, so `Sw` maps it to the model frame as (x, y, −z). All parts are modelled in this one assembly frame, and shared positions live in `Layout.cs`.
  - `CreateExplodedView` turns whatever is selected into a chain step, so clear the selection first. Component colours set through `SetMaterialPropertyValues2` or the display-state appearance API do not render in 2027, so colour the part document itself (`ModelDoc2.MaterialPropertyValues`).
  - `ModelView.Orientation3` takes the view axes as matrix **columns**. Axis-aligned views look the same either way, so check orientation with an oblique view.
- Source of truth: the generator code plus `cad/params.json`. If something is changed by hand in the SolidWorks GUI, port it back into the generator; don't let the model and the code diverge.
- Commit STEP and 3MF exports in `cad/out/` so people without SolidWorks can use them. Files saved by the Makers edition carry a license watermark, so treat the exports as the shareable artifacts.
- Design rules: FDM printing, two-piece clamshell, M3 heat-set brass inserts for the shell and M2 inserts for internal modules, point-to-point silicone wiring (no carrier PCB), and 0.2–0.3 mm clearance fits. Part dimensions come from caliper measurements in `docs/enclosure-measurements.md`, not from listings alone.
- Layout: TFT centered, an encoder on each side, the piezo grille on the top face, the RP2040-Zero USB-C port on the bottom face, and a vented sensor bay kept away from heat sources and the piezo.

## Wiring

- Edit `wiring/wires.csv`, then run `build`. Never edit the generated schematic, `pads.svg`, or the table in `docs/wiring.md` by hand; `check` fails on hand edits. Symbol pads and drawing lanes live in `tools/wiring.py`.
- Pin changes start in the spec's pin plan. `check` compares the two.
- Colors: red 3.3 V, white 5 V, black GND; blue, yellow and green for signals only.

## Commands

- Regenerate the wiring outputs (needs KiCad 10): `uv run tools/wiring.py build`
- Check the wire list against the spec, the KiCad netlist, ERC and the guide: `uv run tools/wiring.py check`
<!-- Fill in as each piece lands. -->
- Build the CAD generator: `dotnet build cad/SwBuild`
- Validate the design rules in `cad/params.json` (SolidWorks not needed): `dotnet run --project cad/SwBuild -- check`
- Build the fit-test coupon: `dotnet run --project cad/SwBuild -- coupon`. Writes `cad/out/coupon-fit.{step,3mf,png}`.
- Build the enclosure: `dotnet run --project cad/SwBuild -- all` (or `front`, `lid`, `baycover`). Writes STEP, 3MF and PNG files to `cad/out/`.
- Fit check: `dotnet run --project cad/SwBuild -- fit` builds proxy solids for every module, assembles them with the printed parts, and fails on any interference. `fit --probe` adds a deliberate 50 mm³ overlap to prove the check works. Run it after every geometry change.
- Review assembly: `dotnet run --project cad/SwBuild -- shell` assembles the printed parts with coloured module proxies, adds an exploded view (steps in install order), saves `cad/out/sldprt/shell.SLDASM` and leaves it open. It writes `cad/out/shell.step` (assembled) plus `shell.png` and `shell-exploded.png`. PNG exports render in greyscale. The part-building and `fit` commands close it first, because it holds the part files open.
- Run the SolidWorks spike: `dotnet run --project cad/SwBuild -- spike`. SolidWorks must already be running and logged in through the 3DEXPERIENCE launcher, because the tool attaches to it and a cold COM launch fails. Output goes to `cad/out/scratch/` (git-ignored).
