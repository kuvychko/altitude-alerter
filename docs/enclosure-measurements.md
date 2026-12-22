# Enclosure measurements

Caliper measurements of the actual parts. The enclosure generator (`cad/params.json`) takes its values from this sheet. "Typical" values come from listings and datasheets and are only starting points. Fill in **Measured**, in mm, with 0.1 mm resolution unless noted.

Conventions:
- Look at each board from its component side (the display from the glass side), with the edge named in the row at the bottom.
- X runs right and Y runs up, both measured from the board's **lower-left corner**. Hole positions are hole **centers**.
- Heights are measured from the PCB bottom surface, so they include the PCB thickness.

## ILI9341 2.8" TFT module (SPI, no touch)

Orientation: glass side up, pin header on the left (landscape).

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB width × height | 86.0 × 50.0 | 81.7 x 50.2 |
| PCB thickness | 1.6 | 1.6 |
| Mounting hole diameter | 3.0–3.2 | 3.2 |
| Hole centers (4×), X, Y | ~3, ~3 / 83, 3 / 3, 47 / 83, 47 | 3.1, 3.1 / generate the rest of the offsets using width x height - hole distance from the edges are the same |
| Glass outline W × H | ~69 × 50 | 69.5 x 50.0 |
| Glass outline offset from PCB lower-left, X, Y | 5.7 | 0.2 |
| Glass top surface height above PCB bottom | ~5.5 | 3.0 |
| Active area W × H (lit pixels) | 57.6 × 43.2 | not sure |
| Active area offset from PCB lower-left, X, Y | | |
| Flex ribbon side (which edge) and its bulge beyond the glass | left side | I included it in the glass dimension - it's ~0.2 |
| Pin header: edge, pin count, pitch, height above PCB | 14 pin, 2.54 | left edge. 8.4 from the top of the PCB (opposite of the glass), 1.2 from the bottom of the PCB (glass-side) |
| Tallest component on the back side, height below PCB | SD card pocket | 2.9 |
| SD card slot present? Its edge and overhang | yes | no overhang |
| Will you solder wires straight to the header holes, or keep the pins? | keep the pins - desoldering will be tricky, even with hot air | |

## Bourns PEC11R-4220F-S0024 encoder (×2)

Decoded part number: 4 = PC pins horizontal, **rear facing** (pins point straight back along the shaft axis); 2 = 24 detents; 20 = 20 mm shaft; F = metal flatted shaft; S = push switch; 0024 = 24 pulses/rev.

Values from the Bourns datasheet (rev. 04/26), drawing "PEC11R-4xxxF-Sxxxx". Tolerance is ±0.3 below 10 mm and ±0.5 from 10 mm up. Datasheet: <https://www.bourns.com/docs/Product-Datasheets/PEC11R.pdf>.

| Item | Datasheet | Measured |
| --- | ---: | ---: |
| Body W × H (front view, looking at the shaft) | 12.5 × 13.4 | |
| Body depth behind the mounting surface | 6.5 | |
| Terminals: length beyond the body back | 3.7 | |
| A / C / B pins: A to B 5.0, C midway, offset below the shaft axis | 7.5 | |
| Switch pins 1 / 2: 5.0 apart, offset above the shaft axis | 7.0 | |
| Mounting tabs: 2, spaced 13.2 apart, 2.6 × 1.8 slots | 13.2 | |
| Bushing thread M7 × 0.75, length LB from the mounting surface | 7.0 | |
| Shaft Ø, length L from the mounting surface | 6.0 / 20 | |
| Flat: length F from the shaft tip, flat-to-round | 10 / 4.5 | |
| Push switch travel | 0.5 | |
| Nut: across flats × thickness | 10.0 × 2.0 | |
| Washer: OD / ID / thickness | 12.0 / 7.1 / 0.5 | |
| Anti-rotation tab | none shown | none (confirmed) |

Enclosure consequences:
- **Panel thickness at the encoder ≤ 4.5 mm** (7.0 bushing − 2.0 nut − 0.5 washer). Target 2.4–3.0 mm so the nut gets full thread engagement.
- **Registration by body recess**: the rectangular 12.5 × 13.4 body sits in a printed rectangular pocket behind the panel, which keys rotation. This approach is proven in a previous build. Start with 0.2 mm clearance per side and confirm on a fit coupon.
- Rear-facing pins need about 3.7 mm plus solder joint and heat-shrink clearance, roughly **12 mm** of free depth behind the body before the rear shell.

## Knobs

Knurled metal knobs for 6 mm shafts, already proven with these encoders.

| Item | Measured |
| --- | ---: |
| Outer diameter (largest, including any skirt) | 18.0 |
| Overall height | 18.5 |
| Bore depth (how far the shaft goes in) | 16.0 |
| Retention: set screw or push-on (D-bore) | set screw |
| Underside: flat, or recessed so it can clear the nut? Recess diameter and depth | recessed: depth 2.8, diameter 15.8 |
| Gap you like between the knob underside and the panel | 1.0 |

I propose we aim for 20-25mm gap between the center of the knob and the visible edge of the LCD.

## Waveshare RP2040-Zero

Orientation: component side up, USB-C at the bottom.

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | 18.0 × 23.5 × 1.0 | 18.0 × 23.5 × 1.0 |
| USB-C receptacle width, height above PCB bottom, overhang past the edge | ~9.0 / ~3.3 / | 8.9 / 3.2 above the PCB top (shell sits on the board) / 1.0 |
| USB-C receptacle length (front face to back end), clear strip behind it | | 7.4 / 3.0 |
| USB-C center offset from the left edge | 9.0 | 9.0 |
| BOOT button position X, Y, and height | 13.5 / 16.0 / 2.5 | measured from bottom left edge |
| RESET button position X, Y, and height | 4.5 / 16.0 / 2.5  | measured from bottom left edge |
| Tallest component height | 0.5 | LED |
| Tallest component height on the back side | 1.0 | 5-led SMD IC |
| Any mounting holes? (Assume none: castellated) | none | none (castellated pads on the left, right and top edges; the USB edge is clear) |

## DFRobot Gravity BMP581 (SEN0665?)

| Item | Typical | Measured |
| --- | ---: | ---: |
| Board marking (confirm SEN0665) | BMP581 | BMP581 |
| PCB W × H × thickness | 32.3 x 27.0 x 1.6 | |
| Mounting hole diameter and centers | 3.1 | 3.2 - centers offset from each edge by 2.6 |
| Sensor package position X, Y (the vent hole on top) measured from bottom left corner | 19.0 | 13.0 |
| Connector type and edge (Gravity 4-pin PH2.0) and its height | 4-pin connector, left edge of the board (centered at the horizontal mid-line, flush with left edge) | 7.5 x 12 x 5.7 width x height x depth |

## BMP280 breakout

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | ~11.5 × 15.0 × 1.0 | 12.2 x 15.6 x 1.6 |
| Mounting hole(s) diameter and centers | 3.2 | 2.4 off edge - two holes opposite of the header vias |
| Sensor package position X, Y | 8.0 | 8.0 |
| Header edge and pin count | 6 | left edge |

## 5 V passive piezo module

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | 32.0 x 13.2 x 1.6 | |
| Mounting hole(s) diameter and centers | 4.5 | mid-board, x=15.4 and y = 6.7 |
| Transducer diameter, height, and center X, Y | ~12 / ~9.5 | 11.8 / 8.4 |
| Sound opening on top of the transducer? | yes | |
| Header edge, pin count, height | no header - three vias, right edge | |

## Hardware on hand

| Item | Measured |
| --- | ---: |
| M3 heat-set insert: OD, length, and the recommended hole diameter | 4.6 x 5.7 x 4.0 |
| M2 heat-set insert: OD, length, and the recommended hole diameter | 3.2 x 6 x 3.0 |
| M3 screws available (lengths, head type) | wide variety |
| M2 screws available (lengths, head type) | wide variety |
| USB-C cable plug body: width, thickness, overmold length (for the bottom cutout) | not needed: the receptacle face is flush with the outer surface, so any plug seats against the case |
| Silicone wire gauge (AWG) and outer diameter | 26 AWG, 1.4 mm OD |

## Fit-test coupon results (2026-12)

| Feature | Variants printed | Best fit | Used in `cad/params.json` |
| --- | --- | --- | --- |
| Encoder body pocket, clearance per side | 0.1 / 0.2 / 0.3 | 0.1 (one dimple) | `encoder.pocketClearance` 0.1 |
| M3 heat-set insert hole | 3.9 / 4.0 / 4.1 | 4.0 (two dimples) | `inserts.m3.hole` 4.0 |
| M2 heat-set insert hole | 2.9 / 3.0 / 3.1 | 3.0 (two dimples) | `inserts.m2.hole` 3.0 |
