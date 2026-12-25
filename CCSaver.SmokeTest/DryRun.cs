using System.Diagnostics;
using CCSaver.Core;

/// <summary>
/// READ-ONLY rehearsal on the real Downloads: find it, check access, clone it into
/// <c>dataFolder</c>, verify the clone, compare. Never calls Restorer; never writes to Downloads.
/// </summary>
static class DryRun
{
    public static int Run(string dataFolder)
    {
        var sw = Stopwatch.StartNew();
        string T() => $"[{sw.Elapsed.TotalSeconds,6:0.0}s]";

        var downloads = DownloadsLocator.Find();
        Console.WriteLine($"{T()} Downloads (from paths.json): {downloads ?? "NOT FOUND"}");
        if (downloads == null) return 1;
        if (DownloadsLocator.Override != null) { Console.WriteLine("CCSAVER_DOWNLOADS is set; refusing"); return 1; }

        var access = Permission.Check(downloads);
        Console.WriteLine($"{T()} Access: {access}");
        if (access != AccessResult.Ok) return 1;

        var before = TreeScanner.Scan(downloads);
        Console.WriteLine($"{T()} Scanned: {before.Values.Count(e => e.Kind == EntryKind.File)} files, " +
                          $"{before.Values.Count(e => e.Kind == EntryKind.Directory)} folders, " +
                          $"{before.Values.Count(e => e.Kind == EntryKind.Link)} links");

        var store = new Store(dataFolder);
        store.Protected.Add(downloads);
        var clone = store.NewClonePath();
        var disk = Cloner.DiskInfo(downloads);
        Console.WriteLine($"{T()} Disk {disk.Device}, free {disk.FreeBytes / (1024 * 1024 * 1024)} GB");
        try
        {
            Cloner.CloneTree(downloads, clone);
        }
        catch (FriendlyException ex)
        {
            Console.WriteLine($"{T()} CLONE FAILED: {ex.Message}");
            return 1;
        }
        var freeAfter = Cloner.DiskInfo(downloads).FreeBytes;
        Console.WriteLine($"{T()} Cloned to {clone}");
        Console.WriteLine($"         space used by clone: ~{(disk.FreeBytes - freeAfter) / (1024 * 1024)} MB (approx; other apps also write)");

        var problems = Cloner.VerifyClone(downloads, clone, out var files, out var links);
        Console.WriteLine($"{T()} Verify: {(problems.Count == 0 ? "complete" : $"{problems.Count} PROBLEMS")} ({files} files)");
        foreach (var p in problems.Take(20)) Console.WriteLine("           " + p);

        var result = Comparer.Compare(clone, downloads);
        Console.WriteLine($"{T()} Compare: {result.FilesChecked} checked, {result.Missing.Count} missing, " +
                          $"{result.MovedOrRenamed} moved/renamed, {result.Changed.Count} changed");
        foreach (var m in result.Missing.Take(20)) Console.WriteLine("           missing: " + m.RelPath);
        foreach (var c in result.Changed.Take(20)) Console.WriteLine("           changed: " + c);

        var after = TreeScanner.Scan(downloads);
        bool unchanged = after.Count == before.Count && before.Values.All(e =>
            after.TryGetValue(e.RelPath, out var a) && a.Kind == e.Kind && a.Size == e.Size && a.MtimeUtc == e.MtimeUtc);
        Console.WriteLine($"{T()} Downloads unchanged by the dry run: {(unchanged ? "YES" : "NO!")}");

        return problems.Count == 0 && result.Missing.Count == 0 && unchanged ? 0 : 1;
    }
}
