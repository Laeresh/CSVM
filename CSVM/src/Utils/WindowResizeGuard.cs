using System;
using System.Runtime.InteropServices;
using Godot;

namespace CSVM.Utils;

// shortcut: Windows only. Other systems have the same gap, so extend it if a resize crashes there.
/// <summary>
/// Lets the render thread finish before the window takes a new size. Godot 4.7 stores that size from the window's thread
/// without a lock, and its render thread reads it after it has fetched the frame's image. A window that grows in between is
/// drawn past the image's edge, and the NVIDIA driver then drops the device. Windows only.
/// </summary>
public static class WindowResizeGuard
{
    private const int WindowProcedure = -4;
    private const uint PositionChanged = 0x0047;
    private const uint NoSize = 0x0001;

    // Held for as long as the window calls it.
    private static WindowProc? _own;
    private static nint _window;
    private static nint _engine;

    private delegate nint WindowProc(nint window, uint message, nint wide, nint data);

    /// <summary>Puts the guard before the engine's own window procedure. ⚠ On the main thread, and not while the engine handles
    /// window messages. It waits for the render thread, whose boot splash asks for the window's size.</summary>
    public static void Install()
    {
        if (_own != null || !OperatingSystem.IsWindows() || DisplayServer.GetName() == "headless")
        {
            return;
        }

        _window = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        if (_window == 0)
        {
            return;
        }

        RenderingServer.ForceSync();
        _own = Take;
        _engine = SetWindowLongPtrW(_window, WindowProcedure, Marshal.GetFunctionPointerForDelegate(_own));
        if (_engine == 0)
        {
            Log.Warn("core", $"window: no resize guard, error {Marshal.GetLastWin32Error()}");
            _own = null;
        }
    }

    /// <summary>Gives the window back to the engine. ⚠ Before the .NET runtime ends, since the window outlives it.</summary>
    public static void Remove()
    {
        if (_own != null)
        {
            SetWindowLongPtrW(_window, WindowProcedure, _engine);
            _own = null;
        }
    }

    private static nint Take(nint window, uint message, nint wide, nint data)
    {
        if (message == PositionChanged && (Marshal.PtrToStructure<Position>(data).Flags & NoSize) == 0)
        {
            RenderingServer.ForceSync();
        }

        return CallWindowProcW(_engine, window, message, wide, data);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetWindowLongPtrW(nint window, int index, nint value);

    [DllImport("user32.dll")]
    private static extern nint CallWindowProcW(nint procedure, nint window, uint message, nint wide, nint data);

    // WINDOWPOS.
    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public nint Window;
        public nint After;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public uint Flags;
    }
}
