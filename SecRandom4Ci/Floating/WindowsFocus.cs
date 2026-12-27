using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace SecRandom4Ci.Floating;

// Scoped to the plugin window. Never change focus or the styles of the ClassIsland host.
internal sealed class WindowsFocus(Window window)
{
    private const int ExtendedStyle = -20, NoActivate = 0x08000000;
    private const uint NoMoveOrResizeOrActivate = 0x0002 | 0x0001 | 0x0010;
    private const uint NoZOrder = 0x0004, FrameChanged = 0x0020;
    private const uint MouseActivate = 0x0021, PointerActivate = 0x024B;
    private nint _handle;

    public void Apply(bool focusFree, bool topmost)
    {
        window.ShowActivated = !focusFree;
        window.Focusable = !focusFree;
        window.Topmost = topmost;
        if (!OperatingSystem.IsWindows() || window.TryGetPlatformHandle() is not
            { HandleDescriptor: "HWND", Handle: var handle } || handle == 0) return;

        if (_handle != handle)
        {
            _handle = handle;
            Win32Properties.AddWindowStylesCallback(window, Styles);
            Win32Properties.AddWndProcHookCallback(window, OnMessage);
        }
        SetActivationStyle(handle, focusFree);
        ReassertTopmost();
    }

    // Avalonia can recompute the extended style when other window properties change.
    private (uint, uint) Styles(uint style, uint extended) => (style, window.ShowActivated
        ? extended & ~(uint)NoActivate : extended | NoActivate);

    private nint OnMessage(nint hwnd, uint message, nint wParam, nint lParam, ref bool handled)
    {
        if (window.ShowActivated || message is not (MouseActivate or PointerActivate)) return 0;
        handled = true;
        return 3; // MA_NOACTIVATE / PA_NOACTIVATE: keep delivering the pointer event.
    }

    internal static void SetActivationStyle(nint handle, bool focusFree)
    {
        var previous = GetWindowLongW(handle, ExtendedStyle);
        if (previous == 0 && Marshal.GetLastPInvokeError() != 0) { LogError(); return; }
        var next = focusFree ? previous | NoActivate : previous & ~NoActivate;
        if (previous == next) return;
        if (SetWindowLongW(handle, ExtendedStyle, next) == 0 && Marshal.GetLastPInvokeError() != 0)
        {
            LogError();
            return;
        }
        if (!SetWindowPos(handle, 0, 0, 0, 0, 0, NoMoveOrResizeOrActivate | NoZOrder | FrameChanged)) LogError();
    }

    public void ReassertTopmost()
    {
        if (_handle != 0 && window.Topmost && !SetWindowPos(_handle, -1, 0, 0, 0, 0, NoMoveOrResizeOrActivate))
            LogError();
    }

    private static void LogError() => Trace.TraceWarning("SecRandom 抽取窗口样式更新失败，Win32 错误码 {0}",
        Marshal.GetLastPInvokeError());

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
}
