using System.Security.Cryptography;

namespace CCSaver.Core;

public enum EntryKind { File, Directory, Link }

public sealed record TreeEntry(string RelPath, EntryKind Kind, long Size, DateTime MtimeUtc);

/// <summary>Walks a folder tree (without following symlinks) and fingerprints files.</summary>
public static class TreeScanner
{
    /// <summary>Finder litter that comes and goes on its own and is never CC.</summary>
    public static bool IsIgnored(string name) => name == ".DS_Store";

    public static string Normalize(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public static Dictionary<string, TreeEntry> Scan(string root, CancellationToken ct = default)
    {
        root = Normalize(root);
        var result = new Dictionary<string, TreeEntry>(StringComparer.Ordinal);
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,  // we recurse ourselves: .NET's own recursion follows symlinked folders
            AttributesToSkip = 0,           // include hidden files
            IgnoreInaccessible = false,     // a permission problem must surface, not be skipped
            ReturnSpecialDirectories = false,
        };

        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while (pending.Count > 0)
        {
            foreach (var info in pending.Pop().EnumerateFileSystemInfos("*", options))
            {
                ct.ThrowIfCancellationRequested();
                if (IsIgnored(info.Name)) continue;

                var rel = Path.GetRelativePath(root, info.FullName);
                if (info.LinkTarget != null)
                    result[rel] = new TreeEntry(rel, EntryKind.Link, 0, info.LastWriteTimeUtc);
                else if (info is DirectoryInfo dir)
                {
                    result[rel] = new TreeEntry(rel, EntryKind.Directory, 0, info.LastWriteTimeUtc);
                    pending.Push(dir);
                }
                else
                    result[rel] = new TreeEntry(rel, EntryKind.File, ((FileInfo)info).Length, info.LastWriteTimeUtc);
            }
        }
        return result;
    }

    public static string Hash(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                                          1 << 20, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
