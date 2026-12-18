using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using DG.Tweening;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

[HarmonyPatch]
public static class PSPLauncherPatch
{
    private static bool _bgCreated = false;
    private static Tween _overlayTween = null;
    private static LauncherView _activeView = null;
    private static bool _hasSavedMenuPos = false;
    private static Vector3 _savedGs1Pos;
    private static Vector3 _savedGs2Pos;

    private static readonly Dictionary<string, Sprite> _spriteCache = new();
    private static readonly Dictionary<int, Sprite> _savedGlowSprites = new();
    private static readonly HashSet<string> _missingTextures = new();

    // How long (seconds) it takes the overlay to travel across the screen
    private const float OverlayScrollDuration = 12f;

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.Initialize))]
    [HarmonyPostfix]
    public static void LauncherView_Initialize_Postfix(LauncherView __instance)
    {
        if (__instance != null) _activeView = __instance;
        ApplyToLauncherView(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.Start))]
    [HarmonyPostfix]
    public static void LauncherView_Start_Postfix(LauncherView __instance)
    {
        if (__instance != null) _activeView = __instance;
        ApplyToLauncherView(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.SetLauncherUIDisp))]
    [HarmonyPostfix]
    public static void LauncherView_SetLauncherUIDisp_Postfix(LauncherView __instance, bool dispOn)
    {
        if (__instance != null) _activeView = __instance;

        if (dispOn)
        {
            ApplyToLauncherView(__instance);
            if (Plugin.Config?.PSPLauncher?.Value == true && _overlayTween != null && _overlayTween.IsActive())
                _overlayTween.Play();
        }
        else if (_overlayTween != null && _overlayTween.IsActive())
        {
            _overlayTween.Pause();
        }
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.OnDestroy))]
    [HarmonyPostfix]
    public static void LauncherView_OnDestroy_Postfix()
    {
        if (_overlayTween != null)
        {
            _overlayTween.Kill(false);
            _overlayTween = null;
        }
        _activeView = null;
        _bgCreated = false;
        _hasSavedMenuPos = false;
        _savedGlowSprites.Clear();
        _missingTextures.Clear();
    }

    /// <summary>
    /// Live-toggles between Default and PSP launcher layout from Settings 2 without requiring a restart.
    /// </summary>
    public static void SetPSPLauncherEnabled(bool enabled)
    {
        if (Plugin.Config?.PSPLauncher != null)
        {
            Plugin.Config.PSPLauncher.Value = enabled;
            try
            {
                Plugin.Config.PSPLauncher.ConfigFile.Save();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[PSPLauncherPatch] Failed to save config: {ex.Message}");
            }
        }

        LauncherView view = (_activeView != null && _activeView)
            ? _activeView
            : UnityEngine.Object.FindObjectOfType<LauncherView>();

        if (view == null)
            return;

        _activeView = view;

        if (enabled)
        {
            ApplyToLauncherView(view, forceApply: true);
            if (_overlayTween != null && _overlayTween.IsActive())
                _overlayTween.Play();
        }
        else
        {
            RevertLauncherView(view);
        }
    }

    private static Transform FindWaterTransform(LauncherView view)
    {
        Transform root = view.transform.root;
        return root.Find("Launcher_Root_3d_bg/model_water")
               ?? view.transform.Find("Launcher_Root_3d_bg/model_water");
    }

    private static Transform FindUiCanvas(LauncherView view)
    {
        Transform root = view.transform.root;
        return view.transform.Find("Launcher_Root_UI/UI_Canvas")
               ?? root.Find("Launcher_Root_UI/UI_Canvas");
    }

    private static void ApplyToLauncherView(LauncherView view, bool forceApply = false)
    {
        if (view == null || Plugin.Config?.PSPLauncher?.Value != true)
            return;

        Transform waterTransform = FindWaterTransform(view);
        if (waterTransform != null && waterTransform.gameObject.activeSelf)
        {
            waterTransform.gameObject.SetActive(false);
        }

        if (!_bgCreated || forceApply)
        {
            Transform uiCanvas = FindUiCanvas(view);
            if (uiCanvas != null)
                ApplyPSPLayout(uiCanvas.gameObject);
        }
    }

    private static void RevertLauncherView(LauncherView view)
    {
        if (view == null)
            return;

        if (_overlayTween != null && _overlayTween.IsActive())
            _overlayTween.Pause();

        Transform waterTransform = FindWaterTransform(view);
        if (waterTransform != null && !waterTransform.gameObject.activeSelf)
            waterTransform.gameObject.SetActive(true);

        Transform uiCanvas = FindUiCanvas(view);
        if (uiCanvas == null)
            return;

        // Hide PSP injected elements
        SetChildActive(uiCanvas, "PSPBg", false);
        SetChildActive(uiCanvas, "PSPOverlay", false);
        SetChildActive(uiCanvas, "screen/UI_Top_Title02_003", false);

        // Restore vanilla screen chrome & header group (keeps whichever single header child LauncherView has active)
        SetChildActive(uiCanvas, "screen/screen_gradation", true);
        SetChildActive(uiCanvas, "screen/frame", true);
        SetChildActive(uiCanvas, "screen/title", true);
        SetChildActive(uiCanvas, "header_group", true);

        // Restore menu_gs1 & menu_gs2
        RevertGameMenu(uiCanvas, "menu_group/menu_title/menu_gs1/all", _hasSavedMenuPos ? _savedGs1Pos : null, "UI_Top_Title_BG_GSD1", "PSPSuikoden1Logo");
        RevertGameMenu(uiCanvas, "menu_group/menu_title/menu_gs2/all", _hasSavedMenuPos ? _savedGs2Pos : null, "UI_Top_Title_BG_GSD2", "PSPSuikoden2Logo");
    }

    private static void RevertGameMenu(
        Transform launcherRoot,
        string menuAllPath,
        Vector3? savedPos,
        string bgTextureName,
        string logoTextureName)
    {
        Transform menuAll = launcherRoot.Find(menuAllPath);
        if (menuAll == null)
            return;

        if (savedPos.HasValue)
            menuAll.localPosition = savedPos.Value;

        SetChildActive(menuAll, "reflect", true);

        Transform body = menuAll.Find("body");
        if (body == null)
            return;

        SetChildActive(body, "title", true);
        SetChildActive(body, "pic", true);
        RestoreGlowSprite(body);
        SetChildActive(body, bgTextureName, false);
        SetChildActive(body, logoTextureName, false);
    }

    private static void ApplyPSPLayout(GameObject launcherRoot)
    {
        Transform rootTransform = launcherRoot.transform;

        // Save vanilla menu positions once before first modification
        if (!_hasSavedMenuPos)
        {
            Transform gs1All = rootTransform.Find("menu_group/menu_title/menu_gs1/all");
            Transform gs2All = rootTransform.Find("menu_group/menu_title/menu_gs2/all");
            if (gs1All != null && gs2All != null)
            {
                _savedGs1Pos = gs1All.localPosition;
                _savedGs2Pos = gs2All.localPosition;
                _hasSavedMenuPos = true;
            }
        }

        // --- Background (index 0, behind everything) ---
        Transform existingBg = rootTransform.Find("PSPBg");
        if (existingBg != null)
        {
            if (!existingBg.gameObject.activeSelf)
                existingBg.gameObject.SetActive(true);
        }
        else
        {
            Sprite bgSprite = GetOrLoadSprite("PSPLauncherbg");
            if (bgSprite == null)
            {
                _bgCreated = true;
                return;
            }

            GameObject bgGO = new GameObject("PSPBg");
            bgGO.transform.SetParent(rootTransform, false);
            bgGO.transform.SetSiblingIndex(0);

            RectTransform bgRt = bgGO.AddComponent<RectTransform>();
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;

            Image bgImg = bgGO.AddComponent<Image>();
            bgImg.sprite = bgSprite;
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;
        }

        // Disable vanilla screen chrome & header group as a whole so LauncherView hover animations cannot leak vanilla headers into PSP
        SetChildActive(rootTransform, "screen/screen_gradation", false);
        SetChildActive(rootTransform, "screen/frame", false);
        SetChildActive(rootTransform, "screen/title", false);
        SetChildActive(rootTransform, "header_group", false);

        // Insert or show top title
        Transform screenGroup = rootTransform.Find("screen");
        if (screenGroup != null)
        {
            EnsureImageElement(
                screenGroup,
                "UI_Top_Title02_003",
                new Vector3(0f, 354.713f, 0f),
                new Vector3(0.55f, 0.55f, 1f));
        }

        // --- Scrolling overlay (index 1, just above bg) ---
        Transform existingOverlay = rootTransform.Find("PSPOverlay");
        if (existingOverlay != null)
        {
            if (!existingOverlay.gameObject.activeSelf)
                existingOverlay.gameObject.SetActive(true);
        }
        else
        {
            Sprite overlaySprite = GetOrLoadSprite("PSPLauncherOverlay", warnIfMissing: false);
            if (overlaySprite != null)
            {
                CreateScrollingOverlay(launcherRoot, overlaySprite);
            }
        }

        // Setup Suikoden I & II menu cards
        SetupGameMenu(
            rootTransform,
            "menu_group/menu_title/menu_gs1/all",
            new Vector3(-0.0004f, -73.1621f, 0f),
            "UI_Top_Title_BG_GSD1",
            new Vector3(-11f, 256.5577f, 0f),
            new Vector3(0.9f, 0.9f, 1f),
            "PSPSuikoden1Logo",
            new Vector3(2.6419f, 437.0217f, 0f),
            new Vector3(0.18f, 0.18f, 1f),
            "launcher_menu_gs1_active");

        SetupGameMenu(
            rootTransform,
            "menu_group/menu_title/menu_gs2/all",
            new Vector3(0.0004f, -78.1504f, 0f),
            "UI_Top_Title_BG_GSD2",
            new Vector3(-3.9999f, 236.2321f, 0f),
            new Vector3(0.9f, 0.9f, 1f),
            "PSPSuikoden2Logo",
            new Vector3(-5.1141f, 393.6655f, 0f),
            new Vector3(0.3f, 0.3f, 1f),
            "launcher_menu_gs2_active");

        _bgCreated = true;
    }

    private static void SetupGameMenu(
        Transform launcherRoot,
        string menuAllPath,
        Vector3 menuLocalPos,
        string bgTextureName,
        Vector3 bgPos,
        Vector3 bgScale,
        string logoTextureName,
        Vector3 logoPos,
        Vector3 logoScale,
        string glowTextureName)
    {
        Transform menuAll = launcherRoot.Find(menuAllPath);
        if (menuAll == null)
            return;

        menuAll.localPosition = menuLocalPos;
        SetChildActive(menuAll, "reflect", false);

        Transform body = menuAll.Find("body");
        if (body == null)
            return;

        SetChildActive(body, "title", false);
        SetChildActive(body, "pic", false);
        ApplyGlowSprite(body, glowTextureName);

        Transform efcActive = body.Find("efc_active");
        int bgSiblingIndex = efcActive != null ? efcActive.GetSiblingIndex() + 1 : 0;

        EnsureImageElement(body, bgTextureName, bgPos, bgScale, bgSiblingIndex);
        EnsureImageElement(body, logoTextureName, logoPos, logoScale);
    }

    private static void EnsureImageElement(
        Transform parent,
        string textureName,
        Vector3 localPos,
        Vector3 localScale,
        int? siblingIndex = null)
    {
        Transform existing = parent.Find(textureName);
        if (existing != null)
        {
            if (!existing.gameObject.activeSelf)
                existing.gameObject.SetActive(true);
            return;
        }

        Sprite sprite = GetOrLoadSprite(textureName);
        if (sprite == null)
            return;

        GameObject go = new GameObject(textureName);
        go.transform.SetParent(parent, false);
        if (siblingIndex.HasValue)
            go.transform.SetSiblingIndex(siblingIndex.Value);

        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(sprite.rect.width, sprite.rect.height);
        rt.localPosition = localPos;
        rt.localScale = localScale;

        Image img = go.AddComponent<Image>();
        img.sprite = sprite;
        img.color = Color.white;
        img.raycastTarget = false;
    }

    private static void CreateScrollingOverlay(GameObject parent, Sprite overlaySprite)
    {
        // Two-tile seamless scroll:
        // A container holding two side-by-side copies of the sprite is animated
        // one tile-width to the left, then restarts. At the restart point tile B
        // is exactly where tile A started, so the loop is invisible.
        RectTransform parentRt = parent.GetComponent<RectTransform>();
        float tileWidth = parentRt != null && parentRt.rect.width > 1920f
            ? parentRt.rect.width
            : 1920f;

        GameObject containerGO = new GameObject("PSPOverlay");
        containerGO.transform.SetParent(parent.transform, false);
        containerGO.transform.SetSiblingIndex(1); // just above PSPBg

        RectTransform containerRt = containerGO.AddComponent<RectTransform>();
        containerRt.anchorMin = new Vector2(0f, 0f);
        containerRt.anchorMax = new Vector2(0f, 1f);
        containerRt.pivot = new Vector2(0f, 0.5f);
        containerRt.sizeDelta = new Vector2(tileWidth * 2f, 0f);
        containerRt.anchoredPosition = Vector2.zero;

        for (int i = 0; i < 2; i++)
        {
            GameObject tileGO = new GameObject($"PSPOverlayTile{i}");
            tileGO.transform.SetParent(containerGO.transform, false);

            RectTransform tileRt = tileGO.AddComponent<RectTransform>();
            tileRt.anchorMin = new Vector2(0f, 0f);
            tileRt.anchorMax = new Vector2(0f, 1f);
            tileRt.pivot = new Vector2(0f, 0.5f);
            tileRt.sizeDelta = new Vector2(tileWidth, 0f);
            tileRt.anchoredPosition = new Vector2(tileWidth * i, 0f);

            Image img = tileGO.AddComponent<Image>();
            img.sprite = overlaySprite;
            img.color = Color.white;
            img.raycastTarget = false;
        }

        if (_overlayTween != null)
            _overlayTween.Kill(false);

        _overlayTween = containerRt.DOAnchorPosX(-tileWidth, OverlayScrollDuration)
            .SetEase(Ease.Linear)
            .SetLoops(-1, LoopType.Restart)
            .SetUpdate(UpdateType.Normal, true)
            .SetLink(containerGO);
    }

    private static void SetChildActive(Transform parent, string path, bool active)
    {
        Transform child = parent.Find(path);
        if (child != null && child.gameObject.activeSelf != active)
            child.gameObject.SetActive(active);
    }

    private static void ApplyGlowSprite(Transform body, string glowTextureName)
    {
        Transform efcActive = body.Find("efc_active");
        if (efcActive == null)
            return;

        if (!efcActive.gameObject.activeSelf)
            efcActive.gameObject.SetActive(true);

        var images = efcActive.GetComponentsInChildren<Image>(true);
        if (images == null)
            return;

        foreach (var img in images)
        {
            if (img == null || !img)
                continue;

            img.enabled = true;

            int id = img.GetInstanceID();
            if (!_savedGlowSprites.ContainsKey(id) && img.sprite != null)
                _savedGlowSprites[id] = img.sprite;

            Sprite glowSprite = GetOrLoadSprite(glowTextureName, warnIfMissing: false, templateSprite: img.sprite);
            if (glowSprite != null)
                img.sprite = glowSprite;
        }
    }

    private static void RestoreGlowSprite(Transform body)
    {
        Transform efcActive = body.Find("efc_active");
        if (efcActive == null)
            return;

        if (!efcActive.gameObject.activeSelf)
            efcActive.gameObject.SetActive(true);

        var images = efcActive.GetComponentsInChildren<Image>(true);
        if (images == null)
            return;

        foreach (var img in images)
        {
            if (img == null || !img)
                continue;

            img.enabled = true;

            int id = img.GetInstanceID();
            if (_savedGlowSprites.TryGetValue(id, out Sprite orig) && orig != null)
                img.sprite = orig;
        }
    }

    private static Sprite GetOrLoadSprite(string textureName, bool warnIfMissing = true, Sprite templateSprite = null)
    {
        if (_spriteCache.TryGetValue(textureName, out Sprite cached))
        {
            if (cached != null && cached)
                return cached;
            _spriteCache.Remove(textureName);
        }

        if (_missingTextures.Contains(textureName))
            return null;

        Texture2D tex = LoadPSPTextureFromDisk(textureName)
                        ?? CustomTexturePatch.LoadCustomTexture(textureName);
        if (tex == null)
        {
            _missingTextures.Add(textureName);
            if (warnIfMissing)
                Plugin.Log.LogWarning($"[PSPLauncherPatch] {textureName} texture not found. Place {textureName}.dds/.png in PKCore/Textures/PSPLauncher/ or PKCore/Textures/Launcher/.");
            return null;
        }

        float ppu = (templateSprite != null && templateSprite.pixelsPerUnit > 0f)
            ? templateSprite.pixelsPerUnit
            : 100f;
        Vector4 border = templateSprite != null ? templateSprite.border : Vector4.zero;

        Sprite sprite = Sprite.Create(
            tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f),
            ppu,
            0,
            SpriteMeshType.FullRect,
            border);
        sprite.name = textureName;
        UnityEngine.Object.DontDestroyOnLoad(sprite);
        _spriteCache[textureName] = sprite;
        return sprite;
    }

    private static Texture2D LoadPSPTextureFromDisk(string textureName)
    {
        string pkRoot = Path.Combine(Paths.GameRootPath, "PKCore", "Textures");
        string[] searchDirs =
        {
            Path.Combine(pkRoot, "PSPLauncher"),
            Path.Combine(pkRoot, "Launcher")
        };
        string[] extensions = { ".DDS", ".dds", ".png", ".PNG" };

        foreach (string dir in searchDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (string ext in extensions)
            {
                string candidate = Path.Combine(dir, textureName + ext);
                if (!File.Exists(candidate))
                    continue;

                try
                {
                    Texture2D tex;
                    if (candidate.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
                    {
                        tex = DDSLoader.LoadDDS(candidate);
                    }
                    else
                    {
                        byte[] bytes = File.ReadAllBytes(candidate);
                        tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(tex, bytes, false))
                        {
                            UnityEngine.Object.Destroy(tex);
                            continue;
                        }
                        tex.name = textureName;
                    }

                    if (tex != null)
                    {
                        tex.filterMode = FilterMode.Bilinear;
                        tex.wrapMode = TextureWrapMode.Clamp;
                        UnityEngine.Object.DontDestroyOnLoad(tex);
                        return tex;
                    }
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[PSPLauncherPatch] Failed to load '{candidate}': {ex.Message}");
                }
            }
        }

        return null;
    }
}
