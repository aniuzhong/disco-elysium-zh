using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace Disco;

public static class Build
{
    public static void Run(string rootDir)
    {
        var dataDir = Path.Combine(rootDir, "data");
        var chineseBundlePath = BaselinePaths.ChineseBundlePath(rootDir);
        var outputPath = BaselinePaths.BuildPath(rootDir);

        Console.WriteLine($"Loading translations: {dataDir}");
        var entries = TsvIO.ReadDir(dataDir);
        var trans = new Dictionary<(string ArticyId, string TermType), string>();
        foreach (var e in entries)
            if (!string.IsNullOrEmpty(e.Zh))
                trans[(e.ArticyId, e.TermType)] = e.Zh;
        Console.WriteLine($"  {trans.Count:N0} entries");

        Console.WriteLine($"Loading original bundle: {chineseBundlePath}");
        var updated = Apply(trans, chineseBundlePath, outputPath);

        if (updated == 0)
        {
            Console.WriteLine("  No changes.");
            return;
        }

        var outSize = new FileInfo(outputPath).Length;
        Console.WriteLine($"\nSaved: {outputPath} ({outSize:N0} bytes)");
        Console.WriteLine($"Total terms updated: {updated}");
    }

    public static int Apply(
        IReadOnlyDictionary<(string ArticyId, string TermType), string> translations,
        string chineseBundlePath,
        string outputPath)
    {
        var manager = new AssetsManager();
        try
        {
            var bunInst = manager.LoadBundleFile(chineseBundlePath, true);
            var bun = bunInst.file;
            var afileInst = manager.LoadAssetsFileFromBundle(bunInst, 0, false);
            var afile = afileInst.file;

            int updated = 0;
            foreach (var info in afile.Metadata.AssetInfos)
            {
                var bf = manager.GetBaseField(afileInst, info);
                if (bf == null) continue;

                var mName = bf["m_Name"].AsString;
                if (mName != "DialoguesLockitChinese" && mName != "GeneralLockitChinese")
                    continue;

                int localUpdated = 0;

                foreach (var term in bf["mSource"]["mTerms"]["Array"].Children)
                {
                    if (!TermKey.TryParse(term["Term"].AsString, out var articy, out var termType))
                        continue;

                    if (!translations.TryGetValue((articy, termType), out var newZh))
                        continue;

                    var langs = term["Languages"]["Array"];
                    var oldZh = langs.Children.Count > 0 ? langs.Children[0].AsString : "";
                    if (oldZh != newZh)
                    {
                        langs.Children[0].AsString = newZh;
                        localUpdated++;
                    }
                }

                if (localUpdated > 0)
                {
                    info.SetNewData(bf.WriteToByteArray(false));
                    Console.WriteLine($"  {mName}: {localUpdated} terms updated");
                    updated += localUpdated;
                }
            }

            if (updated == 0)
                return 0;

            bun.BlockAndDirInfo.DirectoryInfos[0].SetNewData(afile);

            var outputDir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(outputDir))
                Directory.CreateDirectory(outputDir);

            using (var writer = new AssetsFileWriter(outputPath))
            {
                bun.Write(writer);
            }

            return updated;
        }
        finally
        {
            manager.UnloadAll();
        }
    }
}
