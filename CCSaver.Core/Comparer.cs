namespace CCSaver.Core;

public sealed record MissingFile(string RelPath, long Size);

public sealed class CompareResult
{
    /// <summary>Files whose contents exist nowhere in Downloads any more.</summary>
    public List<MissingFile> Missing { get; } = new();
    /// <summary>Files still at the same path but with different contents (shown for information only).</summary>
    public List<string> Changed { get; } = new();
    /// <summary>Files gone from their old path whose contents turned up elsewhere (renamed, moved, or a duplicate).</summary>
    public int MovedOrRenamed { get; set; }
    public int FilesChecked { get; set; }
}

/// <summary>Works out what disappeared from Downloads by comparing it with the clone. Read-only.</summary>
public static class Comparer
{
    public static CompareResult Compare(string clonePath, string downloads,
                                        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        progress?.Report("Reading the safety copy…");
        var before = TreeScanner.Scan(clonePath, ct);
        progress?.Report("Reading Downloads…");
        var now = TreeScanner.Scan(downloads, ct);

        var result = new CompareResult();
        var nowHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        string NowHash(string rel) =>
            nowHashes.TryGetValue(rel, out var h) ? h : nowHashes[rel] = TreeScanner.Hash(Path.Combine(downloads, rel));

        // 1. Same path, same size and date: untouched. Anything else becomes a candidate.
        var candidates = new List<TreeEntry>();
        foreach (var old in before.Values)
        {
            ct.ThrowIfCancellationRequested();
            if (old.Kind != EntryKind.File) continue;
            result.FilesChecked++;

            if (now.TryGetValue(old.RelPath, out var cur) && cur.Kind == EntryKind.File)
            {
                if (cur.Size == old.Size && cur.MtimeUtc == old.MtimeUtc) continue;
                if (cur.Size == old.Size &&
                    TreeScanner.Hash(Path.Combine(clonePath, old.RelPath)) == NowHash(old.RelPath))
                    continue;   // only the date changed
                result.Changed.Add(old.RelPath);
                continue;
            }
            candidates.Add(old);
        }

        // 2. For each file whose path is gone, look for the same contents anywhere in Downloads.
        //    Only files of a matching size are ever fingerprinted, which keeps this quick.
        var nowBySize = now.Values.Where(e => e.Kind == EntryKind.File)
                                  .GroupBy(e => e.Size)
                                  .ToDictionary(g => g.Key, g => g.ToList());
        int done = 0;
        foreach (var old in candidates)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Checking files that moved or vanished ({++done} of {candidates.Count})…");

            bool found = false;
            if (nowBySize.TryGetValue(old.Size, out var sameSize))
            {
                var oldHash = TreeScanner.Hash(Path.Combine(clonePath, old.RelPath));
                found = sameSize.Any(e => NowHash(e.RelPath) == oldHash);
            }
            if (found) result.MovedOrRenamed++;
            else result.Missing.Add(new MissingFile(old.RelPath, old.Size));
        }

        result.Missing.Sort((a, b) => string.Compare(a.RelPath, b.RelPath, StringComparison.OrdinalIgnoreCase));
        result.Changed.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }
}
