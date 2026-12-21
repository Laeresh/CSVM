using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CSVM.Launch;

/// <summary>Starts this executable again for a VR mode switch, writing to this process's own output. Godot's
/// <c>OS.CreateProcess</c> hands the child no standard handles. A child of a launch writing to files (RunGame.ps1)
/// then attaches to the launching terminal and prints over it. Windows only.</summary>
internal static class ChildProcess
{
    private const int StdInput = -10;
    private const int StdOutput = -11;
    private const int StdError = -12;
    private const uint HandleFlagInherit = 1;
    private const int StartfUseStdHandles = 0x100;

    /// <summary>The new process's id. Null when this process has no output to hand on (a launch from Explorer)
    /// or Windows refused the start. The caller then starts it Godot's way.</summary>
    public static int? StartWithOwnOutput(string program, IReadOnlyList<string> args)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        nint output = GetStdHandle(StdOutput), error = GetStdHandle(StdError);
        if (!Usable(output) || !Usable(error))
            return null;

        nint input = GetStdHandle(StdInput);
        foreach (nint handle in new[] { input, output, error })
        {
            if (Usable(handle))
                SetHandleInformation(handle, HandleFlagInherit, HandleFlagInherit);
        }

        var startup = new StartupInfo
        {
            Cb = Marshal.SizeOf<StartupInfo>(),
            Flags = StartfUseStdHandles,
            StdInput = Usable(input) ? input : 0,
            StdOutput = output,
            StdError = error,
        };
        if (!CreateProcessW(null, XrRelaunch.CommandLine(program, args), 0, 0, true, 0, 0, null, ref startup, out var info))
            return null;

        CloseHandle(info.Thread);
        CloseHandle(info.Process);
        return info.ProcessId;
    }

    private static bool Usable(nint handle) => handle != 0 && handle != -1;

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int which);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetHandleInformation(nint handle, uint mask, uint flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(
        string? applicationName, string commandLine, nint processAttributes, nint threadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint creationFlags, nint environment,
        string? currentDirectory, ref StartupInfo startupInfo, out ProcessInformation processInformation);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint handle);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Cb;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2Size;
        public nint Reserved2;
        public nint StdInput;
        public nint StdOutput;
        public nint StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process;
        public nint Thread;
        public int ProcessId;
        public int ThreadId;
    }
}
