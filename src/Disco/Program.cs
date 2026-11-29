if (args is not [var arg])
{
    PrintUsage();
    return;
}

var command = arg.ToLowerInvariant();
if (command is not ("extract" or "build" or "diff"))
{
    Console.WriteLine($"Unknown: {arg}");
    PrintUsage();
    return;
}

var root = Disco.RepositoryRoot.Find() ?? throw new("Root not found");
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
