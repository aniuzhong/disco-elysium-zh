using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Xunit;

namespace Disco.Tests.Fidelity;

public partial class PipelineConsistency
{
    private static readonly string RootDir = FindRootDir();
    private static string DialoguePath() =>
        Directory.GetFiles(Path.Combine(RootDir, "assets"), "dialoguebundle*")[0];
    private static string ChinesePath() =>
        Path.Combine(RootDir, "assets", "lockits", "chinese_0");

    [Fact]
    public void Test1_ExtractFidelity()
    {
        var expected = TsvIO.ReadDir(Path.Combine(RootDir, "data"))
            .OrderBy(e => e.ConvTitle).ThenBy(e => e.ArticyId).ThenBy(e => e.TermType)
            .ToList();

        var manager = new AssetsManager();
        var zhMap = Extract.ExtractChinese(manager, ChinesePath());
        manager.UnloadAll();

        var actual = Extract.ExtractEntries(DialoguePath(), ChinesePath())
            .OrderBy(e => e.ConvTitle).ThenBy(e => e.ArticyId).ThenBy(e => e.TermType)
            .ToList();

        Assert.Equal(expected.Count, actual.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i].ArticyId, actual[i].ArticyId);
            Assert.Equal(expected[i].TermType, actual[i].TermType);
            Assert.Equal(expected[i].ConvTitle, actual[i].ConvTitle);
            Assert.Equal(expected[i].Actor, actual[i].Actor);
            Assert.Equal(expected[i].En.Replace("\\n", "\n").Replace("\\t", "\t"), actual[i].En);

            var key = (actual[i].ArticyId, actual[i].TermType);
            Assert.True(zhMap.ContainsKey(key) || expected[i].Zh.Length == 0);
            Assert.Equal(zhMap.GetValueOrDefault(key, ""), actual[i].Zh);
        }
    }

    [Fact]
    public void Test2_DataLayerIdentity()
    {
        // dec(B(T0, C0)) == dec(C0): all I2 terms preserved after identity build
        var chinesePath = ChinesePath();
        var origTerms = ExtractI2Terms(chinesePath);

        var manager = new AssetsManager();
        var bunInst = manager.LoadBundleFile(chinesePath, true);
        var bun = bunInst.file;

        using var ms = new MemoryStream();
        using (var writer = new AssetsFileWriter(ms))
            bun.Write(writer);
        var builtBytes = ms.ToArray();
        manager.UnloadAll();

        var rebuiltTerms = ExtractI2Terms(builtBytes);

        Assert.Equal(origTerms.Count, rebuiltTerms.Count);
        foreach (var kv in origTerms)
            Assert.Equal(kv.Value, rebuiltTerms[kv.Key]);
    }

    [Fact]
    public void Test3_EditSurvival()
    {
        // (a) edits survive B  (b) unedited unchanged  (c) B is stable
        var chinesePath = ChinesePath();
        var origTerms = ExtractI2Terms(chinesePath);
        var keys = origTerms.Keys.OrderBy(k => k).ToList();
        var a = keys[100];
        var b = keys[200];

        var edited = new Dictionary<(string, string), string>(origTerms)
        {
            [a] = "[TEST A] " + origTerms[a],
            [b] = origTerms[b] + " [TEST B]"
        };

        var built1 = BuildWithEdits(chinesePath, edited);
        Assert.NotNull(built1);
        var round1 = ExtractI2Terms(built1);

        Assert.Equal(edited[a], round1[a]);
        Assert.Equal(edited[b], round1[b]);
        foreach (var kv in origTerms)
            if (!kv.Key.Equals(a) && !kv.Key.Equals(b))
                Assert.Equal(kv.Value, round1[kv.Key]);

        var built2 = BuildWithEdits(chinesePath, round1);
        Assert.NotNull(built2);
        var round2 = ExtractI2Terms(built2);
        foreach (var kv in round1)
            Assert.Equal(kv.Value, round2[kv.Key]);
    }

    // ── Helpers ──

    private static Dictionary<(string ArticyId, string TermType), string> ExtractI2Terms(string bundlePath)
    {
        using var fs = File.OpenRead(bundlePath);
        return ExtractI2Terms(ReadAllBytes(fs));
    }

    private static Dictionary<(string ArticyId, string TermType), string> ExtractI2Terms(byte[] bundleBytes)
    {
        var manager = new AssetsManager();
        using var ms = new MemoryStream(bundleBytes);
        var bunInst = manager.LoadBundleFile(ms, "temp.bundle", true);
        var afileInst = manager.LoadAssetsFileFromBundle(bunInst, 0, false);
        var terms = new Dictionary<(string, string), string>();
        foreach (var info in afileInst.file.Metadata.AssetInfos)
        {
            var bf = manager.GetBaseField(afileInst, info);
            if (bf == null) continue;
            var ms2 = bf["mSource"];
            if (ms2.IsDummy || ms2["mTerms"].IsDummy) continue;
            foreach (var term in ms2["mTerms"]["Array"].Children)
            {
                var key = term["Term"].AsString;
                var m = ArticyRegex().Match(key);
                if (!m.Success) continue;
                var art = m.Groups[1].Value;
                var termType = key.Split('/')[0];
                var val = term["Languages"]["Array"].Children.Count > 0
                    ? term["Languages"]["Array"].Children[0].AsString : "";
                var pair = (art, termType);
                if (!terms.ContainsKey(pair))
                    terms[pair] = val;
            }
        }
        manager.UnloadAll();
        return terms;
    }

    private static byte[]? BuildWithEdits(string bundlePath,
        Dictionary<(string ArticyId, string TermType), string> translations)
    {
        var outputPath = Path.Combine(Path.GetTempPath(), $"disco-test-{Guid.NewGuid():N}.bundle");
        try
        {
            if (Build.Apply(translations, bundlePath, outputPath) == 0)
                return null;
            return File.ReadAllBytes(outputPath);
        }
        finally
        {
            if (File.Exists(outputPath))
                File.Delete(outputPath);
        }
    }

    [GeneratedRegex(@"(0x[0-9A-Fa-f]+)")]
    private static partial Regex ArticyRegex();

    private static byte[] ReadAllBytes(Stream s)
    {
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string FindRootDir()
    {
        var dir = Environment.CurrentDirectory;
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir, "assets", "lockits", "chinese_0"))) return dir;
            var p = Path.GetDirectoryName(dir);
            if (p == dir) break;
            dir = p;
        }
        throw new("Root not found");
    }
}
