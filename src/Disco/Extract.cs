using System.Text;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Disco;

public static class Extract
{
    const string DataDir = "data";
    static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    public static void Run(string rootDir)
    {
        var dialogueBundlePath = BaselinePaths.DialogueBundlePath(rootDir);
        var chineseBundlePath = BaselinePaths.ChineseBundlePath(rootDir);

        Console.WriteLine($"Dialogue bundle: {Path.GetFileName(dialogueBundlePath)}");
        Console.WriteLine($"Chinese bundle:  {Path.GetFileName(chineseBundlePath)}");

        var entries = ExtractEntries(
            dialogueBundlePath, chineseBundlePath, out var zhTerms, out var matched);

        Console.WriteLine($"  EN entries: {entries.Count:N0}");
        Console.WriteLine($"  ZH terms:   {zhTerms.Count:N0}");
        Console.WriteLine($"  Matched:    {matched:N0} / {entries.Count:N0} ({matched * 100.0 / entries.Count:F1}%)");

        var outputDir = Path.Combine(rootDir, DataDir);
        Directory.CreateDirectory(outputDir);

        // Remove old TSV files
        foreach (var f in Directory.GetFiles(outputDir, "*.tsv"))
            File.Delete(f);

        // Group by convTitle prefix
        int fileCount = 0;
        foreach (var group in entries.GroupBy(e => Prefix(e.ConvTitle)).OrderBy(g => g.Key))
        {
            var filePath = Path.Combine(outputDir, $"{SanitizeFileName(group.Key)}.tsv");
            using var writer = new StreamWriter(filePath, false, new UTF8Encoding(true));
            writer.WriteLine("ArticyId\tTermType\tConvTitle\tActor\tEn\tZh");
            foreach (var e in group.OrderBy(e => e.ConvTitle).ThenBy(e => e.ArticyId).ThenBy(e => e.TermType))
            {
                writer.WriteLine($"{e.ArticyId}\t{e.TermType}\t{e.ConvTitle}\t{e.Actor}\t{TsvIO.Escape(e.En)}\t{TsvIO.Escape(e.Zh)}");
            }
            fileCount++;
        }

        Console.WriteLine($"\nOutput: {fileCount} files -> {outputDir}");
    }

    public static List<DialogueEntry> ExtractEntries(
        string dialogueBundlePath,
        string chineseBundlePath,
        out Dictionary<(string ArticyId, string TermType), string> zhTerms,
        out int matched)
    {
        var manager = new AssetsManager();
        try
        {
            var entries = ExtractEnglish(manager, dialogueBundlePath);
            zhTerms = ExtractChinese(manager, chineseBundlePath);
            matched = Merge(entries, zhTerms);
            return entries;
        }
        finally
        {
            manager.UnloadAll();
        }
    }

    static int Merge(
        List<DialogueEntry> entries,
        Dictionary<(string ArticyId, string TermType), string> zhMap)
    {
        int matched = 0;
        foreach (var entry in entries)
        {
            if (zhMap.TryGetValue((entry.ArticyId, entry.TermType), out var zh))
            {
                entry.Zh = zh;
                matched++;
            }
        }
        return matched;
    }

    static List<DialogueEntry> ExtractEnglish(AssetsManager manager, string bundlePath)
    {
        var bunInst = manager.LoadBundleFile(bundlePath, true);
        var afileInst = manager.LoadAssetsFileFromBundle(bunInst, 0, false);

        var deField = afileInst.file.Metadata.AssetInfos
            .Select(info => manager.GetBaseField(afileInst, info))
            .FirstOrDefault(bf => bf != null && bf["m_Name"].AsString == "Disco Elysium")
            ?? throw new InvalidDataException("Disco Elysium MonoBehaviour not found in dialogue bundle");

        var actors = new Dictionary<int, string>();
        foreach (var actor in deField["actors"]["Array"].Children)
        {
            var id = actor["id"].AsInt;
            var name = GetFieldValue(actor["fields"]["Array"], "Name") ?? "";
            actors[id] = name;
        }

        Console.WriteLine($"  Actors: {actors.Count}");

        var entries = new List<DialogueEntry>();
        foreach (var conv in deField["conversations"]["Array"].Children)
        {
            var convTitle = GetFieldValue(conv["fields"]["Array"], "Title") ?? "";

            foreach (var entry in conv["dialogueEntries"]["Array"].Children)
            {
                var ef = entry["fields"]["Array"];
                var articyId = GetFieldValue(ef, "Articy Id");

                if (string.IsNullOrEmpty(articyId) || articyId == "0x0000000000000000")
                    continue;

                var actorIdStr = GetFieldValue(ef, "Actor") ?? "";
                var actorName = int.TryParse(actorIdStr, out var actorId)
                    && actors.TryGetValue(actorId, out var an)
                        ? an
                        : "";

                void AddEntry(string termType, string? text)
                {
                    if (string.IsNullOrEmpty(text))
                        return;
                    entries.Add(new DialogueEntry
                    {
                        ArticyId = articyId,
                        TermType = termType,
                        ConvTitle = convTitle,
                        Actor = actorName,
                        En = text,
                        Zh = ""
                    });
                }

                // Primary: Dialogue Text (with Menu Text fallback for entries lacking dialogue text)
                AddEntry("Dialogue Text",
                    GetFieldValue(ef, "Dialogue Text") ?? GetFieldValue(ef, "Menu Text"));

                // Alternates and tooltips — each comes from a same-named PixelCrushers field
                for (int i = 1; i <= 4; i++)
                    AddEntry($"Alternate{i}", GetFieldValue(ef, $"Alternate{i}"));

                for (int i = 1; i <= 10; i++)
                    AddEntry($"tooltip{i}", GetFieldValue(ef, $"tooltip{i}"));
            }
        }

        return entries;
    }

    public static Dictionary<(string ArticyId, string TermType), string> ExtractChinese(
        AssetsManager manager, string bundlePath)
    {
        var bunInst = manager.LoadBundleFile(bundlePath, true);
        var afileInst = manager.LoadAssetsFileFromBundle(bunInst, 0, false);

        var zhMap = new Dictionary<(string ArticyId, string TermType), string>();

        foreach (var info in afileInst.file.Metadata.AssetInfos)
        {
            var bf = manager.GetBaseField(afileInst, info);
            if (bf == null)
                continue;

            var mSource = bf["mSource"];
            if (mSource.IsDummy || mSource["mTerms"].IsDummy)
                continue;

            foreach (var term in mSource["mTerms"]["Array"].Children)
            {
                if (!TermKey.TryParse(term["Term"].AsString, out var articy, out var termType))
                    continue;

                var langs = term["Languages"]["Array"];
                var zh = langs.Children.Count > 0 ? langs.Children[0].AsString : "";
                zhMap.TryAdd((articy, termType), zh);
            }
        }

        return zhMap;
    }

    /// PixelCrushers field arrays use {title, value} pairs.
    static string? GetFieldValue(AssetTypeValueField fieldsArray, string targetTitle) =>
        fieldsArray.Children.Find(f => f["title"].AsString == targetTitle)?["value"].AsString;

    static string Prefix(string convTitle)
    {
        var idx = convTitle.IndexOf(" / ", StringComparison.Ordinal);
        return idx > 0 ? convTitle[..idx] : "_other";
    }

    static string SanitizeFileName(string prefix) =>
        new string(prefix.Select(c => Array.IndexOf(InvalidFileNameChars, c) >= 0 ? '_' : c).ToArray())
            .Trim();
}
