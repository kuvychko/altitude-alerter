# Wiring guide

> Experimental bench and simulator prototype. No connection to aircraft systems and no flight validation or approval. Not for flight use.

Use this with the [schematic (PDF)](../wiring/schematic.pdf) or the KiCad project in [`wiring/`](../wiring/). The picture shows what goes on each pad; the schematic shows how everything connects.

![Pads and wires](../wiring/pads.svg)

## Colors

| Insulation | Meaning |
| --- | --- |
| Red | 3.3 V |
| White | **5 V**. One wire only, W22 to the TFT. Never to a sensor or GPIO |
| Black | GND |
| Blue, yellow, green | Signals. I²C is always green SDA, blue SCL |

Signal colors repeat, so label both ends of every TFT wire with its wire number (W12 to W18).

The BMP581's Gravity cable uses the same colors: red VCC, black GND, blue SCL, green SDA ([DFRobot](https://www.dfrobot.com/product-1581.html)).

## Before soldering: bench tests

You need a multimeter, clip leads, a 1 kΩ and a 4.7 kΩ resistor, and the bare RP2040-Zero on USB as a 3.3 V and 5 V source. Disconnect USB before moving any lead, and don't let clips touch neighboring pads.

First, compare the names printed on every board with the picture. If a name or order differs, trust the board and stop to update `wires.csv`.

### Test 1: piezo (decides W11 and W31)

1. Connect VCC to 3V3 and GND to GND. Leave I/O open and measure it. It must not exceed 3.3 V.
2. Measure supply current with I/O connected through 1 kΩ to 3V3, then through 1 kΩ to GND. The level with almost no current is the **idle level**. Write it down for the firmware.
3. If idle is **high**, solder 4.7 kΩ between I/O and VCC on the module. This keeps it off while the RP2040 starts, when GP7 is not yet driven.
4. Loudness needs a tone, so it waits for firmware. If 3.3 V proves too quiet, don't just move VCC to 5 V: a PNP driver would stay on and could push more than 3.3 V into GP7. See the [spec](altitude-alerter.md#sound-and-fault-behavior) for the conditions.

### Test 2: TFT (decides W15, W18 and W22)

1. Find the 3.3 V bypass jumper on the back, usually marked **J1**, beside the regulator. For 5 V supply it must be **open**. If it is bridged, open it or stop: 5 V would go straight to the display.
2. Connect VCC to 5V and GND to GND. Measure the regulator output: about 3.3 V.
3. Measure MISO to GND. It must not exceed 3.3 V. If it does, leave W15 out; the display works without it.
4. Put the meter in mA mode between 3V3 and LED. The backlight should light.
   - **8 mA or less** (about 3 mA is typical): the module has its own transistor. Wire W18 as listed.
   - **More than 8 mA:** GP15 cannot drive it. Run W18 from splice 3V3 to LED in red instead, leave GP15 empty, and change the spec and `wires.csv`.

The reference design has the transistor ([LCDwiki schematic](https://www.lcdwiki.com/res/MSP2807/MSP2807-2.8-SPI.pdf)), but your board is a different brand, so measure it.

### Test 3: sensors

1. Set the BMP581 switches to **I2C** and address **0x47** (both are the defaults).
2. Power each board from **3V3**. SDA and SCL should each read about 3.3 V.
3. Never power the BMP581 from 5 V. Its I²C pull-ups follow its supply, so SDA and SCL would rise to 5 V ([DFRobot schematic](https://dfimg.dfrobot.com/wiki/23429/SEN0665_bmp581-sensor_schematics_V1.0.pdf)).

## Solder order

Cut each wire after measuring its route in the open case. The sensor boards sit on the lid, so their wires need enough slack to lay the lid beside the case. Slide heat-shrink on before soldering.

1. **Pigtails and splices (step 1).** Solder W01 and W03 to the RP2040 and add the W02 link. Leave the free ends open for now.
2. **Jumpers (step 2).** Fit J01 to J04. On each encoder, join C to switch pin 2. Solder encoder pins quickly; Bourns does not recommend hand soldering because heat can damage the body.
3. **RP2040, GP0 to GP7 edge (step 3).** W04 to W11. For W04 and W05, cut the far plug off the Gravity cable and use its wires. Keep the PH2.0 plug that fits the sensor.
4. **RP2040, GP9 to GP13 edge (step 4).** W12 to W16.
5. **RP2040, power edge (step 5).** W17 to W22. Leave the TFT end of W22 (white) unsoldered and insulated until first power-up.
6. **Supply wires and splices (step 6).** W23 to W31. Twist, solder and heat-shrink the ground splices:
   - GND-1: W01, W02, W23, W24
   - GND-2: W02, W25, W26, W27, W28

   Solder W29, W30 and W31 at the modules, but **leave the 3V3 splice open** (W03, W29, W30, W31) and keep the bare ends apart. It is closed during first power-up.

Tick each wire off here. If a bench test ruled a wire out, skip it and note why.

<!-- wire-table:begin (generated) -->
| Done | Wire | Step | From | To | Color | Note |
| :---: | --- | :---: | --- | --- | --- | --- |
| ☐ | W01 | 1 | RP2040 GND | splice GND-1 | black | Pigtail: the only wire on the RP2040 GND pad |
| ☐ | W02 | 1 | splice GND-1 | splice GND-2 | black | Link between the two ground splices |
| ☐ | W03 | 1 | RP2040 3V3 | splice 3V3 | red | Pigtail: the only wire on the RP2040 3V3 pad |
| ☐ | J01 | 2 | Left encoder C | Left encoder pin 2 | black | Jumper at the encoder |
| ☐ | J02 | 2 | Right encoder C | Right encoder pin 2 | black | Jumper at the encoder |
| ☐ | J03 | 2 | BMP280 VCC | BMP280 CSB | red | Jumper at the board: selects I2C mode |
| ☐ | J04 | 2 | BMP280 GND | BMP280 SDO | black | Jumper at the board: selects address 0x76 |
| ☐ | W04 | 3 | RP2040 GP0 | BMP581 D/T | green | Gravity cable wire |
| ☐ | W05 | 3 | RP2040 GP1 | BMP581 C/R | blue | Gravity cable wire |
| ☐ | W06 | 3 | RP2040 GP2 | BMP280 SDA | green |  |
| ☐ | W07 | 3 | RP2040 GP3 | BMP280 SCL | blue |  |
| ☐ | W08 | 3 | RP2040 GP4 | Right encoder A | yellow |  |
| ☐ | W09 | 3 | RP2040 GP5 | Right encoder B | green |  |
| ☐ | W10 | 3 | RP2040 GP6 | Right encoder pin 1 | blue |  |
| ☐ | W11 | 3 | RP2040 GP7 | Piezo I/O | yellow | Only after bench test 1 |
| ☐ | W12 | 4 | RP2040 GP9 | TFT DC | blue |  |
| ☐ | W13 | 4 | RP2040 GP10 | TFT SCK | yellow |  |
| ☐ | W14 | 4 | RP2040 GP11 | TFT MOSI | green |  |
| ☐ | W15 | 4 | RP2040 GP12 | TFT MISO | blue | Only after bench test 2 |
| ☐ | W16 | 4 | RP2040 GP13 | TFT CS | green |  |
| ☐ | W17 | 5 | RP2040 GP14 | TFT RESET | yellow |  |
| ☐ | W18 | 5 | RP2040 GP15 | TFT LED | green | Only after bench test 2 |
| ☐ | W19 | 5 | RP2040 GP26 | Left encoder A | yellow |  |
| ☐ | W20 | 5 | RP2040 GP27 | Left encoder B | green |  |
| ☐ | W21 | 5 | RP2040 GP28 | Left encoder pin 1 | blue |  |
| ☐ | W22 | 5 | RP2040 5V | TFT VCC | white | The only 5 V wire. Only after bench test 2 |
| ☐ | W23 | 6 | splice GND-1 | TFT GND | black |  |
| ☐ | W24 | 6 | splice GND-1 | Piezo GND | black |  |
| ☐ | W25 | 6 | splice GND-2 | BMP581 GND | black | Gravity cable wire |
| ☐ | W26 | 6 | splice GND-2 | BMP280 GND | black |  |
| ☐ | W27 | 6 | splice GND-2 | Left encoder C | black |  |
| ☐ | W28 | 6 | splice GND-2 | Right encoder C | black |  |
| ☐ | W29 | 6 | splice 3V3 | BMP581 VCC | red | Gravity cable wire. Never 5 V |
| ☐ | W30 | 6 | splice 3V3 | BMP280 VCC | red |  |
| ☐ | W31 | 6 | splice 3V3 | Piezo VCC | red | 3.3 V by default; see bench test 1 |
<!-- wire-table:end -->

GP8, GP29 and the five touch pins (T_CLK to T_IRQ) stay empty.

**Encoder view:** the picture shows the encoder from the **rear**, where you solder. Left and right are swapped from the Bourns drawing, which looks at the shaft. If a knob counts backwards, swap A and B in firmware, not in the wiring.

## Checks with power off

USB unplugged, BMP581 cable plugged in.

1. Check continuity of every wire in the table, end to end. W22 and the 3V3 splice are still open; check those wires on their own.
2. Check there is no short (no beep) between:
   - 5V and GND
   - 3V3 and GND
   - 5V and 3V3
3. Check there is no short between neighboring RP2040 pads.
4. Between C and pin 1 on each encoder: open normally, closed when the knob is pressed.

A brief beep that stops is a capacitor charging, not a short.

## First power-up

The loads go on one at a time. Unplug USB before each change, and insulate any bare end that is not connected yet.

1. RP2040 alone: 5V reads 4.75 to 5.25 V, 3V3 reads 3.2 to 3.4 V.
2. Clip W29 (BMP581) to W03, then add W30 (BMP280), then W31 (piezo). After each one, check that 3V3 is still 3.2 to 3.4 V and nothing gets warm.
3. Unplug. Solder and heat-shrink the 3V3 splice, and solder W22 to TFT VCC. Repeat the power-off short checks.
4. Plug in and check 5V and 3V3 once more.

A dark or blank screen and a silent piezo are normal without firmware. Unplug at once if anything gets hot or 3V3 sags.

## Changing the wiring

Edit `wiring/wires.csv` (and the pin plan in the [spec](altitude-alerter.md#pin-plan-waveshare-rp2040-zero) if a pin moves), then run:

```text
uv run tools/wiring.py build
uv run tools/wiring.py check
```

`check` compares the wire list with the spec, the KiCad netlist and this table. It cannot tell whether your boards match the drawings.

## Sources

- [Waveshare RP2040-Zero](https://www.waveshare.com/wiki/RP2040-Zero): pad order
- [LCDwiki 2.8" ILI9341 SPI module](http://www.lcdwiki.com/2.8inch_SPI_Module_ILI9341_SKU:MSP2807): TFT header order. Reference design, not your exact board
- [DFRobot SEN0665](https://wiki.dfrobot.com/sen0665/): BMP581 pads, supply and address
- [Bourns PEC11R](https://www.bourns.com/docs/Product-Datasheets/PEC11R.pdf): encoder terminals
- BMP280 and piezo pad order: not confirmed from a manufacturer. Check the labels on the boards
