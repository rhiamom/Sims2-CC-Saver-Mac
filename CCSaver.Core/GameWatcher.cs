using System.Diagnostics;
using System.Text;

namespace CCSaver.Core;

public enum WaitResult { Quit, NeverStarted }

/// <summary>Finds, launches and watches The Sims 2 (the Aspyr launcher plus the game it starts).</summary>
public static class GameWatcher
{
    public const string GameBundleId = "com.aspyr.sims2.appstore";

    /// <summary>Test override: CCSAVER_GAME_APP points at a fake game .app.</summary>
    public static string? FindGameApp()
    {
        if (Environment.GetEnvironmentVariable("CCSAVER_GAME_APP") is { Length: > 0 } o)
            return Directory.Exists(o) ? TreeScanner.Normalize(o) : null;

        try
        {
            using var p = Process.Start(new ProcessStartInfo("/usr/bin/mdfind",
                [$"kMDItemCFBundleIdentifier == '{GameBundleId}'"])
            { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var lines = p.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            p.WaitForExit();
            var hit = lines.FirstOrDefault(l => l.StartsWith("/Applications/")) ?? lines.FirstOrDefault();
            if (hit != null && Directory.Exists(hit)) return TreeScanner.Normalize(hit);
        }
        catch { }

        const string fallback = "/Applications/The Sims 2.app";
        return Directory.Exists(fallback) ? fallback : null;
    }

    /// <summary>Process IDs of every program running from inside the game's .app.</summary>
    public static List<int> RunningPids(string gameApp)
    {
        var prefix = TreeScanner.Normalize(gameApp) + "/Contents/";
        var found = new List<int>();
        int count = Native.proc_listallpids(null, 0);
        if (count <= 0) return found;
        var pids = new int[count + 64];
        count = Native.proc_listallpids(pids, pids.Length * sizeof(int));
        var buf = new byte[4096];
        for (int i = 0; i < count; i++)
        {
            if (pids[i] <= 0) continue;
            int len = Native.proc_pidpath(pids[i], buf, (uint)buf.Length);
            if (len <= 0) continue;
            if (Encoding.UTF8.GetString(buf, 0, len).StartsWith(prefix, StringComparison.Ordinal))
                found.Add(pids[i]);
        }
        return found;
    }

    public static bool IsRunning(string gameApp) => RunningPids(gameApp).Count > 0;

    public static void Launch(string gameApp)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("/usr/bin/open", [gameApp])
            { RedirectStandardOutput = true, RedirectStandardError = true })!;
            var err = p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode != 0)
                throw new FriendlyException($"macOS couldn't open The Sims 2.\n\n{err.Trim()}");
        }
        catch (FriendlyException) { throw; }
        catch (Exception ex)
        {
            throw new FriendlyException($"macOS couldn't open The Sims 2: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Waits until nothing from the game's .app has run for <paramref name="quiet"/>.
    /// The quiet period covers the moment the launcher hands over to the game.
    /// </summary>
    /// <param name="running">Called with true when the game is seen, false when it disappears (once each change).</param>
    public static async Task<WaitResult> WaitForQuitAsync(string gameApp, TimeSpan quiet, TimeSpan startTimeout,
                                                           TimeSpan poll, CancellationToken ct = default,
                                                           Action<bool>? running = null)
    {
        var started = DateTime.UtcNow;
        bool seen = false;
        bool? reported = null;
        var lastSeen = DateTime.UtcNow;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            bool now = IsRunning(gameApp);
            if (seen && reported != now) { reported = now; running?.Invoke(now); }
            if (now)
            {
                if (!seen) { reported = true; running?.Invoke(true); }
                seen = true; lastSeen = DateTime.UtcNow;
            }
            else if (seen && DateTime.UtcNow - lastSeen >= quiet) return WaitResult.Quit;
            else if (!seen && DateTime.UtcNow - started >= startTimeout) return WaitResult.NeverStarted;
            await Task.Delay(poll, ct);
        }
    }
}
