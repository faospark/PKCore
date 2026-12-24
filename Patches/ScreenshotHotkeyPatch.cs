using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PKCore.Patches;

/// <summary>
/// Captures a native PNG screenshot when Numpad Minus (VK_SUBTRACT) is pressed,
/// and toggles Project Kyaro Colors live when Numpad Multiply (VK_MULTIPLY) is pressed.
/// Saves to: &lt;GameRoot&gt;/Screenshots/Suikoden I and II HD Remaster yyyy-MM-dd HH-mm-ss_fff.png
/// Controlled live via ModConfiguration.EnableScreenshotHotkey (Settings UI).
/// </summary>
public static class ScreenshotHotkeyPatch
{
    private const int VK_MULTIPLY = 0x6A; // Numpad '*'
    private const int VK_SUBTRACT = 0x6D; // Numpad '-'

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private static readonly uint _currentPid = (uint)Environment.ProcessId;

    private static bool IsGameWindowFocused()
    {
        IntPtr hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid == _currentPid;
    }

    private static bool _wasDown;
    private static bool _wasMultiplyDown;
    private static bool _capturePending;
    private static System.Reflection.MethodInfo _captureMethod;
    private static bool _captureMethodResolved;

    public static void Update()
    {
        try
        {
            if (ProjectKyaroColorsPatch.TryConsumeCapturedBackBuffer(out byte[] rgba, out int w, out int h))
            {
                SaveCapturedRgbaToPng(rgba, w, h);
            }

            if (!IsGameWindowFocused())
            {
                _wasDown = false;
                _wasMultiplyDown = false;
                return;
            }

            // Numpad '*': Live toggle for Project Kyaro Colors
            bool isMultiplyDown = (GetAsyncKeyState(VK_MULTIPLY) & 0x8000) != 0;
            if (isMultiplyDown && !_wasMultiplyDown)
            {
                ToggleProjectKyaroColors();
            }
            _wasMultiplyDown = isMultiplyDown;

            if (Plugin.Config?.EnableScreenshotHotkey?.Value != true)
            {
                _wasDown = false;
                _capturePending = false;
                return;
            }

            bool isDown = (GetAsyncKeyState(VK_SUBTRACT) & 0x8000) != 0;
            if (isDown && !_wasDown)
            {
                // Hide any active toast immediately so it is not captured in this frame
                ToastNotification.HideImmediate();
                _capturePending = true;
            }
            _wasDown = isDown;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Screenshot] Update error: {ex.Message}");
        }
    }

    public static void LateUpdate()
    {
        if (!_capturePending)
            return;

        _capturePending = false;
        CaptureScreenshot();
    }

    private static void ToggleProjectKyaroColors()
    {
        if (Plugin.Config?.ProjectKyaroColors == null)
            return;

        bool next = !Plugin.Config.ProjectKyaroColors.Value;
        Plugin.Config.ProjectKyaroColors.Value = next;
        try
        {
            Plugin.Config.ProjectKyaroColors.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[ProjectKyaroColors] Failed to save config: {ex.Message}");
        }

        ProjectKyaroColorsPatch.RefreshLive();
        string state = next ? "On" : "Off";
        Plugin.Log.LogInfo($"[ProjectKyaroColors] Toggled live via Numpad *: {state}");
        ToastNotification.Show($"Project Kyaro Colors: {state}");
    }

    private static void ResolveCaptureMethod()
    {
        if (_captureMethodResolved)
            return;
        _captureMethodResolved = true;

        var type = Type.GetType("UnityEngine.ScreenCapture, UnityEngine.ScreenCaptureModule");
        if (type != null)
        {
            _captureMethod = type.GetMethod("CaptureScreenshot", new[] { typeof(string) });
        }
    }

    private static void CaptureScreenshot()
    {
        try
        {
            // When Project Kyaro Colors is active, capture directly from the post-processed D3D11 backbuffer
            // so the saved PNG includes Clarity + Curves + Vibrance.
            if (ProjectKyaroColorsPatch.RequestBackBufferCapture())
                return;

            ResolveCaptureMethod();
            if (_captureMethod == null)
            {
                Plugin.Log.LogWarning("[Screenshot] UnityEngine.ScreenCapture.CaptureScreenshot not found.");
                return;
            }

            string dir = Path.Combine(BepInEx.Paths.GameRootPath, "Screenshots");
            Directory.CreateDirectory(dir);

            string fileName = $"Suikoden I and II HD Remaster {DateTime.Now:yyyy-MM-dd HH-mm-ss_fff}.png";
            string fullPath = Path.Combine(dir, fileName);

            _captureMethod.Invoke(null, new object[] { fullPath });
            Plugin.Log.LogInfo($"[Screenshot] Saved: {fullPath}");

            // Defer showing the toast by 2 frames so ScreenCapture finishes grabbing the clean frame
            ToastNotification.Show("Screenshot saved", delayFrames: 2);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[Screenshot] Failed to capture screenshot: {ex.Message}");
        }
    }

    private static void SaveCapturedRgbaToPng(byte[] scanlines, int width, int height)
    {
        string dir = Path.Combine(BepInEx.Paths.GameRootPath, "Screenshots");
        string fileName = $"Suikoden I and II HD Remaster {DateTime.Now:yyyy-MM-dd HH-mm-ss_fff}.png";
        string fullPath = Path.Combine(dir, fileName);

        // Show toast immediately; encode and write the PNG completely off the main thread
        ToastNotification.Show("Screenshot saved");

        Task.Run(() =>
        {
            try
            {
                Directory.CreateDirectory(dir);
                WriteRgb24Png(fullPath, scanlines, width, height);
                Plugin.Log.LogInfo($"[Screenshot] Saved (with Project Kyaro Colors): {fullPath}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[Screenshot] Failed to save D3D11 screenshot: {ex.Message}");
            }
        });
    }

    private static readonly uint[] Crc32Table = BuildCrc32Table();

    private static uint[] BuildCrc32Table()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
            table[n] = c;
        }
        return table;
    }

    private static void WriteRgb24Png(string path, byte[] scanlines, int width, int height)
    {
        byte[] compressed;
        using (var ms = new MemoryStream(scanlines.Length / 2))
        {
            using (var zlib = new ZLibStream(ms, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                zlib.Write(scanlines, 0, scanlines.Length);
            }
            compressed = ms.ToArray();
        }

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 65536);
        // PNG signature
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);

        // IHDR: width, height, bitDepth=8, colorType=2 (RGB), compression=0, filter=0, interlace=0
        var ihdr = new byte[13];
        WriteBigEndianInt(ihdr, 0, width);
        WriteBigEndianInt(ihdr, 4, height);
        ihdr[8] = 8;
        ihdr[9] = 2;
        WritePngChunk(fs, "IHDR", ihdr);
        WritePngChunk(fs, "IDAT", compressed);
        WritePngChunk(fs, "IEND", Array.Empty<byte>());
    }

    private static void WritePngChunk(Stream s, string type, byte[] data)
    {
        var header = new byte[8];
        WriteBigEndianInt(header, 0, data.Length);
        header[4] = (byte)type[0];
        header[5] = (byte)type[1];
        header[6] = (byte)type[2];
        header[7] = (byte)type[3];
        s.Write(header, 0, 8);
        if (data.Length > 0)
            s.Write(data, 0, data.Length);

        uint crc = 0xFFFFFFFFu;
        for (int i = 4; i < 8; i++)
            crc = Crc32Table[(crc ^ header[i]) & 0xFF] ^ (crc >> 8);
        for (int i = 0; i < data.Length; i++)
            crc = Crc32Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
        crc ^= 0xFFFFFFFFu;

        var crcBytes = new byte[4];
        WriteBigEndianInt(crcBytes, 0, (int)crc);
        s.Write(crcBytes, 0, 4);
    }

    private static void WriteBigEndianInt(byte[] buf, int offset, int value)
    {
        buf[offset + 0] = (byte)((value >> 24) & 0xFF);
        buf[offset + 1] = (byte)((value >> 16) & 0xFF);
        buf[offset + 2] = (byte)((value >> 8) & 0xFF);
        buf[offset + 3] = (byte)(value & 0xFF);
    }
}
