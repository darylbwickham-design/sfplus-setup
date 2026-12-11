using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

internal static class ModPack
{
    private const long MaxDownloadBytes = 1024L * 1024 * 1024;
    private const long MaxExpandedBytes = 2L * 1024 * 1024 * 1024;
    private const string PinnedGameVersion = ">=517554 <517555";

    private sealed class Pin
    {
        public readonly string Name;
        public readonly string Version;
        public readonly string VersionId;
        public readonly string Sha256;
        public readonly bool GameFeature;

        public Pin(string name, string version, string versionId, string sha256, bool gameFeature)
        {
            Name = name;
            Version = version;
            VersionId = versionId;
            Sha256 = sha256;
            GameFeature = gameFeature;
        }
    }

    // The active CL 517554 Plus 1.2 profile's exact Windows package pins.
    private static readonly Pin[] Pins = {
        new Pin("SML", "3.12.0", "74YqQBq2KJKN77", "ff2f1d5a5d7af5f2fe896305cf6389cf7f2200e392975f5e11a20a67146107af", false),
        new Pin("SatisfactoryPlus", "2026.3.489", "3DyxKZ3vWEZaEE", "b8fec52509198211acac57a250a316aba94ccf4c408072a11f0c509deb17abed", true),
        new Pin("InfiniteZoop", "1.11.2", "7AKJPojez3bKZG", "8765a765d17991a2863e7b79f8b32a2bafd770aa4d36ffc4e6dd0a29fa034eb1", true),
        new Pin("RoadMaker", "1.4.0", "QkY7ZQw1FajY3", "ef1eecbac01f3a604cc7f044eb746d590ea44289cb6f74e17729e8b0d7d79280", false),
        new Pin("AB_FluidExtras", "1.0.13", "7iWb1CNJ8p42iA", "ee6ad1bcd099943acbba5f9caafcd43e4e897f05d917f7ca51f40a6bda907166", true),
        new Pin("FicsitFarming", "2026.3.18", "4Rf66ZED2v5gUx", "bb6da348dd657d32a1acf96dfa8ca74681d04d664290c90ba6cc5b6b8b5f72dc", true),
        new Pin("KAPI", "2026.3.506", "FDm4nwQCnKRG1m", "1034cc44e84e583cfb0c305ab1704a466d8b128da52def8ca64bfc5d13664e19", true),
        new Pin("KBFL", "2026.4.661", "6vr4MSDHzP5Jox", "71dd183b542d1c6c59673c809ca915e20fd815ff309320fae0b8cdc685cc431d", true),
        new Pin("KDataForge", "2026.4.582", "C9227PaMKhjhS", "cde1d11df051bd8239aa96823bbe35c4608d69772e92c452afa7a0fd043c6b66", true),
        new Pin("KLib", "2026.3.512", "Dm6sUuTJ7jB1EJ", "fa8402cb486a5302e0d1a35af4ce8da7349aeeeeb433411d0b3606e93d888546", true),
        new Pin("KPatchwork", "2026.4.97", "BSqjd4HaP7Kgba", "774f87d030cd7b15ac3c6627f5b7edfa7229f613cd164e2a6b11bf8c1cbf9be6", false),
        new Pin("KPrivateCodeLib", "2026.3.514", "3gSvP6RmVkzWrc", "de58c0ac6b06ed5027398a658e4b2482ce40fb93d1cbba446ef317ef59d8ee34", true),
        new Pin("KUI", "2026.3.511", "2h8WyUhzKkSQGE", "f8c81fc65134859a133c6e727854fe685c2d35e7dfb93d8d46885065f3b48c99", true),
        new Pin("ModularUI", "2026.3.8", "CWJVtuHPFDbCbf", "f62e72fe99c35eff3b54436a81b7e522625797e5597c41f66241b497c6c2dc28", false),
        new Pin("RefinedPower", "2026.3.28", "2nuT4dBuzEnPFH", "f6811f5dc6cd00b7c2ffd0f1fc9a25a43569558fd11925f6dc1bc73ebeeaa83a", true),
        new Pin("RefinedRDApi", "2026.3.12", "6SPi6hZeMo4WMW", "5bd82ea026493cfb22dfa0d6945c5c045dcd7debe791d3ff7d1d539d0397e5be", false),
        new Pin("RefinedRDLib", "2026.3.44", "8QRpQTdk6Rymxh", "24cb6ffe2e6fb2670826cca0526e5e1f535a28e2f7f44c94cabfbe5d8ebc5f92", false)
    };

    public static void Install(
        string modsDirectory, string workDirectory, string factoryLiveArchive,
        Action<string> report, CancellationToken cancellation)
    {
        Directory.CreateDirectory(modsDirectory);
        if (Directory.GetFileSystemEntries(modsDirectory).Length != 0)
            throw new IOException("The mod staging directory is not empty.");
        if (factoryLiveArchive != null) VerifyFactoryLive(factoryLiveArchive, cancellation);

        string cache = Path.Combine(workDirectory, "mod-cache");
        Directory.CreateDirectory(cache);
        string smmCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                       "ficsit", "downloadCache");
        int total = Pins.Length + (factoryLiveArchive != null ? 1 : 0);
        for (int index = 0; index < Pins.Length; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            Pin pin = Pins[index];
            report(String.Format("Installing mods ({0}/{1}): {2} {3}", index + 1, total, pin.Name, pin.Version));
            string archive = GetArchive(pin, cache, smmCache, cancellation);
            string parent = pin.GameFeature ? Path.Combine(modsDirectory, "GameFeatures") : modsDirectory;
            Extract(archive, Path.Combine(parent, pin.Name), pin.Name, pin.Version, null, cancellation);
        }
        if (factoryLiveArchive != null)
        {
            report(String.Format("Installing mods ({0}/{0}): Factory Live {1}", total, BuildAssets.FactoryLiveVersion));
            ExtractFactoryLive(factoryLiveArchive, Path.Combine(modsDirectory, "FactoryLive"), cancellation);
        }
    }

    public static void VerifyFactoryLive(string archive, CancellationToken cancellation)
    {
        if (!HasHash(archive, BuildAssets.FactoryLiveSha256, cancellation))
            throw new InvalidDataException("The Factory Live ZIP is missing or failed its checksum. Extract a fresh copy of the setup bundle.");
    }

    public static void ExtractFactoryLive(string archive, string destination, CancellationToken cancellation)
    {
        Extract(archive, destination, "FactoryLive", BuildAssets.FactoryLiveVersion, "FactoryLive/", cancellation);
    }

    private static string GetArchive(Pin pin, string cache, string smmCache, CancellationToken cancellation)
    {
        string name = pin.Name + "_" + pin.Version + "_Windows.zip";
        string target = Path.Combine(cache, name);
        if (HasHash(target, pin.Sha256, cancellation)) return target;
        string smmArchive = Path.Combine(smmCache, name);
        if (HasHash(smmArchive, pin.Sha256, cancellation)) return smmArchive;

        string partial = target + ".partial";
        string url = "https://api.ficsit.app/v1/version/" + pin.VersionId + "/Windows/download";
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                Download(url, partial, cancellation);
                if (!HasHash(partial, pin.Sha256, cancellation))
                    throw new InvalidDataException("The download did not match the pinned checksum.");
                if (File.Exists(target)) File.Delete(target);
                File.Move(partial, target);
                return target;
            }
            catch (WebException ex)
            {
                cancellation.ThrowIfCancellationRequested();
                if (attempt >= 3) throw new IOException("Could not download " + pin.Name + " " + pin.Version + " from ficsit.app.", ex);
                if (cancellation.WaitHandle.WaitOne(attempt * 1000))
                    cancellation.ThrowIfCancellationRequested();
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException("Could not verify " + pin.Name + " " + pin.Version + ".", ex);
            }
            finally
            {
                if (File.Exists(partial)) File.Delete(partial);
            }
        }
    }

    private static void Download(string url, string file, CancellationToken cancellation)
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "LumiCon-SFPlus-Setup/1.0";
        request.Timeout = 30000;
        request.ReadWriteTimeout = 45000;
        request.MaximumAutomaticRedirections = 5;
        using (cancellation.Register(request.Abort))
        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
        {
            if (response.ResponseUri.Scheme != Uri.UriSchemeHttps || response.ContentLength > MaxDownloadBytes)
                throw new InvalidDataException("The download URL or size is unexpected.");
            using (Stream input = response.GetResponseStream())
            using (Stream output = File.Create(file))
                CopyBounded(input, output, MaxDownloadBytes, cancellation);
        }
    }

    private static bool HasHash(string file, string expected, CancellationToken cancellation)
    {
        if (!File.Exists(file) || String.IsNullOrEmpty(expected)) return false;
        cancellation.ThrowIfCancellationRequested();
        using (FileStream input = File.OpenRead(file))
        using (SHA256 hash = SHA256.Create())
        {
            byte[] buffer = new byte[1024 * 1024];
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                cancellation.ThrowIfCancellationRequested();
                hash.TransformBlock(buffer, 0, count, buffer, 0);
            }
            hash.TransformFinalBlock(new byte[0], 0, 0);
            return String.Equals(BitConverter.ToString(hash.Hash).Replace("-", ""), expected, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static void Extract(
        string path, string destination, string name, string version, string prefix, CancellationToken cancellation)
    {
        using (Stream file = File.OpenRead(path))
        using (ZipArchive zip = new ZipArchive(file, ZipArchiveMode.Read))
        {
            string descriptorName = (prefix ?? "") + name + ".uplugin";
            ZipArchiveEntry descriptor = null;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                if (entry.FullName.Replace('\\', '/') != descriptorName) continue;
                if (descriptor != null) throw new InvalidDataException("Duplicate descriptor for " + name + ".");
                descriptor = entry;
            }
            if (descriptor == null || descriptor.Length > 512 * 1024)
                throw new InvalidDataException("Missing or invalid descriptor for " + name + ".");
            using (StreamReader reader = new StreamReader(descriptor.Open()))
            {
                var data = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(reader.ReadToEnd());
                object semVersion;
                if (data == null || !data.TryGetValue("SemVersion", out semVersion) || !String.Equals(semVersion as string, version, StringComparison.Ordinal))
                    throw new InvalidDataException("Unexpected installed version for " + name + ".");
                object gameVersion;
                if (name == "FactoryLive" &&
                    (!data.TryGetValue("GameVersion", out gameVersion) || !String.Equals(gameVersion as string, PinnedGameVersion, StringComparison.Ordinal)))
                    throw new InvalidDataException("This Factory Live ZIP does not target CL 517554.");
            }

            Directory.CreateDirectory(destination);
            string root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            long remaining = MaxExpandedBytes;
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                cancellation.ThrowIfCancellationRequested();
                string relative = entry.FullName.Replace('\\', '/');
                if (prefix != null)
                {
                    if (!relative.StartsWith(prefix, StringComparison.Ordinal))
                        throw new InvalidDataException("Unexpected entry in the Factory Live ZIP.");
                    relative = relative.Substring(prefix.Length);
                    if (relative.Length == 0) continue;
                }
                bool directory = relative.EndsWith("/", StringComparison.Ordinal);
                string target = SafeTarget(root, relative, entry);
                if (directory)
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                if (entry.Length > remaining)
                    throw new InvalidDataException("The expanded " + name + " archive is larger than expected.");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (Stream input = entry.Open())
                using (Stream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
                {
                    long actual = CopyBounded(input, output, entry.Length, cancellation);
                    if (actual != entry.Length) throw new InvalidDataException("A file in the mod archive was incomplete.");
                    remaining -= actual;
                }
            }
        }
    }

    private static string SafeTarget(string root, string relative, ZipArchiveEntry entry)
    {
        string path = relative.TrimEnd('/');
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0 || part.EndsWith(".", StringComparison.Ordinal) ||
                part.EndsWith(" ", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid path in the mod archive.");
        }
        int attributes = entry.ExternalAttributes;
        if ((attributes & 0x400) != 0 || ((attributes >> 16) & 0xf000) == 0xa000)
            throw new InvalidDataException("Archive links are unsupported.");
        string target = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
        if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The mod archive points outside its staging directory.");
        return target;
    }

    private static long CopyBounded(Stream input, Stream output, long limit, CancellationToken cancellation)
    {
        byte[] buffer = new byte[256 * 1024];
        long total = 0;
        int count;
        while ((count = input.Read(buffer, 0, buffer.Length)) != 0)
        {
            cancellation.ThrowIfCancellationRequested();
            total += count;
            if (total > limit) throw new InvalidDataException("The archive is larger than expected.");
            output.Write(buffer, 0, count);
        }
        return total;
    }
}
