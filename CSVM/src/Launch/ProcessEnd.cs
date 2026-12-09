using System;
using System.Runtime.InteropServices;
using CSVM.Utils;

namespace CSVM.Launch;

/// <summary>Ends the process with exit code 0 once the game's own teardown is done. Godot's
/// teardown after that point frees the native heap one block at a time on the main thread, seconds
/// the OS reclaims at once (docs/architecture/Launch.md). ⚠ Call it only for a quit whose code is
/// 0, and only last: every file the process writes must already be flushed.</summary>
internal static class ProcessEnd
{
    /// <summary>Ends the process here. Nothing after the call runs.</summary>
    public static void Now()
    {
        Log.Info("core", $"exit: teardown done, the process ends here");
        if (OperatingSystem.IsWindows())
        {
            TerminateProcess(GetCurrentProcess(), 0);
        }
        else
        {
            UnixExit(0);
        }
    }

    /// <summary>True once Windows has destroyed the main window behind Godot's back. Alt+F4 on the
    /// "Not Responding" ghost of a frame-long load does that and delivers no close request.</summary>
    public static bool MainWindowDestroyed()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }
        nint hwnd = (nint)Godot.DisplayServer.WindowGetNativeHandle(Godot.DisplayServer.HandleType.WindowHandle);
        return hwnd != 0 && !IsWindow(hwnd);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint hWnd);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr process, uint exitCode);

    [DllImport("libc", EntryPoint = "_exit")]
    private static extern void UnixExit(int status);
}
