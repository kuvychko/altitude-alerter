using SolidWorks.Interop.sldworks;

namespace SwBuild;

/// <summary>
/// Removable cover that closes the front of the sensor bay (the bay walls hang from the lid), so
/// the sensors share one enclosed volume vented only through the lid. Press fit with an inner
/// lip; leave it off to compare open-bay and closed-bay step responses. Printed plate-down.
/// </summary>
static class BayCover
{
    public const double Thickness = 1.2, LipW = 1.2, LipH = 1.5, Fit = 0.15;

    public static void Build(SldWorks app, Layout L, string outDir)
    {
        var s = L.P.Sensors;
        double zf = s.BayFrontZ;          // bay walls end here
        double z0 = zf - Thickness;

        // The lip must stay clear of the BMP581's back face.
        double bmp581Back = L.LidInZ - (s.Bmp581.ConnectorH + 0.5) - s.Bmp581.T;
        if (zf + LipH > bmp581Back - 0.2)
            throw new InvalidDataException($"bay cover lip reaches Z={zf + LipH:0.##}, BMP581 back is at {bmp581Back:0.##}");

        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                using (var sk = new Sw.ModelSketch(app, doc)) sk.Rect(s.BayX0, -s.BayY, 0, s.BayX1, s.BayY, 0);
                Sw.ExtrudeFromPlane(doc, z0, Thickness);

                double ox0 = s.BayX0 + s.BayWall + Fit, ox1 = s.BayX1 - s.BayWall - Fit, oy = s.BayY - s.BayWall - Fit;
                Sw.SketchOn(app, doc, Sw.PZ, zf, sk =>
                {
                    sk.Rect(ox0, -oy, zf, ox1, oy, zf);
                    sk.Rect(ox0 + LipW, -oy + LipW, zf, ox1 - LipW, oy - LipW, zf);
                });
                Sw.Extrude(doc, LipH);

                // Gap in the lip at the wall's wire notch.
                Sw.SketchOn(app, doc, Sw.PZ, zf + LipH, sk => sk.Rect(ox0, s.NotchY0, zf + LipH, ox0 + LipW, s.NotchY1, zf + LipH));
                Sw.Cut(doc, LipH);
                doc.ForceRebuild3(false);
            }

            var b = Sw.BoxMm(Sw.SolidBody(doc));
            Sw.Log($"box [{string.Join(", ", b.Select(v => v.ToString("0.###")))}] mm");
            Sw.Export(app, doc, outDir, "bay-cover", (0.6, 0.5, 1.0));
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }
}
