using System;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Threading;

internal static partial class ModPack
{
    // The archive digest, not the file name or download location, determines what can be installed.
    private sealed class ArchiveSource
    {
        private readonly string cache;
        private readonly string manual;
        private readonly string smm;
        private readonly Action<string> report;

        public ArchiveSource(string work, Action<string> report)
        {
            cache = Path.Combine(work, "mod-cache");
            manual = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ModDownloads");
            smm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                               "ficsit", "downloadCache");
            this.report = report;
        }

        public string Get(Pin pin, CancellationToken cancellation)
        {
            Setup.EnsurePlainDirectory(cache);
            string target = Path.Combine(cache, pin.ArchiveName);
            Setup.EnsurePlainFileIfPresent(target);
            if (Matches(target, pin, cancellation)) return target;
            if (File.Exists(target)) report("Replacing an incomplete or changed copy of " + pin.ArchiveName);

            string local = FindLocal(pin, cancellation);
            if (local != null) return local;

            string url = "https://api.ficsit.app/v1/version/" + pin.VersionId + "/Windows/download";
            string temporary = Path.Combine(cache, Guid.NewGuid().ToString("N") + ".partial");
            try
            {
                DownloadVerified(url, temporary, pin.ArchiveBytes, pin.Sha256, pin.Name, report, cancellation,
                    (address, path, bytes, token) => Download(address, path, bytes, token,
                        percent => report("Downloading " + pin.Name + " " + pin.Version + " (" + percent + "%)")));
                cancellation.ThrowIfCancellationRequested();
                if (File.Exists(target))
                    File.Replace(temporary, target, null);
                else
                    File.Move(temporary, target);
                return target;
            }
            catch (WebException error)
            {
                throw new IOException("The download failed. Retry in the same install folder, or open this link in a browser:\r\n"
                    + url + "\r\nSave the ZIP without extracting it in the ModDownloads folder next to SFPlus-Setup.exe, then retry.", error);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private string FindLocal(Pin pin, CancellationToken cancellation)
        {
            // Browser downloads may have generic names or a suffix such as (1).
            try
            {
                if (Directory.Exists(manual) && (File.GetAttributes(manual) & FileAttributes.ReparsePoint) == 0)
                    foreach (string path in Directory.EnumerateFiles(manual, "*.zip"))
                        if (Matches(path, pin, cancellation)) return path;
            }
            catch (UnauthorizedAccessException) { report("Cannot read ModDownloads. Checking the SMM cache."); }
            catch (IOException) { report("ModDownloads is unavailable. Checking the SMM cache."); }
            string smmFile = Path.Combine(smm, pin.ArchiveName);
            return Matches(smmFile, pin, cancellation) ? smmFile : null;
        }

        private static bool Matches(string path, Pin pin, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                FileInfo info = new FileInfo(path);
                return info.Exists && (info.Attributes & FileAttributes.ReparsePoint) == 0
                    && info.Length == pin.ArchiveBytes && HasHash(path, pin.Sha256, cancellation);
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    internal static void DownloadVerified(string url, string temporary, long bytes, string hash,
        string name, Action<string> report, CancellationToken cancellation,
        Action<string, string, long, CancellationToken> fetch)
    {
        for (int attempt = 1; ; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                fetch(url, temporary, bytes, cancellation);
                if (new FileInfo(temporary).Length != bytes || !HasHash(temporary, hash, cancellation))
                    throw new WebException("The ZIP size or SHA-256 checksum was incorrect. No files from it were installed.");
                return;
            }
            catch (WebException ex)
            {
                if (ex.Response != null) ex.Response.Close();
                cancellation.ThrowIfCancellationRequested();
                if (attempt >= 3) throw;
                if (File.Exists(temporary)) File.Delete(temporary);
                report("Retrying " + name + " (" + (attempt + 1) + "/3). " + ex.Message);
                if (cancellation.WaitHandle.WaitOne(attempt * 1000))
                    cancellation.ThrowIfCancellationRequested();
            }
        }
    }

    internal static void Download(string url, string file, long bytes, CancellationToken cancellation, Action<int> progress)
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "LumiCon-SFPlus-Setup/1.0";
        request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.BypassCache);
        request.Timeout = 30000;
        request.ReadWriteTimeout = 45000;
        request.MaximumAutomaticRedirections = 5;
        using (cancellation.Register(request.Abort))
        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
        {
            if (response.ResponseUri.Scheme != Uri.UriSchemeHttps || response.StatusCode != HttpStatusCode.OK ||
                (response.ContentLength >= 0 && response.ContentLength != bytes))
                throw new WebException("The server did not return the expected Windows ZIP.");
            using (Stream input = response.GetResponseStream())
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[256 * 1024];
                int previous = -1;
                long received = 0;
                while (true)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int count;
                    try { count = input.Read(buffer, 0, buffer.Length); }
                    catch (IOException ex) { throw new WebException("The download was interrupted.", ex); }
                    if (count == 0) return;
                    received += count;
                    if (received > bytes) throw new WebException("The download exceeded the expected ZIP size.");
                    output.Write(buffer, 0, count);
                    int percent = (int)(100L * received / bytes);
                    if (percent != previous)
                    {
                        progress(percent);
                        previous = percent;
                    }
                }
            }
        }
    }
}
