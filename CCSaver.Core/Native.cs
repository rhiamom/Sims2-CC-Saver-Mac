using System.Runtime.InteropServices;

namespace CCSaver.Core;

/// <summary>The few macOS system calls .NET doesn't wrap.</summary>
internal static class Native
{
    private const string LibSystem = "/usr/lib/libSystem.dylib";

    /// <summary>Don't follow a symlink at <c>src</c>: clone the link itself.</summary>
    public const uint CLONE_NOFOLLOW = 0x0001;

    /// <summary>
    /// APFS copy-on-write clone. Works on a single file or a whole folder tree.
    /// Fails with EEXIST if <c>dst</c> exists, so it can never overwrite anything.
    /// </summary>
    [DllImport(LibSystem, SetLastError = true)]
    public static extern int clonefile(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string src,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string dst,
        uint flags);

    [DllImport(LibSystem, SetLastError = true)]
    public static extern int proc_listallpids(int[]? buffer, int bufferSizeBytes);

    [DllImport(LibSystem, SetLastError = true)]
    public static extern int proc_pidpath(int pid, byte[] buffer, uint bufferSize);

    public const int EPERM = 1, ENOENT = 2, EACCES = 13, EEXIST = 17, EXDEV = 18,
                     ENOSPC = 28, ENOTSUP = 45, EDQUOT = 69;

    /// <summary>Plain-English reason for a macOS error number.</summary>
    public static string Describe(int errno) => errno switch
    {
        EPERM or EACCES => "macOS didn't give Sims 2 CC Saver permission to do that",
        ENOENT => "a file or folder it expected wasn't there",
        EEXIST => "something with that name is already there",
        EXDEV => "the two folders are on different drives, so an instant APFS clone isn't possible",
        ENOSPC => "the disk is full",
        ENOTSUP => "this drive doesn't support instant clones (it isn't formatted as APFS)",
        EDQUOT => "the disk's storage limit was reached",
        _ => $"macOS reported error number {errno}",
    };
}

/// <summary>An error whose message is already written for the person using the app.</summary>
public sealed class FriendlyException(string message, Exception? inner = null) : Exception(message, inner);
