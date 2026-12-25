using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CCSaver.Core;

/// <summary>
/// Finds Downloads through the shared <c>~/Library/Application Support/Sims2Tools/paths.json</c>
/// that Clean Installer and the other Sims 2 Mac tools use.
/// </summary>
public static class DownloadsLocator
{
    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public static string RegistryFile =>
        Path.Combine(Home, "Library", "Application Support", "Sims2Tools", "paths.json");

    public static readonly string[] CandidateUserFolders =
    {
        Path.Combine(Home, "Library", "Containers", "com.aspyr.sims2.appstore", "Data",
                     "Library", "Application Support", "Aspyr", "The Sims 2"),
        Path.Combine(Home, "Library", "Application Support", "Aspyr", "The Sims 2"),
    };

    /// <summary>Test override: CCSAVER_DOWNLOADS points at a dummy Downloads folder.</summary>
    public static string? Override =>
        Environment.GetEnvironmentVariable("CCSAVER_DOWNLOADS") is { Length: > 0 } p ? p : null;

    /// <summary>Returns the Downloads folder, or null if none of the known places has one.</summary>
    public static string? Find()
    {
        if (Override is { } o) return Directory.Exists(o) ? TreeScanner.Normalize(o) : null;

        var doc = Load();
        var saved = doc?["downloadsPath"]?.GetValue<string>();
        if (!string.IsNullOrEmpty(saved) && Directory.Exists(saved))
            return TreeScanner.Normalize(saved);

        var candidates = (doc?["candidates"] as JsonArray)?.Select(n => n?.GetValue<string>())
                         .OfType<string>().ToList() ?? new List<string>();
        candidates.AddRange(CandidateUserFolders);
        foreach (var folder in candidates)
        {
            var dl = Path.Combine(folder, "Downloads");
            if (Directory.Exists(dl)) return TreeScanner.Normalize(dl);
        }
        return null;
    }

    /// <summary>Saves a folder the person picked, so all the Sims 2 tools agree. Keeps other fields.</summary>
    public static void Remember(string downloads)
    {
        if (Override != null) return;
        try
        {
            var doc = Load() ?? new JsonObject { ["version"] = 1 };
            doc["downloadsPath"] = TreeScanner.Normalize(downloads) + "/";
            doc["updatedBy"] = "CCSaver";
            Directory.CreateDirectory(Path.GetDirectoryName(RegistryFile)!);
            File.WriteAllText(RegistryFile, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best effort; the folder still works this session */ }
    }

    private static JsonObject? Load()
    {
        try
        {
            return File.Exists(RegistryFile) ? JsonNode.Parse(File.ReadAllText(RegistryFile)) as JsonObject : null;
        }
        catch { return null; }
    }
}

public enum AccessResult { Ok, Denied, NotFound }

/// <summary>macOS "access data from other apps" permission (TCC App Data, macOS 14+).</summary>
public static class Permission
{
    public const string BundleId = "com.gramzesweatshop.cc-saver";

    /// <summary>
    /// Tries to read Downloads. The first time, macOS shows its permission prompt here and this
    /// call waits until it's answered, so run it off the UI thread.
    /// </summary>
    public static AccessResult Check(string downloads)
    {
        try
        {
            if (!Directory.Exists(downloads)) return AccessResult.NotFound;
            foreach (var entry in Directory.EnumerateFileSystemEntries(downloads, "*",
                         new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0 }))
            {
                if (!File.Exists(entry)) continue;
                using var fs = File.OpenRead(entry);
                fs.ReadByte();
                break;
            }
            return AccessResult.Ok;
        }
        catch (UnauthorizedAccessException) { return AccessResult.Denied; }
        catch (IOException ex) when (ex.HResult == 1 || ex.Message.Contains("not permitted")) { return AccessResult.Denied; }
        catch (DirectoryNotFoundException) { return AccessResult.NotFound; }
    }

    /// <summary>
    /// Clones one file from Downloads into CC Saver's own folder and removes the copy.
    /// Reading alone doesn't make macOS ask for permission; cloning does, so this brings the
    /// prompt up at startup instead of at Play. Returns 0 if allowed, else the errno.
    /// </summary>
    public static int CloneProbe(string downloads, string ownFolder)
    {
        var sample = Directory.EnumerateFiles(downloads, "*",
                         new EnumerationOptions { RecurseSubdirectories = false, AttributesToSkip = 0 })
                     .FirstOrDefault(f => !TreeScanner.IsIgnored(Path.GetFileName(f)) && new FileInfo(f).LinkTarget == null);
        if (sample == null) return 0;   // nothing at the top level to try with; Play will find out
        Directory.CreateDirectory(ownFolder);
        var probe = Path.Combine(ownFolder, $".probe-{Guid.NewGuid():N}");
        int rc = Native.clonefile(sample, probe, Native.CLONE_NOFOLLOW);
        int errno = rc == 0 ? 0 : System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
        try { if (File.Exists(probe)) File.Delete(probe); } catch { }   // our own probe file
        return errno == Native.EXDEV || errno == Native.ENOTSUP ? 0 : errno;   // drive problems are reported at Play
    }

    public static void OpenPrivacySettings()
    {
        try { Process.Start("/usr/bin/open", "x-apple.systempreferences:com.apple.preference.security?Privacy_FilesAndFolders"); }
        catch { }
    }
}
