using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwBuild;

/// <summary>Thin helpers over the SOLIDWORKS COM API. All API lengths are metres; helpers take millimetres.</summary>
static class Sw
{
    public const double MM = 0.001;

    /// <summary>
    /// Attach to a running SOLIDWORKS. The 3DEXPERIENCE edition must be started through the
    /// platform (login), so a cold COM launch fails with CO_E_SERVER_EXEC_FAILURE.
    /// </summary>
    public static SldWorks Connect()
    {
        var type = Type.GetTypeFromProgID("SldWorks.Application")
            ?? throw new InvalidOperationException("SOLIDWORKS is not registered (ProgID SldWorks.Application).");
        int hr = GetActiveObject(type.GUID, IntPtr.Zero, out object? running);
        if (hr != 0 || running is null)
            throw new InvalidOperationException(
                $"SOLIDWORKS is not running (GetActiveObject hr=0x{hr:X8}). Start it from the 3DEXPERIENCE launcher, log in, then retry.");
        var app = (SldWorks)running;
        app.Visible = true;
        return app;
    }

    [System.Runtime.InteropServices.DllImport("oleaut32.dll", PreserveSig = true)]
    static extern int GetActiveObject(in Guid rclsid, IntPtr reserved,
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.IUnknown)] out object? ppunk);

    /// <summary>
    /// New part from the template that matches the running version (the user preference can still
    /// point at a previous version's folder after an upgrade). Sketch entities are written straight
    /// to the database: the interactive sketch path (snapping, inferencing, UI command routing) is
    /// slow and crashed SOLIDWORKS 2027 SP0 inside CreateCornerRectangle.
    /// </summary>
    public static ModelDoc2 NewPart(SldWorks app)
    {
        int year = 1992 + int.Parse(app.RevisionNumber().Split('.')[0]); // 35 -> 2027
        string matched = $@"C:\ProgramData\SolidWorks\SOLIDWORKS {year}\templates\Part.prtdot";
        string template = File.Exists(matched)
            ? matched
            : app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
        if (string.IsNullOrEmpty(template))
            throw new InvalidOperationException("No part template found.");
        Log($"template {template}");
        var doc = (ModelDoc2?)app.NewDocument(template, 0, 0, 0)
            ?? throw new InvalidOperationException($"NewDocument failed for template '{template}'.");
        doc.SketchManager.AddToDB = true;
        doc.SketchManager.DisplayWhenAdded = false;
        return doc;
    }

    /// <summary>Suppress UI and graphics churn while a model is being built; restore afterwards.</summary>
    public static IDisposable Quiet(SldWorks app, ModelDoc2 doc)
    {
        app.CommandInProgress = true;
        var view = (ModelView?)doc.ActiveView;
        if (view != null) view.EnableGraphicsUpdate = false;
        return new Restore(() =>
        {
            if (view != null) view.EnableGraphicsUpdate = true;
            app.CommandInProgress = false;
            doc.GraphicsRedraw2();
        });
    }

    sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    public static void Log(string msg) => Console.WriteLine($"  {DateTime.Now:HH:mm:ss.fff} {msg}");

    public static void Select(ModelDoc2 doc, string name, string type, bool append = false, int mark = 0)
    {
        if (!doc.Extension.SelectByID2(name, type, 0, 0, 0, append, mark, null, 0))
            throw new InvalidOperationException($"Could not select {type} '{name}'.");
    }

    // ---- Reference planes and model-coordinate sketching ----

    /// <summary>
    /// The default reference plane whose normal is ±axis (0 = X, 1 = Y, 2 = Z). Plane names and
    /// orientation depend on the template (this one's "Front Plane" is YZ), so find it by geometry.
    /// </summary>
    public static Feature PlaneNormalTo(ModelDoc2 doc, int axis)
    {
        for (var f = (Feature?)doc.FirstFeature(); f != null; f = (Feature?)f.GetNextFeature())
        {
            if (f.GetTypeName2() != "RefPlane") continue;
            var xf = (double[])((MathTransform)((RefPlane)f.GetSpecificFeature2()).Transform).ArrayData;
            // Rotation rows 0..8; the plane normal is the third row. Default planes pass through the origin.
            double[] n = [xf[6], xf[7], xf[8]];
            if (Math.Abs(Math.Abs(n[axis]) - 1) < 1e-9 && Math.Abs(xf[9]) + Math.Abs(xf[10]) + Math.Abs(xf[11]) < 1e-12)
                return f;
        }
        throw new InvalidOperationException($"No default plane normal to axis {axis}.");
    }

    /// <summary>
    /// Opens a sketch on the selected plane or face; geometry is given in model mm and converted
    /// with the sketch's own transform, so callers never deal with sketch-local axes. Dispose closes it.
    /// </summary>
    public sealed class ModelSketch : IDisposable
    {
        readonly ModelDoc2 _doc;
        readonly MathTransform _toSketch;
        readonly MathUtility _math;

        public ModelSketch(SldWorks app, ModelDoc2 doc)
        {
            _doc = doc;
            _math = (MathUtility)app.GetMathUtility();
            doc.SketchManager.InsertSketch(true);
            var sketch = (Sketch?)doc.SketchManager.ActiveSketch
                ?? throw new InvalidOperationException("Sketch did not open; is a plane or face selected?");
            _toSketch = (MathTransform)sketch.ModelToSketchTransform;
        }

        double[] ToSketch(double x, double y, double z)
        {
            var p = (MathPoint)_math.CreatePoint(new[] { x * MM, y * MM, z * MM });
            return (double[])((MathPoint)p.MultiplyTransform(_toSketch)).ArrayData;
        }

        /// <summary>Axis-aligned rectangle given by two opposite corners in model mm (they must lie in the sketch plane).</summary>
        public void Rect(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            var a = ToSketch(x1, y1, z1);
            var b = ToSketch(x2, y2, z2);
            if (_doc.SketchManager.CreateCornerRectangle(a[0], a[1], 0, b[0], b[1], 0) is null)
                throw new InvalidOperationException("CreateCornerRectangle failed.");
        }

        public void Circle(double cx, double cy, double cz, double diameterMm)
        {
            var c = ToSketch(cx, cy, cz);
            if (_doc.SketchManager.CreateCircleByRadius(c[0], c[1], 0, diameterMm / 2 * MM) is null)
                throw new InvalidOperationException("CreateCircleByRadius failed.");
        }

        public void Dispose() => _doc.SketchManager.InsertSketch(true);
    }

    // ---- Topology queries: select by geometry, not by screen picking ----

    public static Body2 SolidBody(ModelDoc2 doc)
    {
        var bodies = (object[]?)((PartDoc)doc).GetBodies2((int)swBodyType_e.swSolidBody, true);
        if (bodies is null || bodies.Length != 1)
            throw new InvalidOperationException($"Expected exactly one solid body, found {bodies?.Length ?? 0}.");
        return (Body2)bodies[0];
    }

    /// <summary>Bounding box in mm: [xmin, ymin, zmin, xmax, ymax, zmax].</summary>
    public static double[] BoxMm(Body2 body) => ((double[])body.GetBodyBox()).Select(v => v / MM).ToArray();

    /// <summary>Straight edges whose endpoints (mm) satisfy the predicate.</summary>
    public static List<Edge> LinearEdges(Body2 body, Func<double[], double[], bool> match)
    {
        var result = new List<Edge>();
        foreach (Edge e in (object[])body.GetEdges())
        {
            if (e.GetStartVertex() is not Vertex v0 || e.GetEndVertex() is not Vertex v1) continue;
            if (!((Curve)e.GetCurve()).IsLine()) continue;
            var a = ((double[])v0.GetPoint()).Select(v => v / MM).ToArray();
            var b = ((double[])v1.GetPoint()).Select(v => v / MM).ToArray();
            if (match(a, b)) result.Add(e);
        }
        return result;
    }

    /// <summary>Edges parallel to an axis (0 = X, 1 = Y, 2 = Z).</summary>
    public static List<Edge> EdgesAlong(Body2 body, int axis) =>
        LinearEdges(body, (a, b) => Enumerable.Range(0, 3).All(i => i == axis || Math.Abs(a[i] - b[i]) < 1e-6));

    /// <summary>The planar face with the given outward normal that lies furthest along it.</summary>
    public static Face2 OuterPlanarFace(Body2 body, double nx, double ny, double nz)
    {
        Face2? best = null;
        double bestD = double.NegativeInfinity;
        foreach (Face2 f in (object[])body.GetFaces())
        {
            var n = (double[])f.Normal;
            if (Math.Abs(n[0] - nx) > 1e-6 || Math.Abs(n[1] - ny) > 1e-6 || Math.Abs(n[2] - nz) > 1e-6) continue;
            var box = (double[])f.GetBox();
            double d = box[3] * nx + box[4] * ny + box[5] * nz;
            if (d > bestD) { bestD = d; best = f; }
        }
        return best ?? throw new InvalidOperationException($"No planar face with normal ({nx}, {ny}, {nz}).");
    }

    public static void SelectEntities(ModelDoc2 doc, IEnumerable<object> entities, int mark = 0, bool append = false)
    {
        var selMgr = (SelectionMgr)doc.SelectionManager;
        var data = (SelectData)selMgr.CreateSelectData();
        data.Mark = mark;
        if (!append) doc.ClearSelection2(true);
        int n = 0;
        foreach (Entity ent in entities)
        {
            if (!ent.Select4(true, data)) throw new InvalidOperationException("Entity selection failed.");
            n++;
        }
        if (n == 0) throw new InvalidOperationException("Nothing to select.");
    }

    /// <summary>Blind boss extrusion of the active (just-closed) sketch.</summary>
    public static Feature Extrude(ModelDoc2 doc, double depthMm, bool flip = false)
    {
        var f = doc.FeatureManager.FeatureExtrusion2(
            true, false, flip,
            (int)swEndConditions_e.swEndCondBlind, 0, depthMm * MM, 0,
            false, false, false, false, 0, 0,
            false, false, false, false,
            true, true, true,
            (int)swStartConditions_e.swStartSketchPlane, 0, false);
        return f ?? throw new InvalidOperationException("Extrusion failed.");
    }

    /// <summary>Blind cut of the active (just-closed) sketch.</summary>
    public static Feature Cut(ModelDoc2 doc, double depthMm, bool flip = false)
    {
        var f = doc.FeatureManager.FeatureCut4(
            true, false, flip,
            (int)swEndConditions_e.swEndCondBlind, 0, depthMm * MM, 0,
            false, false, false, false, 0, 0,
            false, false, false, false,
            false, true, true, true, true, false,
            (int)swStartConditions_e.swStartSketchPlane, 0, false, false);
        return f ?? throw new InvalidOperationException("Cut failed.");
    }

    /// <summary>Constant-radius fillet on the currently selected edges.</summary>
    public static Feature Fillet(ModelDoc2 doc, double radiusMm)
    {
        var f = (Feature?)doc.FeatureManager.FeatureFillet3(
            195, radiusMm * MM, 0, 0,
            (int)swFeatureFilletType_e.swFeatureFilletType_Simple, 0, 0,
            null, null, null, null, null, null, null);
        return f ?? throw new InvalidOperationException("Fillet failed.");
    }

    /// <summary>Save or export by file extension (.SLDPRT, .step, .stl, .3mf, .png ...).</summary>
    public static void SaveAs(ModelDoc2 doc, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        int errors = 0, warnings = 0;
        bool ok = doc.Extension.SaveAs3(path,
            (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
            (int)(swSaveAsOptions_e.swSaveAsOptions_Silent | swSaveAsOptions_e.swSaveAsOptions_Copy),
            null, null, ref errors, ref warnings);
        if (!ok || errors != 0)
            throw new InvalidOperationException($"SaveAs '{path}' failed (errors=0x{errors:X}, warnings=0x{warnings:X}).");
        if (warnings != 0)
            Console.WriteLine($"  warning 0x{warnings:X} saving {Path.GetFileName(path)}");
    }
}
