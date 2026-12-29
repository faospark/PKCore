using System.Collections.Generic;
using HarmonyLib;
using TMPro;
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
    private const string SubmenuHeaderObjectName = "PSPGallerySubmenuHeader";
    private const string EventSectionHeaderS1Name = "PSPGalleryEventHeader_S1";
    private const string EventSectionHeaderS2Name = "PSPGalleryEventHeader_S2";
    private const int EventHeaderTopPadding = 84;

    private static bool _initialized = false;
    private static readonly Dictionary<string, Sprite> _spriteCache = new();
    private static readonly HashSet<string> _missingTextures = new();

    private static string _lastSelectedGalleryLabel;
    private static TMP_FontAsset _cachedNativeFont;
    private static Material _cachedNativeFontMaterial;
    private static GameObject _cachedWindowBgTemplate;
    private static GameObject _cachedWindowFrameTemplate;
    private static int? _originalGallery01PaddingTop;

    private static readonly Color GalleryBgTint = new(0.1f, 0.345f, 0.922f, 1f);
    private static readonly Color FooterBgTint = new(0f, 0f, 0f, 0.7f);
    private static readonly Color HeaderFallbackBgColor = new(0.05f, 0.08f, 0.16f, 0.88f);
    private static readonly Color HeaderTextColor = new(0.98f, 0.96f, 0.90f, 1f);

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
        CacheGalleryTopSelection(__instance);
    }

    [HarmonyPatch(typeof(UIGalleryTop01), nameof(UIGalleryTop01.SetSelect))]
    [HarmonyPostfix]
    public static void UIGalleryTop01_SetSelect_Postfix(UIGalleryTop01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        CacheGalleryTopSelection(__instance);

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
        ApplySubmenuHeader(__instance.transform, ResolveSubmenuLabel("Sounds"), 54f);
    }

    [HarmonyPatch(typeof(UISoundList01), nameof(UISoundList01.OnEnable))]
    [HarmonyPostfix]
    public static void UISoundList01_OnEnable_Postfix(UISoundList01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplySoundGalleryBg(__instance.transform);
        ApplySubmenuHeader(__instance.transform, ResolveSubmenuLabel("Sounds"), 54f);
    }

    // ── UIGallery01 hooks (Movies / Events Gallery) ───────────────────────

    [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.Init))]
    [HarmonyPostfix]
    public static void UIGallery01_Init_Postfix(UIGallery01 __instance, GSDTitleSelect.State _state)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, _state);
        ApplySubmenuHeader(__instance.transform, ResolveGallery01Label(_state), 12f);
        ApplyEventSectionHeaders(__instance, _state);
    }

    [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.OnEnable))]
    [HarmonyPostfix]
    public static void UIGallery01_OnEnable_Postfix(UIGallery01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, __instance.State);
        ApplySubmenuHeader(__instance.transform, ResolveGallery01Label(__instance.State), 12f);
        ApplyEventSectionHeaders(__instance, __instance.State);
    }

    // ── UIGallery02 hooks (Endings / Staffroll Gallery) ───────────────────

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.Init))]
    [HarmonyPostfix]
    public static void UIGallery02_Init_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        TryReplaceGallery02ImgPicSprite(__instance);
        ApplySubmenuHeader(__instance.transform, ResolveGallery02Label(__instance.category), 0f);
    }

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.OnEnable))]
    [HarmonyPostfix]
    public static void UIGallery02_OnEnable_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        TryReplaceGallery02ImgPicSprite(__instance);
        ApplySubmenuHeader(__instance.transform, ResolveGallery02Label(__instance.category), 0f);
    }

    [HarmonyPatch(typeof(UIGallery02), nameof(UIGallery02.SetSelect))]
    [HarmonyPostfix]
    public static void UIGallery02_SetSelect_Postfix(UIGallery02 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        TryReplaceGallery02ImgPicSprite(__instance);
    }

    // ── UITips hooks (Global UI_Com_Footer styling when EnhancedGallery is on) ──

    [HarmonyPatch(typeof(UITips), nameof(UITips.OpenTips))]
    [HarmonyPostfix]
    public static void UITips_OpenTips_Postfix(UITips __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyFooterStyle(__instance.transform);
    }

    [HarmonyPatch(typeof(UITips), nameof(UITips.SetTips), new[] { typeof(UITips.TIPS_TYPE) })]
    [HarmonyPostfix]
    public static void UITips_SetTips_Postfix(UITips __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyFooterStyle(__instance.transform);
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
        ApplyFooterStyle(canvasRoot.Find("UI_Com_Footer(Clone)"));
    }

    private static void ApplyFooterStyle(Transform uiFooter)
    {
        if (uiFooter == null) return;

        Transform imgBg = uiFooter.Find("Img_Bg");
        if (imgBg == null) return;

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

        var tmp = child.GetComponent<TextMeshProUGUI>();
        if (tmp != null) tmp.color = Color.white;
    }

    // ── Submenu Header Plaque (Native TMP + Native Window Chrome) ─────────

    private static void CacheGalleryTopSelection(UIGalleryTop01 top)
    {
        if (top == null || top.text == null || top.text.Length == 0)
            return;

        for (int i = 0; i < top.text.Length; i++)
        {
            var entry = top.text[i];
            if (entry != null && entry.font != null)
            {
                _cachedNativeFont = entry.font;
                _cachedNativeFontMaterial = entry.fontSharedMaterial;
                break;
            }
        }

        int idx = top.Select;
        if (idx >= 0 && idx < top.text.Length && top.text[idx] != null)
        {
            string label = top.text[idx].text?.Trim();
            if (!string.IsNullOrEmpty(label))
                _lastSelectedGalleryLabel = label;
        }
    }

    private static string ResolveSubmenuLabel(string fallback)
    {
        return !string.IsNullOrEmpty(_lastSelectedGalleryLabel) ? _lastSelectedGalleryLabel : fallback;
    }

    private static string ResolveGallery01Label(GSDTitleSelect.State state)
    {
        string fallback = state switch
        {
            GSDTitleSelect.State.GalleryMovie => "Movies",
            GSDTitleSelect.State.GalleryEvent => "Events",
            _ => "Gallery"
        };
        return ResolveSubmenuLabel(fallback);
    }

    private static string ResolveGallery02Label(int category)
    {
        string fallback = category switch
        {
            0 => "Endings",
            1 => "Staff Roll",
            _ => "Gallery"
        };
        return ResolveSubmenuLabel(fallback);
    }

    private static void CacheWindowTemplatesFrom(Transform submenuRoot)
    {
        if (_cachedWindowBgTemplate != null && _cachedWindowFrameTemplate != null)
            return;

        TryCacheTemplatesFromWindow(submenuRoot.Find("Window01"));

        if ((_cachedWindowBgTemplate == null || _cachedWindowFrameTemplate == null) && submenuRoot.parent != null)
        {
            TryCacheTemplatesFromWindow(submenuRoot.parent.Find("UI_SoundList_01(Clone)/Window01"));
            TryCacheTemplatesFromWindow(submenuRoot.parent.Find("UI_Gallery_01(Clone)/Window01"));
        }
    }

    private static void TryCacheTemplatesFromWindow(Transform window)
    {
        if (window == null) return;

        if (_cachedWindowBgTemplate == null)
        {
            Transform bg = window.Find("Img_bg") ?? window.Find("Img_Bg");
            if (bg != null)
                _cachedWindowBgTemplate = bg.gameObject;
        }

        if (_cachedWindowFrameTemplate == null)
        {
            Transform frame = window.Find("Img_Flame") ?? window.Find("Img_flame");
            if (frame != null)
                _cachedWindowFrameTemplate = frame.gameObject;
        }
    }

    private static void StretchCloneToParent(GameObject clone, Transform parent, int uiLayer, string name)
    {
        clone.name = name;
        clone.layer = uiLayer;
        clone.SetActive(true);
        clone.transform.SetParent(parent, false);
        clone.transform.localScale = Vector3.one;

        RectTransform rt = clone.GetComponent<RectTransform>();
        if (rt != null)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.anchoredPosition = Vector2.zero;
        }

        Image img = clone.GetComponent<Image>();
        if (img != null)
            img.raycastTarget = false;
    }

    private static TextMeshProUGUI FindNativeTmpSource(Transform submenuRoot)
    {
        var existingTmp = submenuRoot.GetComponentInChildren<TextMeshProUGUI>(true);
        if (existingTmp != null && existingTmp.font != null)
        {
            if (_cachedNativeFont == null)
            {
                _cachedNativeFont = existingTmp.font;
                _cachedNativeFontMaterial = existingTmp.fontSharedMaterial;
            }
            return existingTmp;
        }
        return null;
    }

    private static void ApplySubmenuHeader(Transform submenuRoot, string titleText, float bgOffsetY)
    {
        if (submenuRoot == null || string.IsNullOrEmpty(titleText))
            return;

        CacheWindowTemplatesFrom(submenuRoot);
        var nativeTmpSource = FindNativeTmpSource(submenuRoot);

        // Parent to Window01 when present so we share its exact Canvas and coordinate space
        Transform targetParent = submenuRoot.Find("Window01") ?? submenuRoot;
        int uiLayer = targetParent.gameObject.layer;

        Transform existing = targetParent.Find(SubmenuHeaderObjectName);
        if (existing != null)
        {
            existing.SetAsLastSibling();
            var existingLabel = existing.Find("Header_Text")?.GetComponent<TextMeshProUGUI>();
            if (existingLabel != null)
            {
                ApplyNativeFont(existingLabel, nativeTmpSource);
                existingLabel.text = titleText;
            }
            return;
        }

        // Root plaque aligned to top-left above Window01 in 1920x1080 center-anchored space
        GameObject headerGO = new GameObject(SubmenuHeaderObjectName);
        headerGO.layer = uiLayer;
        headerGO.transform.SetParent(targetParent, false);
        headerGO.transform.SetAsLastSibling();

        // Align left edge pixel-perfectly with Window01's Img_Flame when present
        float leftX = -836f;
        Transform windowFlame = targetParent.Find("Img_Flame") ?? targetParent.Find("Img_flame");
        if (windowFlame != null)
        {
            RectTransform flameRt = windowFlame.GetComponent<RectTransform>();
            if (flameRt != null && flameRt.rect.width > 0f)
                leftX = flameRt.anchoredPosition.x + flameRt.rect.xMin * flameRt.localScale.x;
        }

        RectTransform headerRt = headerGO.AddComponent<RectTransform>();
        headerRt.anchorMin = new Vector2(0.5f, 0.5f);
        headerRt.anchorMax = new Vector2(0.5f, 0.5f);
        headerRt.pivot = new Vector2(0f, 1f);
        headerRt.anchoredPosition = new Vector2(leftX, 540f + bgOffsetY - 44f);
        headerRt.sizeDelta = new Vector2(540f, 76f);

        // Native background cloned directly from Window01/Img_bg
        if (_cachedWindowBgTemplate != null)
        {
            GameObject bgClone = UnityEngine.Object.Instantiate(_cachedWindowBgTemplate);
            StretchCloneToParent(bgClone, headerGO.transform, uiLayer, "Header_Bg");
        }
        else
        {
            GameObject bgGO = new GameObject("Header_Bg");
            bgGO.layer = uiLayer;
            bgGO.transform.SetParent(headerGO.transform, false);
            RectTransform bgRt = bgGO.AddComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            Image bgImg = bgGO.AddComponent<Image>();
            bgImg.color = HeaderFallbackBgColor;
            bgImg.raycastTarget = false;
        }

        // Native border cloned directly from Window01/Img_Flame
        if (_cachedWindowFrameTemplate != null)
        {
            GameObject frameClone = UnityEngine.Object.Instantiate(_cachedWindowFrameTemplate);
            StretchCloneToParent(frameClone, headerGO.transform, uiLayer, "Header_Frame");
        }

        // Native TextMeshProUGUI label
        GameObject textGO = new GameObject("Header_Text");
        textGO.layer = uiLayer;
        textGO.transform.SetParent(headerGO.transform, false);
        RectTransform textRt = textGO.AddComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(28f, 6f);
        textRt.offsetMax = new Vector2(-24f, -6f);

        TextMeshProUGUI tmp = textGO.AddComponent<TextMeshProUGUI>();
        ApplyNativeFont(tmp, nativeTmpSource);
        tmp.text = titleText;
        tmp.fontSize = 36f;
        tmp.color = HeaderTextColor;
        tmp.alignment = TextAlignmentOptions.MidlineLeft;
        tmp.enableWordWrapping = false;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[PSPGalleryEnhanced] Created submenu header '{titleText}' under {submenuRoot.name}/{targetParent.name} (bgClone={_cachedWindowBgTemplate != null}, frameClone={_cachedWindowFrameTemplate != null})");
    }

    // ── Event Viewer Section Labels (Native TMP, ignoreLayout) ────────────

    private static void ApplyEventSectionHeaders(UIGallery01 gallery, GSDTitleSelect.State state)
    {
        if (gallery == null) return;

        RectTransform content = gallery.content;
        if (content == null) return;

        GridLayoutGroup grid = content.GetComponent<GridLayoutGroup>();
        if (grid == null) return;

        if (state != GSDTitleSelect.State.GalleryEvent)
        {
            SetHeaderActive(content, EventSectionHeaderS1Name, false);
            SetHeaderActive(content, EventSectionHeaderS2Name, false);

            if (_originalGallery01PaddingTop.HasValue && grid.padding.top != _originalGallery01PaddingTop.Value)
            {
                grid.padding.top = _originalGallery01PaddingTop.Value;
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            }
            return;
        }

        if (!_originalGallery01PaddingTop.HasValue)
            _originalGallery01PaddingTop = grid.padding.top;

        int targetTopPadding = _originalGallery01PaddingTop.Value + EventHeaderTopPadding;
        if (grid.padding.top != targetTopPadding)
        {
            grid.padding.top = targetTopPadding;
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        }

        int cols = Mathf.Max(1, grid.constraintCount);
        int s1Count = (Plugin.Config?.EnableS1ExtraEventViewer?.Value == true && gallery.Length >= 25) ? 13 : 4;
        int s1Rows = (s1Count + cols - 1) / cols;

        float padLeft = grid.padding.left;
        float padTop = grid.padding.top;
        float rowStride = grid.cellSize.y + grid.spacing.y;

        float s1LabelY = -(padTop - 52f);
        float s2LabelY = -(padTop + s1Rows * rowStride - 52f);

        var nativeTmpSource = FindNativeTmpSource(gallery.transform);
        int uiLayer = content.gameObject.layer;

        EnsureEventSectionHeader(content, EventSectionHeaderS1Name, "Suikoden I", padLeft, s1LabelY, uiLayer, nativeTmpSource);

        if (gallery.Length > s1Count)
            EnsureEventSectionHeader(content, EventSectionHeaderS2Name, "Suikoden II", padLeft, s2LabelY, uiLayer, nativeTmpSource);
        else
            SetHeaderActive(content, EventSectionHeaderS2Name, false);
    }

    private static void SetHeaderActive(Transform content, string name, bool active)
    {
        Transform existing = content.Find(name);
        if (existing != null && existing.gameObject.activeSelf != active)
            existing.gameObject.SetActive(active);
    }

    private static void EnsureEventSectionHeader(
        RectTransform content,
        string objectName,
        string labelText,
        float leftX,
        float topY,
        int uiLayer,
        TextMeshProUGUI nativeTmpSource)
    {
        Transform existing = content.Find(objectName);
        GameObject headerGO;
        TextMeshProUGUI tmp;
        RectTransform rt;

        if (existing != null)
        {
            headerGO = existing.gameObject;
            if (!headerGO.activeSelf)
                headerGO.SetActive(true);
            rt = headerGO.GetComponent<RectTransform>();
            tmp = headerGO.GetComponent<TextMeshProUGUI>();
        }
        else
        {
            headerGO = new GameObject(objectName);
            headerGO.layer = uiLayer;
            headerGO.transform.SetParent(content, false);

            rt = headerGO.AddComponent<RectTransform>();
            var layoutElement = headerGO.AddComponent<LayoutElement>();
            layoutElement.ignoreLayout = true;

            tmp = headerGO.AddComponent<TextMeshProUGUI>();
            tmp.fontSize = 28f;
            tmp.color = HeaderTextColor;
            tmp.alignment = TextAlignmentOptions.BottomLeft;
            tmp.enableWordWrapping = false;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
        }

        headerGO.transform.SetAsLastSibling();

        if (rt != null)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(-leftX, 36f);
            rt.anchoredPosition = new Vector2(leftX, topY);
        }

        if (tmp != null)
        {
            ApplyNativeFont(tmp, nativeTmpSource);
            tmp.text = labelText;
        }
    }

    private static void ApplyNativeFont(TextMeshProUGUI target, TextMeshProUGUI source)
    {
        TMP_FontAsset font = _cachedNativeFont ?? source?.font;
        Material mat = _cachedNativeFontMaterial ?? source?.fontSharedMaterial;

        if (font != null)
            target.font = font;
        if (mat != null)
            target.fontSharedMaterial = mat;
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
