using SolidWorks.Interop.sldworks;

namespace SwBuild;

/// <summary>
/// Front shell: a tray holding the TFT, both encoders, the RP2040 and the piezo. Modelled in the
/// assembly frame and printed face-down (front face Z=0 on the bed), so every feature grows +Z or
/// is self-supporting.
/// </summary>
static class Front
{
    public static void Build(SldWorks app, Layout L, string outDir)
    {
        var p = L.P; var c = p.Case; var e = p.Encoder; var pz = p.Piezo; var r = p.Rp2040;
        double wall = L.Wall;
        double z0 = L.LidInZ;   // shell rim

        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                // Outer block, rounded, then shelled open at the back.
                Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                using (var s = new Sw.ModelSketch(app, doc)) s.Rect(-L.HalfW, -L.HalfH, 0, L.HalfW, L.HalfH, 0);
                Sw.ExtrudeFromPlane(doc, z0);
                Sw.SelectEntities(doc, Sw.EdgesAlong(Sw.SolidBody(doc), 2), mark: 1);
                Sw.Fillet(doc, c.CornerR);
                Sw.SelectEntities(doc, Sw.FaceEdges(Sw.PlanarFaceAt(Sw.SolidBody(doc), 0, 0, -1, 0)), mark: 1);
                Sw.Fillet(doc, c.FrontEdgeR);
                Sw.SelectEntities(doc, [Sw.PlanarFaceAt(Sw.SolidBody(doc), 0, 0, 1, z0)]);
                Sw.Shell(doc, wall);
                Sw.Log("shell");

                // Encoder pads (local panel thickness) and body-registration pockets.
                Sw.SketchOn(app, doc, Sw.PZ, wall, s =>
                {
                    foreach (var x in new[] { -L.KnobX, L.KnobX })
                        s.Rect(x - L.PocketOutW / 2, -L.PocketOutH / 2, wall, x + L.PocketOutW / 2, L.PocketOutH / 2, wall);
                });
                Sw.Extrude(doc, e.PanelThickness - wall);
                Sw.SketchOn(app, doc, Sw.PZ, e.PanelThickness, s =>
                {
                    foreach (var x in new[] { -L.KnobX, L.KnobX })
                    {
                        s.Rect(x - L.PocketOutW / 2, -L.PocketOutH / 2, e.PanelThickness, x + L.PocketOutW / 2, L.PocketOutH / 2, e.PanelThickness);
                        s.Rect(x - L.PocketInW / 2, -L.PocketInH / 2, e.PanelThickness, x + L.PocketInW / 2, L.PocketInH / 2, e.PanelThickness);
                    }
                });
                Sw.Extrude(doc, p.Coupon.PocketHeight);
                Sw.Log("encoder pockets");

                // TFT standoffs (the glass rests against the front wall) and corner bosses for the lid.
                Sw.SketchOn(app, doc, Sw.PZ, wall, s =>
                {
                    foreach (var (x, y) in L.TftHoles) s.Circle(x, y, wall, c.TftStandoffD);
                });
                Sw.Extrude(doc, p.Tft.GlassT + c.TftStandoffExtra);
                Sw.SketchOn(app, doc, Sw.PZ, wall, s =>
                {
                    foreach (var (x, y) in L.CornerBosses) s.Circle(x, y, wall, p.Inserts.M3.BossOd);
                });
                Sw.Extrude(doc, z0 - wall);
                Sw.Log("standoffs and corner bosses");

                // Piezo boss hanging from the top wall: teardrop (circle + 45° point toward the bed)
                // so it prints without support.
                double topIn = L.InHalfH;
                double bossLen = pz.TransH;     // transducer face pressed against the top wall
                double br = pz.BossD / 2;
                Sw.SketchOn(app, doc, Sw.NY, -topIn, s => s.Circle(pz.CenterX, topIn, pz.CenterZ, pz.BossD));
                Sw.Extrude(doc, bossLen);
                Sw.SketchOn(app, doc, Sw.NY, -topIn, s =>
                {
                    double d = br / Math.Sqrt(2);
                    s.Polygon((pz.CenterX - d, topIn, pz.CenterZ - d), (pz.CenterX + d, topIn, pz.CenterZ - d),
                              (pz.CenterX, topIn, pz.CenterZ - br * Math.Sqrt(2)));
                });
                Sw.Extrude(doc, bossLen);
                // Centring spigot for the board's oversized hole (shorter than the PCB, so the screw clamps).
                Sw.SketchOn(app, doc, Sw.NY, -(topIn - bossLen), s => s.Circle(pz.CenterX, topIn - bossLen, pz.CenterZ, pz.SpigotD));
                Sw.Extrude(doc, pz.SpigotH);
                Sw.Log("piezo boss");

                // ---- Cuts ----

                // Display window, chamfered on the front.
                Sw.SketchOn(app, doc, Sw.NZ, 0, s => s.Rect(-L.WinHalfW, -L.WinHalfH, 0, L.WinHalfW, L.WinHalfH, 0));
                Sw.Cut(doc, wall + 0.5);
                var winEdges = Sw.LinearEdges(Sw.SolidBody(doc), (a, b) =>
                    Math.Abs(a[2]) < 1e-6 && Math.Abs(b[2]) < 1e-6 &&
                    Math.Max(Math.Abs(a[0]), Math.Abs(b[0])) <= L.WinHalfW + 1e-6 &&
                    Math.Max(Math.Abs(a[1]), Math.Abs(b[1])) <= L.WinHalfH + 1e-6);
                if (winEdges.Count != 4) throw new InvalidOperationException($"Expected 4 window edges, found {winEdges.Count}.");
                Sw.SelectEntities(doc, winEdges, mark: 1);
                Sw.Chamfer(doc, c.WindowChamfer);
                Sw.Log("window");

                // Through holes from the front: encoder bushings and TFT screws.
                Sw.SketchOn(app, doc, Sw.NZ, 0, s =>
                {
                    foreach (var x in new[] { -L.KnobX, L.KnobX }) s.Circle(x, 0, 0, e.BushingD + e.BushingHoleClearance);
                    foreach (var (x, y) in L.TftHoles) s.Circle(x, y, 0, c.M3ClearanceD);
                });
                Sw.Cut(doc, e.PanelThickness + p.Tft.GlassT + 1);
                var csk = Sw.CircularEdges(Sw.SolidBody(doc), c.M3ClearanceD / 2, ctr => Math.Abs(ctr[2]) < 1e-6);
                if (csk.Count != 4) throw new InvalidOperationException($"Expected 4 TFT screw edges, found {csk.Count}.");
                Sw.SelectEntities(doc, csk, mark: 1);
                Sw.Chamfer(doc, (c.M3CountersinkD - c.M3ClearanceD) / 2);
                Sw.Log("bushing and TFT screw holes");

                // Heat-set insert holes in the corner bosses (from the rim).
                Sw.SketchOn(app, doc, Sw.PZ, z0, s =>
                {
                    foreach (var (x, y) in L.CornerBosses) s.Circle(x, y, z0, p.Inserts.M3.Hole);
                });
                Sw.Cut(doc, p.Inserts.M3.Length + 1);

                // M2 insert hole in the piezo boss, from the spigot tip.
                double bossEnd = topIn - bossLen - pz.SpigotH;
                Sw.SketchOn(app, doc, Sw.NY, -bossEnd, s => s.Circle(pz.CenterX, bossEnd, pz.CenterZ, p.Inserts.M2.Hole));
                Sw.Cut(doc, p.Inserts.M2.Length + 1);
                Sw.Log("insert holes");

                // Piezo grille: slots through the top wall over the transducer.
                double transX = L.TransducerX;
                Sw.SketchOn(app, doc, Sw.PY, L.HalfH, s =>
                {
                    double x0 = transX - pz.GrillePitch * (pz.GrilleSlots - 1) / 2;
                    for (int i = 0; i < pz.GrilleSlots; i++)
                    {
                        double x = x0 + i * pz.GrillePitch;
                        s.Rect(x - pz.GrilleSlotW / 2, L.HalfH, pz.CenterZ - pz.GrilleSlotL / 2,
                               x + pz.GrilleSlotW / 2, L.HalfH, pz.CenterZ + pz.GrilleSlotL / 2);
                    }
                });
                Sw.Cut(doc, wall + 0.5);
                Sw.Log("piezo grille");

                // USB-C: stadium opening through the bottom wall, sized to the receptacle shell (its face
                // is flush with the outside), cut as a rectangle plus two end circles.
                double uz = (L.UsbZ0 + L.UsbZ1) / 2, uh = r.UsbShellH + 2 * r.UsbClearance;
                double ustraight = r.UsbW + 2 * r.UsbClearance - uh;
                Sw.SketchOn(app, doc, Sw.NY, L.HalfH, s =>
                    s.Rect(r.CenterX - ustraight / 2, -L.HalfH, uz - uh / 2, r.CenterX + ustraight / 2, -L.HalfH, uz + uh / 2));
                Sw.Cut(doc, wall + 0.1);
                Sw.SketchOn(app, doc, Sw.NY, L.HalfH, s =>
                {
                    s.Circle(r.CenterX - ustraight / 2, -L.HalfH, uz, uh);
                    s.Circle(r.CenterX + ustraight / 2, -L.HalfH, uz, uh);
                });
                Sw.Cut(doc, wall + 0.1);
                // Slot in the inside of the bottom wall for the board edge (PCB plus back-side parts).
                double sc = r.EdgeSlotClearance;
                Sw.SketchOn(app, doc, Sw.PY, -L.InHalfH, s =>
                    s.Rect(L.RpLeft - sc, -L.InHalfH, r.PcbBackZ - r.BackPartsH - sc, L.RpRight + sc, -L.InHalfH, r.PcbBackZ + r.T + sc));
                Sw.Cut(doc, L.RpBottom - sc - (-L.InHalfH) < 0 ? (-L.InHalfH) - (L.RpBottom - sc) : 0.01);
                Sw.Log("USB opening and board edge slot");

                doc.ForceRebuild3(false);
            }

            var box = Sw.BoxMm(Sw.SolidBody(doc));
            Sw.Log($"box [{string.Join(", ", box.Select(v => v.ToString("0.###")))}] mm");
            Sw.Export(app, doc, outDir, "front");
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "front-face.png"), 0, 0, -1);
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "front-inside.png"), 0, 0, 1);
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "scratch", "front-top.png"), 0, 1, 0, 0, 0, -1);
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "scratch", "front-bottom.png"), 0, -1, 0, 0, 0, -1);
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }
}
