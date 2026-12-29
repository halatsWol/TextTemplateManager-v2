using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TextTemplateManager.Data;

/// <summary>Whether the user may change a sync file, asked of Windows by opening it for writing; nothing is written.</summary>
public static class WriteProtection
{
    private const uint FileWriteData = 0x2, FileAddFile = 0x2, Delete = 0x10000;
    private const uint ShareAll = 0x7, OpenExisting = 3, BackupSemantics = 0x02000000;   // the flag opens folders
    private const int AccessDenied = 5, MediaWriteProtected = 19;

    /// <summary>True when permissions or the read-only attribute forbid it, false when it may be written, null when
    /// that can't be told now (missing, offline, open elsewhere). Saving replaces the file with a new one, so the
    /// folder has to allow new files too.</summary>
    public static bool? Check(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly)) return true;
            if (Path.GetDirectoryName(Path.GetFullPath(path)) is not { } folder) return null;
            bool? file = IsDenied(path, FileWriteData | Delete);
            return file == false ? IsDenied(folder, FileAddFile) : file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    private static bool? IsDenied(string path, uint access)
    {
        using var handle = CreateFileW(path, access, ShareAll, IntPtr.Zero, OpenExisting, BackupSemantics, IntPtr.Zero);
        if (!handle.IsInvalid) return false;
        return Marshal.GetLastWin32Error() is AccessDenied or MediaWriteProtected ? true : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
}
