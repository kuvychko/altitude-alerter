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
| PCB width × height | 86.0 × 50.0 | |
| PCB thickness | 1.6 | |
| Mounting hole diameter | 3.0–3.2 | |
| Hole centers (4×), X, Y | ~3, ~3 / 83, 3 / 3, 47 / 83, 47 | |
| Glass outline W × H | ~69 × 50 | |
| Glass outline offset from PCB lower-left, X, Y | | |
| Glass top surface height above PCB bottom | ~5.5 | |
| Active area W × H (lit pixels) | 57.6 × 43.2 | |
| Active area offset from PCB lower-left, X, Y | | |
| Flex ribbon side (which edge) and its bulge beyond the glass | | |
| Pin header: edge, pin count, pitch, height above PCB | 14 pin, 2.54 | |
| Tallest component on the back side, height below PCB | | |
| SD card slot present? Its edge and overhang | | |
| Will you solder wires straight to the header holes, or keep the pins? | | |

## Bourns PEC11R-4220F-S0024 encoder (×2)

Decoded part number: 4 = PC pins horizontal, **rear facing** (pins point straight back along the shaft axis); 2 = 24 detents; 20 = 20 mm shaft; F = metal flatted shaft; S = push switch; 0024 = 24 pulses/rev.

Values from the Bourns datasheet (rev. 04/26), drawing "PEC11R-4xxxF-Sxxxx". Tolerance is ±0.3 below 10 mm and ±0.5 from 10 mm up. Datasheet: <https://www.bourns.com/docs/Product-Datasheets/PEC11R.pdf>.

| Item | Datasheet | Measured |
| --- | ---: | ---: |
| Body W × H (front view, looking at the shaft) | 12.5 × 13.4 | |
| Body depth behind the mounting surface | 6.5 | |
| Terminals: length beyond the body back | 3.7 | |
| A / C / B pins: 3 at 5.0 pitch, offset below the shaft axis | 7.5 | |
| Switch pins 1 / 2: 2 at 5.0 pitch, offset above the shaft axis | 7.0 | |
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
| Outer diameter (largest, including any skirt) | |
| Overall height | |
| Bore depth (how far the shaft goes in) | |
| Retention: set screw or push-on (D-bore) | |
| Underside: flat, or recessed so it can clear the nut? Recess diameter and depth | |
| Gap you like between the knob underside and the panel | |

## Waveshare RP2040-Zero

Orientation: component side up, USB-C at the bottom.

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | 18.0 × 23.5 × 1.0 | |
| USB-C receptacle width, height above PCB bottom, overhang past the edge | ~9.0 / ~3.3 / | |
| USB-C center offset from the left edge | 9.0 | |
| BOOT button position X, Y, and height | | |
| RESET button position X, Y, and height | | |
| Tallest component height | | |
| Any mounting holes? (Assume none: castellated) | none | |

## DFRobot Gravity BMP581 (SEN0665?)

| Item | Typical | Measured |
| --- | ---: | ---: |
| Board marking (confirm SEN0665) | | |
| PCB W × H × thickness | | |
| Mounting hole diameter and centers | 3.1 | |
| Sensor package position X, Y (the vent hole on top) | | |
| Connector type and edge (Gravity 4-pin PH2.0?) and its height | | |

## BMP280 breakout

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | ~11.5 × 15.0 × 1.0 | |
| Mounting hole(s) diameter and centers | | |
| Sensor package position X, Y | | |
| Header edge and pin count | 6 | |

## 5 V passive piezo module

| Item | Typical | Measured |
| --- | ---: | ---: |
| PCB W × H × thickness | | |
| Mounting hole(s) diameter and centers | | |
| Transducer diameter, height, and center X, Y | ~12 / ~9.5 | |
| Sound opening on top of the transducer? | | |
| Header edge, pin count, height | | |

## Hardware on hand

| Item | Measured |
| --- | ---: |
| M3 heat-set insert: OD, length, and the recommended hole diameter | |
| M2 heat-set insert: OD, length, and the recommended hole diameter | |
| M3 screws available (lengths, head type) | |
| M2 screws available (lengths, head type) | |
| USB-C cable plug body: width, thickness, overmold length (for the bottom cutout) | |
| Silicone wire gauge (AWG) and outer diameter | |
