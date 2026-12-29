extern alias GSD2;

using System;
using System.Threading.Tasks;
using HarmonyLib;
using Share.UI.Panel;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Replaces the Suikoden II title screen background clouds (UI_Title_and_BG/gsd2/gs2)
/// with a seamless, zero-AssetBundle multi-layer periodic FBM storm cloud animation
/// driven by RawImage.uvRect (vertex UVs — works on every Unity UI shader with zero seams).
/// Scrolls strictly left-to-right with multi-depth parallax in an exact seamless loop.
/// </summary>
public static class S2TitleCloudShaderPatch
{
    private const float LoopSeconds = 20f;
    private const int SkyWidth = 16;
    private const int SkyHeight = 256;
    private const int CloudWidth = 512;
    private const int CloudHeight = 256;

    private static readonly string[] VanillaCloudLayers =
    {
        "colud_bg",
        "cloud_main",
        "cloud_top_detail",
        "cloud_top_detail_02"
    };

    // Integer cycles per loop guarantee exact seamless wrapping at t = 0 and t = 1.
    private static readonly float[] LayerCycles = { 1f, 2f, 3f };
    private static readonly float[] LayerTileX = { 1.0f, 1.0f, 1.25f };

    private static GameObject _rootObject;
    private static Transform _gs2Transform;
    private static RawImage[] _cloudImages;
    private static Texture2D _skyTexture;
    private static Texture2D[] _cloudTextures;
    private static byte[][] _pendingCloudBytes;
    private static volatile bool _texturesGenerating;
    private static volatile bool _texturesReady;
    private static volatile bool _texturesFailed;
    private static bool _waitingForTextures;
    private static bool _active;

    private static bool IsEnabled =>
        GameDetection.IsGSD2() && Plugin.Config?.Enable3DTitleBackground?.Value == true;

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(TitlePanel_Initialize_Patch));
        harmony.PatchAll(typeof(TitleChapter_TitleMain_Patch));
        harmony.PatchAll(typeof(TitlePanel_OnDestroy_Patch));
    }

    private static void SetupBackground(TitlePanel panel)
    {
        if (panel == null)
            return;

        var gs2 = panel.transform.Find("UI_Title_and_BG/gsd2/gs2");
        if (gs2 == null)
            return;

        Cleanup();

        if (!IsEnabled)
        {
            SetVanillaCloudsActive(gs2, true);
            return;
        }

        _gs2Transform = gs2;

        if (HasAllTextures())
        {
            ActivateCloudLayers(gs2);
            return;
        }

        // Generate the FBM cloud textures on background threads using pure managed math
        // so TitlePanel.Initialize returns immediately and never stalls the loading animation.
        _waitingForTextures = true;
        StartTextureGeneration();
    }

    private static bool HasAllTextures()
    {
        return _skyTexture != null &&
               _cloudTextures != null &&
               _cloudTextures.Length == 3 &&
               _cloudTextures[0] != null &&
               _cloudTextures[1] != null &&
               _cloudTextures[2] != null;
    }

    private static void StartTextureGeneration()
    {
        if (_texturesGenerating || _texturesReady)
            return;

        _texturesGenerating = true;
        _texturesFailed = false;

        Task.Run(() =>
        {
            try
            {
                byte[] far = null;
                byte[] mid = null;
                byte[] near = null;

                Parallel.Invoke(
                    () => far = BuildFarCloudBytes(CloudWidth, CloudHeight, 101),
                    () => mid = BuildMidStormDeckBytes(CloudWidth, CloudHeight, 317),
                    () => near = BuildNearWispBytes(CloudWidth, CloudHeight, 709)
                );

                _pendingCloudBytes = new[] { far, mid, near };
                _texturesReady = true;
            }
            catch (Exception ex)
            {
                _texturesFailed = true;
                Plugin.Log.LogError($"[S2TitleCloudShader] Background texture generation failed: {ex}");
            }
            finally
            {
                _texturesGenerating = false;
            }
        });
    }

    private static void FinalizePendingTextures()
    {
        var buffers = _pendingCloudBytes;
        _pendingCloudBytes = null;
        _texturesReady = false;

        if (buffers == null || buffers.Length != 3)
            return;

        if (_skyTexture == null)
            _skyTexture = BuildSkyGradientTexture(SkyWidth, SkyHeight);

        if (_cloudTextures == null || _cloudTextures.Length != 3)
            _cloudTextures = new Texture2D[3];

        for (int i = 0; i < 3; i++)
        {
            if (_cloudTextures[i] == null && buffers[i] != null)
                _cloudTextures[i] = CreateCloudTexture(CloudWidth, CloudHeight, buffers[i]);
        }
    }

    private static void ActivateCloudLayers(Transform gs2)
    {
        if (gs2 == null)
            return;

        if (_skyTexture == null)
            _skyTexture = BuildSkyGradientTexture(SkyWidth, SkyHeight);

        _rootObject = new GameObject("PK_S2TitleCloudLayers");
        _rootObject.transform.SetParent(gs2, false);
        var rootRect = _rootObject.AddComponent<RectTransform>();
        ConfigureFullScreenRect(rootRect);

        // Layer 0: static vertical sky gradient (deep navy -> slate blue -> luminous overcast sky).
        CreateLayer("SkyGradient", _rootObject.transform, _skyTexture, Color.white, TextureWrapMode.Clamp);

        // Layers 1..3: seamless periodic FBM cloud decks scrolling left-to-right via vertex uvRect.
        _cloudImages = new RawImage[3];
        _cloudImages[0] = CreateLayer("CloudFar",  _rootObject.transform, _cloudTextures[0], new Color(0.86f, 0.92f, 1.00f, 0.72f), TextureWrapMode.Repeat);
        _cloudImages[1] = CreateLayer("CloudMid",  _rootObject.transform, _cloudTextures[1], new Color(1.00f, 1.00f, 1.00f, 0.94f), TextureWrapMode.Repeat);
        _cloudImages[2] = CreateLayer("CloudNear", _rootObject.transform, _cloudTextures[2], new Color(0.92f, 0.96f, 1.00f, 0.65f), TextureWrapMode.Repeat);

        // Place above base_color inside gs2 (Logo is a sibling of gs2, so Logo stays crisp in front).
        _rootObject.transform.SetAsLastSibling();
        SetVanillaCloudsActive(gs2, false);

        _waitingForTextures = false;
        _active = true;
        UpdateAnimation();
        Plugin.Log.LogInfo("[S2TitleCloudShader] Active (seamless 3-layer left-to-right FBM clouds, zero AssetBundle).");
    }

    private static RawImage CreateLayer(string name, Transform parent, Texture2D texture, Color color, TextureWrapMode wrapMode)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        ConfigureFullScreenRect(rect);

        texture.wrapMode = wrapMode;
        var img = go.AddComponent<RawImage>();
        img.texture = texture;
        img.color = color;
        img.raycastTarget = false;
        img.uvRect = new Rect(0f, 0f, 1f, 1f);
        return img;
    }

    private static void ConfigureFullScreenRect(RectTransform rect)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(1920f, 1080f);
    }

    private static void UpdateAnimation()
    {
        if (_waitingForTextures)
        {
            if (!IsEnabled || _gs2Transform == null)
            {
                _waitingForTextures = false;
                if (_gs2Transform != null)
                    SetVanillaCloudsActive(_gs2Transform, true);
                return;
            }

            if (_texturesFailed)
            {
                _waitingForTextures = false;
                return;
            }

            if (_texturesReady)
            {
                FinalizePendingTextures();
                if (HasAllTextures())
                    ActivateCloudLayers(_gs2Transform);
            }
            return;
        }

        if (!_active || _cloudImages == null)
            return;

        if (!IsEnabled)
        {
            if (_gs2Transform != null)
                SetVanillaCloudsActive(_gs2Transform, true);
            Cleanup();
            return;
        }

        float phase = (Time.unscaledTime % LoopSeconds) / LoopSeconds;
        for (int i = 0; i < _cloudImages.Length; i++)
        {
            var img = _cloudImages[i];
            if (img == null)
                continue;

            // Negative U shift moves the texture left-to-right across the screen seamlessly.
            float u = -phase * LayerCycles[i];
            img.uvRect = new Rect(u, 0f, LayerTileX[i], 1f);
        }
    }

    private static void SetVanillaCloudsActive(Transform gs2, bool visible)
    {
        if (gs2 == null)
            return;

        foreach (var layerName in VanillaCloudLayers)
        {
            var child = gs2.Find(layerName);
            if (child != null)
                child.gameObject.SetActive(visible);
        }
    }

    private static void Cleanup()
    {
        _active = false;
        _waitingForTextures = false;
        _cloudImages = null;

        if (_rootObject != null)
        {
            UnityEngine.Object.Destroy(_rootObject);
            _rootObject = null;
        }
    }

    private static Texture2D CreateCloudTexture(int width, int height, byte[] rgbaPixels)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };
        tex.LoadRawTextureData(rgbaPixels);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D BuildSkyGradientTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        const float bR = 0.000f, bG = 0.045f, bB = 0.145f;
        const float mR = 0.055f, mG = 0.165f, mB = 0.310f;
        const float tR = 0.945f, tG = 0.975f, tB = 1.000f;

        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            float r, g, b;
            if (v < 0.50f)
            {
                float t = SmoothStep(0f, 0.50f, v);
                r = Lerp(bR, mR, t);
                g = Lerp(bG, mG, t);
                b = Lerp(bB, mB, t);
            }
            else
            {
                float t = SmoothStep(0.50f, 0.94f, v);
                r = Lerp(mR, tR, t);
                g = Lerp(mG, tG, t);
                b = Lerp(mB, tB, t);
            }

            byte rB = ToByte(r), gB = ToByte(g), bByte = ToByte(b);
            int row = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int idx = row + x * 4;
                pixels[idx] = rB;
                pixels[idx + 1] = gB;
                pixels[idx + 2] = bByte;
                pixels[idx + 3] = 255;
            }
        }

        tex.LoadRawTextureData(pixels);
        tex.Apply(false, true);
        return tex;
    }

    // Distant overcast haze bank behind the Suikoden II logo (pure managed C#, thread-safe).
    private static byte[] BuildFarCloudBytes(int width, int height, int seed)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            float vertMask = SmoothStep(0.05f, 0.55f, v) * SmoothStep(1.00f, 0.65f, v);
            int row = y * width * 4;

            for (int x = 0; x < width; x++)
            {
                float u = x / (float)width;
                float n = PeriodicFbmX(u, v, 4, 3, 5, seed);
                float alpha = SmoothStep(0.32f, 0.78f, n) * vertMask * 0.65f;
                float t = SmoothStep(0.30f, 0.80f, n);

                int idx = row + x * 4;
                pixels[idx] = ToByte(Lerp(0.14f, 0.95f, t));
                pixels[idx + 1] = ToByte(Lerp(0.25f, 0.98f, t));
                pixels[idx + 2] = ToByte(Lerp(0.39f, 1.00f, t));
                pixels[idx + 3] = ToByte(alpha);
            }
        }

        return pixels;
    }

    // Main billowing storm cloud deck with perspective foreshortening near the horizon (pure managed C#, thread-safe).
    private static byte[] BuildMidStormDeckBytes(int width, int height, int seed)
    {
        const float darkR = 0.012f, darkG = 0.055f, darkB = 0.150f;
        const float midR = 0.130f, midG = 0.240f, midB = 0.360f;
        const float brightR = 0.940f, brightG = 0.975f, brightB = 1.000f;

        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            float perspY = (v - 0.56f) * (1.0f + (1.0f - v) * 0.9f) + 0.5f;
            float rimV = SmoothStep(0.18f, 0.72f, v);
            int row = y * width * 4;

            for (int x = 0; x < width; x++)
            {
                float u = x / (float)width;
                float n = PeriodicFbmX(u, perspY, 4, 4, 5, seed);
                float ridge = MathF.Pow(Clamp01(n), 1.15f);

                // Dramatic horizon line between bright upper sky and deep storm clouds below.
                float deck = SmoothStep(0.84f, 0.28f, v + (n - 0.5f) * 0.42f);
                float rim = SmoothStep(0.42f, 0.86f, ridge) * rimV;

                float tMid = SmoothStep(0.28f, 0.74f, ridge);
                float r = Lerp(darkR, midR, tMid);
                float g = Lerp(darkG, midG, tMid);
                float b = Lerp(darkB, midB, tMid);

                float tRim = rim * 0.85f;
                r = Lerp(r, brightR, tRim);
                g = Lerp(g, brightG, tRim);
                b = Lerp(b, brightB, tRim);

                // Keep upper sky translucent so the far layer and glowing sky shine through.
                float alpha = Clamp01(deck * 0.96f + rim * 0.25f);
                int idx = row + x * 4;
                pixels[idx] = ToByte(r);
                pixels[idx + 1] = ToByte(g);
                pixels[idx + 2] = ToByte(b);
                pixels[idx + 3] = ToByte(alpha);
            }
        }

        return pixels;
    }

    // Fast-moving high-contrast foreground wisps for strong left-to-right parallax (pure managed C#, thread-safe).
    private static byte[] BuildNearWispBytes(int width, int height, int seed)
    {
        const float darkR = 0.010f, darkG = 0.045f, darkB = 0.130f;
        const float lightR = 0.960f, lightG = 0.985f, lightB = 1.000f;

        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            float v = y / (float)(height - 1);
            float vertFade = SmoothStep(0.0f, 0.18f, v) * SmoothStep(1.0f, 0.82f, v);
            float tv = SmoothStep(0.25f, 0.85f, v);
            byte rB = ToByte(Lerp(darkR, lightR, tv));
            byte gB = ToByte(Lerp(darkG, lightG, tv));
            byte bByte = ToByte(Lerp(darkB, lightB, tv));
            int row = y * width * 4;

            for (int x = 0; x < width; x++)
            {
                float u = x / (float)width;
                float n = PeriodicFbmX(u, v, 6, 4, 4, seed);
                float alpha = SmoothStep(0.46f, 0.86f, n) * vertFade * 0.62f;

                int idx = row + x * 4;
                pixels[idx] = rB;
                pixels[idx + 1] = gB;
                pixels[idx + 2] = bByte;
                pixels[idx + 3] = ToByte(alpha);
            }
        }

        return pixels;
    }

    private static float PeriodicFbmX(float u, float v, int baseFreqX, int baseFreqY, int octaves, int seed)
    {
        float value = 0f;
        float amp = 0.5f;
        float norm = 0f;
        int fx = baseFreqX;
        int fy = baseFreqY;

        for (int o = 0; o < octaves; o++)
        {
            value += amp * PeriodicValueNoiseX(u * fx, v * fy, fx, seed + o * 131);
            norm += amp;
            amp *= 0.5f;
            fx *= 2;
            fy *= 2;
        }

        return value / norm;
    }

    private static float PeriodicValueNoiseX(float x, float y, int periodX, int seed)
    {
        int xFloor = (int)MathF.Floor(x);
        int x0 = xFloor % periodX;
        if (x0 < 0) x0 += periodX;
        int x1 = (x0 + 1) % periodX;

        int y0 = (int)MathF.Floor(y);
        int y1 = y0 + 1;

        float fx = x - xFloor;
        float fy = y - y0;
        float sx = fx * fx * (3f - 2f * fx);
        float sy = fy * fy * (3f - 2f * fy);

        float n00 = Hash01(x0, y0, seed);
        float n10 = Hash01(x1, y0, seed);
        float n01 = Hash01(x0, y1, seed);
        float n11 = Hash01(x1, y1, seed);

        float nx0 = Lerp(n00, n10, sx);
        float nx1 = Lerp(n01, n11, sx);
        return Lerp(nx0, nx1, sy);
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    private static float Clamp01(float value)
    {
        if (value < 0f) return 0f;
        if (value > 1f) return 1f;
        return value;
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    private static byte ToByte(float value)
    {
        int v = (int)(Clamp01(value) * 255f + 0.5f);
        if (v < 0) return 0;
        if (v > 255) return 255;
        return (byte)v;
    }

    private static float Hash01(int x, int y, int seed)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1442695041;
            h = (h ^ (h >> 13)) * 1274126177;
            h = h ^ (h >> 16);
            return (h & 0x7FFFFFFF) / (float)0x7FFFFFFF;
        }
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.Initialize))]
    public static class TitlePanel_Initialize_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(TitlePanel __instance)
        {
            try
            {
                SetupBackground(__instance);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"[S2TitleCloudShader] Initialize failed: {ex}");
            }
        }
    }

    [HarmonyPatch(typeof(GSD2::TitleChapter), nameof(GSD2::TitleChapter.TitleMain))]
    public static class TitleChapter_TitleMain_Patch
    {
        [HarmonyPostfix]
        public static void Postfix()
        {
            if (_active || _waitingForTextures)
                UpdateAnimation();
        }
    }

    [HarmonyPatch(typeof(TitlePanel), "OnDestroy")]
    public static class TitlePanel_OnDestroy_Patch
    {
        [HarmonyPostfix]
        public static void Postfix(TitlePanel __instance)
        {
            if (_gs2Transform != null && __instance != null && _gs2Transform.IsChildOf(__instance.transform))
            {
                Cleanup();
                _gs2Transform = null;
            }
        }
    }
}
