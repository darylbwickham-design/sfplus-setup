using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Threading;

internal static partial class ModPack
{
    private sealed class ModFile
    {
        public readonly string RelativePath;
        public readonly long Size;
        public readonly string Hash;

        public ModFile(string path, long size, string hash)
        {
            RelativePath = path.Replace('/', Path.DirectorySeparatorChar);
            Size = size;
            Hash = hash;
        }

        public bool Matches(string path, CancellationToken cancellation)
        {
            Setup.EnsurePlainFileIfPresent(path);
            return File.Exists(path) && new FileInfo(path).Length == Size && HasHash(path, Hash, cancellation);
        }
    }

    // Embedded at build time so a healthy install can be checked without any cache or network.
    static ModPack()
    {
        var lookup = new Dictionary<string, Pin>();
        foreach (Pin pin in Pins) lookup.Add(pin.Name, pin);
        using (var reader = new StreamReader(typeof(ModPack).Assembly.GetManifestResourceStream("ModFiles.tsv")))
        {
            string row;
            while ((row = reader.ReadLine()) != null)
            {
                string[] fields = row.Split('\t');
                Pin pin = lookup[fields[0]];
                long bytes = long.Parse(fields[2], CultureInfo.InvariantCulture);
                if (pin.Sha256 != fields[1] || bytes <= 0 || bytes > MaxDownloadBytes ||
                    (pin.ArchiveBytes != 0 && pin.ArchiveBytes != bytes))
                    throw new InvalidDataException("The setup file list does not match " + pin.Name + ".");
                pin.ArchiveBytes = bytes;
                pin.Files.Add(new ModFile(fields[3], long.Parse(fields[4], CultureInfo.InvariantCulture), fields[5]));
            }
        }
        foreach (Pin pin in Pins)
            if (pin.Files.Count == 0) throw new InvalidDataException("Missing file list for " + pin.Name + ".");
    }

    private sealed class Replacement
    {
        public string Target;
        public string Staged;
        public string Backup;
    }

    public static void Repair(string modsDirectory, string workDirectory, Action<string> report, CancellationToken cancellation)
    {
        Setup.RequirePlainDirectory(modsDirectory);
        Setup.EnsurePlainDirectory(workDirectory);
        var archives = new ArchiveSource(workDirectory, report);
        string transaction = Path.Combine(workDirectory, "fix-" + Guid.NewGuid().ToString("N").Substring(0, 12));
        string stage = Path.Combine(transaction, "new");
        string backup = Path.Combine(transaction, "previous");
        var changes = new List<Replacement>();
        try
        {
            foreach (Pin pin in Pins)
            {
                cancellation.ThrowIfCancellationRequested();
                report("Checking " + pin.Name + " " + pin.Version + "...");
                string installed = Path.Combine(modsDirectory, pin.Folder);
                var damaged = new List<ModFile>();
                foreach (ModFile file in pin.Files)
                {
                    string path = Path.Combine(installed, file.RelativePath);
                    Setup.CheckDirectoryChain(Path.GetDirectoryName(path));
                    if (!file.Matches(path, cancellation)) damaged.Add(file);
                }
                if (damaged.Count == 0) continue;

                report("Preparing repairs for " + pin.Name + " " + pin.Version + "...");
                Directory.CreateDirectory(stage);
                try
                {
                    // Only unpack damaged files, even for large mods. Short staging names avoid MAX_PATH.
                    using (var zip = ZipFile.OpenRead(archives.Get(pin, cancellation)))
                    foreach (ModFile file in damaged)
                    {
                        var entry = zip.GetEntry(file.RelativePath.Replace('\\', '/')) ?? zip.GetEntry(file.RelativePath);
                        if (entry == null || entry.Length != file.Size) throw new InvalidDataException(file.RelativePath);
                        string source = Path.Combine(stage, changes.Count.ToString(CultureInfo.InvariantCulture));
                        using (var input = entry.Open())
                        using (var output = new FileStream(source, FileMode.CreateNew, FileAccess.Write))
                            CopyBounded(input, output, file.Size, cancellation);
                        if (!file.Matches(source, cancellation))
                            throw new InvalidDataException("Could not verify " + file.RelativePath);
                        changes.Add(new Replacement {
                            Target = Path.Combine(installed, file.RelativePath),
                            Staged = source,
                            Backup = Path.Combine(backup, pin.Folder, file.RelativePath)
                        });
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    cancellation.ThrowIfCancellationRequested();
                    throw new IOException("Could not repair " + pin.Name + " " + pin.Version + ". No mod files changed.", ex);
                }
            }
            cancellation.ThrowIfCancellationRequested();
            if (changes.Count == 0) return;
            report("Repairing " + changes.Count + " mod files...");
            CommitRepairs(changes);
            if (Directory.Exists(backup)) report("Previous mod files saved in " + backup);
        }
        finally
        {
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            if (Directory.Exists(transaction) && !Directory.Exists(backup)) Directory.Delete(transaction);
        }
    }

    // All downloads and verification finish before the first replacement. Keep user-added files in place.
    private static void CommitRepairs(List<Replacement> changes)
    {
        var completed = new Stack<Replacement>();
        try
        {
            foreach (Replacement file in changes)
            {
                Setup.EnsurePlainDirectory(Path.GetDirectoryName(file.Target));
                Setup.EnsurePlainFileIfPresent(file.Target);
                if (File.Exists(file.Target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file.Backup));
                    File.Move(file.Target, file.Backup);
                }
                completed.Push(file);
                File.Move(file.Staged, file.Target);
            }
        }
        catch (Exception error)
        {
            string failed = null;
            foreach (Replacement file in completed)
            {
                try
                {
                    if (!File.Exists(file.Staged)) File.Move(file.Target, file.Staged);
                    if (File.Exists(file.Backup)) File.Move(file.Backup, file.Target);
                }
                catch (IOException) { failed = file.Target; }
                catch (UnauthorizedAccessException) { failed = file.Target; }
            }
            if (failed != null)
                throw new IOException("Could not restore " + failed + ". Keep the .setup backups and retry with the game closed.", error);
            throw new IOException("Repair stopped. Previous files restored. Close the game and retry in the same folder.", error);
        }
    }
}
