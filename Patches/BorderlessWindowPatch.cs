using HarmonyLib;
using UnityEngine;
using System;
using System.Runtime.InteropServices;

namespace PKCore.Patches;

/// <summary>
/// Borderless Window Patch:
/// Strips Win32 window decorations (caption titlebar, sizing borders, system menu)
/// while maintaining windowed mode. This allows the game to run at custom, smaller window sizes
/// without window chrome, distinct from Unity's full-screen -popupwindow mode.
/// </summary>
public class BorderlessWindowPatch
{
    private static bool _enabled = false;
    private static IntPtr _cachedHwnd = IntPtr.Zero;

    #region Win32 API
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int WS_EX_DLGMODALFRAME = 0x00000001;
    private const int WS_EX_WINDOWEDGE = 0x00000100;
    private const int WS_EX_CLIENTEDGE = 0x00000200;
    private const int WS_EX_STATICEDGE = 0x00020000;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    #endregion

    public static void Initialize()
    {
        _enabled = Plugin.Config.EnableBorderlessWindow.Value;

        if (!_enabled)
        {
            Plugin.Log.LogInfo("Borderless window mode disabled.");
            return;
        }

        try
        {
            // Force windowed mode first so we can strip borders without locking to native screen resolution
            if (Screen.fullScreenMode != FullScreenMode.Windowed)
            {
                Screen.fullScreenMode = FullScreenMode.Windowed;
            }

            // Apply border removal slightly delayed to ensure the window handle is initialized
            if (PkCoreMainLoop.Instance != null)
            {
                PkCoreMainLoop.Instance.Invoke(nameof(PkCoreMainLoop.ApplyBorderlessStyle), 0.1f);
            }
            else
            {
                Plugin.Log.LogWarning("PkCoreMainLoop not initialized, cannot defer borderless style update.");
            }

            Plugin.Log.LogInfo("✓ Windowed Borderless mode enabled.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"✗ Failed to enable borderless window: {ex.Message}");
        }
    }

    private static IntPtr ResolveGameWindowHandle()
    {
        IntPtr hWnd = GetActiveWindow();
        if (hWnd != IntPtr.Zero)
        {
            _cachedHwnd = hWnd;
            return hWnd;
        }

        if (_cachedHwnd != IntPtr.Zero)
            return _cachedHwnd;

        try
        {
            hWnd = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle;
            if (hWnd != IntPtr.Zero)
                _cachedHwnd = hWnd;
        }
        catch { }

        return _cachedHwnd;
    }

    public static void ApplyBorderlessStyle()
    {
        try
        {
            IntPtr hWnd = ResolveGameWindowHandle();
            if (hWnd == IntPtr.Zero) return;

            int style = GetWindowLong(hWnd, GWL_STYLE);

            // Remove caption, sizing border, system menu, and min/max buttons; mark as WS_POPUP
            style &= ~(WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX);
            style |= WS_POPUP;
            SetWindowLong(hWnd, GWL_STYLE, style);

            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            exStyle &= ~(WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE);
            SetWindowLong(hWnd, GWL_EXSTYLE, exStyle);

            // If the game window matches full monitor dimensions, snap it to the full rcMonitor
            // bounds (including behind any taskbar/sidebar) so Windows suppresses the taskbar.
            // Otherwise keep compact floating borderless window position & size intact.
            IntPtr hMonitor = MonitorFromWindow(hWnd, MONITOR_DEFAULTTONEAREST);
            var monitorInfo = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (hMonitor != IntPtr.Zero && GetMonitorInfo(hMonitor, ref monitorInfo))
            {
                int monitorW = monitorInfo.rcMonitor.Right - monitorInfo.rcMonitor.Left;
                int monitorH = monitorInfo.rcMonitor.Bottom - monitorInfo.rcMonitor.Top;

                if (Screen.width >= monitorW - 2 && Screen.height >= monitorH - 2)
                {
                    SetWindowPos(
                        hWnd,
                        IntPtr.Zero,
                        monitorInfo.rcMonitor.Left,
                        monitorInfo.rcMonitor.Top,
                        monitorW,
                        monitorH,
                        SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);

                    Plugin.Log.LogInfo($"Applied Win32 borderless fullscreen style ({monitorW}x{monitorH} at {monitorInfo.rcMonitor.Left},{monitorInfo.rcMonitor.Top}).");
                    return;
                }
            }

            // Trigger window frame refresh without altering position or size for compact windows
            SetWindowPos(hWnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_FRAMECHANGED | SWP_SHOWWINDOW);

            Plugin.Log.LogInfo("Applied Win32 borderless window style.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"Error applying borderless style: {ex.Message}");
        }
    }

    private static void ScheduleStyleApply()
    {
        if (PkCoreMainLoop.Instance != null)
        {
            PkCoreMainLoop.Instance.Invoke(nameof(PkCoreMainLoop.ApplyBorderlessStyle), 0.1f);
        }
    }

    // Intercept SetResolution overloads to enforce Windowed mode + Borderless style
    [HarmonyPatch(typeof(Screen), nameof(Screen.SetResolution), new[] { typeof(int), typeof(int), typeof(FullScreenMode) })]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static void SetResolution(ref int width, ref int height, ref FullScreenMode fullscreenMode)
    {
        if (!_enabled) return;

        fullscreenMode = FullScreenMode.Windowed;
        ScheduleStyleApply();
    }

    [HarmonyPatch(typeof(Screen), nameof(Screen.SetResolution), new[] { typeof(int), typeof(int), typeof(FullScreenMode), typeof(RefreshRate) })]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static void SetResolutionWithRefreshRate(ref int width, ref int height, ref FullScreenMode fullscreenMode)
    {
        if (!_enabled) return;

        fullscreenMode = FullScreenMode.Windowed;
        ScheduleStyleApply();
    }

    [HarmonyPatch(typeof(Screen), nameof(Screen.SetResolution), new[] { typeof(int), typeof(int), typeof(bool) })]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static bool SetResolutionBool(int width, int height, bool fullscreen)
    {
        if (!_enabled) return true;

        Screen.SetResolution(width, height, FullScreenMode.Windowed);
        ScheduleStyleApply();
        return false;
    }

    [HarmonyPatch(typeof(Screen), nameof(Screen.SetResolution), new[] { typeof(int), typeof(int), typeof(bool), typeof(int) })]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static bool SetResolutionBoolWithRefreshRate(int width, int height, bool fullscreen, int preferredRefreshRate)
    {
        if (!_enabled) return true;

        Screen.SetResolution(width, height, FullScreenMode.Windowed);
        ScheduleStyleApply();
        return false;
    }

    [HarmonyPatch(typeof(Screen), nameof(Screen.fullScreenMode), MethodType.Setter)]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static void SetFullScreenMode(ref FullScreenMode value)
    {
        if (!_enabled) return;

        value = FullScreenMode.Windowed;
        ScheduleStyleApply();
    }

    [HarmonyPatch(typeof(Screen), nameof(Screen.fullScreen), MethodType.Setter)]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Last)]
    static void SetFullScreen(ref bool value)
    {
        if (!_enabled) return;

        value = false;
        ScheduleStyleApply();
    }
}
