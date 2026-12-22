# /// script
# requires-python = ">=3.11"
# ///
"""Wiring generator and checker. wiring/wires.csv is the source of truth.

  uv run tools/wiring.py build   write the KiCad project, PDF, pads.svg and the table in docs/wiring.md
  uv run tools/wiring.py check   verify wires.csv against the spec, the KiCad netlist and the guide

Set KICAD_CLI if kicad-cli is not on PATH or in the default Windows location.
"""
import argparse
import csv
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import uuid
import xml.etree.ElementTree as ET
from collections import defaultdict
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "wiring"
NAME = "altitude-alerter"
SPEC = ROOT / "docs" / "altitude-alerter.md"
GUIDE = ROOT / "docs" / "wiring.md"
BEGIN, END = "<!-- wire-table:begin (generated) -->", "<!-- wire-table:end -->"
DISCLAIMER = "EXPERIMENTAL BENCH PROTOTYPE - NOT FOR FLIGHT USE"
SUPPLY_COLORS = {"GND": "black", "3V3": "red", "5V": "white"}
SIGNAL_COLORS = {"blue", "yellow", "green"}

# Schematic colours. White insulation is drawn as dashed grey: white is invisible on paper.
KICAD_RGB = {"black": (0, 0, 0), "red": (215, 25, 25), "white": (140, 140, 140),
             "blue": (25, 90, 215), "yellow": (220, 170, 0), "green": (15, 145, 60)}
SVG_RGB = {"black": "#111", "red": "#d71919", "white": "#fff",
           "blue": "#195ad7", "yellow": "#f5c800", "green": "#0f913c"}

U = 2.54  # schematic grid unit, mm


class Part:
    """Schematic symbol. pins: (name, side, position along that side); all in absolute grid units."""

    def __init__(self, sym, value, box, pins, short):
        self.sym, self.value, self.box, self.pins, self.short = sym, value, box, pins, short

    def pin_end(self, name):
        x0, y0, x1, y1 = self.box
        for n, side, at in self.pins:
            if n == name:
                return {"L": (x0 - 2, at), "R": (x1 + 2, at), "T": (at, y0 - 2)}[side]
        raise SystemExit(f"unknown pad {self.short}.{name}")


def rows(names, side, start):
    return [(n, side, start + 2 * i) for i, n in enumerate(names)]


ENC_PINS = ["A", "C", "B", "1", "2"]
# RP2040-Zero as seen in the open case: component side up, USB-C down.
PARTS = {
    "U1": Part("RP2040-Zero", "Waveshare RP2040-Zero (component side, USB-C down)", (68, 38, 92, 60),
               rows([f"GP{i}" for i in range(8, -1, -1)], "L", 40.5)
               + rows(["GP14", "GP15", "GP26", "GP27", "GP28", "GP29", "3V3", "GND", "5V"], "R", 40.5)
               + rows([f"GP{i}" for i in range(9, 14)], "T", 76), "RP2040"),
    "BZ1": Part("Piezo_Module", "Passive piezo module", (12, 8, 26, 16),
                rows(["VCC", "I/O", "GND"], "R", 10), "Piezo"),
    "ENC2": Part("PEC11R", "RIGHT encoder PEC11R-4220F-S0024", (12, 30, 26, 42),
                 rows(ENC_PINS, "R", 32), "Right encoder"),
    "U3": Part("BMP280_Module", "BMP280 monitor", (12, 48, 26, 62),
               rows(["VCC", "GND", "SCL", "SDA", "CSB", "SDO"], "R", 50), "BMP280"),
    "U2": Part("Gravity_BMP581", "Gravity BMP581 primary (SEN0665)", (12, 68, 26, 78),
               rows(["D/T", "C/R", "GND", "VCC"], "R", 70), "BMP581"),
    "DS1": Part("ILI9341_TFT", "2.8in ILI9341 TFT, SPI", (130, 12, 146, 42),
                rows(["VCC", "GND", "CS", "RESET", "DC", "MOSI", "SCK", "LED", "MISO",
                      "T_CLK", "T_CS", "T_DIN", "T_DO", "T_IRQ"], "L", 14), "TFT"),
    "ENC1": Part("PEC11R_L", "LEFT encoder PEC11R-4220F-S0024", (130, 48, 146, 60),
                 rows(ENC_PINS, "L", 50), "Left encoder"),
}
SPLICES = {"S1": "GND-1", "S2": "GND-2", "S3": "3V3"}
BAR_X = {"S1": 100, "S2": 42, "S3": 38}  # each splice is a vertical bar in the schematic

# Routing hints: the vertical lane(s) a wire uses. Endpoints always come from wires.csv.
LANE = {"W04": 62, "W05": 64, "W06": 54, "W07": 56, "W08": 58, "W09": 60, "W10": 62, "W11": 64,
        "W17": 106, "W18": 108, "W19": 112, "W20": 110, "W21": 108, "W22": 104,
        "J01": 126, "J02": 31, "J03": 31, "J04": 33}
UNDER = {"W03": (97, 86), "W27": (106, 90)}  # (lane x, y) for wires passing under the RP2040
LINK_Y = 88


def load(path):
    with open(path, newline="", encoding="utf-8") as f:
        return list(csv.DictReader(f))


def split_pad(p):
    ref, _, pad = p.partition(".")
    return ref, pad


def pad_text(p):
    if p in SPLICES:
        return f"splice {SPLICES[p]}"
    ref, pad = split_pad(p)
    return f"{PARTS[ref].short} {'pin ' if pad.isdigit() else ''}{pad}"


def nets_of(wires):
    """Group pads that the wires join, splices included (union-find). Returns the pad groups."""
    parent = {}

    def find(a):
        parent.setdefault(a, a)
        while parent[a] != a:
            a = parent[a]
        return a
    for w in wires:
        parent[find(w["from"])] = find(w["to"])
    groups = defaultdict(set)
    for p in list(parent):
        groups[find(p)].add(p)
    return list(groups.values())


# ---------------------------------------------------------------- KiCad

def uid(*key):
    return str(uuid.uuid5(uuid.NAMESPACE_URL, "altitude-alerter/" + "/".join(map(str, key))))


def q(s):
    return '"' + str(s).replace("\\", "\\\\").replace('"', '\\"') + '"'


def mm(v):
    return f"{v * U:.4f}".rstrip("0").rstrip(".")


def font(size=1.27, extra="", hide=False):
    return f"(effects (font (size {size} {size})){extra}{' (hide yes)' if hide else ''})"


def symbol_def(part, prefix, ref):
    x0, y0, x1, y1 = part.box
    letters = re.match(r"[A-Z]+", ref)[0]
    name = part.sym
    s = [f'(symbol {q(prefix + name)} (pin_names (offset 1.016)) (exclude_from_sim no) (in_bom yes) (on_board no)',
         f'(property "Reference" {q(letters)} (at 0 0 0) {font()})',
         f'(property "Value" {q(name)} (at 0 0 0) {font()})',
         f'(property "Footprint" "" (at 0 0 0) {font(hide=True)})',
         f'(property "Datasheet" "" (at 0 0 0) {font(hide=True)})',
         f'(symbol {q(name + "_0_1")} (rectangle (start 0 0) (end {mm(x1 - x0)} {mm(y0 - y1)}) '
         '(stroke (width 0.254) (type default)) (fill (type background))))',
         f'(symbol {q(name + "_1_1")}']
    for i, (pin, side, _) in enumerate(part.pins, 1):
        px, py = part.pin_end(pin)
        rot = {"L": 0, "R": 180, "T": 270}[side]
        s.append(f'(pin passive line (at {mm(px - x0)} {mm(y0 - py)} {rot}) (length {mm(2)}) '
                 f'(name {q(pin)} {font()}) (number {q(i)} {font(1.0)}))')
    return "\n".join(s) + "))"


def route(w):
    """Polyline for a wire in grid units, from wires.csv endpoints plus lane hints."""
    wid, a, b = w["id"], w["from"], w["to"]
    if a in SPLICES and b in SPLICES:
        return [(BAR_X[a], LINK_Y), (BAR_X[b], LINK_Y)]
    if a in SPLICES or b in SPLICES:
        s, p = (a, b) if a in SPLICES else (b, a)
        ref, pad = split_pad(p)
        x, y = PARTS[ref].pin_end(pad)
        if wid in UNDER:
            lx, ly = UNDER[wid]
            return [(x, y), (lx, y), (lx, ly), (BAR_X[s], ly)]
        return [(x, y), (BAR_X[s], y)]
    (ra, pa), (rb, pb) = split_pad(a), split_pad(b)
    p, r = PARTS[ra].pin_end(pa), PARTS[rb].pin_end(pb)
    if any(n == pa and side == "T" for n, side, _ in PARTS[ra].pins):
        return [p, (p[0], r[1]), r]
    if wid not in LANE:
        raise SystemExit(f"{wid}: no drawing lane for {a} to {b}; add one to LANE in tools/wiring.py")
    lx = LANE[wid]
    return [p, (lx, p[1]), (lx, r[1]), r]


def schematic(wires):
    root = uid("root")
    out = ['(kicad_sch (version 20250114) (generator "altitude_alerter_wiring") (generator_version "9.0")',
           f'(uuid {q(root)}) (paper "A3")',
           f'(title_block (title "Altitude Alerter - point-to-point wiring") (rev "1") '
           f'(comment 1 {q(DISCLAIMER)}) (comment 2 "Generated by tools/wiring.py from wiring/wires.csv: do not edit by hand"))',
           "(lib_symbols"]
    out += [symbol_def(p, NAME + ":", r) for r, p in PARTS.items()]
    out.append(")")

    def text(s, x, y, size=1.27, just="left bottom", key=""):
        s = s.replace("\n", "\\n")
        out.append(f'(text "{s}" (exclude_from_sim no) (at {mm(x)} {mm(y)} 0) '
                   f'{font(size, f" (justify {just})")} (uuid {q(uid("text", key or s))}))')

    def line(a, b, color, key):
        rgb = " ".join(map(str, KICAD_RGB[color]))
        style = "dash" if color == "white" else "solid"
        out.append(f'(wire (pts (xy {mm(a[0])} {mm(a[1])}) (xy {mm(b[0])} {mm(b[1])})) '
                   f'(stroke (width 0.5) (type {style}) (color {rgb} 1)) (uuid {q(uid("wire", *key))}))')

    def junction(x, y, color, size=1.2):
        rgb = " ".join(map(str, KICAD_RGB[color]))
        out.append(f'(junction (at {mm(x)} {mm(y)}) (diameter {size}) (color {rgb} 1) (uuid {q(uid("j", x, y))}))')

    bars, labelled, pad_use = defaultdict(set), set(), defaultdict(int)
    for w in wires:
        pts = route(w)
        for i, (a, b) in enumerate(zip(pts, pts[1:])):
            if a != b:
                line(a, b, w["color"], (w["id"], i))
        for s in {w["from"], w["to"]} & set(SPLICES):
            bars[s].add(next(y for x, y in pts if x == BAR_X[s]))
        for p in (w["from"], w["to"]):
            pad_use[p] += 1
        if w["id"].startswith("J"):  # jumpers tap the horizontal run of the supply wire
            junction(*pts[1], w["color"])
            text(w["id"], pts[1][0] + 0.2, pts[1][1] - 0.2 if w["id"] != "J04" else pts[1][1] + 1.0, 1.0, key=w["id"])
            continue
        # Wire number and net label sit on the module-side horizontal run.
        if w["id"] == "W02":
            text("W02 link", 70, LINK_Y - 0.2, key="W02")
        elif w["id"] in ("W01", "W03"):
            text(w["id"], pts[0][0] + 0.2, pts[0][1] - 0.2, 1.0, key=w["id"])
        else:
            end = w["to"]
            x, y = PARTS[split_pad(end)[0]].pin_end(split_pad(end)[1])
            left = x < 60
            text(w["id"], 34.3 if left else 122.6, y - 0.2, 1.0, key=w["id"])
            if w["net"] not in SUPPLY_COLORS:
                lx = 43.5 if left else 113.5
                out.append(f'(label {q(w["net"])} (at {mm(lx)} {mm(y)} 0) {font(1.27, " (justify left bottom)")} '
                           f'(uuid {q(uid("label", w["net"]))}))')
                labelled.add(w["net"])
        if w["net"] == "5V":
            out.append(f'(label "5V" (at {mm(113.5)} {mm(pts[-1][1])} 0) {font(1.27, " (justify left bottom)")} (uuid {q(uid("label", "5V"))}))')
    for s, ys in bars.items():
        color = "red" if s == "S3" else "black"
        ys = sorted(ys)
        for a, b in zip(ys, ys[1:]):
            line((BAR_X[s], a), (BAR_X[s], b), color, (s, a))
        for y in ys:
            junction(BAR_X[s], y, color, 1.6)
        text(f"SPLICE {SPLICES[s]}", BAR_X[s] + 0.4, {"S1": 13.2, "S2": 30.9, "S3": 9.2}[s], 1.5, key=s)
    for s, net in (("S2", "GND"), ("S3", "3V3")):
        y = max(bars[s])
        out.append(f'(label {q(net)} (at {mm(BAR_X[s] + 2)} {mm(y)} 0) {font(1.27, " (justify left bottom)")} (uuid {q(uid("label", net))}))')

    for ref, part in PARTS.items():
        x0, y0, x1, y1 = part.box
        for i, (pin, _, _) in enumerate(part.pins, 1):
            if not pad_use[f"{ref}.{pin}"]:
                x, y = part.pin_end(pin)
                out.append(f'(no_connect (at {mm(x)} {mm(y)}) (uuid {q(uid("nc", ref, pin))}))')
        # U1's top edge carries wires, so its name goes underneath.
        ty = (y1 + 1.2, y1 + 2.4) if ref == "U1" else (y0 - 1.6, y0 - 0.5)
        pins = " ".join(f'(pin {q(i)} (uuid {q(uid("pin", ref, i))}))' for i in range(1, len(part.pins) + 1))
        just = " (justify left)"
        out.append(f'(symbol (lib_id {q(NAME + ":" + part.sym)}) (at {mm(x0)} {mm(y0)} 0) (unit 1) (exclude_from_sim no) '
                   f'(in_bom yes) (on_board no) (dnp no) (uuid {q(uid("sym", ref))}) '
                   f'(property "Reference" {q(ref)} (at {mm(x0)} {mm(ty[0])} 0) {font(1.5, just)}) '
                   f'(property "Value" {q(part.value)} (at {mm(x0)} {mm(ty[1])} 0) {font(1.27, just)}) '
                   f'(property "Footprint" "" (at {mm(x0)} {mm(y0)} 0) {font(hide=True)}) '
                   f'(property "Datasheet" "" (at {mm(x0)} {mm(y0)} 0) {font(hide=True)}) {pins} '
                   f'(instances (project {q(NAME)} (path {q("/" + root)} (reference {q(ref)}) (unit 1)))))')
    text(DISCLAIMER, 12, 95, 2.5, key="disclaimer")
    text("Wire colors are the real 26 AWG insulation colors. Dashed grey = WHITE insulation (5 V).\n"
         "Red = 3.3 V   White = 5 V   Black = GND   Blue / yellow / green = signals\n"
         "Large dots on a vertical bar = one soldered splice. Crossing lines without a dot are not connected.\n"
         "W11, W15, W18, W22 and W31 depend on the bench tests in docs/wiring.md.", 12, 102, 1.6, key="notes")
    out.append('(sheet_instances (path "/" (page "1"))) (embedded_fonts no))')
    return "\n".join(out) + "\n"


def kicad_cli(*args):
    exe = os.environ.get("KICAD_CLI") or shutil.which("kicad-cli")
    if not exe:
        found = sorted(Path("C:/Program Files/KiCad").glob("*/bin/kicad-cli.exe"),
                       key=lambda p: [int(n) for n in re.findall(r"\d+", p.parts[-3])])
        exe = found[-1] if found else None
    if not exe:
        raise SystemExit("kicad-cli not found: set KICAD_CLI")
    r = subprocess.run([str(exe), *map(str, args)], capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode:
        raise SystemExit(f"kicad-cli {' '.join(map(str, args))} failed:\n{r.stdout}{r.stderr}")
    return r.stdout


# ---------------------------------------------------------------- pad picture

def pads_svg(wires):
    """Boards with pads in true order. Every wire is a coloured stub tagged with its far end."""
    use = defaultdict(list)
    for w in wires:
        use[w["from"]].append((w, w["to"]))
        use[w["to"]].append((w, w["from"]))
    out = []

    def text(x, y, s, size=13, anchor="start", weight="normal", rot=0, fill="#111"):
        r = f' transform="rotate({rot} {x} {y})"' if rot else ""
        out.append(f'<text x="{x}" y="{y}" font-size="{size}" text-anchor="{anchor}" font-weight="{weight}" fill="{fill}"{r}>{escape(s)}</text>')

    def wire(pts, color):
        p = " ".join(f"{x},{y}" for x, y in pts)
        out.append(f'<polyline points="{p}" fill="none" stroke="#444" stroke-width="8"/>'
                   f'<polyline points="{p}" fill="none" stroke="{SVG_RGB[color]}" stroke-width="5.5"/>')

    def board(x, y, w, h, title, sub, fill="#e3ecf5", ty=None):
        out.append(f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="6" fill="{fill}" stroke="#345" stroke-width="2"/>')
        ty = y - 30 if ty is None else ty
        text(x, ty, title, 17, weight="bold")
        text(x, ty + 18, sub, 12, fill="#444")

    def pad(ref, name, x, y, d, label_at, stub=46):
        """d: direction of the stub (L, R, T, B). label_at: (dx, dy, anchor) of the pad name."""
        out.append(f'<circle cx="{x}" cy="{y}" r="7" fill="#d9b44a" stroke="#333"/>')
        text(x + label_at[0], y + label_at[1], name, 12, label_at[2], "bold")
        ws = use[f"{ref}.{name}"]
        dx, dy = {"L": (-1, 0), "R": (1, 0), "T": (0, -1), "B": (0, 1)}[d]
        main = [(w, o) for w, o in ws if not w["id"].startswith("J")]
        jump = [f'{w["id"]} jumper to {split_pad(o)[1]}' for w, o in ws if w["id"].startswith("J")]
        if main:
            wire([(x, y), (x + dx * stub, y + dy * stub)], main[0][0]["color"])
        tag = "; ".join([f'{w["id"]} {w["color"]} to {pad_text(o)}' for w, o in main] + jump) or "not connected"
        color = "#111" if ws else "#888"
        if d in "LR":
            text(x + dx * (stub + 8 if main else 14), y + 4, tag, 13, "start" if d == "R" else "end", fill=color)
        else:
            text(x + 4, y + dy * (stub + 8 if main else 14), tag, 13, "start" if d == "T" else "end", rot=-90, fill=color)

    text(30, 38, "Altitude Alerter: pads and wires", 24, weight="bold")
    text(30, 62, DISCLAIMER, 15, weight="bold", fill="#b00")
    text(30, 84, "Match the printed pad NAME on your board, not only its position. "
         "Boards are not to the same scale. Generated from wiring/wires.csv.", 13)

    # RP2040, component side, USB down: the view with the lid off.
    x, y, p = 560, 370, 36
    board(x, y, 280, 370, "", "")
    out.append(f'<rect x="{x + 75}" y="{y + 290}" width="130" height="92" rx="8" fill="#bbb" stroke="#333"/>')
    text(x + 140, y + 340, "USB-C", 14, "middle", "bold")
    text(x + 140, y + 150, "RP2040-Zero (U1)", 17, "middle", "bold")
    text(x + 140, y + 172, "component side up, USB down", 12, "middle")
    text(x + 140, y + 190, "= view with the lid off", 12, "middle")
    for i in range(9):
        pad("U1", f"GP{8 - i}", x + 10, y + 40 + i * p, "L", (14, 4, "start"))
    for i, n in enumerate(["GP14", "GP15", "GP26", "GP27", "GP28", "GP29", "3V3", "GND", "5V"]):
        pad("U1", n, x + 270, y + 40 + i * p, "R", (-14, 4, "end"))
    for i in range(5):
        pad("U1", f"GP{9 + i}", x + 68 + i * p, y + 10, "T", (0, 24, "middle"))

    def column(ref, names, x, y, w, title, sub, d="R", pitch=30):
        board(x, y, w, pitch * len(names) + 10, title, sub)
        for i, n in enumerate(names):
            px = x + w - 12 if d == "R" else x + 12
            pad(ref, n, px, y + 20 + i * pitch, d, (-14, 4, "end") if d == "R" else (14, 4, "start"))

    column("DS1", [n for n, _, _ in PARTS["DS1"].pins], 1230, 150, 110, "TFT header (DS1)", "14 pins; find VCC on the silkscreen")

    def encoder(ref, x, y, title):
        board(x, y, 175, 188, title, "REAR view (solder side), switch pins up", ty=y - 72)
        text(x + 115, y + 110, "rear", 12, "middle", fill="#666")
        # Jumper from C to 2, drawn first so the pads sit on top.
        wire([(x + 87, y + 176), (x + 87, y + 140), (x + 28, y + 140), (x + 28, y + 12), (x + 52, y + 12)], "black")
        jumper = next(w["id"] for w, _ in use[f"{ref}.2"])
        text(x + 38, y + 80, f"{jumper} black", 12)
        out.append(f'<circle cx="{x + 52}" cy="{y + 12}" r="7" fill="#d9b44a" stroke="#333"/>')
        text(x + 52, y + 36, "2", 12, "middle", "bold")
        pad(ref, "1", x + 122, y + 12, "R", (0, 24, "middle"))
        pad(ref, "B", x + 52, y + 176, "L", (0, -14, "middle"))
        pad(ref, "A", x + 122, y + 176, "R", (0, -14, "middle"))
        # C goes straight down, with a horizontal tag.
        cx, cy = x + 87, y + 176
        out.append(f'<circle cx="{cx}" cy="{cy}" r="7" fill="#d9b44a" stroke="#333"/>')
        text(cx + 14, cy - 14, "C", 12, "middle", "bold")
        w, o = next((w, o) for w, o in use[f"{ref}.C"] if w["id"].startswith("W"))
        wire([(cx, cy), (cx, cy + 42)], w["color"])
        text(cx, cy + 60, f'{w["id"]} {w["color"]} to {pad_text(o)}; jumper to 2', 13, "middle")

    encoder("ENC2", 240, 890, "RIGHT encoder (ENC2)")
    encoder("ENC1", 830, 890, "LEFT encoder (ENC1)")
    column("BZ1", ["VCC", "I/O", "GND"], 40, 180, 110, "Piezo (BZ1)", "order may differ: check labels")
    column("U3", ["VCC", "GND", "SCL", "SDA", "CSB", "SDO"], 40, 370, 110, "BMP280 (U3)", "check labels")
    column("U2", ["D/T", "C/R", "GND", "VCC"], 40, 640, 110, "BMP581 (U2)", "Gravity cable; check labels")

    for i, s in enumerate(SPLICES):
        sy = 660 + i * 190
        text(1230, sy - 12, f"Splice {SPLICES[s]} ({s})", 17, weight="bold")
        n = len(use[s])
        color = SVG_RGB[use[s][0][0]["color"]]
        out.append(f'<rect x="1230" y="{sy}" width="26" height="{n * 28}" rx="10" fill="{color}" stroke="#444"/>')
        for k, (w, o) in enumerate(use[s]):
            wire([(1256, sy + 14 + 28 * k), (1300, sy + 14 + 28 * k)], w["color"])
            text(1308, sy + 18 + 28 * k, f'{w["id"]} to {pad_text(o)}', 13)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1640 1200" font-family="Arial, Helvetica, sans-serif">\n'
            '<rect width="1640" height="1200" fill="#fff"/>\n' + "\n".join(out) + "\n</svg>\n")


# ---------------------------------------------------------------- guide table, build, check

def table(wires):
    lines = ["| Done | Wire | Step | From | To | Color | Note |", "| :---: | --- | :---: | --- | --- | --- | --- |"]
    for w in wires:
        lines.append(f'| ☐ | {w["id"]} | {w["step"]} | {pad_text(w["from"])} | {pad_text(w["to"])} | {w["color"]} | {w["note"]} |')
    return "\n".join(lines)


def with_table(doc, wires):
    if BEGIN not in doc or END not in doc:
        raise SystemExit(f"{GUIDE}: wire-table markers missing")
    return doc.split(BEGIN)[0] + BEGIN + "\n" + table(wires) + "\n" + END + doc.split(END)[1]


def write(path, s):
    path.write_text(s, encoding="utf-8", newline="\n")
    print("wrote", path.relative_to(ROOT))


def build(wires):
    problems = rules(wires)
    if problems:
        fail(problems)
    write(OUT / f"{NAME}.kicad_sch", schematic(wires))
    write(OUT / f"{NAME}.kicad_sym", '(kicad_symbol_lib (version 20241209) (generator "altitude_alerter_wiring") (generator_version "9.0")\n'
          + "\n".join(symbol_def(p, "", r) for r, p in PARTS.items()) + ")\n")
    write(OUT / "sym-lib-table", f'(sym_lib_table\n  (version 7)\n  (lib (name "{NAME}")(type "KiCad")(uri "${{KIPRJMOD}}/{NAME}.kicad_sym")(options "")(descr ""))\n)\n')
    if not (OUT / f"{NAME}.kicad_pro").exists():
        write(OUT / f"{NAME}.kicad_pro", json.dumps({"meta": {"filename": f"{NAME}.kicad_pro", "version": 3}}, indent=2) + "\n")
    write(OUT / "pads.svg", pads_svg(wires))
    write(GUIDE, with_table(GUIDE.read_text(encoding="utf-8"), wires))
    kicad_cli("sch", "export", "pdf", "-o", OUT / "schematic.pdf", OUT / f"{NAME}.kicad_sch")
    print("wrote", Path("wiring/schematic.pdf"))


def spec_pins():
    """GPIO per function, parsed from the spec's pin plan: {'GP0': 'U2.D/T', ...}."""
    text = SPEC.read_text(encoding="utf-8")
    sec = text.split("### Pin plan")[1].split("\n## ")[0]
    cells = {}
    for line in sec.splitlines():
        c = [x.strip() for x in line.strip().strip("|").split("|")]
        if len(c) >= 2:
            cells[c[0]] = re.sub(r"\([^)]*\)", "", c[1])
    want = {"BMP581, I²C0": {"SDA": "U2.D/T", "SCL": "U2.C/R"}, "BMP280, I²C1": {"SDA": "U3.SDA", "SCL": "U3.SCL"},
            "Right encoder": {"A": "ENC2.A", "B": "ENC2.B", "switch": "ENC2.1"},
            "Left encoder": {"A": "ENC1.A", "B": "ENC1.B", "switch": "ENC1.1"},
            "TFT, SPI1": {k: f"DS1.{k}" for k in ("SCK", "MOSI", "MISO", "CS", "DC")},
            "TFT control": {"RESET": "DS1.RESET", "LED": "DS1.LED"}}
    pins = {re.search(r"GP\d+", cells["Piezo PWM"])[0]: "BZ1.I/O"}
    for row, funcs in want.items():
        found = {f: g for g, f in re.findall(r"(GP\d+) (\w+)", cells[row])}
        for f, target in funcs.items():
            if f in found:  # a function dropped from the spec must be dropped from wires.csv too
                pins[found[f]] = target
    return pins


def rules(wires):
    """Checks on wires.csv alone and against the spec."""
    bad = []
    ids = [w["id"] for w in wires]
    bad += [f"duplicate wire id {i}" for i in sorted({i for i in ids if ids.count(i) > 1})]
    for w in wires:
        for p in (w["from"], w["to"]):
            ref, pad = split_pad(p)
            if p not in SPLICES and (ref not in PARTS or pad not in [n for n, _, _ in PARTS[ref].pins]):
                bad.append(f'{w["id"]}: unknown pad {p}')
        want = SUPPLY_COLORS.get(w["net"])
        if want and w["color"] != want:
            bad.append(f'{w["id"]}: {w["net"]} must be {want}, not {w["color"]}')
        if not want and w["color"] not in SIGNAL_COLORS:
            bad.append(f'{w["id"]}: signal {w["net"]} must not be {w["color"]}')
    used = defaultdict(list)
    for w in wires:
        for p in (w["from"], w["to"]):
            if p.startswith("U1."):
                used[p].append(w["id"])
    bad += [f"{p} has more than one wire: {', '.join(v)}" for p, v in used.items() if len(v) > 1]
    names = defaultdict(set)
    for g in nets_of(wires):
        if "U1.5V" in g and g != {"U1.5V", "DS1.VCC"}:
            bad.append(f"5 V may only go to DS1.VCC, but reaches {sorted(g - {'U1.5V', 'DS1.VCC'})}")
        net = {w["net"] for w in wires if w["from"] in g}
        if len(net) != 1:
            bad.append(f"pads joined but named as different nets: {sorted(net)}")
        for n in net:
            names[n].add(frozenset(g))
    bad += [f"net {n} is in {len(g)} unconnected pieces" for n, g in names.items() if len(g) > 1]
    got = {}
    for w in wires:
        for a, b in ((w["from"], w["to"]), (w["to"], w["from"])):
            if re.match(r"U1\.GP\d+$", a):
                got[a[3:]] = b
    want = spec_pins()
    for g in sorted(set(got) | set(want), key=lambda s: int(s[2:])):
        if got.get(g) != want.get(g):
            bad.append(f"{g}: wires.csv has {got.get(g)}, spec pin plan has {want.get(g)}")
    color = {p: w["color"] for w in wires for p in (w["from"], w["to"]) if w["net"] not in SUPPLY_COLORS}
    for ref in ("U1", "DS1"):
        pins = [(n, side) for n, side, _ in PARTS[ref].pins]
        for (a, sa), (b, sb) in zip(pins, pins[1:]):
            ca, cb = color.get(f"{ref}.{a}"), color.get(f"{ref}.{b}")
            if sa == sb and ca and ca == cb:
                bad.append(f"{ref}: neighbours {a} and {b} are both {ca}")
    return bad


def fail(problems):
    for p in problems:
        print("FAIL", p)
    sys.exit(1)


def check(wires):
    bad = rules(wires)
    for p in bad:
        print("FAIL", p)  # before drawing, which may not be possible for a bad wire list
    broken, bad = bool(bad), []
    sch = OUT / f"{NAME}.kicad_sch"
    with tempfile.TemporaryDirectory() as tmp:
        net, erc = Path(tmp) / "n.xml", Path(tmp) / "erc.json"
        kicad_cli("sch", "export", "netlist", "--format", "kicadxml", "-o", net, sch)
        kicad_cli("sch", "erc", "--format", "json", "--severity-all", "-o", erc, sch)
        tree = ET.parse(net)
        report = json.loads(erc.read_text(encoding="utf-8"))
    pin_name = {(r, str(i)): f"{r}.{n}" for r, p in PARTS.items() for i, (n, _, _) in enumerate(p.pins, 1)}
    actual = {}
    for n in tree.iter("net"):
        pads = frozenset(pin_name[(x.get("ref"), x.get("pin"))] for x in n.iter("node"))
        if len(pads) > 1:
            actual[pads] = n.get("name").lstrip("/")
    expected = {}
    for g in nets_of(wires):
        expected[frozenset(p for p in g if p not in SPLICES)] = next(w["net"] for w in wires if w["from"] in g)
    for g in expected.keys() - actual.keys():
        bad.append(f"in wires.csv but not in the schematic: {expected[g]} = {sorted(g)}")
    for g in actual.keys() - expected.keys():
        bad.append(f"in the schematic but not in wires.csv: {actual[g]} = {sorted(g)}")
    for g in actual.keys() & expected.keys():
        if actual[g] != expected[g]:
            bad.append(f"net name differs: schematic {actual[g]}, wires.csv {expected[g]}")
    for sheet in report["sheets"]:
        for v in sheet["violations"]:
            bad.append(f'ERC {v["severity"]}: {v["description"]}')
    # Colours and the drawn pictures are not in the netlist, so compare the generated files too.
    for path, want in ((sch, schematic(wires)), (OUT / "pads.svg", pads_svg(wires))):
        if path.read_text(encoding="utf-8") != want:
            bad.append(f"{path.relative_to(ROOT)} is out of date or hand-edited: run build")
    doc = GUIDE.read_text(encoding="utf-8")
    if with_table(doc, wires) != doc:
        bad.append("docs/wiring.md table is out of date: run build")
    if bad or broken:
        fail(bad)
    print(f"OK: {len(wires)} wires, {len(expected)} nets match the KiCad netlist, spec pin plan and guide; ERC clean")


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("command", choices=["build", "check"])
    ap.add_argument("--wires", type=Path, default=OUT / "wires.csv", help="alternative wire list (for testing check)")
    args = ap.parse_args()
    {"build": build, "check": check}[args.command](load(args.wires))
