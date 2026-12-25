using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CCSaver.Core;

/// <summary>Makes and checks the APFS clone of Downloads. Reads Downloads; writes only the clone.</summary>
public static class Cloner
{
    /// <summary>A clone needs room for its folder records only; this is a generous floor.</summary>
    public const long MinFreeBytes = 500L * 1024 * 1024;

    /// <summary>Clones <paramref name="downloads"/> to <paramref name="clonePath"/> (which must not exist).</summary>
    public static void CloneTree(string downloads, string clonePath)
    {
        downloads = TreeScanner.Normalize(downloads);
        if (!Directory.Exists(downloads))
            throw new FriendlyException($"The Downloads folder isn't there anymore:\n{downloads}");
        if (Directory.Exists(clonePath) || File.Exists(clonePath))
            throw new FriendlyException($"A safety copy with the same name already exists:\n{clonePath}");

        var parent = Path.GetDirectoryName(clonePath)!;
        Directory.CreateDirectory(parent);

        var src = DiskInfo(downloads);
        var dst = DiskInfo(parent);
        if (src.Device != null && dst.Device != null && src.Device != dst.Device)
            throw new FriendlyException(
                "Your Downloads folder is on a different drive from CC Saver's safety-copy folder, " +
                "so an instant APFS clone isn't possible.\n\n" +
                $"Downloads is on: {src.Device}\nSafety copies go on: {dst.Device}");
        if (dst.FreeBytes is long free && free < MinFreeBytes)
            throw new FriendlyException(
                $"The disk is nearly full ({free / (1024 * 1024)} MB free). " +
                "CC Saver needs at least 500 MB free to make its safety copy safely.");

        if (Native.clonefile(downloads, clonePath, Native.CLONE_NOFOLLOW) != 0)
        {
            int errno = Marshal.GetLastPInvokeError();
            throw new FriendlyException(
                $"CC Saver couldn't make its safety copy of Downloads, because {Native.Describe(errno)}.\n\n" +
                (errno is Native.EPERM or Native.EACCES
                    ? "Turn on Sims 2 CC Saver in System Settings › Privacy & Security › Files and Folders, then click Try Again.\n\n"
                    : "") +
                $"Copying from: {downloads}\nCopying to: {parent}");
        }
    }

    /// <summary>
    /// Compares the clone with the original, entry by entry. Returns a list of problems,
    /// already in plain English; an empty list means the clone is complete.
    /// </summary>
    public static List<string> VerifyClone(string downloads, string clonePath, out int fileCount, out int linkCount)
    {
        var original = TreeScanner.Scan(downloads);
        var clone = TreeScanner.Scan(clonePath);
        var problems = new List<string>();
        fileCount = 0; linkCount = 0;

        foreach (var e in original.Values)
        {
            if (e.Kind == EntryKind.File) fileCount++;
            if (e.Kind == EntryKind.Link) linkCount++;

            if (!clone.TryGetValue(e.RelPath, out var c))
                problems.Add($"Missing from the safety copy: {e.RelPath}");
            else if (c.Kind != e.Kind)
                problems.Add($"Wrong kind of item in the safety copy: {e.RelPath}");
            else if (e.Kind == EntryKind.File && (c.Size != e.Size || c.MtimeUtc != e.MtimeUtc))
                problems.Add($"Doesn't match the original: {e.RelPath}");
        }
        foreach (var c in clone.Values)
            if (!original.ContainsKey(c.RelPath))
                problems.Add($"In the safety copy but not in Downloads: {c.RelPath}");

        return problems;
    }

    public readonly record struct Disk(string? Device, long? FreeBytes);

    /// <summary>Which disk a path lives on, and its free space, from <c>df</c>.</summary>
    public static Disk DiskInfo(string path)
    {
        try
        {
            var psi = new ProcessStartInfo("/bin/df", ["-k", "-P", path])
            { RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            if (p.ExitCode != 0 || lines.Length < 2) return new Disk(null, null);
            // Filesystem 1024-blocks Used Available Capacity Mounted-on (mount point may contain spaces)
            var cols = lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            long? free = cols.Length > 3 && long.TryParse(cols[3], out var kb) ? kb * 1024 : null;
            return new Disk(cols[0], free);
        }
        catch
        {
            return new Disk(null, null);
        }
    }
}
