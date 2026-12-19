using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwBuild;

/// <summary>
/// Review assembly: the printed parts plus the module proxies from the fit check, coloured, with an
/// exploded view in assembly order. Saves cad/out/sldprt/shell.SLDASM (local only), exports the
/// assembled STEP and PNGs of the assembled and exploded states, and leaves the assembly open.
/// </summary>
static class Shell
{
    // Explode steps in design coordinates: components, direction (design axis, sign), distance mm.
    // The front tray stays put; everything else moves out the back in the order it is installed.
    static readonly (string[] Names, int Axis, int Sign, double Mm)[] Steps =
    [
        (["encoders"], 2, +1, 35),
        (["tft"], 2, +1, 55),
        (["piezo"], 1, -1, 14),      // hangs from the top-wall boss, screwed from below
        (["rp2040"], 2, +1, 75),
        (["bay-cover"], 2, +1, 100),
        (["sensors"], 2, +1, 125),
        (["lid"], 2, +1, 150),
    ];

    // Module proxy colours (the printed parts keep the default grey).
    internal static readonly Dictionary<string, (double R, double G, double B)> Colours = new()
    {
        ["tft"] = (0.10, 0.35, 0.20),
        ["encoders"] = (0.78, 0.78, 0.80),
        ["rp2040"] = (0.12, 0.12, 0.14),
        ["piezo"] = (0.15, 0.45, 0.25),
        ["sensors"] = (0.55, 0.25, 0.65),
    };

    public static void Build(SldWorks app, Layout L, string outDir)
    {
        string sldprt = Path.Combine(outDir, "sldprt");
        CloseLeftovers(app, sldprt);
        var parts = new List<(string Name, string Path)>();
        foreach (var n in new[] { "front", "lid", "bay-cover" })
        {
            string f = Path.Combine(sldprt, n + ".SLDPRT");
            if (!File.Exists(f)) throw new FileNotFoundException("Build the parts first (SwBuild all).", f);
            parts.Add((n, f));
        }
        foreach (var (name, boxes, cyls) in Fit.Proxies(L))
            parts.Add((name, Fit.BuildProxy(app, Path.Combine(sldprt, "proxies"), name, boxes, cyls, Colours[name])));

        // Components must be loaded before AddComponent4.
        var opened = new List<ModelDoc2>();
        foreach (var (_, path) in parts)
        {
            int err = 0, warn = 0;
            opened.Add(app.OpenDoc6(path, (int)swDocumentTypes_e.swDocPART, (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref err, ref warn)
                ?? throw new InvalidOperationException($"Could not open {path} (error 0x{err:X})."));
        }

        int year = 1992 + int.Parse(app.RevisionNumber().Split('.')[0]);
        var asmDoc = (ModelDoc2)app.NewDocument($@"C:\ProgramData\SolidWorks\SOLIDWORKS {year}\templates\Assembly.asmdot", 0, 0, 0);
        var asm = (AssemblyDoc)asmDoc;
        var math = (MathUtility)app.GetMathUtility();
        var identity = (MathTransform)math.CreateTransform(new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 });

        var comps = new Dictionary<string, Component2>();
        foreach (var (name, path) in parts)
        {
            var comp = asm.AddComponent4(path, "", 0, 0, 0) ?? throw new InvalidOperationException($"Could not add {path}.");
            comp.Transform2 = identity;   // all parts share the assembly frame
            comps[name] = comp;
        }
        foreach (var d in opened) app.CloseDoc(d.GetTitle());
        app.ActivateDoc3(asmDoc.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, 0);
        asmDoc.ForceRebuild3(false);

        string asmPath = Path.Combine(sldprt, "shell.SLDASM");
        int e1 = 0, w1 = 0;
        asmDoc.ClearSelection2(true);
        if (!asmDoc.Extension.SaveAs3(asmPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, null, ref e1, ref w1))
            throw new InvalidOperationException($"Saving {asmPath} failed (errors=0x{e1:X}).");
        Sw.Log($"wrote sldprt/shell.SLDASM");

        app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, 214);
        Sw.SaveAs(asmDoc, Path.Combine(outDir, "shell.step"));
        Sw.Log("wrote shell.step");
        Sw.SaveViewAlong(app, asmDoc, Path.Combine(outDir, "shell.png"), 0.6, 0.5, -1.0);
        Sw.Log("wrote shell.png");

        // Exploded view.
        // CreateExplodedView turns any current selection into a chain step: start with none, and
        // drop whatever it adds so only our steps remain.
        asmDoc.ClearSelection2(true);
        asm.CreateExplodedView();
        var config = (Configuration)asmDoc.GetActiveConfiguration();
        for (int i = config.GetNumberOfExplodeSteps() - 1; i >= 0; i--)
            config.DeleteExplodeStep(((ExplodeStep)config.GetExplodeStep(i)).Name);
        foreach (var (names, axis, sign, mm) in Steps)
        {
            var selMgr = (SelectionMgr)asmDoc.SelectionManager;
            var data = selMgr.CreateSelectData();
            data.Mark = 1;
            asmDoc.ClearSelection2(true);
            foreach (var n in names)
                if (!comps[n].Select4(true, data, false)) throw new InvalidOperationException($"Could not select {n}.");
            // Triad axes follow the model frame; design Z is model −Z.
            bool reverse = axis == 2 ? sign > 0 : sign < 0;
            int err = 0;
            var step = config.AddExplodeStep2(mm / 1000.0, axis, reverse, 0, 0, false, false, false, out err);
            if (step == null || err != 0)
                throw new InvalidOperationException($"Explode step for {string.Join(", ", names)} failed (error {err}).");
        }
        asmDoc.ClearSelection2(true);
        asm.ShowExploded2(true, "");
        Sw.Log($"exploded view: {config.GetNumberOfExplodeSteps()} steps");

        Sw.SaveViewAlong(app, asmDoc, Path.Combine(outDir, "shell-exploded.png"), 1.0, 0.6, 0.45);
        Sw.SaveViewAlong(app, asmDoc, Path.Combine(outDir, "scratch", "shell-exploded-front.png"), 0.5, 0.45, -1.0);
        Sw.Log("wrote shell-exploded.png");
        asmDoc.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref e1, ref w1);
        Sw.Log("saved; assembly left open in SOLIDWORKS");
    }

    // A previous run leaves the assembly open (and a failed one, an unsaved assembly holding the
    // proxies): close those and any part loaded from out/sldprt, so the files can be rewritten.
    internal static void CloseLeftovers(SldWorks app, string sldprt)
    {
        string root = Path.GetFullPath(sldprt);
        foreach (ModelDoc2 d in (object[]?)app.GetDocuments() ?? [])
        {
            string path = d.GetPathName();
            bool ours = path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                || (path == "" && d.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY);
            if (ours && d.Visible) app.CloseDoc(d.GetTitle());
        }
        foreach (ModelDoc2 d in (object[]?)app.GetDocuments() ?? [])
            if (d.GetPathName().StartsWith(root, StringComparison.OrdinalIgnoreCase)) app.CloseDoc(d.GetTitle());
    }
}
