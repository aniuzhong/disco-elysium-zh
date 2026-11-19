if (args.Length != 1)
{
    PrintUsage();
    return;
}

var command = args[0].ToLowerInvariant();
if (command is not ("extract" or "build" or "diff"))
{
    Console.WriteLine($"Unknown: {args[0]}");
    PrintUsage();
    return;
}

var root = TryFindRoot() ?? throw new("Root not found");
switch (command)
{
    case "extract": Disco.Extract.Run(root); break;
    case "build":   Disco.Build.Run(root);   break;
    case "diff":    Disco.Diff.Run(root);    break;
}

static void PrintUsage()
{
    Console.WriteLine("Usage: dotnet run -- <command>");
    Console.WriteLine("  extract   Extract EN+ZH to data/<area>.tsv");
    Console.WriteLine("  build     Build build/chinese from data/*.tsv");
    Console.WriteLine("  diff      Compare current translations with original, write build/diff.md");
}

static string? TryFindRoot()
{
    var d = Environment.CurrentDirectory;
    while (d != null)
    {
        if (File.Exists(Path.Combine(d, "assets", "lockits", "chinese_0")))
            return d;
        var parent = Path.GetDirectoryName(d);
        if (parent == d)
            break;
        d = parent;
    }
    return null;
}
