using System.Runtime.InteropServices;

namespace CCSaver.Core;

public sealed record RestoreOutcome(string RelPath, bool Ok, string Message);

/// <summary>
/// THE ONLY CODE THAT WRITES INTO THE GAME'S FOLDER. It can do exactly two things:
/// create a subfolder that doesn't exist, and add a file where nothing exists.
/// It contains no delete, move, rename or overwrite of any kind.
/// </summary>
public static class Restorer
{
    public static List<RestoreOutcome> PutBack(string clonePath, string downloads, IEnumerable<string> relPaths,
                                               IProgress<string>? progress = null)
    {
        clonePath = TreeScanner.Normalize(clonePath);
        downloads = TreeScanner.Normalize(downloads);
        var outcomes = new List<RestoreOutcome>();
        foreach (var rel in relPaths)
        {
            progress?.Report($"Putting back {rel}…");
            try
            {
                outcomes.Add(PutBackOne(clonePath, downloads, rel));
            }
            catch (Exception ex)
            {
                outcomes.Add(new RestoreOutcome(rel, false, $"Couldn't put it back: {Plain(ex)}"));
            }
        }
        return outcomes;
    }

    private static RestoreOutcome PutBackOne(string clonePath, string downloads, string rel)
    {
        var src = Path.GetFullPath(Path.Combine(clonePath, rel));
        var dst = Path.GetFullPath(Path.Combine(downloads, rel));
        if (!IsInside(src, clonePath) || !IsInside(dst, downloads))
            return new(rel, false, "Skipped: that name points outside Downloads.");
        if (!File.Exists(src))
            return new(rel, false, "Couldn't put it back: it isn't in the safety copy.");

        // Create any missing subfolders, one level at a time, never replacing anything.
        var relDir = Path.GetDirectoryName(rel) ?? "";
        var current = downloads;
        foreach (var part in relDir.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (Directory.Exists(current)) continue;
            if (File.Exists(current))
                return new(rel, false, $"Left alone: a file named \"{part}\" is where its folder should be.");
            Directory.CreateDirectory(current);
        }

        if (File.Exists(dst) || Directory.Exists(dst))
            return new(rel, false, "Left alone: something with that name is already there.");

        // clonefile refuses (EEXIST) if anything appeared at dst in the meantime: no overwrite possible.
        if (Native.clonefile(src, dst, Native.CLONE_NOFOLLOW) != 0)
        {
            int errno = Marshal.GetLastPInvokeError();
            if (errno == Native.EEXIST)
                return new(rel, false, "Left alone: something with that name is already there.");
            if (errno != Native.EXDEV && errno != Native.ENOTSUP)
                return new(rel, false, $"Couldn't put it back, because {Native.Describe(errno)}.");
            File.Copy(src, dst, overwrite: false);   // different drive: plain copy, still no overwrite
        }

        if (TreeScanner.Hash(src) != TreeScanner.Hash(dst))
            return new(rel, false, "Put back, but the copy doesn't match the original. Please check this file.");
        return new(rel, true, "Put back.");
    }

    internal static bool IsInside(string path, string root) =>
        path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    internal static string Plain(Exception ex) => ex switch
    {
        FriendlyException f => f.Message,
        UnauthorizedAccessException => "macOS didn't give Sims 2 CC Saver permission to write there.",
        IOException io when io.Message.Contains("space", StringComparison.OrdinalIgnoreCase) => "the disk is full.",
        _ => ex.Message,
    };
}
