using System;
using System.Runtime.InteropServices;
using Godot;

namespace Mist;

/// <summary>A test's window: off every screen, and never the one that gets the keyboard, as somebody may be typing elsewhere. Godot's own
/// switch for that (WindowFlags.NoFocus) hides a window that is already open, and Windows then shows a grey one in its place (D70).</summary>
public static class TestWindow
{
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetLong(nint window, int which);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetLong(nint window, int which, nint value);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);

    public static void PutAway()
    {
        if (DisplayServer.GetName() != "Windows") return;
        DisplayServer.WindowSetPosition(new Vector2I(-9000, -9000));
        nint own = (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle);
        const int style = -20; const long never = 0x08000000;      // WS_EX_NOACTIVATE
        SetLong(own, style, (nint)((long)GetLong(own, style) | never));
        // it had the keyboard from the start: back to the window that was in front before
        if (GetForegroundWindow() != own) return;
        nint next = own;
        do next = GetWindow(next, 2); while (next != 0 && !IsWindowVisible(next));
        if (next != 0) SetForegroundWindow(next);
    }
}
