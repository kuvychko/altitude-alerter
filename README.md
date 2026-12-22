# Altitude Alerter

A standalone barometric altitude reminder for bench and simulator evaluation.
It stores one selected altitude, compares it against a pressure-derived
estimate, and announces approach, entry and deviation on a small TFT display
and piezo buzzer. It uses an RP2040 board, a BMP581 primary sensor, a BMP280
consistency monitor, two rotary encoders and USB power.

> **Experimental. Not for flight use.** This is a bench prototype with no
> connection to aircraft systems and no flight validation or approval. Do not
> rely on it for navigation, separation, terrain clearance, altitude compliance
> or autopilot operation.

## Status

Early design. The enclosure is printed; the electronics are not wired or tested yet.

- [Architecture and design notes](docs/altitude-alerter.md): the working spec
- [Wiring guide](docs/wiring.md) and [schematic](wiring/schematic.pdf): wire colors, solder order and electrical checks
- Enclosure: scripted SolidWorks model, in progress under [`cad/`](cad/)

## Repository layout

| Path | Contents |
| --- | --- |
| `docs/` | Design notes, measurements and bench results |
| `cad/` | Enclosure generator and exported STEP/3MF |
| `wiring/` | Wire list, generated KiCad schematic and pad picture |
| `core/` | Portable C++ measurement and alert logic (planned) |
| `firmware/` | RP2040 device code (planned) |
| `tools/` | Wiring generator; Python capture and analysis tools (planned) |
| `tests/traces/` | Synthetic input traces (planned) |

## License

- Software, firmware and tools: [MIT](LICENSE)
- Hardware design files under `cad/`: [CERN-OHL-P-2.0](cad/LICENSE)
