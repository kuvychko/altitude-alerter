using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwBuild;

/// <summary>
/// Fit check: builds simple proxy solids for every module (from the measured dimensions), puts
/// them in an assembly with the printed parts — all modelled in the same frame, so every
/// component sits at the origin — and runs SOLIDWORKS interference detection. Contact is not
/// interference; any overlap volume is reported and fails the check.
/// </summary>
static class Fit
{
    internal sealed record Box(double X0, double Y0, double Z0, double X1, double Y1, double Z1);
    internal sealed record Cyl(double X, double Y, double D, double Z0, double Z1);

    public static int Run(SldWorks app, Layout L, string outDir, bool probe = false)
    {
        string dir = Path.Combine(outDir, "sldprt", "proxies");   // shared with the shell assembly
        var parts = new List<string>
        {
            Path.Combine(outDir, "sldprt", "front.SLDPRT"),
            Path.Combine(outDir, "sldprt", "lid.SLDPRT"),
            Path.Combine(outDir, "sldprt", "bay-cover.SLDPRT"),
        };
        foreach (var f in parts)
            if (!File.Exists(f)) throw new FileNotFoundException("Build the parts first (SwBuild all).", f);

        foreach (var (name, boxes, cyls) in Proxies(L))
            parts.Add(BuildProxy(app, dir, name, boxes, cyls, Shell.Colours[name]));

        // Self-test: a 10 × 1 × 5 mm block buried in the bottom wall must be reported (50 mm³).
        if (probe)
            parts.Add(BuildProxy(app, dir, "probe", [new(-5, -L.HalfH + 0.5, 5, 5, -L.HalfH + 1.5, 10)], []));

        return Check(app, parts);
    }

    internal static IEnumerable<(string Name, Box[] Boxes, Cyl[] Cyls)> Proxies(Layout L)
    {
        var p = L.P; var t = p.Tft; var e = p.Encoder; var r = p.Rp2040; var pz = p.Piezo; var s = p.Sensors;
        double glassZ0 = L.Wall + p.Case.TftStandoffExtra, pcbZ0 = L.TftPcbFrontZ, pcbZ1 = pcbZ0 + t.PcbT;

        // TFT: glass, PCB, back-side components (kept clear of the screw/nut corners), header pins and wires, M3 nuts.
        yield return ("tft",
        [
            new(L.GlassLeft, L.GlassBottom, glassZ0, L.GlassRight, L.GlassTop, pcbZ0),
            new(L.PcbLeft, L.PcbBottom, pcbZ0, L.PcbRight, L.PcbTop, pcbZ1),
            new(L.PcbLeft + 7, L.PcbBottom + 1, pcbZ1, L.PcbRight - 7, L.PcbTop - 1, pcbZ1 + t.BackComponents),
            new(L.PcbLeft + 0.5, -18, pcbZ0 - 1.2, L.PcbLeft + 3.5, 18, pcbZ0),                    // pins, glass side
            new(L.PcbLeft + 0.5, -18, pcbZ1, L.PcbLeft + 3.5, 18, pcbZ1 + t.HeaderPinsBack + 3),   // pins + soldered wires
        ],
        L.TftHoles.Select(h => new Cyl(h.X, h.Y, 6.4, pcbZ1, pcbZ1 + 2.4)).ToArray());

        // Encoders: body, bushing through the panel, rear pins plus solder/heat-shrink zone.
        var enc = new List<Box>();
        var encCyl = new List<Cyl>();
        foreach (var x in new[] { -L.KnobX, L.KnobX })
        {
            double z0 = e.PanelThickness;
            enc.Add(new(x - e.BodyW / 2, -e.BodyH / 2, z0, x + e.BodyW / 2, e.BodyH / 2, z0 + e.BodyDepth));
            enc.Add(new(x - 6, -9, z0 + e.BodyDepth, x + 6, 9, z0 + e.BodyDepth + e.PinLength + 5));
            encCyl.Add(new(x, 0, e.BushingD, z0 - e.BushingLength, z0));
        }
        yield return ("encoders", enc.ToArray(), encCyl.ToArray());

        // RP2040: back-side parts, PCB, component side up to the buttons.
        yield return ("rp2040", new Box[]
        {
            new(L.RpLeft, L.RpBottom, r.PcbBackZ - r.BackPartsH, L.RpRight, L.RpTop, r.PcbBackZ),
            new(L.RpLeft, L.RpBottom, r.PcbBackZ, L.RpRight, L.RpTop, r.PcbBackZ + r.T),
            // Component side: the measured clear strip behind the receptacle (low parts only, if any), full height beyond it.
            new(L.RpLeft + 0.5, L.UsbBackY, r.PcbBackZ + r.T, L.RpRight - 0.5, L.UsbBackY + r.UsbBackClear, r.PcbBackZ + r.T + Math.Max(r.UsbBackPartsH, 0.01)),
            new(L.RpLeft + 0.5, L.UsbBackY + r.UsbBackClear, r.PcbBackZ + r.T, L.RpRight - 0.5, L.RpTop - 0.5, r.PcbBackZ + r.ButtonH),
            // USB-C shell (stadium) as a cross of two boxes that stays inside the rounded ends.
            new(r.CenterX - (r.UsbW - r.UsbShellH) / 2, L.RpBottom - r.UsbOverhang, L.UsbZ0, r.CenterX + (r.UsbW - r.UsbShellH) / 2, L.RpBottom - r.UsbOverhang + r.UsbLength, L.UsbZ1),
            new(r.CenterX - r.UsbW / 2, L.RpBottom - r.UsbOverhang, L.UsbZ0 + 1.0, r.CenterX + r.UsbW / 2, L.RpBottom - r.UsbOverhang + r.UsbLength, L.UsbZ1 - 1.0),
        }, []);

        // Piezo: board hanging under the transducer, transducer touching the top wall (box approximation).
        double pcbTopY = L.InHalfH - pz.TransH, boardL = pz.CenterX - pz.HoleX, h = pz.HoleD / 2;
        yield return ("piezo",
        [
            // PCB split round a square opening at the centre hole, where the boss spigot sits.
            new(boardL, pcbTopY - pz.PcbT, pz.CenterZ - pz.PcbD / 2, pz.CenterX - h, pcbTopY, pz.CenterZ + pz.PcbD / 2),
            new(pz.CenterX + h, pcbTopY - pz.PcbT, pz.CenterZ - pz.PcbD / 2, boardL + pz.PcbW, pcbTopY, pz.CenterZ + pz.PcbD / 2),
            new(pz.CenterX - h, pcbTopY - pz.PcbT, pz.CenterZ - pz.PcbD / 2, pz.CenterX + h, pcbTopY, pz.CenterZ - h),
            new(pz.CenterX - h, pcbTopY - pz.PcbT, pz.CenterZ + h, pz.CenterX + h, pcbTopY, pz.CenterZ + pz.PcbD / 2),
            new(L.TransducerX - pz.TransD / 2, pcbTopY, pz.CenterZ - pz.TransD / 2, L.TransducerX + pz.TransD / 2, L.InHalfH, pz.CenterZ + pz.TransD / 2),
        ], []);

        // Sensors: boards resting on the standoff tips, components toward the lid.
        double tip = L.LidInZ - (s.Bmp581.ConnectorH + 0.5);
        double inX0 = s.BayX0 + s.BayWall + 0.2, inY = s.BayY - s.BayWall - 0.2;
        double ay0 = inY - s.Bmp581.H, ax0 = s.BayX0 + s.BayWall + s.Bmp581Gap, aym = (ay0 + inY) / 2;
        yield return ("sensors",
        [
            new(ax0, ay0, tip - s.Bmp581.T, ax0 + s.Bmp581.W, inY, tip),
            new(ax0, aym - 6, tip, ax0 + 7.5, aym + 6, tip + s.Bmp581.ConnectorH),
            // PH2.0 plug protruding from the connector edge.
            new(ax0 - s.PlugProtrusion, aym - s.PlugH / 2, tip + 0.3, ax0, aym + s.PlugH / 2, tip + s.Bmp581.ConnectorH - 0.3),
            new(inX0, -inY, tip - s.Bmp280.T, inX0 + s.Bmp280.W, -inY + s.Bmp280.H, tip),
        ], []);
    }

    internal static string BuildProxy(SldWorks app, string dir, string name, Box[] boxes, Cyl[] cyls,
        (double R, double G, double B)? colour = null)
    {
        ModelDoc2 doc = Sw.NewPart(app);
        try
        {
            using (Sw.Quiet(app, doc))
            {
                foreach (var b in boxes)
                {
                    Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                    using (var sk = new Sw.ModelSketch(app, doc)) sk.Rect(b.X0, b.Y0, 0, b.X1, b.Y1, 0);
                    Sw.ExtrudeFromPlane(doc, b.Z0, b.Z1 - b.Z0);
                }
                foreach (var c in cyls)
                {
                    Sw.SelectEntities(doc, [Sw.PlaneNormalTo(doc, 2)]);
                    using (var sk = new Sw.ModelSketch(app, doc)) sk.Circle(c.X, c.Y, 0, c.D);
                    Sw.ExtrudeFromPlane(doc, c.Z0, c.Z1 - c.Z0);
                }
            }
            if (colour is var (cr, cg, cb))
                doc.MaterialPropertyValues = new[] { cr, cg, cb, 0.5, 0.8, 0.3, 0.3, 0.0, 0.0 };
            string path = Path.Combine(dir, $"proxy-{name}.SLDPRT");
            Sw.SaveAs(doc, path);
            Sw.Log($"proxy {name}");
            return path;
        }
        finally
        {
            app.CloseDoc(doc.GetTitle());
        }
    }

    static int Check(SldWorks app, List<string> parts)
    {
        int year = 1992 + int.Parse(app.RevisionNumber().Split('.')[0]);
        string template = $@"C:\ProgramData\SolidWorks\SOLIDWORKS {year}\templates\Assembly.asmdot";
        var opened = new List<ModelDoc2>();
        foreach (var path in parts)
        {
            int err = 0, warn = 0;
            var d = app.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref err, ref warn)
                ?? throw new InvalidOperationException($"Could not open {path} (error 0x{err:X}).");
            opened.Add(d);
        }

        var asmDoc = (ModelDoc2)app.NewDocument(template, 0, 0, 0);
        var asm = (AssemblyDoc)asmDoc;
        var math = (MathUtility)app.GetMathUtility();
        var identity = (MathTransform)math.CreateTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });
        try
        {
            foreach (var path in parts)
            {
                var comp = asm.AddComponent4(path, "", 0, 0, 0)
                    ?? throw new InvalidOperationException($"Could not add {path}.");
                comp.Transform2 = identity;   // parts share the assembly frame
            }
            asmDoc.ForceRebuild3(false);
            asmDoc.ViewZoomtofit2();

            var mgr = asm.InterferenceDetectionManager;
            mgr.TreatCoincidenceAsInterference = false;
            var found = (object[]?)mgr.GetInterferences() ?? [];
            foreach (Interference i in found)
            {
                var names = ((object[])i.Components).Cast<Component2>().Select(c => c.Name2);
                Console.WriteLine($"  INTERFERENCE {string.Join(" × ", names)}: {i.Volume * 1e9:0.###} mm³");
            }
            mgr.Done();
            Console.WriteLine(found.Length == 0 ? "  no interference" : $"  {found.Length} interference(s)");
            return found.Length;
        }
        finally
        {
            app.CloseDoc(asmDoc.GetTitle());
            foreach (var d in opened) app.CloseDoc(d.GetTitle());
        }
    }
}
