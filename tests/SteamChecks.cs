using System;
using System.IO;
using System.Threading;

internal static class SteamChecks
{
    public static void Run(string scratch)
    {
        string root = Path.Combine(scratch, "mock-steam");
        string logs = Directory.CreateDirectory(Path.Combine(root, "logs")).FullName;
        string active = Path.Combine(logs, "console_log.txt");
        string previous = Path.Combine(logs, "console_log.previous.txt");
        string depot = Path.Combine(root, @"steamapps\content\app_526870\depot_526871");
        Directory.CreateDirectory(depot);
        const string manifest = "1619268426364904509";
        string complete = "Depot download complete : \"" + depot + "\" (manifest " + manifest + ")\r\n";
        File.WriteAllText(active, complete);
        var token = CancellationToken.None;
        var realCheck = new SteamDepot.DepotSearch(new[] { root }, SteamDepot.IsPinnedBuild);
        Check(realCheck.Find(token) == null, "A completion message alone accepted an empty depot.");

        int attempts = 0;
        var search = new SteamDepot.DepotSearch(new[] { root }, path => path == depot && ++attempts > 1);
        Check(search.Find(token) == null, "The first verification failure was ignored.");
        Check(search.Find(token) == depot, "Setup missed a newly readable depot with an unchanged log.");

        File.Move(active, previous);
        File.WriteAllText(active, "unrelated log line\r\n");
        Check(search.Find(token) == depot, "Setup ignored a valid rotated log.");
        File.AppendAllText(active, complete.Replace(manifest, "123456"));
        Check(search.Find(token) == null && search.Find(token) == null,
            "A stale manifest in a rotated log overrode a newer download.");
        File.AppendAllText(active, complete);
        Check(search.Find(token) == depot, "Setup missed a new completion in the active log.");

        using (var stop = new CancellationTokenSource())
        {
            stop.CancelAfter(50);
            try
            {
                search.WaitForDownload(message => { }, stop.Token);
                throw new InvalidOperationException("Setup continued after cancelling the Steam wait.");
            }
            catch (OperationCanceledException error) { Check(error.CancellationToken == stop.Token, "Unexpected cancellation."); }
        }
        Console.WriteLine("PASS: Steam completion retry, manifest precedence, rotation, cancellation and incomplete depot checks.");
    }

    private static void Check(bool passed, string message)
    {
        if (!passed) throw new InvalidOperationException(message);
    }
}
