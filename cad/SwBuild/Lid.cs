using SolidWorks.Interop.sldworks;

namespace SwBuild;

/// <summary>
/// Rear lid, modelled in the assembly frame (Z from LidInZ to LidOutZ) and printed outer face
/// down, so all inner features grow toward the bed-opposite side. Carries the locating lip, lid
/// screws, four M3 mounting inserts for a bracket, the RP2040 BOOT access tube and USB-retaining finger, and the walled sensor bay with vents.
/// </summary>
static class Lid
{
    public static void Build(SldWorks app, Layout L, string outDir)
    {
        var p = L.P; var lid = p.Lid; var r = p.Rp2040; var s = p.Sensors; var c = p.Case;
        double zi = L.LidInZ, zo = L.LidOutZ;

        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                // Plate.
                Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                using (var sk = new Sw.ModelSketch(app, doc)) sk.Rect(-L.HalfW, -L.HalfH, 0, L.HalfW, L.HalfH, 0);
                Sw.ExtrudeFromPlane(doc, zi, lid.Thickness);
                var box = Sw.BoxMm(Sw.SolidBody(doc));
                if (Math.Abs(box[2] - zi) > 1e-3 || Math.Abs(box[5] - zo) > 1e-3)
                    throw new InvalidOperationException($"Lid plate at Z [{box[2]:0.###}, {box[5]:0.###}], expected [{zi}, {zo}].");
                Sw.SelectEntities(doc, Sw.EdgesAlong(Sw.SolidBody(doc), 2), mark: 1);
                Sw.Fillet(doc, c.CornerR);
                Sw.SelectEntities(doc, Sw.FaceEdges(Sw.PlanarFaceAt(Sw.SolidBody(doc), 0, 0, 1, zo)), mark: 1);
                Sw.Fillet(doc, c.FrontEdgeR);
                Sw.Log("plate");

                // Inner-face features (sketch on the face at Z=zi, facing -Z, extrude toward the front).
                void OnInner(Action<Sw.ModelSketch> draw) => Sw.SketchOn(app, doc, Sw.NZ, -zi, draw);

                // Locating lip: four straight bars inside the walls, clear of the corner bosses.
                double lx = L.InHalfW - lid.LipClearance, ly = L.InHalfH - lid.LipClearance, w = lid.LipWidth;
                double sx = L.InHalfW - lid.LipCornerSetback, sy = L.InHalfH - lid.LipCornerSetback;
                // The top bar is split around the piezo transducer, which reaches the top wall.
                var pz = p.Piezo;
                double gap0 = L.TransducerX - pz.TransD / 2 - 1, gap1 = L.TransducerX + pz.TransD / 2 + 1;
                OnInner(sk =>
                {
                    sk.Rect(-sx, ly - w, zi, gap0, ly, zi);
                    sk.Rect(gap1, ly - w, zi, sx, ly, zi);
                    sk.Rect(-sx, -ly, zi, sx, -ly + w, zi);
                    sk.Rect(lx - w, -sy, zi, lx, sy, zi);
                    sk.Rect(-lx, -sy, zi, -lx + w, sy, zi);
                });
                Sw.Extrude(doc, lid.LipHeight);
                Sw.Log("lip");

                // BOOT access tube, ending just above the button.
                double buttonTop = r.PcbBackZ + r.ButtonH;
                double tubeLen = zi - (buttonTop + r.BootTubeGap);
                OnInner(sk => sk.Circle(L.Boot.X, L.Boot.Y, zi, r.BootTubeOd));
                Sw.Extrude(doc, tubeLen);

                // Mounting bosses for M3 inserts pressed in from the outside (bracket attachment).
                OnInner(sk => { foreach (var (x, y) in L.MountHoles) sk.Circle(x, y, zi, p.Inserts.M3.BossOd); });
                Sw.Extrude(doc, lid.MountBossLen);

                // Finger pushing the USB receptacle's back end into the bottom wall (the board's other
                // three edges carry solder pads), with a lip over the receptacle top against lifting.
                double fx0 = r.CenterX - r.FingerW / 2, fx1 = r.CenterX + r.FingerW / 2;
                double fy0 = L.UsbBackY + r.FingerGap, fy1 = fy0 + r.FingerT;
                OnInner(sk => sk.Rect(fx0, L.UsbBackY - r.FingerLip, zi, fx1, fy1, zi));
                Sw.Extrude(doc, zi - (L.UsbZ1 + r.FingerGap));
                OnInner(sk => sk.Rect(fx0, fy0, zi, fx1, fy1, zi));
                Sw.Extrude(doc, zi - (r.PcbBackZ + r.T + r.UsbBackPartsH + 0.2));
                Sw.Log("RP2040 tube and finger");

                // Sensor bay walls.
                double bw = s.BayWall;
                OnInner(sk =>
                {
                    sk.Rect(s.BayX0, -s.BayY, zi, s.BayX1, s.BayY, zi);
                    sk.Rect(s.BayX0 + bw, -s.BayY + bw, zi, s.BayX1 - bw, s.BayY - bw, zi);
                });
                Sw.Extrude(doc, zi - s.BayFrontZ);

                // Sensor standoffs: BMP581 across the top of the bay, BMP280 bottom-left, ports facing the lid.
                var (holes581, holes280) = SensorHoles(L);
                double standoffLen = s.Bmp581.ConnectorH + 0.5;
                OnInner(sk =>
                {
                    foreach (var (x, y) in holes581.Concat(holes280)) sk.Circle(x, y, zi, s.StandoffD);
                });
                Sw.Extrude(doc, standoffLen);

                // Baffle between the vents and the BMP280 (no direct line from vent to port).
                double inY = s.BayY - bw;
                double baffleTop = BayBmp581Bottom(L) - 1.0;
                OnInner(sk => sk.Rect(s.BaffleX, -inY, zi, s.BaffleX + 1.2, baffleTop, zi));
                Sw.Extrude(doc, s.BaffleH);
                Sw.Log("sensor bay");

                // ---- Cuts ----

                // Lid screws, countersunk on the outside.
                Sw.SketchOn(app, doc, Sw.PZ, zo, sk =>
                {
                    foreach (var (x, y) in L.CornerBosses) sk.Circle(x, y, zo, c.M3ClearanceD);
                    sk.Circle(L.Boot.X, L.Boot.Y, zo, r.BootHoleD);
                });
                Sw.Cut(doc, lid.Thickness + 10);
                var csk = Sw.CircularEdges(Sw.SolidBody(doc), c.M3ClearanceD / 2, ctr => Math.Abs(ctr[2] - zo) < 1e-6);
                if (csk.Count != 4) throw new InvalidOperationException($"Expected 4 lid screw edges, found {csk.Count}.");
                Sw.SelectEntities(doc, csk, mark: 1);
                Sw.Chamfer(doc, (c.M3CountersinkD - c.M3ClearanceD) / 2);

                // Mount insert holes from the outside.
                Sw.SketchOn(app, doc, Sw.PZ, zo, sk => { foreach (var (x, y) in L.MountHoles) sk.Circle(x, y, zo, p.Inserts.M3.Hole); });
                Sw.Cut(doc, p.Inserts.M3.Length + 1.0);

                // M2 insert holes in the sensor standoffs.
                double standoffTip = zi - standoffLen;
                Sw.SketchOn(app, doc, Sw.NZ, -standoffTip, sk =>
                {
                    foreach (var (x, y) in holes581.Concat(holes280)) sk.Circle(x, y, standoffTip, p.Inserts.M2.Hole);
                });
                Sw.Cut(doc, p.Inserts.M2.Length + 1);

                // Vents through the lid, beside the baffle, away from the sensor ports.
                Sw.SketchOn(app, doc, Sw.PZ, zo, sk =>
                {
                    double cy = (-inY + baffleTop) / 2;
                    double x0 = s.VentX - s.VentPitch * (s.VentSlots - 1) / 2;
                    for (int i = 0; i < s.VentSlots; i++)
                    {
                        double x = x0 + i * s.VentPitch;
                        sk.Rect(x - s.VentSlotW / 2, cy - s.VentSlotL / 2, zo, x + s.VentSlotW / 2, cy + s.VentSlotL / 2, zo);
                    }
                });
                Sw.Cut(doc, lid.Thickness + 0.5);

                // Wire entry notch in the bay's left wall, at its open (front) edge.
                Sw.SketchOn(app, doc, Sw.NZ, -s.BayFrontZ, sk =>
                    sk.Rect(s.BayX0, s.NotchY0, s.BayFrontZ, s.BayX0 + bw, s.NotchY1, s.BayFrontZ));
                Sw.Cut(doc, s.NotchDepth);
                Sw.Log("cuts");

                doc.ForceRebuild3(false);
            }

            var b = Sw.BoxMm(Sw.SolidBody(doc));
            Sw.Log($"box [{string.Join(", ", b.Select(v => v.ToString("0.###")))}] mm");
            Sw.Export(app, doc, outDir, "lid", (0.6, 0.5, 1.0));
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "lid-inside.png"), 0, 0, -1);
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "scratch", "lid-outside.png"), 0, 0, 1);
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }

    static double BayBmp581Bottom(Layout L)
    {
        var s = L.P.Sensors;
        return s.BayY - s.BayWall - 0.2 - s.Bmp581.H;
    }

    /// <summary>Mounting-hole centres: BMP581 (4 corners) at the top of the bay, shifted right of the left wall
    /// by Bmp581Gap for its plug; BMP280 (2, opposite its header) bottom-left.</summary>
    public static ((double X, double Y)[] B581, (double X, double Y)[] B280) SensorHoles(Layout L)
    {
        var s = L.P.Sensors;
        double inX0 = s.BayX0 + s.BayWall + 0.2, inY = s.BayY - s.BayWall - 0.2;
        var a = s.Bmp581; double ai = a.HoleInset;
        double ax0 = s.BayX0 + s.BayWall + s.Bmp581Gap, ay1 = inY, ax1 = ax0 + a.W, ay0 = ay1 - a.H;
        (double, double)[] b581 = [(ax0 + ai, ay0 + ai), (ax1 - ai, ay0 + ai), (ax0 + ai, ay1 - ai), (ax1 - ai, ay1 - ai)];

        var m = s.Bmp280; double mi = m.HoleInset;
        double mx0 = inX0, my0 = -inY, mx1 = mx0 + m.W, my1 = my0 + m.H;
        (double, double)[] b280 = [(mx1 - mi, my0 + mi), (mx1 - mi, my1 - mi)];
        return (b581, b280);
    }
}
