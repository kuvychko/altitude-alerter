using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace SwBuild;

/// <summary>
/// Thin helpers over the SOLIDWORKS COM API. All API lengths are metres; helpers take millimetres.
///
/// Every helper speaks the DESIGN frame: X right and Y up as seen from the front, Z into the case
/// (front face at Z=0). That frame is left-handed, so it maps to the right-handed model frame as
/// model = (x, y, -z). Only this class converts; callers never see model coordinates.
/// </summary>
static class Sw
{
    public const double MM = 0.001;

    /// <summary>Design ↔ model point conversion (an involution: the same flip both ways).</summary>
    static double[] Flip(double x, double y, double z) => [x, y, -z];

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
            var p = (MathPoint)_math.CreatePoint(new[] { x * MM, y * MM, -z * MM });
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

        public void Line(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            var a = ToSketch(x1, y1, z1);
            var b = ToSketch(x2, y2, z2);
            if (_doc.SketchManager.CreateLine(a[0], a[1], 0, b[0], b[1], 0) is null)
                throw new InvalidOperationException("CreateLine failed.");
        }

        /// <summary>Closed polygon through model points (mm).</summary>
        public void Polygon(params (double X, double Y, double Z)[] pts)
        {
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i]; var b = pts[(i + 1) % pts.Length];
                Line(a.X, a.Y, a.Z, b.X, b.Y, b.Z);
            }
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

    /// <summary>Bounding box in design mm: [xmin, ymin, zmin, xmax, ymax, zmax].</summary>
    public static double[] BoxMm(Body2 body)
    {
        var b = ((double[])body.GetBodyBox()).Select(v => v / MM).ToArray();
        return [b[0], b[1], -b[5], b[3], b[4], -b[2]];
    }

    /// <summary>Blind extrusion of a sketch on a default reference plane, toward design +Z.</summary>
    public static Feature ExtrudeFromPlane(ModelDoc2 doc, double depthMm) => Extrude(doc, depthMm, flip: true);

    /// <summary>Extrusion of a reference-plane sketch from design Z=startMm to Z=startMm+depthMm.</summary>
    public static Feature ExtrudeFromPlane(ModelDoc2 doc, double startMm, double depthMm)
    {
        var f = doc.FeatureManager.FeatureExtrusion2(
            true, false, true,
            (int)swEndConditions_e.swEndCondBlind, 0, depthMm * MM, 0,
            false, false, false, false, 0, 0,
            false, false, false, false,
            true, true, true,
            (int)swStartConditions_e.swStartOffset, startMm * MM, true);
        return f ?? throw new InvalidOperationException("Offset extrusion failed.");
    }

    /// <summary>Straight edges whose endpoints (mm) satisfy the predicate.</summary>
    public static List<Edge> LinearEdges(Body2 body, Func<double[], double[], bool> match)
    {
        var result = new List<Edge>();
        foreach (Edge e in (object[])body.GetEdges())
        {
            if (e.GetStartVertex() is not Vertex v0 || e.GetEndVertex() is not Vertex v1) continue;
            if (!((Curve)e.GetCurve()).IsLine()) continue;
            var pa = (double[])v0.GetPoint(); var pb = (double[])v1.GetPoint();
            var a = Flip(pa[0] / MM, pa[1] / MM, pa[2] / MM);
            var b = Flip(pb[0] / MM, pb[1] / MM, pb[2] / MM);
            if (match(a, b)) result.Add(e);
        }
        return result;
    }

    /// <summary>Edges parallel to an axis (0 = X, 1 = Y, 2 = Z).</summary>
    public static List<Edge> EdgesAlong(Body2 body, int axis) =>
        LinearEdges(body, (a, b) => Enumerable.Range(0, 3).All(i => i == axis || Math.Abs(a[i] - b[i]) < 1e-6));

    /// <summary>The planar face with the given outward (design) normal that lies furthest along it.</summary>
    public static Face2 OuterPlanarFace(Body2 body, double nx, double ny, double nz)
    {
        nz = -nz;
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

    /// <summary>
    /// The largest planar face with the given outward (design) normal lying at `at` mm along that
    /// normal, e.g. (0,0,1) at 2.4 is a face at design Z=2.4 facing into the case.
    /// </summary>
    public static Face2 PlanarFaceAt(Body2 body, double nx, double ny, double nz, double atMm)
    {
        double dnz = nz;
        nz = -nz; // to model; distance along the normal is the same in both frames
        Face2? best = null;
        double bestArea = 0;
        foreach (Face2 f in (object[])body.GetFaces())
        {
            var n = (double[])f.Normal;
            if (Math.Abs(n[0] - nx) > 1e-6 || Math.Abs(n[1] - ny) > 1e-6 || Math.Abs(n[2] - nz) > 1e-6) continue;
            var box = (double[])f.GetBox();
            double d = (box[3] * nx + box[4] * ny + box[5] * nz) / MM;
            if (Math.Abs(d - atMm) > 1e-4) continue;
            double area = f.GetArea();
            if (area > bestArea) { bestArea = area; best = f; }
        }
        return best ?? throw new InvalidOperationException($"No planar face with normal ({nx}, {ny}, {dnz}) at {atMm} mm.");
    }

    /// <summary>Sketch on the planar face with outward normal n lying at `at` mm along n; geometry in model mm.</summary>
    public static void SketchOn(SldWorks app, ModelDoc2 doc, (double X, double Y, double Z) n, double at, Action<ModelSketch> draw)
    {
        SelectEntities(doc, [PlanarFaceAt(SolidBody(doc), n.X, n.Y, n.Z, at)]);
        using var s = new ModelSketch(app, doc);
        draw(s);
    }

    public static readonly (double, double, double) PX = (1, 0, 0), NX = (-1, 0, 0), PY = (0, 1, 0), NY = (0, -1, 0), PZ = (0, 0, 1), NZ = (0, 0, -1);

    public static List<Edge> FaceEdges(Face2 face) => ((object[])face.GetEdges()).Cast<Edge>().ToList();

    /// <summary>Circular edges of the given radius (mm) whose centre satisfies the predicate (centre in mm).</summary>
    public static List<Edge> CircularEdges(Body2 body, double radiusMm, Func<double[], bool>? where = null)
    {
        var result = new List<Edge>();
        foreach (Edge e in (object[])body.GetEdges())
        {
            var curve = (Curve)e.GetCurve();
            if (!curve.IsCircle()) continue;
            var cp = (double[])curve.CircleParams; // centre xyz, axis xyz, radius
            if (Math.Abs(cp[6] / MM - radiusMm) > 1e-4) continue;
            var centre = Flip(cp[0] / MM, cp[1] / MM, cp[2] / MM);
            if (where is null || where(centre)) result.Add(e);
        }
        return result;
    }

    /// <summary>Equal-distance 45° chamfer on the currently selected edges.</summary>
    public static Feature Chamfer(ModelDoc2 doc, double distMm)
    {
        var f = doc.FeatureManager.InsertFeatureChamfer(
            0, (int)swChamferType_e.swChamferAngleDistance, distMm * MM, Math.PI / 4, 0, 0, 0, 0);
        return f ?? throw new InvalidOperationException("Chamfer failed.");
    }

    /// <summary>Shell the body, removing the currently selected face(s).</summary>
    public static void Shell(ModelDoc2 doc, double thicknessMm)
    {
        int before = ((FeatureManager)doc.FeatureManager).GetFeatureCount(true);
        doc.InsertFeatureShell(thicknessMm * MM, false);
        if (((FeatureManager)doc.FeatureManager).GetFeatureCount(true) == before)
            throw new InvalidOperationException("Shell failed.");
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

    /// <summary>Cut of the active (just-closed) sketch into the material, blind or (depth null) through all.</summary>
    public static Feature Cut(ModelDoc2 doc, double? depthMm, bool flip = false)
    {
        int end = depthMm is null ? (int)swEndConditions_e.swEndCondThroughAll : (int)swEndConditions_e.swEndCondBlind;
        var f = doc.FeatureManager.FeatureCut4(
            true, false, flip,
            end, 0, (depthMm ?? 0) * MM, 0,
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

    /// <summary>
    /// Publishes a part: STEP, 3MF and an isometric PNG go to outDir (committed); the native
    /// SLDPRT goes to outDir/sldprt (git-ignored, regenerable, Makers-watermarked).
    /// </summary>
    public static void Export(SldWorks app, ModelDoc2 doc, string outDir, string name, (double X, double Y, double Z)? isoFrom = null)
    {
        app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swStepAP, 214);
        foreach (var path in new[]
        {
            Path.Combine(outDir, "sldprt", name + ".SLDPRT"),
            Path.Combine(outDir, name + ".step"),
            Path.Combine(outDir, name + ".3mf"),
        })
        {
            SaveAs(doc, path);
            Log($"wrote {Path.GetRelativePath(outDir, path)} ({new FileInfo(path).Length:N0} bytes)");
        }
        // Default picture: from front-right-above.
        var v = isoFrom ?? (0.6, 0.5, -1.0);
        SaveViewAlong(app, doc, Path.Combine(outDir, name + ".png"), v.X, v.Y, v.Z);
        Log($"wrote {name}.png");
    }

    /// <summary>
    /// PNG of the model seen from direction (dx,dy,dz) in design coordinates: the viewer sits at
    /// +dir looking back at the origin, e.g. (0,0,-1) is the front view. `up` is the screen-up hint.
    /// </summary>
    public static void SaveViewAlong(SldWorks app, ModelDoc2 doc, string path, double dx, double dy, double dz, double upX = 0, double upY = 1, double upZ = 0)
    {
        var view = (ModelView)doc.ActiveView;
        // Orientation3 columns are the view's X (right), Y (up) and Z (toward viewer) axes in model
        // space (rows give a transposed, i.e. mirrored-direction, view; axis-aligned views can't tell).
        double[] z = Normalize(Flip(dx, dy, dz));
        double[] y0 = Flip(upX, upY, upZ);
        double dot = y0[0] * z[0] + y0[1] * z[1] + y0[2] * z[2];
        double[] y = Normalize([y0[0] - dot * z[0], y0[1] - dot * z[1], y0[2] - dot * z[2]]);
        double[] x = [y[1] * z[2] - y[2] * z[1], y[2] * z[0] - y[0] * z[2], y[0] * z[1] - y[1] * z[0]];
        var math = (MathUtility)app.GetMathUtility();
        double[] data = [x[0], y[0], z[0], x[1], y[1], z[1], x[2], y[2], z[2], 0, 0, 0, 1, 0, 0, 0];
        view.Orientation3 = (MathTransform)math.CreateTransform(data);
        doc.ViewZoomtofit2();
        doc.GraphicsRedraw2();
        SaveAs(doc, path);
    }

    static double[] Normalize(double[] v)
    {
        double n = Math.Sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
        return [v[0] / n, v[1] / n, v[2] / n];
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
