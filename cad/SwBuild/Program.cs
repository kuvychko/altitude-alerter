using SwBuild;

string command = args.Length > 0 ? args[0] : "help";
string cadDir = FindCadDir();

switch (command)
{
    case "spike":
        var app = Sw.Connect();
        Console.WriteLine($"Connected to SOLIDWORKS {app.RevisionNumber()}");
        Spike.Run(app, Path.Combine(cadDir, "out", "scratch"));
        Console.WriteLine("Spike OK");
        return 0;

    default:
        Console.WriteLine("usage: SwBuild <command>\n  spike   build a test block and export SLDPRT/STEP/STL/3MF/PNG to cad/out/scratch");
        return command == "help" ? 0 : 2;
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
