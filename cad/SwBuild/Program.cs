using SwBuild;

string command = args.Length > 0 ? args[0] : "help";
string cadDir = FindCadDir();
string outDir = Path.Combine(cadDir, "out");

switch (command)
{
    case "spike":
        Spike.Run(Connect(), Path.Combine(outDir, "scratch"));
        Console.WriteLine("Spike OK");
        return 0;

    case "check":
        Console.WriteLine(new Layout(Params.Load(Path.Combine(cadDir, "params.json"))));
        Console.WriteLine("params.json OK");
        return 0;

    case "front":
    case "lid":
    case "baycover":
    case "all":
    {
        var layout = new Layout(Params.Load(Path.Combine(cadDir, "params.json")));
        Console.WriteLine(layout);
        var app = Connect();
        Shell.CloseLeftovers(app, Path.Combine(outDir, "sldprt"));   // the review assembly holds the part files
        if (command is "front" or "all") Front.Build(app, layout, outDir);
        if (command is "lid" or "all") Lid.Build(app, layout, outDir);
        if (command is "baycover" or "all") BayCover.Build(app, layout, outDir);
        Console.WriteLine($"{command} OK");
        return 0;
    }

    case "coupon":
        Coupon.Build(Connect(), Params.Load(Path.Combine(cadDir, "params.json")), outDir);
        Console.WriteLine("Coupon OK");
        return 0;

    case "shell":
    {
        var layout = new Layout(Params.Load(Path.Combine(cadDir, "params.json")));
        Shell.Build(Connect(), layout, outDir);
        Console.WriteLine("shell OK");
        return 0;
    }

    case "fit":
    {
        var layout = new Layout(Params.Load(Path.Combine(cadDir, "params.json")));
        var app = Connect();
        Shell.CloseLeftovers(app, Path.Combine(outDir, "sldprt"));
        int n = Fit.Run(app, layout, outDir, probe: args.Contains("--probe"));
        Console.WriteLine(n == 0 ? "Fit OK" : "Fit FAILED");
        return n == 0 ? 0 : 1;
    }

    default:
        Console.WriteLine("""
            usage: SwBuild <command>
              check    validate cad/params.json design rules (no SOLIDWORKS needed)
              coupon   build the fit-test coupon into cad/out
              all      build front, lid and bay cover (or: front, lid, baycover)
              fit      interference check of parts + module proxies (--probe: self-test)
              shell    review assembly with exploded view, left open in SOLIDWORKS
              spike    build a test block into cad/out/scratch
            """);
        return command == "help" ? 0 : 2;
}

static SolidWorks.Interop.sldworks.SldWorks Connect()
{
    var app = Sw.Connect();
    Console.WriteLine($"Connected to SOLIDWORKS {app.RevisionNumber()}");
    return app;
}

// cad/ is the directory that contains SwBuild/; walk up from the working directory to find it.
static string FindCadDir()
{
    for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
    {
        if (Directory.Exists(Path.Combine(dir.FullName, "SwBuild"))) return dir.FullName;
        if (Directory.Exists(Path.Combine(dir.FullName, "cad", "SwBuild"))) return Path.Combine(dir.FullName, "cad");
    }
    throw new DirectoryNotFoundException("Run from inside the altitude-alerter repository.");
}
