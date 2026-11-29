using System.Text.RegularExpressions;

namespace Disco;

public record DialogueEntry
{
    public required string ArticyId  { get; init; }
    public required string TermType  { get; init; }
    public required string ConvTitle { get; init; }
    public required string Actor     { get; init; }
    public required string En        { get; init; }
    public required string Zh        { get; set;  }
}

public static class TsvIO
{
    public static List<DialogueEntry> ReadDir(string dataDir)
    {
        var entries = new List<DialogueEntry>();
        foreach (var path in Directory.EnumerateFiles(dataDir, "*.tsv"))
        {
            foreach (var line in File.ReadLines(path).Skip(1))
            {
                var parts = line.Split('\t');
                if (parts.Length < 6)
                    continue;
                entries.Add(new DialogueEntry
                {
                    ArticyId  = parts[0].Trim(),
                    TermType  = parts[1].Trim(),
                    ConvTitle = parts[2].Trim(),
                    Actor     = parts[3].Trim(),
                    En        = parts[4],
                    Zh        = Unescape(parts[5])
                });
            }
        }
        return entries;
    }

    public static string Escape(string s) =>
        s.Replace("\t", " ").Replace("\n", "\\n");

    public static string Unescape(string s) =>
        s.Replace("\\n", "\n").Replace("\\t", "\t");
}

public static partial class TermKey
{
    [GeneratedRegex(@"(0x[0-9A-Fa-f]+)")]
    private static partial Regex ArticyIdRegex();

    public static bool TryParse(string termKey, out string articyId, out string termType)
    {
        var match = ArticyIdRegex().Match(termKey);
        if (!match.Success)
        {
            articyId = "";
            termType = "";
            return false;
        }

        articyId = match.Groups[1].Value;
        termType = termKey.Split('/', 2)[0];
        return true;
    }
}

public static class RepositoryRoot
{
    public static string? Find()
    {
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "assets", "lockits", "chinese_0")))
                return dir.FullName;
        return null;
    }
}

public static class BaselinePaths
{
    public static string AssetsDir(string rootDir) =>
        Path.Combine(rootDir, "assets");

    public static string ChineseBundlePath(string rootDir) =>
        Path.Combine(AssetsDir(rootDir), "lockits", "chinese_0");

    public static string DialogueBundlePath(string rootDir) =>
        Directory.GetFiles(AssetsDir(rootDir), "dialoguebundle*") switch
        {
            [] => throw new FileNotFoundException("No dialoguebundle found in assets"),
            [var bundle] => bundle,
            _ => throw new InvalidDataException("Multiple dialoguebundles found in assets")
        };

    public static string BuildPath(string rootDir) =>
        Path.Combine(rootDir, "build", "chinese");

    public static string DiffPath(string rootDir) =>
        Path.Combine(rootDir, "build", "diff.md");
}
