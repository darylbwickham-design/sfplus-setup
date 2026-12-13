using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;

internal static class Tests
{
    [STAThread]
    public static int Main(string[] args)
    {
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        string scratch = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            SteamChecks.Run(scratch);
            DownloadChecks(scratch);
            FolderChecks(scratch);
            if (args.Length == 2) PackChecks.Run(scratch, args[0], args[1]);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            Directory.Delete(scratch, true);
        }
    }

    private static void DownloadChecks(string scratch)
    {
        string temp = Path.Combine(scratch, "download.partial");
        var expected = new byte[] { 11, 22, 33, 44 };
        string hash;
        using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(expected)).Replace("-", "");
        int attempts = 0;
        ModPack.DownloadVerified("test", temp, expected.Length, hash, "TestMod", Console.WriteLine,
            CancellationToken.None, (url, path, bytes, token) =>
            {
                Check(!File.Exists(path), "Old partial file survived a retry.");
                attempts++;
                if (attempts == 1) File.WriteAllBytes(path, new byte[2]);
                else if (attempts == 2) File.WriteAllBytes(path, new byte[4]);
                else File.WriteAllBytes(path, expected);
            });
        Check(attempts == 3 && File.ReadAllBytes(temp)[0] == 11, "Incorrect ZIP accepted.");
        File.Delete(temp);
        using (var stop = new CancellationTokenSource())
        {
            Expect<OperationCanceledException>(() => ModPack.DownloadVerified("test", temp, 4, hash, "TestMod",
                message => stop.Cancel(), stop.Token, (url, path, bytes, token) => { throw new WebException("503"); }));
        }
        Expect<IOException>(() => ModPack.DownloadVerified("test", temp, 4, hash, "TestMod", Console.WriteLine,
            CancellationToken.None, (url, path, bytes, token) => { throw new IOException("Storage full"); }));
        var error = new IOException("TestMod 1.2.3", new WebException("Connection closed"));
        string details = SetupForm.ErrorDetails(error);
        Check(details.Contains("TestMod 1.2.3") && details.Contains("Connection closed"), "Incomplete error details.");
        Console.WriteLine("PASS: truncated downloads, incorrect checksum, retries, cancellation, disk error and error details.");
    }

    private static void FolderChecks(string scratch)
    {
        var token = CancellationToken.None;
        string source = Directory.CreateDirectory(Path.Combine(scratch, "original")).FullName;
        string target = Path.Combine(scratch, "copy");
        string save = Path.Combine(source, "keep.sav");
        File.WriteAllText(save, "sample");
        File.WriteAllText(Path.Combine(source, "other.txt"), "ignore");
        Expect<IOException>(() => Setup.Install(source, false, false, null, s => {}, token));
        Expect<IOException>(() => Setup.Install("C:relative", false, false, null, s => {}, token));
        Expect<IOException>(() => Setup.Install(Path.GetPathRoot(source), false, false, null, s => {}, token));
        Expect<PathTooLongException>(() => ModPack.CheckInstallPath("D:\\" + new string('A', 175)));
        ModPack.CheckInstallPath(@"D:\SFPlus");
        Check(Directory.GetFileSystemEntries(source).Length == 2, "Unmanaged folder modified.");
        Setup.CopySaveFiles(source, target, token);
        File.WriteAllText(save, "changed");
        Setup.CopySaveFiles(source, target, token);
        Check(Directory.GetFiles(target).Length == 1 && File.ReadAllText(Path.Combine(target,"keep.sav")) == "sample",
            "Existing save overwritten or extra files copied.");
        Console.WriteLine("PASS: rejected unrelated folders, drive roots and relative paths. Existing saves preserved.");
    }

    internal static void Expect<T>(Action act) where T : Exception
    {
        try { act(); }
        catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
