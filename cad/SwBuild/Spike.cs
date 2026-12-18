using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwBuild;

/// <summary>Proves the toolchain: sketch, extrude, fillet, insert hole, save and export.</summary>
static class Spike
{
    public static void Run(SldWorks app, string outDir)
    {
        const double W = 60, H = 40, T = 10;      // block, mm (X, Y, Z)
        const double InsertHoleD = 4.0, InsertHoleDepth = 6.0; // typical M3 heat-set insert

        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                // Block on the XY plane, extruded +Z.
                Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                using (var s = new Sw.ModelSketch(app, doc))
                    s.Rect(-W / 2, -H / 2, 0, W / 2, H / 2, 0);
                Sw.ExtrudeFromPlane(doc, T);
                var box = Sw.BoxMm(Sw.SolidBody(doc));
                Sw.Log($"extruded block, box [{string.Join(", ", box.Select(v => v.ToString("0.###")))}] mm");
                if (Math.Abs(box[5] - box[2] - T) > 1e-6 || box[2] < -1e-6)
                    throw new InvalidOperationException("Block did not extrude +Z.");

                // Fillet the four vertical (Z) edges.
                var zEdges = Sw.EdgesAlong(Sw.SolidBody(doc), 2);
                if (zEdges.Count != 4) throw new InvalidOperationException($"Expected 4 Z edges, found {zEdges.Count}.");
                Sw.SelectEntities(doc, zEdges, mark: 1);
                Sw.Fillet(doc, 4);
                Sw.Log("filleted edges");

                // Heat-set insert pilot hole, centred in the top (+Z) face.
                Sw.SelectEntities(doc, [Sw.OuterPlanarFace(Sw.SolidBody(doc), 0, 0, 1)]);
                using (var s = new Sw.ModelSketch(app, doc))
                    s.Circle(0, 0, T, InsertHoleD);
                Sw.Cut(doc, InsertHoleDepth);
                Sw.Log("cut insert hole");

                doc.ForceRebuild3(false);
            }

            doc.ShowNamedView2("*Isometric", (int)swStandardViews_e.swIsometricView);
            doc.ViewZoomtofit2();

            app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, 214);
            foreach (var ext in new[] { ".SLDPRT", ".step", ".stl", ".3mf", ".png" })
            {
                string path = Path.Combine(outDir, "spike" + ext);
                Sw.SaveAs(doc, path);
                Sw.Log($"wrote {path} ({new FileInfo(path).Length:N0} bytes)");
            }
            // 60×40×10 block − 4 corner fillets (r 4, 10 high) − Ø4×6 hole.
            double expected = W * H * T - 4 * (16 - Math.PI * 4) * T - Math.PI * 4 * InsertHoleDepth;
            double volume = ((MassProperty)doc.Extension.CreateMassProperty()).Volume / (Sw.MM * Sw.MM * Sw.MM);
            Sw.Log($"volume {volume:0.0} mm³ (expected {expected:0.0})");
            if (Math.Abs(volume - expected) > 0.5) throw new InvalidOperationException("Volume mismatch.");
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }
}
