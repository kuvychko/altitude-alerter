using SolidWorks.Interop.sldworks;

namespace SwBuild;

/// <summary>
/// Fit-test coupon, printed face-down like the front shell. A 3.5 mm plate (the front panel
/// thickness at the encoders) with:
///  - row 1: three encoder stations (bushing hole + body-registration pocket) at increasing clearance,
///  - row 2: three M3 and three M2 heat-set insert bosses at increasing hole diameter.
/// Variants are marked on the back with 1, 2 or 3 dimples, left to right = smallest to largest.
/// </summary>
static class Coupon
{
    public static void Build(SldWorks app, Params p, string outDir)
    {
        var e = p.Encoder; var c = p.Coupon;
        double t = e.PanelThickness;

        const double Pitch = 22, Margin = 11;
        int n = c.EncoderClearances.Length;
        double L = Margin * 2 + Pitch * (n - 1);           // plate X
        double row1Y = 13, row2Y = 36, W = 44;             // plate Y
        double[] stationX = Enumerable.Range(0, n).Select(i => Margin + Pitch * i).ToArray();

        double[] m3X = [7, 18, 29];
        double[] m2X = [L - 29, L - 18, L - 7];

        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                // Plate: front face at Z=0 (print bed), back face at Z=t.
                Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                using (var s = new Sw.ModelSketch(app, doc)) s.Rect(0, 0, 0, L, W, 0);
                Sw.ExtrudeFromPlane(doc, t);

                // Encoder body pockets: rectangular rings on the back face.
                SketchOnBack(app, doc, t, s =>
                {
                    for (int i = 0; i < n; i++)
                    {
                        double cl = c.EncoderClearances[i];
                        double iw = e.BodyW + 2 * cl, ih = e.BodyH + 2 * cl;
                        double ow = iw + 2 * c.PocketWall, oh = ih + 2 * c.PocketWall;
                        s.Rect(stationX[i] - ow / 2, row1Y - oh / 2, t, stationX[i] + ow / 2, row1Y + oh / 2, t);
                        s.Rect(stationX[i] - iw / 2, row1Y - ih / 2, t, stationX[i] + iw / 2, row1Y + ih / 2, t);
                    }
                });
                Sw.Extrude(doc, c.PocketHeight);
                Sw.Log("encoder pockets");

                // Insert bosses.
                SketchOnBack(app, doc, t, s =>
                {
                    foreach (var x in m3X) s.Circle(x, row2Y, t, p.Inserts.M3.BossOd);
                    foreach (var x in m2X) s.Circle(x, row2Y, t, p.Inserts.M2.BossOd);
                });
                Sw.Extrude(doc, c.BossHeight);
                Sw.Log("insert bosses");

                // Bushing holes through the panel.
                SketchOnBack(app, doc, t, s =>
                {
                    foreach (var x in stationX) s.Circle(x, row1Y, t, e.BushingD + e.BushingHoleClearance);
                });
                Sw.Cut(doc, null);
                Sw.Log("bushing holes");

                // Insert holes from the boss tops; depth = longest insert + extra.
                double top = t + c.BossHeight;
                Sw.SelectEntities(doc, [Sw.PlanarFaceAt(Sw.SolidBody(doc), 0, 0, 1, top)]);
                using (var s = new Sw.ModelSketch(app, doc))
                {
                    for (int i = 0; i < 3; i++) s.Circle(m3X[i], row2Y, top, c.M3HoleVariants[i]);
                    for (int i = 0; i < 3; i++) s.Circle(m2X[i], row2Y, top, c.M2HoleVariants[i]);
                }
                Sw.Cut(doc, Math.Max(p.Inserts.M3.Length, p.Inserts.M2.Length) + c.HoleExtraDepth);
                Sw.Log("insert holes");

                // Variant dimples: 1..3 dots below each encoder station and above each boss.
                SketchOnBack(app, doc, t, s =>
                {
                    for (int i = 0; i < n; i++) Dots(s, stationX[i], 2.2, t, i + 1);
                    for (int i = 0; i < 3; i++) { Dots(s, m3X[i], W - 2.2, t, i + 1); Dots(s, m2X[i], W - 2.2, t, i + 1); }
                });
                Sw.Cut(doc, 0.6);
                Sw.Log("variant dimples");

                doc.ForceRebuild3(false);
            }

            var box = Sw.BoxMm(Sw.SolidBody(doc));
            Sw.Log($"box [{string.Join(", ", box.Select(v => v.ToString("0.###")))}] mm");
            Expect(box, [0, 0, 0, L, W, t + c.BossHeight]);
            Sw.Export(app, doc, outDir, "coupon-fit");
            Sw.SaveViewAlong(app, doc, Path.Combine(outDir, "scratch", "coupon-fit-back.png"), 0, 0, 1);
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }

    static void SketchOnBack(SldWorks app, ModelDoc2 doc, double t, Action<Sw.ModelSketch> draw)
    {
        Sw.SelectEntities(doc, [Sw.PlanarFaceAt(Sw.SolidBody(doc), 0, 0, 1, t)]);
        using var s = new Sw.ModelSketch(app, doc);
        draw(s);
    }

    static void Dots(Sw.ModelSketch s, double cx, double y, double z, int count)
    {
        const double D = 1.2, Gap = 2.2;
        double x0 = cx - Gap * (count - 1) / 2;
        for (int k = 0; k < count; k++) s.Circle(x0 + Gap * k, y, z, D);
    }

    static void Expect(double[] box, double[] want)
    {
        for (int i = 0; i < 6; i++)
            if (Math.Abs(box[i] - want[i]) > 1e-3)
                throw new InvalidOperationException($"Bounding box mismatch at {i}: {box[i]:0.###} vs {want[i]:0.###}.");
    }
}
