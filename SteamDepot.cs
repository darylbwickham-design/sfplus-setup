using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

internal static class SteamDepot
{
    public const string ConsoleCommand = "download_depot 526870 526871 1619268426364904509";
    public const string ConsoleInstructions =
        "Paste the command into Steam's Console and press Enter. Setup continues when the depot download completes.";

    private const string AppId = "526870";
    private const string ManifestId = "1619268426364904509";
    private const long GameBytes = 30L * 1024 * 1024 * 1024;
    private const int ConsoleLogTailBytes = 2 * 1024 * 1024;
    private const string DepotRelativePath = @"steamapps\content\app_526870\depot_526871";
    private static readonly Regex CompletedDownload = new Regex(
        "Depot download complete\\s*:\\s*\"(?<path>[^\"]+)\"\\s*\\(manifest (?<manifest>[0-9]+)\\)",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    public static void OpenSteamConsole()
    {
        try
        {
            Process.Start(new ProcessStartInfo("steam://open/console") { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("Open Steam and sign into an account that owns Satisfactory, then try setup again.", ex);
        }
    }

    public static bool IsPinnedBuild(string gamePath)
    {
        if (string.IsNullOrWhiteSpace(gamePath)) return false;
        try
        {
            return HasSize(gamePath, @"FactoryGame\Content\Paks\FactoryGame-Windows.ucas", 11697131808L)
                && HasSize(gamePath, @"FactoryGame\Content\Paks\FactoryGame-Windows.pak", 88508077L)
                && HasSize(gamePath, @"Engine\Binaries\Win64\FactoryGameSteam-Core-Win64-Shipping.dll", 8649736L)
                && HasDigest(gamePath, "FactoryGameSteam.exe",
                    "2EF46D10D9FEB8864BF0E31FD8FAEA76C3A36D746B0117C61D9A3DBF942FA4DA")
                && HasDigest(gamePath, @"Engine\Binaries\Win64\FactoryGameSteam-Win64-Shipping.exe",
                    "59343D94ACD1AFB3D930E4BF10ED25A6961D7547241DA58754AB4A4A700B1353")
                && HasDigest(gamePath, @"FactoryGame\Binaries\Win64\FactoryGameSteam-FactoryGame-Win64-Shipping.dll",
                    "673311F4AB9C31A4388419EBEA46AF19363F273DEB55989E28DFE55563B14EEB")
                && HasDigest(gamePath, @"FactoryGame\Content\Paks\FactoryGame-Windows.utoc",
                    "25A0C727382090EE632C961969DA40517D55F598E8F255F73F7BA9EFA76AA10F");
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public static void Acquire(string destination, string workDirectory, Action<string> report, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string fullDestination = FullPath(destination);
        string marker = GetMarkerPath(workDirectory);
        if (IsCompletedStage(fullDestination, marker))
        {
            report("The staged Satisfactory CL 517554 copy is ready.");
            return;
        }

        RequireSpace(fullDestination);
        string[] roots = FindSteamRoots();
        if (roots.Length == 0)
            throw new InvalidOperationException("Steam was not found. Install Steam and sign into the account that owns Satisfactory.");

        var lastChecked = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string source = FindCompletedDownload(roots, lastChecked);
        if (source == null)
        {
            RequireDownloadSpace(roots[0], fullDestination);
            report(ConsoleInstructions);
            OpenSteamConsole();
            while (source == null)
            {
                if (cancellation.WaitHandle.WaitOne(1750)) cancellation.ThrowIfCancellationRequested();
                source = FindCompletedDownload(roots, lastChecked);
            }
        }

        CopyCompletedDepot(source, fullDestination, marker, report, cancellation);
    }

    public static void AcquireCompletedDepot(
        string source, string destination, string workDirectory, Action<string> report, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string fullDestination = FullPath(destination);
        string marker = GetMarkerPath(workDirectory);
        if (IsCompletedStage(fullDestination, marker))
        {
            report("The staged Satisfactory CL 517554 copy is ready.");
            return;
        }

        RequireSpace(fullDestination);
        CopyCompletedDepot(FullPath(source), fullDestination, marker, report, cancellation);
    }

    private static void CopyCompletedDepot(
        string source, string destination, string marker, Action<string> report, CancellationToken cancellation)
    {
        if (DescendsFrom(source, destination) || DescendsFrom(destination, source))
            throw new InvalidOperationException("Choose a separate install folder outside the Steam depot or existing game copy.");
        if (!IsPinnedBuild(source))
            throw new InvalidDataException("The selected folder is not a complete Satisfactory CL 517554 copy.");

        cancellation.ThrowIfCancellationRequested();
        RequireSpace(destination);
        Directory.CreateDirectory(destination);
        RequireOrdinaryPath(source);
        RequireOrdinaryPath(destination);
        report("Copying the verified Steam build. Large files can take a few minutes.");

        var start = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "robocopy.exe"),
            Arguments = Quote(source) + " " + Quote(destination)
                + " /E /Z /R:2 /W:2 /XJ /COPY:DAT /DCOPY:DAT /NFL /NDL /NJH /NJS /NP /XD "
                + Quote(Path.Combine(source, @"FactoryGame\Mods")) + " "
                + Quote(Path.Combine(source, @"FactoryGame\Saved")) + " "
                + Quote(Path.Combine(source, @"FactoryGame\Configs")) + " "
                + Quote(Path.Combine(source, "UserData")) + " "
                + Quote(Path.Combine(source, ".DepotDownloader")),
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using (Process copy = Process.Start(start))
        {
            if (copy == null) throw new IOException("Windows could not start the game file copy.");
            while (!copy.WaitForExit(250))
            {
                if (!cancellation.IsCancellationRequested) continue;
                try { copy.Kill(); }
                catch (InvalidOperationException) { }
                copy.WaitForExit();
                cancellation.ThrowIfCancellationRequested();
            }
            cancellation.ThrowIfCancellationRequested();
            if (copy.ExitCode >= 8)
                throw new IOException("The game file copy failed. Check free space and permissions, then run setup again to resume.");
        }

        if (!IsPinnedBuild(destination))
            throw new InvalidDataException("The copied game failed the CL 517554 file checks.");
        string appIdPath = Path.Combine(destination, "steam_appid.txt");
        RequireOrdinaryPath(appIdPath);
        if (!File.Exists(appIdPath) || File.ReadAllText(appIdPath, Encoding.UTF8).Trim() != AppId)
            File.WriteAllText(appIdPath, AppId, new UTF8Encoding(false));
        RequireOrdinaryPath(marker);
        File.WriteAllText(marker, ManifestId + "\n" + destination, new UTF8Encoding(false));
        report("Satisfactory CL 517554 verified.");
    }

    private static string FindCompletedDownload(string[] roots, Dictionary<string, string> lastChecked)
    {
        foreach (string root in roots)
        {
            foreach (string logName in new[] { "console_log.txt", "console_log.previous.txt" })
            {
                string logPath = Path.Combine(root, "logs", logName);
                try
                {
                    var info = new FileInfo(logPath);
                    if (!info.Exists) continue;
                    string stamp = info.LastWriteTimeUtc.Ticks.ToString() + "/" + info.Length.ToString();
                    string previousStamp;
                    if (lastChecked.TryGetValue(logPath, out previousStamp) && previousStamp == stamp)
                        continue;

                    string tail;
                    using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        stream.Position = Math.Max(0, stream.Length - ConsoleLogTailBytes);
                        using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                            tail = reader.ReadToEnd();
                    }
                    foreach (Match result in CompletedDownload.Matches(tail).Cast<Match>().Reverse())
                    {
                        string path = result.Groups["path"].Value;
                        if (!IsLocalSteamDepot(path)) continue;
                        if (result.Groups["manifest"].Value == ManifestId && IsPinnedBuild(path))
                            return FullPath(path);
                        break;
                    }
                    lastChecked[logPath] = stamp;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        return null;
    }

    private static bool IsLocalSteamDepot(string path)
    {
        return Regex.IsMatch(path, @"^[a-zA-Z]:[\\/]", RegexOptions.CultureInvariant)
            && path.Replace('/', '\\').TrimEnd('\\').EndsWith(@"\" + DepotRelativePath, StringComparison.OrdinalIgnoreCase);
    }

    private static string[] FindSteamRoots()
    {
        string[] paths = {
            RegistryPath(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
            RegistryPath(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            RegistryPath(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        return paths.Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(FullPath)
            .Where(path => File.Exists(Path.Combine(path, "Steam.exe")))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string RegistryPath(RegistryKey hive, string subkey, string name)
    {
        using (RegistryKey key = hive.OpenSubKey(subkey))
            return key == null ? null : key.GetValue(name) as string;
    }

    private static bool IsCompletedStage(string destination, string marker)
    {
        return File.Exists(marker)
            && File.ReadAllText(marker, Encoding.UTF8) == ManifestId + "\n" + destination
            && IsPinnedBuild(destination);
    }

    private static string GetMarkerPath(string workDirectory)
    {
        Directory.CreateDirectory(workDirectory);
        RequireOrdinaryPath(workDirectory);
        string marker = Path.Combine(workDirectory, "steam-depot-stage.txt");
        RequireOrdinaryPath(marker);
        return marker;
    }

    private static void RequireSpace(string destination)
    {
        var drive = new DriveInfo(Path.GetPathRoot(destination));
        if (string.Equals(drive.DriveFormat, "FAT32", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose an NTFS or exFAT drive. This Steam build contains a file larger than FAT32 supports.");
        long existing = ExistingStageBytes(destination);
        if (drive.AvailableFreeSpace < Math.Max(0L, GameBytes - existing))
            throw new IOException("Choose a drive with about 30 GB free for the separate game copy.");
    }

    private static void RequireDownloadSpace(string steamRoot, string destination)
    {
        string steamVolume = Path.GetPathRoot(steamRoot);
        var steamDrive = new DriveInfo(steamVolume);
        long depotBytes = ExistingStageBytes(Path.Combine(steamRoot, DepotRelativePath));
        long required = Math.Max(0L, GameBytes - depotBytes);

        if (string.Equals(steamVolume, Path.GetPathRoot(destination), StringComparison.OrdinalIgnoreCase))
        {
            required += Math.Max(0L, GameBytes - ExistingStageBytes(destination));
            if (steamDrive.AvailableFreeSpace < required)
                throw new IOException("Steam's depot and your separate copy need around 60 GB together. Choose another setup drive or free space on Steam's drive.");
        }
        else if (steamDrive.AvailableFreeSpace < required)
        {
            throw new IOException("Free about 30 GB on Steam's drive for the depot download.");
        }
    }

    private static long ExistingStageBytes(string path)
    {
        if (!Directory.Exists(path)) return 0;
        RequireOrdinaryPath(path);
        var info = new DirectoryInfo(path);
        long bytes = 0;
        foreach (FileInfo file in info.EnumerateFiles())
        {
            RequireOrdinaryPath(file.FullName);
            bytes += file.Length;
        }
        foreach (DirectoryInfo directory in info.EnumerateDirectories())
            bytes += ExistingStageBytes(directory.FullName);
        return bytes;
    }

    private static bool HasSize(string gamePath, string relative, long length)
    {
        var file = new FileInfo(Path.Combine(gamePath, relative));
        return file.Exists && file.Length == length;
    }

    private static bool HasDigest(string gamePath, string relative, string expected)
    {
        string file = Path.Combine(gamePath, relative);
        if (!File.Exists(file)) return false;
        using (var stream = File.OpenRead(file))
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "") == expected;
    }

    private static bool DescendsFrom(string path, string parent)
    {
        return path.Equals(parent, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }

    private static void RequireOrdinaryPath(string path)
    {
        if ((Directory.Exists(path) || File.Exists(path)) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new IOException("Setup cannot copy into a linked folder or replace a linked file: " + path);
    }

    private static string FullPath(string path)
    {
        string full = Path.GetFullPath(path);
        return full.Length == Path.GetPathRoot(full).Length ? full : full.TrimEnd('\\', '/');
    }

    private static string Quote(string path)
    {
        return "\"" + path + (path.EndsWith("\\", StringComparison.Ordinal) ? "\\" : "") + "\"";
    }
}
