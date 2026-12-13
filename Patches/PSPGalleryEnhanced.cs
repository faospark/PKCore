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
    private static bool _initialized = false;
    private static bool _soundsBgCreated = false;
    private static string _currentMoviesBgName = null;
    private static GSDTitleSelect.State _lastGallery01State = GSDTitleSelect.State.NONE;
    private static Texture2D _moviesBgTex = null;
    private static Texture2D _eventsBgTex = null;
    private static Texture2D _gallery02ImgPicTex01 = null;
    private static Texture2D _gallery02ImgPicTex02 = null;
    private static Texture2D _gallery02ImgPicTex03 = null;
    private static Texture2D _gallery02ImgPicTex04 = null;

    private static bool IsEnabled => Plugin.Config?.EnhancedGallery?.Value == true;

    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;

        GameDetection.OnGameChanged += gameId =>
        {
            if (gameId != "Main")
                ResetState();
        };
    }

    private static void ResetState()
    {
        _soundsBgCreated = false;
        _currentMoviesBgName = null;
        _lastGallery01State = GSDTitleSelect.State.NONE;
        _moviesBgTex = null;
        _eventsBgTex = null;
        _gallery02ImgPicTex01 = null;
        _gallery02ImgPicTex02 = null;
        _gallery02ImgPicTex03 = null;
        _gallery02ImgPicTex04 = null;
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
        _lastGallery01State = _state;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, _state);
    }

    [HarmonyPatch(typeof(UIGallery01), nameof(UIGallery01.OnEnable))]
    [HarmonyPostfix]
    public static void UIGallery01_OnEnable_Postfix(UIGallery01 __instance)
    {
        if (!IsEnabled || __instance == null) return;
        ApplyGalleryChrome(__instance.transform);
        ApplyGallery01Bg(__instance.transform, _lastGallery01State);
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
                    bgImage.color = new Color(0.1f, 0.345f, 0.922f, 1f);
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
                    footerBgImg.color = new Color(0f, 0f, 0f, 0.7f);
                    footerBgImg.raycastTarget = false;
                }
            }
        }
    }

    private static void ApplySoundGalleryBg(Transform soundListRoot)
    {
        Transform soundList = soundListRoot.Find("Window01");
        if (soundList == null) return;

        if (!_soundsBgCreated || soundList.Find("PSPGallerySoundsBg") == null)
        {
            TryInsertGalleryBg(soundList.gameObject, "PSPGallerySoundsBg", ref _soundsBgCreated, new Vector2(1920, 1080), new Vector2(0, 54));
        }

        Transform titleArea = soundList.Find("Title_Area");
        if (titleArea != null)
        {
            Transform fontBehavior = titleArea.Find("Font_Behavior");
            if (fontBehavior != null) fontBehavior.gameObject.SetActive(true);

            Transform title1 = titleArea.Find("Text_Title (1)");
            if (title1 != null)
            {
                var tmp1 = title1.GetComponent<TMPro.TextMeshProUGUI>();
                if (tmp1 != null) tmp1.color = new Color(1f, 1f, 1f, 1f);
            }

            Transform title2 = titleArea.Find("Text_Title (2)");
            if (title2 != null)
            {
                var tmp2 = title2.GetComponent<TMPro.TextMeshProUGUI>();
                if (tmp2 != null) tmp2.color = new Color(1f, 1f, 1f, 1f);
            }
        }
    }

    private static void ApplyGallery01Bg(Transform gallery01Root, GSDTitleSelect.State state)
    {
        Transform galleryMovies = gallery01Root.Find("Window01");
        if (galleryMovies == null) return;

        string desired = null;
        Texture2D desiredTex = null;

        if (state == GSDTitleSelect.State.GalleryMovie)
        {
            desired = "PSPGalleryMoviesBg";
            if (_moviesBgTex == null) _moviesBgTex = CustomTexturePatch.LoadCustomTexture(desired);
            desiredTex = _moviesBgTex;
        }
        else if (state == GSDTitleSelect.State.GalleryEvent)
        {
            desired = "PSPGalleryEventsBg";
            if (_eventsBgTex == null) _eventsBgTex = CustomTexturePatch.LoadCustomTexture(desired);
            desiredTex = _eventsBgTex;
        }
        else if (gallery01Root.parent != null)
        {
            // Fallback: inspect sibling UIGalleryTop01 selection if OnEnable fired before Init
            Transform top01 = gallery01Root.parent.Find("UI_Gallery_Top01(Clone)");
            if (top01 != null)
            {
                Transform imgSelectMovies = top01.Find("Scroll View/Viewport/Content/UI_Gallery_Button_Set (1)/Img_Select");
                Transform imgSelectEvents = top01.Find("Scroll View/Viewport/Content/UI_Gallery_Button_Set (2)/Img_Select");
                if (imgSelectMovies != null && imgSelectMovies.gameObject.activeSelf)
                {
                    desired = "PSPGalleryMoviesBg";
                    if (_moviesBgTex == null) _moviesBgTex = CustomTexturePatch.LoadCustomTexture(desired);
                    desiredTex = _moviesBgTex;
                }
                else if (imgSelectEvents != null && imgSelectEvents.gameObject.activeSelf)
                {
                    desired = "PSPGalleryEventsBg";
                    if (_eventsBgTex == null) _eventsBgTex = CustomTexturePatch.LoadCustomTexture(desired);
                    desiredTex = _eventsBgTex;
                }
            }
        }

        if (desired != null && (desired != _currentMoviesBgName || galleryMovies.Find(desired) == null))
        {
            if (_currentMoviesBgName != null && _currentMoviesBgName != desired)
            {
                Transform old = galleryMovies.Find(_currentMoviesBgName);
                if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            }
            bool dummy = false;
            TryInsertGalleryBg(galleryMovies.gameObject, desired, ref dummy, new Vector2(1920, 1080), new Vector2(0, 12f), desiredTex);
            _currentMoviesBgName = desired;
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

        Transform imgPicTransform = gallery02.transform.Find("Img_Pic");
        if (imgPicTransform == null)
            return;

        Image img = imgPicTransform.GetComponent<Image>();
        if (img == null)
            return;

        Transform galleryParent = gallery02.transform.parent;
        Transform top01 = galleryParent != null ? galleryParent.Find("UI_Gallery_Top01(Clone)") : null;
        if (top01 == null)
            return;

        Transform topButton3Select = top01.Find("Scroll View/Viewport/Content/UI_Gallery_Button_Set (3)/Img_Select");
        Transform topButton4Select = top01.Find("Scroll View/Viewport/Content/UI_Gallery_Button_Set (4)/Img_Select");

        bool isTopButton3Active = topButton3Select != null && topButton3Select.gameObject.activeSelf;
        bool isTopButton4Active = topButton4Select != null && topButton4Select.gameObject.activeSelf;
        if (!isTopButton3Active && !isTopButton4Active)
            return;

        Transform button1Select = gallery02.transform.Find("Btn_Set01/Button_1/Img_Select");
        Transform button2Select = gallery02.transform.Find("Btn_Set01/Button_2/Img_Select");

        bool isButton1Active = button1Select != null && button1Select.gameObject.activeSelf;
        bool isButton2Active = button2Select != null && button2Select.gameObject.activeSelf;

        string targetTextureName = null;
        Texture2D targetTexture = null;

        if (isTopButton3Active && isButton1Active)
        {
            targetTextureName = "UI_Bg_Img01_001_01";
            if (_gallery02ImgPicTex01 == null)
                _gallery02ImgPicTex01 = CustomTexturePatch.LoadCustomTexture(targetTextureName);
            targetTexture = _gallery02ImgPicTex01;
        }
        else if (isTopButton3Active && isButton2Active)
        {
            targetTextureName = "UI_Bg_Img01_001_02";
            if (_gallery02ImgPicTex02 == null)
                _gallery02ImgPicTex02 = CustomTexturePatch.LoadCustomTexture(targetTextureName);
            targetTexture = _gallery02ImgPicTex02;
        }
        else if (isTopButton4Active && isButton1Active)
        {
            targetTextureName = "UI_Bg_Img01_002_01";
            if (_gallery02ImgPicTex03 == null)
                _gallery02ImgPicTex03 = CustomTexturePatch.LoadCustomTexture(targetTextureName);
            targetTexture = _gallery02ImgPicTex03;
        }
        else if (isTopButton4Active && isButton2Active)
        {
            targetTextureName = "UI_Bg_Img01_002_02";
            if (_gallery02ImgPicTex04 == null)
                _gallery02ImgPicTex04 = CustomTexturePatch.LoadCustomTexture(targetTextureName);
            targetTexture = _gallery02ImgPicTex04;
        }
        else
        {
            return;
        }

        if (targetTexture == null)
        {
            Plugin.Log.LogWarning($"[PSPGalleryEnhanced] {targetTextureName} texture not found. Place {targetTextureName}.png in PKCore/Textures/.");
            return;
        }

        string currentName = img.sprite != null ? img.sprite.name : null;
        if (currentName == targetTextureName)
            return;

        Sprite newSprite = Sprite.Create(targetTexture, new Rect(0, 0, targetTexture.width, targetTexture.height), new Vector2(0.5f, 0.5f), 100f);
        newSprite.name = targetTextureName;
        img.sprite = newSprite;

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogInfo($"[PSPGalleryEnhanced] Replaced Img_Pic sprite to {targetTextureName}");
    }

    private static void TryInsertGalleryBg(GameObject parent, string textureName, ref bool createdFlag, Vector2 fixedSize = default, Vector2 anchoredPos = default, Texture2D preloadedTex = null)
    {
        if (parent.transform.Find(textureName) != null)
        {
            createdFlag = true;
            return;
        }

        Texture2D tex = preloadedTex != null ? preloadedTex : CustomTexturePatch.LoadCustomTexture(textureName);
        if (tex == null)
        {
            Plugin.Log.LogWarning($"[PSPGalleryEnhanced] {textureName} texture not found. Place {textureName}.png in PKCore/Textures/.");
            createdFlag = true;
            return;
        }

        GameObject bgGO = new GameObject(textureName);
        bgGO.transform.SetParent(parent.transform, false);
        bgGO.transform.SetSiblingIndex(0);

        RectTransform bgRt = bgGO.AddComponent<RectTransform>();
        if (fixedSize != default)
        {
            bgRt.anchorMin = new Vector2(0.5f, 0.5f);
            bgRt.anchorMax = new Vector2(0.5f, 0.5f);
            bgRt.pivot     = new Vector2(0.5f, 0.5f);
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
        bgImg.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        bgImg.color = Color.white;
        bgImg.raycastTarget = false;

        createdFlag = true;
    }
}
