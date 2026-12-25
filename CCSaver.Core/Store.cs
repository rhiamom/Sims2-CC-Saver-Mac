using System.Text.Json;
using System.Text.Json.Serialization;

namespace CCSaver.Core;

public enum SessionStage
{
    /// <summary>Clone made and checked; game not started yet.</summary>
    Cloned,
    /// <summary>Game started; not checked yet.</summary>
    GameLaunched,
    /// <summary>Missing files found; waiting for the person to choose.</summary>
    Reviewing,
    /// <summary>Checked, but some files were not put back. The clone is kept until the next launch.</summary>
    Kept,
}

public sealed class Session
{
    public string DownloadsPath { get; set; } = "";
    public string ClonePath { get; set; } = "";
    public DateTime StartedLocal { get; set; }
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public SessionStage Stage { get; set; }
    /// <summary>Files left in the clone (not put back), when Stage is Kept.</summary>
    public List<string> NotPutBack { get; set; } = new();
}

/// <summary>
/// CC Saver's own folder: clones, the session file and the log. Never inside the game's folder.
/// The only place anything is ever deleted is <see cref="RemoveClone"/>, and it only accepts
/// folders directly inside <see cref="ClonesDir"/>.
/// </summary>
public sealed class Store
{
    public string Root { get; }
    public string ClonesDir => Path.Combine(Root, "Clones");
    public string SessionFile => Path.Combine(Root, "session.json");
    public string LogFile => Path.Combine(Root, "log.txt");
    public string ExplainedFlag => Path.Combine(Root, ".permission-explained");

    /// <summary>Folders that must never be removed or contain a removed folder (the game's Downloads).</summary>
    public List<string> Protected { get; } = new();

    public Store(string root) => Root = TreeScanner.Normalize(root);

    public static Store Default() => new(
        Environment.GetEnvironmentVariable("CCSAVER_DATA") is { Length: > 0 } env ? env :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                     "Library", "Application Support", "Sims2CCSaver"));

    public string NewClonePath() =>
        Path.Combine(ClonesDir, "Downloads " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"));

    public List<string> ListClones() =>
        Directory.Exists(ClonesDir)
            ? Directory.GetDirectories(ClonesDir).Select(TreeScanner.Normalize).OrderBy(p => p).ToList()
            : new();

    public void RemoveClone(string clonePath)
    {
        var full = TreeScanner.Normalize(clonePath);
        var clones = TreeScanner.Normalize(ClonesDir);
        if (Path.GetDirectoryName(full) != clones)
            throw new FriendlyException($"Refused to remove a folder that isn't one of CC Saver's safety copies:\n{full}");
        foreach (var p in Protected.Select(TreeScanner.Normalize))
            if (full == p || Restorer.IsInside(full, p) || Restorer.IsInside(p, full))
                throw new FriendlyException($"Refused to remove a folder that overlaps the game's Downloads:\n{full}");
        if (new DirectoryInfo(full).LinkTarget != null)
            throw new FriendlyException($"Refused to remove a safety copy that is a link:\n{full}");
        if (!Directory.Exists(full)) return;
        try
        {
            Directory.Delete(full, recursive: true);
        }
        catch (Exception ex)
        {
            throw new FriendlyException($"Couldn't remove the safety copy at\n{full}\n\n{Restorer.Plain(ex)}", ex);
        }
        Log($"Removed safety copy {full}");
    }

    // ---- session ----

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public Session? LoadSession()
    {
        try
        {
            return File.Exists(SessionFile)
                ? JsonSerializer.Deserialize<Session>(File.ReadAllText(SessionFile), Json)
                : null;
        }
        catch (Exception ex)
        {
            Log($"Couldn't read session file: {ex.Message}");
            return null;
        }
    }

    public void SaveSession(Session s)
    {
        Directory.CreateDirectory(Root);
        var tmp = SessionFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Json));
        File.Move(tmp, SessionFile, overwrite: true);   // our own file, outside the game's folder
    }

    public void ClearSession()
    {
        if (File.Exists(SessionFile)) File.Delete(SessionFile);   // our own file, outside the game's folder
    }

    public void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(Root);
            File.AppendAllText(LogFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}\n");
        }
        catch { /* logging must never break the app */ }
    }
}
