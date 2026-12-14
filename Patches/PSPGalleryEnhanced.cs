using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Enhances the launcher gallery screens (Movies, Events, Sounds, Endings, Staffroll) with custom backgrounds.
/// Controlled by the EnhancedGallery config option (independent of PSPLauncher).
/// Event-driven via Harmony hooks on UIGalleryTop01, UIGallery01, UIGallery02, and UISoundList01.
/// </summary>
[HarmonyPatch]
public static class PSPGalleryEnhanced
{
    private const string Gallery01BgObjectName = "PSPGallery01Bg";

    private static bool _initialized = false;
    private static readonly Dictionary<string, Sprite> _spriteCache = new();
    private static readonly HashSet<string> _missingTextures = new();

    private static readonly Color GalleryBgTint = new(0.1f, 0.345f, 0.922f, 1f);
    private static readonly Color FooterBgTint = new(0f, 0f, 0f, 0.7f);

    private static bool IsEnabled => Plugin.Config?.EnhancedGallery?.Value == true;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        GameDetection.OnGameChanged += gameId =>
        {
            if (gameId != "Main")
                _missingTextures.Clear();
        };
    }

    // ── UIGalleryTop01 hooks ──────────────────────────────────────────────

    [HarmonyPatch(typeof(UIGalleryTop01), nameof(UIGalleryTop01.Init))]
    [HarmonyPostfix]
    public static void UIGalleryTop01_Init_Postfix(UIGalleryTop01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
    }

    [HarmonyPatch(typeof(UIGalleryTop01), nameof(UIGalleryTop01.SetSelect))]
    [HarmonyPostfix]
    public static void UIGalleryTop01_SetSelect_Postfix(UIGalleryTop01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);

        Transform galleryParent = __instance.transform.parent;
        if (galleryParent == null) return;

        Transform gallery02Transform = galleryParent.Find("UI_Gallery_02(Clone)");
        if (gallery02Transform != null && gallery02Transform.gameObject.activeInHierarchy)
        {
            var gallery02 = gallery02Transform.GetComponent<UIGallery02>();
            if (gallery02 != null)
                TryReplaceGallery02ImgPicSprite(gallery02);
        }
    }

    // ── UISoundList01 hooks (Sound Gallery) ───────────────────────────────

    [HarmonyPatch(typeof(UISoundList01), nameof(UISoundList01.Init))]
    [HarmonyPostfix]
    public static void UISoundList01_Init_Postfix(UISoundList01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplySoundGalleryBg(__instance.transform);
    }

    [HarmonyPatch(typeof(UISoundList01), nameof(UISoundList01.OnEnable))]
    [HarmonyPostfix]
    public static void UISoundList01_OnEnable_Postfix(UISoundList01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplySoundGalleryBg(__instance.transform);
    }

    // ── UIGallery01 hooks (Movies / Events Gallery) ───────────────────────

    [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.Init))]
    [HarmonyPostfix]
    public static void UIGallery01_Init_Postfix(UIGallery01 __instance, GSDTitleSelect.State _state)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, _state);
    }

    [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.OnEnable))]
    [HarmonyPostfix]
    public static void UIGallery01_OnEnable_Postfix(UIGallery01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, __instance.State);
    }

    // ── UIGallery02 hooks (Endings / Staffroll Gallery) ───────────────────

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.Init))]
    [HarmonyPostfix]
    public static void UIGallery02_Init_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        TryReplaceGallery02ImgPicSprite(__instance);
    }

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.OnEnable))]
    [HarmonyPostfix]
    public static void UIGallery02_OnEnable_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        TryReplaceGallery02ImgPicSprite(__instance);
    }

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.SetSelect))]
    [HarmonyPostfix]
    public static void UIGallery02_SetSelect_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        TryReplaceGallery02ImgPicSprite(__instance);
    }

    // ── Shared Styling Helpers (Zero GameObject.Find) ─────────────────────

    private static Transform FindCanvasRoot(Transform from)
    {
        Transform current = from;
        while (current != null)
        {
            if (current.name == "UI_Canvas_Root")
                return current;
            current = current.parent;
        }
        return null;
    }

    private static void ApplyGalleryChrome(Transform anyGalleryTransform)
    {
        Transform canvasRoot = FindCanvasRoot(anyGalleryTransform);
        if (canvasRoot == null) return;

        // UI_Bg_02(Clone): disable Line and bg_gradation, recolor bg
        Transform uiBg02 = canvasRoot.Find("UI_Bg_02(Clone)");
        if (uiBg02 != null)
        {
            Transform line = uiBg02.Find("Line");
            if (line != null && line.gameObject.activeSelf)
                line.gameObject.SetActive(false);

            Transform bgGradation = uiBg02.Find("bg_gradation");
            if (bgGradation != null && bgGradation.gameObject.activeSelf)
                bgGradation.gameObject.SetActive(false);

            Transform bg = uiBg02.Find("bg");
            if (bg != null)
            {
                Image bgImage = bg.GetComponent<Image>();
                if (bgImage != null)
                    bgImage.color = GalleryBgTint;
            }
        }

        // Handle UI_Com_Footer
        Transform uiFooter = canvasRoot.Find("UI_Com_Footer(Clone)");
        if (uiFooter != null)
        {
            Transform imgBg = uiFooter.Find("Img_Bg");
            if (imgBg != null)
            {
                Image originalBgImg = imgBg.GetComponent<Image>();
                if (originalBgImg != null && originalBgImg.enabled)
                    originalBgImg.enabled = false;

                Transform nestedImgBg = imgBg.Find("Img_Bg");
                if (nestedImgBg != null && nestedImgBg.gameObject.activeSelf)
                    nestedImgBg.gameObject.SetActive(false);

                if (imgBg.Find("footerbg") == null)
                {
                    GameObject footerBgGO = new GameObject("footerbg");
                    footerBgGO.transform.SetParent(imgBg, false);
                    footerBgGO.transform.SetSiblingIndex(0);

                    RectTransform footerBgRt = footerBgGO.AddComponent<RectTransform>();
                    footerBgRt.anchorMin = new Vector2(0f, 0f);
                    footerBgRt.anchorMax = new Vector2(1f, 0f);
                    footerBgRt.pivot = new Vector2(0.5f, 0f);
                    footerBgRt.sizeDelta = new Vector2(0f, 105f);
                    footerBgRt.anchoredPosition = Vector2.zero;

                    Image footerBgImg = footerBgGO.AddComponent<Image>();
                    footerBgImg.color = FooterBgTint;
                    footerBgImg.raycastTarget = false;
                }
            }
        }
    }

    private static void ApplySoundGalleryBg(Transform soundListRoot)
    {
        Transform soundList = soundListRoot.Find("Window01");
        if (soundList == null) return;

        EnsureGalleryBg(soundList, "PSPGallerySoundsBg", "PSPGallerySoundsBg", new Vector2(1920f, 1080f), new Vector2(0f, 54f));

        Transform titleArea = soundList.Find("Title_Area");
        if (titleArea != null)
        {
            Transform fontBehavior = titleArea.Find("Font_Behavior");
            if (fontBehavior != null && !fontBehavior.gameObject.activeSelf)
                fontBehavior.gameObject.SetActive(true);

            SetTmpColorWhite(titleArea, "Text_Title (1)");
            SetTmpColorWhite(titleArea, "Text_Title (2)");
        }
    }

    private static void ApplyGallery01Bg(Transform gallery01Root, GSDTitleSelect.State state)
    {
        Transform galleryMovies = gallery01Root.Find("Window01");
        if (galleryMovies == null) return;

        string desiredTexture = state switch
        {
            GSDTitleSelect.State.GalleryMovie => "PSPGalleryMoviesBg",
            GSDTitleSelect.State.GalleryEvent => "PSPGalleryEventsBg",
            _ => null
        };

        if (desiredTexture != null)
        {
            EnsureGalleryBg(galleryMovies, Gallery01BgObjectName, desiredTexture, new Vector2(1920f, 1080f), new Vector2(0f, 12f));
        }

        Transform imgBg = galleryMovies.Find("Img_bg");
        if (imgBg != null) imgBg.localScale = new Vector3(0.89f, 0.8f, 1f);

        Transform imgFlame = galleryMovies.Find("Img_Flame");
        if (imgFlame != null) imgFlame.localScale = new Vector3(0.89f, 0.8f, 1f);

        Transform scrollView = galleryMovies.Find("Scroll View");
        if (scrollView != null) scrollView.localScale = new Vector3(0.8f, 0.8f, 1f);
    }

    private static void TryReplaceGallery02ImgPicSprite(UIGallery02 gallery02)
    {
        if (gallery02 == null) return;

        // category: 0 = Endings, 1 = Staffroll; Select: 0 = S1, 1 = S2
        string targetTextureName = (gallery02.category, gallery02.Select) switch
        {
            (0, 0) => "UI_Bg_Img01_001_01",
            (0, 1) => "UI_Bg_Img01_001_02",
            (1, 0) => "UI_Bg_Img01_002_01",
            (1, 1) => "UI_Bg_Img01_002_02",
            _ => null
        };
        if (targetTextureName == null)
            return;

        Transform imgPicTransform = gallery02.transform.Find("Img_Pic");
        if (imgPicTransform == null)
            return;

        Image img = imgPicTransform.GetComponent<Image>();
        if (img == null)
            return;

        Sprite targetSprite = GetOrLoadSprite(targetTextureName);
        if (targetSprite == null || img.sprite == targetSprite)
            return;

        img.sprite = targetSprite;

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[PSPGalleryEnhanced] Replaced Img_Pic sprite to {targetTextureName}");
    }

    private static void EnsureGalleryBg(Transform parent, string objectName, string textureName, Vector2 fixedSize, Vector2 anchoredPos)
    {
        Sprite sprite = GetOrLoadSprite(textureName);
        if (sprite == null)
            return;

        Transform existing = parent.Find(objectName);
        if (existing != null)
        {
            Image existingImg = existing.GetComponent<Image>();
            if (existingImg != null && existingImg.sprite != sprite)
                existingImg.sprite = sprite;
            return;
        }

        GameObject bgGO = new GameObject(objectName);
        bgGO.transform.SetParent(parent, false);
        bgGO.transform.SetSiblingIndex(0);

        RectTransform bgRt = bgGO.AddComponent<RectTransform>();
        if (fixedSize != default)
        {
            bgRt.anchorMin = new Vector2(0.5f, 0.5f);
            bgRt.anchorMax = new Vector2(0.5f, 0.5f);
            bgRt.pivot = new Vector2(0.5f, 0.5f);
            bgRt.sizeDelta = fixedSize;
            bgRt.anchoredPosition = anchoredPos;
        }
        else
        {
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
        }

        Image bgImg = bgGO.AddComponent<Image>();
        bgImg.sprite = sprite;
        bgImg.color = Color.white;
        bgImg.raycastTarget = false;
    }

    private static void SetTmpColorWhite(Transform parent, string childName)
    {
        Transform child = parent.Find(childName);
        if (child == null) return;

        var tmp = child.GetComponent<TMPro.TextMeshProUGUI>();
        if (tmp != null) tmp.color = Color.white;
    }

    private static Sprite GetOrLoadSprite(string textureName)
    {
        if (_spriteCache.TryGetValue(textureName, out Sprite cached))
        {
            if (cached != null && cached)
                return cached;
            _spriteCache.Remove(textureName);
        }

        if (_missingTextures.Contains(textureName))
            return null;

        Texture2D tex = CustomTexturePatch.LoadCustomTexture(textureName);
        if (tex == null)
        {
            _missingTextures.Add(textureName);
            Plugin.Log.LogWarning($"[PSPGalleryEnhanced] {textureName} texture not found. Place {textureName}.png in PKCore/Textures/.");
            return null;
        }

        Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        sprite.name = textureName;
        UnityEngine.Object.DontDestroyOnLoad(sprite);
        _spriteCache[textureName] = sprite;
        return sprite;
    }
}
