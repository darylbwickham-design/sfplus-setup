using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal sealed class SetupResult
{
    public readonly string GameDirectory;
    public readonly string UserDirectory;
    public readonly string Shortcut;

    public SetupResult(string gameDirectory, string userDirectory, string shortcut)
    {
        GameDirectory = gameDirectory;
        UserDirectory = userDirectory;
        Shortcut = shortcut;
    }
}

internal static class Setup
{
    public const string FactoryLiveFileName = "FactoryLive_" + BuildAssets.FactoryLiveVersion + "_Steam-517554.zip";
    private const string SetupMarker = ".sfplus-setup";
    private const string ModMarker = ".sfplus-mods";
    private const string BuildIdentity = "LumiCon SFPlus CL517554 setup build 1";
    private const string GameMarker = ".sfplus-installed";

    public static SetupResult Install(string path, bool factoryLive, bool copySaves, string existingGame,
        Action<string> report, CancellationToken cancellation)
    {
        if (String.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
            throw new IOException("Choose a full Windows folder path, such as D:\\SFPlus-517554.");

        string root = Path.GetFullPath(path.Trim()).TrimEnd(Path.DirectorySeparatorChar);
        if (String.Equals(root, Path.GetPathRoot(root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a dedicated folder within a drive.");

        EnsurePlainDirectory(root);
        string owner = Path.Combine(root, SetupMarker);
        if (!File.Exists(owner))
        {
            if (Directory.GetFileSystemEntries(root).Length != 0)
                throw new IOException("Choose an empty folder or a folder made by SFPlus Setup.");

            using (var marker = new FileStream(owner, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(marker, new UTF8Encoding(false)))
                writer.Write(BuildIdentity);
        }
        RequireMarker(owner);

        string lockPath = Path.Combine(root, ".sfplus-setup.lock");
        EnsurePlainFileIfPresent(lockPath);
        using (var installLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
        {
            cancellation.ThrowIfCancellationRequested();
            string game = Path.Combine(root, "Game");
            if (!Directory.Exists(game))
                InstallGame(root, game, factoryLive, existingGame, report, cancellation);
            else
            {
                EnsurePlainDirectory(game);
                RequireMarker(Path.Combine(game, GameMarker));
                report("Checking the SF+ game already in this folder...");
                if (!SteamDepot.IsPinnedBuild(game))
                    throw new IOException("The existing game files do not match CL 517554. Choose a new setup folder.");
                RequireGameClosed(game);
                ConfigureFactoryLive(root, game, factoryLive ? BundledArchive() : null, report, cancellation);
            }

            cancellation.ThrowIfCancellationRequested();
            string user = Path.Combine(root, "UserData");
            EnsurePlainDirectory(user);
            if (copySaves)
            {
                report("Copying local saves into the SF+ save folder...");
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string original = Path.Combine(local, "FactoryGame", "Saved", "SaveGames");
                if (Directory.Exists(original))
                    CopySaveFiles(original, Path.Combine(user, "Saved", "SaveGames"), cancellation);
            }

            cancellation.ThrowIfCancellationRequested();
            report("Creating the desktop shortcut...");
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string shortcut = CreateShortcut(desktop, game, user, factoryLive);
            return new SetupResult(game, user, shortcut);
        }
    }

    private static void InstallGame(string root, string game, bool factoryLive, string existingGame,
        Action<string> report, CancellationToken cancellation)
    {
        string work = Path.Combine(root, ".setup");
        EnsurePlainDirectory(work);
        string stage = Path.Combine(work, "Game.partial");
        EnsurePlainDirectory(stage);

        string archive = factoryLive ? BundledArchive() : null;

        if (String.IsNullOrEmpty(existingGame))
            SteamDepot.Acquire(stage, work, report, cancellation);
        else
            SteamDepot.AcquireCompletedDepot(existingGame, stage, work, report, cancellation);
        cancellation.ThrowIfCancellationRequested();

        string modsParent = Path.Combine(stage, "FactoryGame");
        EnsurePlainDirectory(modsParent);
        string mods = Path.Combine(modsParent, "Mods");
        if (Directory.Exists(mods))
        {
            EnsurePlainDirectory(mods);
            if (Directory.GetFileSystemEntries(mods).Length == 0)
                Directory.Delete(mods);
            else
            {
                RequireMarker(Path.Combine(mods, ModMarker));
                // The previous run validated and committed this mod pack inside the staging tree.
                ConfigureFactoryLive(root, stage, archive, report, cancellation);
                CommitGame(stage, game);
                return;
            }
        }

        string modStage = Path.Combine(work, "mods-" + Guid.NewGuid().ToString("N").Substring(0, 12));
        EnsurePlainDirectory(modStage);
        try
        {
            ModPack.Install(modStage, work, archive, report, cancellation);
            cancellation.ThrowIfCancellationRequested();
            File.WriteAllText(Path.Combine(modStage, ModMarker), BuildIdentity, new UTF8Encoding(false));
            Directory.Move(modStage, mods);
        }
        finally
        {
            if (Directory.Exists(modStage))
            {
                RequirePlainDirectory(modStage);
                Directory.Delete(modStage, true);
            }
        }

        CommitGame(stage, game);
    }

    private static string BundledArchive()
    {
        string archive = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, FactoryLiveFileName);
        EnsurePlainFileIfPresent(archive);
        if (!File.Exists(archive))
            throw new IOException("Extract the whole setup ZIP to keep the Factory Live archive beside SFPlus-Setup.exe.");
        return archive;
    }

    private static void RequireGameClosed(string game)
    {
        string prefix = game + Path.DirectorySeparatorChar;
        foreach (string name in new[] { "FactoryGameSteam", "FactoryGameSteam-Win64-Shipping" })
        foreach (Process process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                string executable;
                try
                {
                    var mainModule = process.MainModule;
                    executable = mainModule == null ? null : mainModule.FileName;
                }
                catch (InvalidOperationException) { continue; }
                catch (System.ComponentModel.Win32Exception) { executable = null; }
                if (executable == null || executable.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Close Satisfactory Plus before changing the installed mods.");
            }
        }
    }

    internal static void ConfigureFactoryLive(string root, string game, string archive, Action<string> report, CancellationToken cancellation)
    {
        string factory = Path.Combine(game, "FactoryGame");
        string mods = Path.Combine(factory, "Mods");
        RequirePlainDirectory(factory);
        RequirePlainDirectory(mods);
        RequireMarker(Path.Combine(mods, ModMarker));
        string target = Path.Combine(mods, "FactoryLive");
        bool upgrading = Directory.Exists(target);
        if (upgrading) RequirePlainDirectory(target);
        if (archive == null && !upgrading) return;
        if (archive != null) ModPack.VerifyFactoryLive(archive, cancellation);

        string work = Path.Combine(root, ".setup");
        EnsurePlainDirectory(work);
        string transaction = Path.Combine(work, "FactoryLive-" + Guid.NewGuid().ToString("N"));
        EnsurePlainDirectory(transaction);
        string staged = Path.Combine(transaction, "new");
        string previous = Path.Combine(transaction, "previous");
        try
        {
            if (archive == null)
            {
                cancellation.ThrowIfCancellationRequested();
                Directory.Move(target, previous);
                report("Stream integrations disabled. Previous Factory Live files saved in " + previous);
                return;
            }
            report("Checking Factory Live " + BuildAssets.FactoryLiveVersion + " for CL 517554...");
            ModPack.ExtractFactoryLive(archive, staged, cancellation);
            if (upgrading && FilesMatch(staged, target, cancellation)) return;
            cancellation.ThrowIfCancellationRequested();
            if (upgrading) Directory.Move(target, previous);
            try { Directory.Move(staged, target); }
            catch
            {
                if (upgrading) Directory.Move(previous, target);
                throw;
            }
            if (upgrading) report("Previous Factory Live files saved in " + previous);
        }
        finally
        {
            if (Directory.Exists(staged)) Directory.Delete(staged, true);
            if (!Directory.Exists(previous)) Directory.Delete(transaction);
        }
    }

    private static bool FilesMatch(string staged, string installed, CancellationToken cancellation)
    {
        foreach (string directory in Directory.GetDirectories(staged))
        {
            string other = Path.Combine(installed, Path.GetFileName(directory));
            if (!Directory.Exists(other)) return false;
            RequirePlainDirectory(other);
            if (!FilesMatch(directory, other, cancellation)) return false;
        }
        using (var hash = System.Security.Cryptography.SHA256.Create())
        foreach (string file in Directory.GetFiles(staged))
        {
            cancellation.ThrowIfCancellationRequested();
            string other = Path.Combine(installed, Path.GetFileName(file));
            EnsurePlainFileIfPresent(other);
            if (!File.Exists(other) || new FileInfo(other).Length != new FileInfo(file).Length) return false;
            using (var left = File.OpenRead(file))
            using (var right = File.OpenRead(other))
                if (!System.Linq.Enumerable.SequenceEqual(hash.ComputeHash(left), hash.ComputeHash(right))) return false;
        }
        return true;
    }

    private static void CommitGame(string stage, string game)
    {
        string appId = Path.Combine(stage, "steam_appid.txt");
        EnsurePlainFileIfPresent(appId);
        if (!File.Exists(appId))
            File.WriteAllText(appId, "526870", Encoding.ASCII);
        else if (new FileInfo(appId).Length > 32 || File.ReadAllText(appId).Trim() != "526870")
            throw new IOException("The staged Steam app ID does not match Satisfactory.");

        string marker = Path.Combine(stage, GameMarker);
        EnsurePlainFileIfPresent(marker);
        File.WriteAllText(marker, BuildIdentity, new UTF8Encoding(false));
        Directory.Move(stage, game);
    }

    private static void CopySaveFiles(string from, string to, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if ((new DirectoryInfo(from).Attributes & FileAttributes.ReparsePoint) != 0)
            return;
        EnsurePlainDirectory(to);
        foreach (var source in Directory.GetFiles(from, "*.sav"))
        {
            cancellation.ThrowIfCancellationRequested();
            if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) == 0)
            {
                string target = Path.Combine(to, Path.GetFileName(source));
                EnsurePlainFileIfPresent(target);
                if (!File.Exists(target))
                    File.Copy(source, target);
            }
        }
        foreach (var child in Directory.GetDirectories(from))
            CopySaveFiles(child, Path.Combine(to, Path.GetFileName(child)), cancellation);
    }

    public static string LaunchArguments(string userDirectory)
    {
        return "-UserDir=\"" + userDirectory + "\"";
    }

    private static string CreateShortcut(string desktop, string game, string user, bool hasFactoryLive)
    {
        if (!Directory.Exists(desktop))
            throw new IOException("The Windows desktop folder is unavailable. The installed game is in " + game);
        string executable = Path.Combine(game, "FactoryGameSteam.exe");
        string title = hasFactoryLive ? "Satisfactory Plus - Factory Live" : "Satisfactory Plus";
        string arguments = LaunchArguments(user);
        var shellType = Type.GetTypeFromProgID("WScript.Shell", true);
        object shell = Activator.CreateInstance(shellType);
        try
        {
            for (int index = 1; index <= 100; index++)
            {
                string suffix = index == 1 ? "" : " (" + index + ")";
                string path = Path.Combine(desktop, title + suffix + ".lnk");
                if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    continue;
                object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                try
                {
                    if (File.Exists(path) &&
                        (!String.Equals((string)GetProperty(shortcut, "TargetPath"), executable, StringComparison.OrdinalIgnoreCase)
                        || (string)GetProperty(shortcut, "Arguments") != arguments))
                        continue;
                    SetProperty(shortcut, "TargetPath", executable);
                    SetProperty(shortcut, "Arguments", arguments);
                    SetProperty(shortcut, "WorkingDirectory", game);
                    SetProperty(shortcut, "Description", "Play the separate Satisfactory Plus CL 517554 install");
                    shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                    return path;
                }
                finally { Marshal.FinalReleaseComObject(shortcut); }
            }
            throw new IOException("Could not find a free desktop shortcut name.");
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    private static object GetProperty(object value, string name)
    {
        return value.GetType().InvokeMember(name, BindingFlags.GetProperty, null, value, null);
    }

    private static void SetProperty(object value, string name, string setting)
    {
        value.GetType().InvokeMember(name, BindingFlags.SetProperty, null, value, new object[] { setting });
    }

    private static void RequireMarker(string path)
    {
        EnsurePlainFileIfPresent(path);
        if (!File.Exists(path) || new FileInfo(path).Length > 128 || File.ReadAllText(path) != BuildIdentity)
            throw new IOException("This folder is outside the SFPlus Setup installation or contains an unfinished manual copy.");
    }

    private static void EnsurePlainDirectory(string path)
    {
        Directory.CreateDirectory(path);
        RequirePlainDirectory(path);
    }

    private static void RequirePlainDirectory(string path)
    {
        if ((new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Choose an ordinary local folder instead of a junction or symbolic link.");
    }

    private static void EnsurePlainFileIfPresent(string path)
    {
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("A setup file points to another location. Choose a dedicated local folder.");
    }
}
