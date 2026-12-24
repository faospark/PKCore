using System;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Procedural CRT overlay filter (scanlines, subtle RGB aperture grille, and corner vignette).
/// Renders on a top-level ScreenSpaceOverlay Canvas with raycastTarget disabled so it never
/// interferes with game cameras, post-processing, or UI input.
/// </summary>
public static class CRTEffectPatch
{
    private static GameObject _canvasObj;
    private static RawImage _scanlineImage;
    private static RawImage _vignetteImage;
    private static Texture2D _scanlineTex;
    private static Texture2D _vignetteTex;

    private static CRTFilterMode _appliedMode = CRTFilterMode.Off;
    private static int _lastWidth = -1;
    private static int _lastHeight = -1;
    private static bool _initialized = false;

    public static void Update()
    {
        if (Plugin.Config?.CRTFilter == null)
            return;

        CRTFilterMode desired = Plugin.Config.CRTFilter.Value;
        int w = Screen.width;
        int h = Screen.height;

        if (!_initialized)
        {
            _initialized = true;
            _appliedMode = desired;
            _lastWidth = w;
            _lastHeight = h;

            if (desired != CRTFilterMode.Off)
                ApplyMode(desired, w, h);
            return;
        }

        if (desired != _appliedMode || (desired != CRTFilterMode.Off && (w != _lastWidth || h != _lastHeight)))
        {
            _appliedMode = desired;
            _lastWidth = w;
            _lastHeight = h;
            ApplyMode(desired, w, h);
        }
    }

    public static void RefreshLive()
    {
        if (Plugin.Config?.CRTFilter == null)
            return;

        _appliedMode = Plugin.Config.CRTFilter.Value;
        _lastWidth = Screen.width;
        _lastHeight = Screen.height;
        ApplyMode(_appliedMode, _lastWidth, _lastHeight);
    }

    private static void ApplyMode(CRTFilterMode mode, int width, int height)
    {
        try
        {
            if (mode == CRTFilterMode.Off)
            {
                if (_canvasObj != null)
                    _canvasObj.SetActive(false);
                return;
            }

            EnsureOverlayCreated();
            if (_canvasObj == null || _scanlineImage == null || _vignetteImage == null)
                return;

            GetPresetParameters(mode, out float scanlineAlpha, out float grilleAlpha, out float vignetteAlpha);

            RebuildScanlineTexture(scanlineAlpha, grilleAlpha);
            RebuildVignetteTexture(vignetteAlpha);

            // Scale scanline tiling proportionally to screen height (~270 virtual CRT lines)
            float virtualLines = 270f;
            float tileY = Math.Max(1f, virtualLines);
            float tileX = Math.Max(1f, width / 6f);
            _scanlineImage.uvRect = new Rect(0f, 0f, tileX, tileY);
            _scanlineImage.texture = _scanlineTex;
            _vignetteImage.texture = _vignetteTex;

            _canvasObj.SetActive(true);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[CRTFilter] Failed to apply CRT mode {mode}: {ex.Message}");
        }
    }

    private static void GetPresetParameters(CRTFilterMode mode, out float scanlineAlpha, out float grilleAlpha, out float vignetteAlpha)
    {
        switch (mode)
        {
            case CRTFilterMode.Subtle:
                scanlineAlpha = 0.14f;
                grilleAlpha = 0.04f;
                vignetteAlpha = 0.18f;
                break;
            case CRTFilterMode.Heavy:
                scanlineAlpha = 0.36f;
                grilleAlpha = 0.10f;
                vignetteAlpha = 0.40f;
                break;
            case CRTFilterMode.Classic:
            default:
                scanlineAlpha = 0.24f;
                grilleAlpha = 0.06f;
                vignetteAlpha = 0.28f;
                break;
        }
    }

    private static void EnsureOverlayCreated()
    {
        if (_canvasObj != null)
            return;

        _canvasObj = new GameObject("PKCore_CRTOverlay");
        UnityEngine.Object.DontDestroyOnLoad(_canvasObj);
        _canvasObj.hideFlags = HideFlags.HideAndDontSave;

        var canvas = _canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        _scanlineImage = CreateFullscreenLayer(_canvasObj.transform, "Scanlines");
        _vignetteImage = CreateFullscreenLayer(_canvasObj.transform, "Vignette");
    }

    private static RawImage CreateFullscreenLayer(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);

        var rect = go.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var img = go.AddComponent<RawImage>();
        img.raycastTarget = false;
        img.color = Color.white;
        return img;
    }

    private static void RebuildScanlineTexture(float scanlineAlpha, float grilleAlpha)
    {
        if (_scanlineTex == null)
        {
            // 6x4 tile: 2-pixel bright + 2-pixel dark scanline rows, 3-column RGB aperture grille
            _scanlineTex = new Texture2D(6, 4, TextureFormat.RGBA32, false);
            _scanlineTex.wrapMode = TextureWrapMode.Repeat;
            _scanlineTex.filterMode = FilterMode.Bilinear;
            _scanlineTex.hideFlags = HideFlags.HideAndDontSave;
        }

        for (int y = 0; y < 4; y++)
        {
            // Rows 0-1: dark scanline gap; Rows 2-3: phosphor beam
            float rowDark = (y == 0) ? scanlineAlpha : (y == 1 ? scanlineAlpha * 0.65f : 0f);

            for (int x = 0; x < 6; x++)
            {
                int triad = x % 3;
                float r = triad == 0 ? 1f : 0.7f;
                float g = triad == 1 ? 1f : 0.7f;
                float b = triad == 2 ? 1f : 0.7f;

                if (rowDark > 0f)
                {
                    // Dark scanline row
                    _scanlineTex.SetPixel(x, y, new Color(0f, 0f, 0f, rowDark));
                }
                else
                {
                    // Subtle RGB phosphor aperture grille on bright rows
                    _scanlineTex.SetPixel(x, y, new Color(r, g, b, grilleAlpha));
                }
            }
        }

        _scanlineTex.Apply(false, false);
    }

    private static void RebuildVignetteTexture(float maxAlpha)
    {
        const int size = 128;
        if (_vignetteTex == null)
        {
            _vignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            _vignetteTex.wrapMode = TextureWrapMode.Clamp;
            _vignetteTex.filterMode = FilterMode.Bilinear;
            _vignetteTex.hideFlags = HideFlags.HideAndDontSave;
        }

        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            float dy = (y - half) / half;
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                // Smooth radial falloff starting around 60% from center
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float t = Mathf.Clamp01((dist - 0.60f) / 0.82f);
                float alpha = t * t * maxAlpha;
                _vignetteTex.SetPixel(x, y, new Color(0f, 0f, 0f, alpha));
            }
        }

        _vignetteTex.Apply(false, false);
    }
}
