using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

internal static class PackChecks
{
    private static readonly string[] Expected = {
        "SML_3.12.0", "SatisfactoryPlus_2026.3.489", "InfiniteZoop_1.11.2", "RoadMaker_1.4.0",
        "AB_FluidExtras_1.0.13", "FicsitFarming_2026.3.18", "KAPI_2026.3.506", "KBFL_2026.4.661",
        "KDataForge_2026.4.582", "KLib_2026.3.512", "KPatchwork_2026.4.97", "KPrivateCodeLib_2026.3.514",
        "KUI_2026.3.511", "ModularUI_2026.3.8", "RefinedPower_2026.3.28", "RefinedRDApi_2026.3.12",
        "RefinedRDLib_2026.3.44"
    };

    public static void Run(string scratch, string sourceCache, string factoryLiveArchive)
    {
        string work = Path.Combine(scratch, "work");
        string cache = Directory.CreateDirectory(Path.Combine(work, "mod-cache")).FullName;
        foreach (string pin in Expected)
        {
            string file = pin + "_Windows.zip";
            File.Copy(Path.Combine(sourceCache, file), Path.Combine(cache, file));
        }

        string game = Path.Combine(scratch, "Game");
        string mods = Path.Combine(game, "FactoryGame", "Mods");
        string bridge = Path.Combine(mods, "FactoryLive");
        Action<string> report = Console.WriteLine;
        var token = CancellationToken.None;
        // A browser may supply a generic file name. Keep the bad cache entry as a competing candidate.
        string manual = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModDownloads");
        bool hadFolder = Directory.Exists(manual);
        Directory.CreateDirectory(manual);
        string alternate = Path.Combine(manual, "download (" + Guid.NewGuid().ToString("N") + ").zip");
        string original = Path.Combine(cache, "KPatchwork_2026.4.97_Windows.zip");
        File.Move(original, alternate);
        try
        {
            File.WriteAllText(original, "wrong zip");
            ModPack.Install(mods, work, null, report, token);
        }
        finally
        {
            File.Delete(original);
            File.Move(alternate, original);
            if (!hadFolder && !Directory.EnumerateFileSystemEntries(manual).Any()) Directory.Delete(manual);
        }
        string[] descriptors = Directory.GetFiles(mods, "*.uplugin", SearchOption.AllDirectories);
        Check(descriptors.Length == Expected.Length && !Directory.Exists(bridge), "Unexpected fresh install.");
        foreach (string pin in Expected)
        {
            string name = pin.Substring(0, pin.LastIndexOf('_')) + ".uplugin";
            string installed = descriptors.Single(file => Path.GetFileName(file) == name);
            using (var zip = ZipFile.OpenRead(Path.Combine(cache, pin + "_Windows.zip")))
            using (var input = zip.GetEntry(name).Open())
            using (var expected = new MemoryStream())
            {
                input.CopyTo(expected);
                Check(Matches(installed, expected.ToArray()), "Wrong descriptor for " + pin);
            }
        }
        File.WriteAllText(Path.Combine(mods, ".sfplus-mods"), "LumiCon SFPlus CL517554 setup build 1");

        string sml = Path.Combine(mods, "SML", "SML.uplugin");
        string plus = Path.Combine(mods, "GameFeatures", "SatisfactoryPlus", "SatisfactoryPlus.uplugin");
        string custom = Path.Combine(Path.GetDirectoryName(plus), "extra.txt");
        File.WriteAllText(custom, "keep me");
        byte[] originalSml = File.ReadAllBytes(sml);
        byte[] originalPlus = File.ReadAllBytes(plus);
        byte[] changed = (byte[])originalPlus.Clone();
        changed[0] ^= 1;
        File.Move(sml, Path.Combine(scratch, "removed.uplugin"));
        File.WriteAllBytes(plus, changed);
        using (File.Open(plus, FileMode.Open, FileAccess.Read, FileShare.Read))
            Tests.Expect<IOException>(() => ModPack.Repair(mods, work, report, token));
        Check(!File.Exists(sml) && Matches(plus, changed), "A locked file left the install partially repaired.");
        ModPack.Repair(mods, work, report, token);
        Check(Matches(sml, originalSml) && Matches(plus, originalPlus), "Missing or damaged file was not repaired.");
        string backup = Directory.GetFiles(work, "*", SearchOption.AllDirectories).Single(f => Matches(f, changed));
        Directory.Move(cache, Path.Combine(scratch, "held-cache"));
        DateTime repaired = File.GetLastWriteTimeUtc(plus);
        ModPack.Repair(mods, work, report, token);
        Check(File.GetLastWriteTimeUtc(plus) == repaired && Matches(backup, changed), "Repeat repair rewrote files.");
        Check(Directory.GetFiles(work, "*", SearchOption.AllDirectories).Length == 1, "Unexpected downloads or backups.");

        string descriptor = Path.Combine(bridge, "FactoryLive.uplugin");
        Setup.ConfigureFactoryLive(scratch, game, factoryLiveArchive, report, token);
        Check(File.ReadAllText(descriptor).Contains("2.0.0"), "Wrong Factory Live version.");
        File.WriteAllText(Path.Combine(bridge, "extra.txt"), "keep this too");
        Setup.ConfigureFactoryLive(scratch, game, factoryLiveArchive, report, token);
        Check(File.ReadAllText(Path.Combine(bridge, "extra.txt")) == "keep this too", "Repeat install replaced Factory Live.");
        Setup.ConfigureFactoryLive(scratch, game, null, report, token);
        string saved = Directory.GetFiles(Path.Combine(scratch, ".setup"), "extra.txt", SearchOption.AllDirectories).Single();
        Check(!Directory.Exists(bridge) && File.ReadAllText(saved) == "keep this too", "Disable lost the previous copy.");
        Setup.ConfigureFactoryLive(scratch, game, null, report, token);
        Setup.ConfigureFactoryLive(scratch, game, factoryLiveArchive, report, token);
        Check(File.Exists(descriptor) && File.Exists(saved) && File.ReadAllText(custom) == "keep me",
            "Re-enable lost installed files or backups.");
        Console.WriteLine("PASS: 17 pinned mods, manual ZIP fallback, locked-file rollback, repair, backups, offline rerun and Factory Live options.");
    }

    private static bool Matches(string path, byte[] bytes)
    {
        return new FileInfo(path).Length == bytes.Length && File.ReadAllBytes(path).SequenceEqual(bytes);
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
