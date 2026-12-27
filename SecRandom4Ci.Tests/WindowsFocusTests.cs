using System.Runtime.InteropServices;
using SecRandom4Ci.Floating;
using Xunit;

namespace SecRandom4Ci.Tests;

public sealed class WindowsFocusTests
{
    [Fact]
    public void NoActivateCanBeToggledOnAnExistingWindowWithoutChangingOtherStyles()
    {
        if (!OperatingSystem.IsWindows()) return;
        // A hidden, process-local popup exercises the real Win32 flags even when Avalonia is headless.
        const int toolWindow = 0x80, noActivate = 0x08000000, extendedStyle = -20;
        var hwnd = CreateWindowExW(toolWindow, "STATIC", "", 0x80000000, 0, 0, 32, 32, 0, 0, 0, 0);
        Assert.NotEqual(0, hwnd);
        try
        {
            var initial = GetWindowLongW(hwnd, extendedStyle);
            Assert.Equal(toolWindow, initial & toolWindow);
            Assert.Equal(0, initial & noActivate);
            foreach (var enabled in new[] { true, true, false, true, false })
            {
                WindowsFocus.SetActivationStyle(hwnd, enabled);
                Assert.Equal(enabled ? initial | noActivate : initial, GetWindowLongW(hwnd, extendedStyle));
            }
        }
        finally { DestroyWindow(hwnd); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint exStyle, string name, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(nint hwnd, int index);
}
