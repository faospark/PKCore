using System;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Scales world camera rendering via an offscreen RenderTexture while keeping the
/// swapchain/backbuffer and all UI (ScreenSpaceOverlay canvases and UI cameras)
/// at 100% native resolution.
/// Supports both downscaling (&lt; 1.0x) and supersampling (&gt; 1.0x).
/// </summary>
public class ResolutionPatch
{
    private const int UILayerMask = 1 << 5; // Unity built-in "UI" layer
    private const string BlitCameraName = "PKCore_WorldBlitCamera";

    private static bool _enabled = false;
    private static float _resolutionScale = 1.0f;
    private static bool _callbacksRegistered = false;
    private static bool _loggedFirstRedirect = false;

    private static RenderTexture _worldRT;
    private static int _worldRtWidth;
    private static int _worldRtHeight;
    private static bool _worldRtHdr;

    private static Camera _blitCamera;
    private static bool _renderedWorldThisFrame;

    public static bool IsEnabled => _enabled;

    public static void Initialize()
    {
        _resolutionScale = Mathf.Clamp(Plugin.Config.ResolutionScale.Value, 0.5f, 2.0f);
        _enabled = !Mathf.Approximately(_resolutionScale, 1.0f);

        if (!_enabled)
            return;

        RegisterCameraCallbacks();
        EnsureBlitCamera();

        Plugin.Log.LogInfo($"[ResolutionScale] Enabled world-only render scaling at {_resolutionScale:F2}x (UI stays at native resolution)");

        if (Plugin.Config.DetailedLogs.Value)
        {
            int exampleW = Mathf.Max(1, Mathf.RoundToInt(1920 * _resolutionScale));
            int exampleH = Mathf.Max(1, Mathf.RoundToInt(1080 * _resolutionScale));
            Plugin.Log.LogInfo($"[ResolutionScale] Example at 1920x1080: World renders at {exampleW}x{exampleH}, UI renders at 1920x1080.");
        }
    }

    public static void LateUpdate()
    {
        if (!_enabled)
            return;

        int screenW = Screen.width;
        int screenH = Screen.height;
        if (screenW <= 0 || screenH <= 0)
            return;

        EnsureBlitCamera();

        var cameras = Camera.allCameras;
        if (cameras == null || cameras.Length == 0)
        {
            if (_blitCamera != null && _blitCamera.enabled)
                _blitCamera.enabled = false;
            _renderedWorldThisFrame = false;
            return;
        }

        int worldCount = 0;
        float maxWorldDepth = float.MinValue;
        float minUiDepth = float.MaxValue;
        bool hasUiCamera = false;
        bool anyWorldHdr = false;

        for (int i = 0; i < cameras.Length; i++)
        {
            var cam = cameras[i];
            if (cam == null || !cam.enabled || !cam.gameObject.activeInHierarchy || cam == _blitCamera)
                continue;

            if (IsUiCamera(cam))
            {
                if (_worldRT != null && cam.targetTexture == _worldRT)
                    cam.targetTexture = null;

                hasUiCamera = true;
                if (cam.depth < minUiDepth)
                    minUiDepth = cam.depth;
                continue;
            }

            if (IsWorldCamera(cam))
            {
                worldCount++;
                if (cam.depth > maxWorldDepth)
                    maxWorldDepth = cam.depth;
                if (cam.allowHDR)
                    anyWorldHdr = true;
            }
        }

        if (worldCount == 0)
        {
            if (_blitCamera != null && _blitCamera.enabled)
                _blitCamera.enabled = false;
            _renderedWorldThisFrame = false;
            return;
        }

        int targetW = Mathf.Max(1, Mathf.RoundToInt(screenW * _resolutionScale));
        int targetH = Mathf.Max(1, Mathf.RoundToInt(screenH * _resolutionScale));
        EnsureWorldRenderTexture(targetW, targetH, anyWorldHdr);

        if (_worldRT == null)
            return;

        for (int i = 0; i < cameras.Length; i++)
        {
            var cam = cameras[i];
            if (cam == null || !cam.enabled || !cam.gameObject.activeInHierarchy || cam == _blitCamera)
                continue;

            if (IsWorldCamera(cam) && cam.targetTexture != _worldRT)
            {
                cam.targetTexture = _worldRT;

                if (!_loggedFirstRedirect || Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogInfo($"[ResolutionScale] Redirected world camera '{cam.name}' (depth {cam.depth}) -> {_worldRtWidth}x{_worldRtHeight} RT (native {screenW}x{screenH})");
                    _loggedFirstRedirect = true;
                }
            }
        }

        if (_blitCamera != null)
        {
            float blitDepth = (hasUiCamera && minUiDepth > maxWorldDepth)
                ? (maxWorldDepth + minUiDepth) * 0.5f
                : maxWorldDepth + 0.5f;

            _blitCamera.depth = blitDepth;
            if (!_blitCamera.enabled)
                _blitCamera.enabled = true;
        }
    }

    private static void RegisterCameraCallbacks()
    {
        if (_callbacksRegistered)
            return;

        Camera.onPreCull += (Camera.CameraCallback)OnCameraPreCull;
        Camera.onPostRender += (Camera.CameraCallback)OnCameraPostRender;
        _callbacksRegistered = true;
    }

    private static void EnsureBlitCamera()
    {
        if (_blitCamera != null)
            return;

        var go = new GameObject(BlitCameraName);
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;

        _blitCamera = go.AddComponent<Camera>();
        _blitCamera.cullingMask = 0;
        _blitCamera.clearFlags = CameraClearFlags.Nothing;
        _blitCamera.targetTexture = null;
        _blitCamera.useOcclusionCulling = false;
        _blitCamera.allowHDR = false;
        _blitCamera.allowMSAA = false;
        _blitCamera.depth = 50f;
        _blitCamera.enabled = false;
    }

    private static void EnsureWorldRenderTexture(int width, int height, bool useHdr)
    {
        if (_worldRT != null && _worldRT.IsCreated() &&
            _worldRtWidth == width && _worldRtHeight == height && _worldRtHdr == useHdr)
        {
            return;
        }

        ReleaseWorldRenderTexture();

        var format = useHdr ? RenderTextureFormat.DefaultHDR : RenderTextureFormat.ARGB32;
        var rt = new RenderTexture(width, height, 24, format);
        rt.name = "PKCore_WorldScaleRT";
        rt.filterMode = FilterMode.Bilinear;
        rt.wrapMode = TextureWrapMode.Clamp;
        rt.antiAliasing = 1;
        rt.hideFlags = HideFlags.HideAndDontSave;
        rt.Create();

        _worldRT = rt;
        _worldRtWidth = width;
        _worldRtHeight = height;
        _worldRtHdr = useHdr;

        if (Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"[ResolutionScale] Allocated world RenderTexture {width}x{height} (HDR={useHdr})");
        }
    }

    private static void ReleaseWorldRenderTexture()
    {
        if (_worldRT == null)
            return;

        var cameras = Camera.allCameras;
        if (cameras != null)
        {
            for (int i = 0; i < cameras.Length; i++)
            {
                var cam = cameras[i];
                if (cam != null && cam.targetTexture == _worldRT)
                    cam.targetTexture = null;
            }
        }

        if (RenderTexture.active == _worldRT)
            RenderTexture.active = null;

        _worldRT.Release();
        UnityEngine.Object.Destroy(_worldRT);
        _worldRT = null;
        _worldRtWidth = 0;
        _worldRtHeight = 0;
    }

    private static bool IsUiCamera(Camera cam)
    {
        if (cam == null || cam.cullingMask == 0)
            return false;

        // Cameras culling only Unity's UI layer (layer 5)
        if ((cam.cullingMask & ~UILayerMask) == 0)
            return true;

        string name = cam.name;
        if (!string.IsNullOrEmpty(name) && name.IndexOf("UI", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        return false;
    }

    private static bool IsWorldCamera(Camera cam)
    {
        if (cam == null || cam == _blitCamera || cam.cullingMask == 0)
            return false;

        // Never hijack cameras that already render to a custom game RenderTexture
        if (cam.targetTexture != null && cam.targetTexture != _worldRT)
            return false;

        if (IsUiCamera(cam))
            return false;

        return true;
    }

    private static void OnCameraPreCull(Camera cam)
    {
        if (!_enabled || cam == null || cam == _blitCamera)
            return;

        if (_worldRT != null && _worldRT.IsCreated() && IsWorldCamera(cam) && cam.targetTexture == null)
        {
            cam.targetTexture = _worldRT;
        }
    }

    private static void OnCameraPostRender(Camera cam)
    {
        if (!_enabled || cam == null)
            return;

        if (cam == _blitCamera)
        {
            if (_renderedWorldThisFrame && _worldRT != null && _worldRT.IsCreated())
            {
                Graphics.Blit(_worldRT, (RenderTexture)null);
                _renderedWorldThisFrame = false;
            }
            return;
        }

        if (_worldRT != null && cam.targetTexture == _worldRT)
        {
            _renderedWorldThisFrame = true;
        }
    }

    // Compensate WorldToScreenPoint for cameras rendering to the scaled RenderTexture
    // so world-anchored UI (damage numbers, status icons, battle cursors) aligns to native screen space.
    [HarmonyPatch(typeof(Camera), nameof(Camera.WorldToScreenPoint), new[] { typeof(Vector3) })]
    [HarmonyPostfix]
    static void WorldToScreenPoint_Postfix(Camera __instance, ref Vector3 __result)
    {
        ScaleScreenPointToNative(__instance, ref __result);
    }

    [HarmonyPatch(typeof(Camera), nameof(Camera.WorldToScreenPoint), new[] { typeof(Vector3), typeof(Camera.MonoOrStereoscopicEye) })]
    [HarmonyPostfix]
    static void WorldToScreenPointEye_Postfix(Camera __instance, ref Vector3 __result)
    {
        ScaleScreenPointToNative(__instance, ref __result);
    }

    private static void ScaleScreenPointToNative(Camera cam, ref Vector3 screenPoint)
    {
        if (!_enabled || _worldRT == null || cam == null || cam.targetTexture != _worldRT)
            return;

        if (_worldRtWidth <= 0 || _worldRtHeight <= 0)
            return;

        screenPoint.x *= (float)Screen.width / _worldRtWidth;
        screenPoint.y *= (float)Screen.height / _worldRtHeight;
    }
}
