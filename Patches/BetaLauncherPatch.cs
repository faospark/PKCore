using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace PKCore.Patches;

/// <summary>
/// Formal live-switchable Beta Launcher patch (unused launcher assets from the game files).
/// Loads the 5 beta launcher sprites directly from PKCore/Textures/BetaLauncher/
/// (with fallback to PKCore/00-Mods/Launcher-Mod/results/) and preserves the vanilla
/// sprites so Default <-> Beta <-> PSP can be toggled live in Settings without restarting.
/// </summary>
[HarmonyPatch]
public static class BetaLauncherPatch
{
    private static readonly HashSet<string> BetaSpriteNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "launcher_bg_head_map_pic",
        "launcher_menu_gs1",
        "launcher_menu_gs1_active",
        "launcher_menu_gs2",
        "launcher_menu_gs2_active"
    };

    private static LauncherView _activeView;
    private static readonly Dictionary<int, (Image Image, string SpriteName, Sprite OriginalSprite)> _trackedImages = new();
    private static readonly Dictionary<int, (RawImage RawImage, string TextureName, Texture OriginalTexture)> _trackedRawImages = new();
    private static readonly Dictionary<string, Texture2D> _textureCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Sprite> _spriteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _missingTextures = new(StringComparer.OrdinalIgnoreCase);

    private static bool ShouldApplyBeta =>
        Plugin.Config?.BetaLauncher?.Value == true &&
        Plugin.Config?.PSPLauncher?.Value != true;

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.Initialize))]
    [HarmonyPostfix]
    public static void LauncherView_Initialize_Postfix(LauncherView __instance)
    {
        if (__instance != null) _activeView = __instance;
        SyncLauncherView(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.Start))]
    [HarmonyPostfix]
    public static void LauncherView_Start_Postfix(LauncherView __instance)
    {
        if (__instance != null) _activeView = __instance;
        SyncLauncherView(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.SetLauncherUIDisp))]
    [HarmonyPostfix]
    public static void LauncherView_SetLauncherUIDisp_Postfix(LauncherView __instance, bool dispOn)
    {
        if (__instance != null) _activeView = __instance;
        if (dispOn)
            SyncLauncherView(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.OnDestroy))]
    [HarmonyPostfix]
    public static void LauncherView_OnDestroy_Postfix()
    {
        _activeView = null;
        _trackedImages.Clear();
        _trackedRawImages.Clear();
        _missingTextures.Clear();
    }

    /// <summary>
    /// Live-toggles Beta Launcher sprites from Settings without requiring a restart.
    /// </summary>
    public static void SetBetaLauncherEnabled(bool enabled)
    {
        if (Plugin.Config?.BetaLauncher != null)
        {
            Plugin.Config.BetaLauncher.Value = enabled;
            try
            {
                Plugin.Config.BetaLauncher.ConfigFile.Save();
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[BetaLauncherPatch] Failed to save config: {ex.Message}");
            }
        }

        LauncherView view = (_activeView != null && _activeView)
            ? _activeView
            : UnityEngine.Object.FindObjectOfType<LauncherView>();

        if (view == null)
            return;

        _activeView = view;
        SyncLauncherView(view);
    }

    private static Transform FindUiCanvas(LauncherView view)
    {
        if (view == null)
            return null;

        Transform root = view.transform.root;
        return view.transform.Find("Launcher_Root_UI/UI_Canvas")
               ?? root.Find("Launcher_Root_UI/UI_Canvas")
               ?? root;
    }

    private static void SyncLauncherView(LauncherView view)
    {
        if (view == null)
            return;

        Transform uiRoot = FindUiCanvas(view);
        if (uiRoot == null)
            return;

        DiscoverTargets(uiRoot);

        if (ShouldApplyBeta)
            ApplyBetaSprites();
        else
            RestoreVanillaSprites();
    }

    private static void DiscoverTargets(Transform uiRoot)
    {
        var images = uiRoot.GetComponentsInChildren<Image>(true);
        if (images != null)
        {
            foreach (Image img in images)
            {
                if (img == null || !img || img.sprite == null)
                    continue;

                int id = img.GetInstanceID();
                if (_trackedImages.ContainsKey(id))
                    continue;

                string matchedName = MatchBetaSpriteName(img.sprite.name, img.sprite.texture?.name);
                if (matchedName != null)
                {
                    _trackedImages[id] = (img, matchedName, img.sprite);
                }
            }
        }

        var rawImages = uiRoot.GetComponentsInChildren<RawImage>(true);
        if (rawImages != null)
        {
            foreach (RawImage raw in rawImages)
            {
                if (raw == null || !raw || raw.texture == null)
                    continue;

                int id = raw.GetInstanceID();
                if (_trackedRawImages.ContainsKey(id))
                    continue;

                string matchedName = MatchBetaSpriteName(raw.texture.name, null);
                if (matchedName != null)
                {
                    _trackedRawImages[id] = (raw, matchedName, raw.texture);
                }
            }
        }
    }

    private static string MatchBetaSpriteName(string primaryName, string fallbackName)
    {
        if (!string.IsNullOrEmpty(primaryName) && BetaSpriteNames.Contains(primaryName))
            return primaryName;
        if (!string.IsNullOrEmpty(fallbackName) && BetaSpriteNames.Contains(fallbackName))
            return fallbackName;
        return null;
    }

    private static void ApplyBetaSprites()
    {
        int swapped = 0;
        foreach (var entry in _trackedImages.Values)
        {
            if (entry.Image == null || !entry.Image)
                continue;

            Sprite betaSprite = GetOrLoadSprite(entry.SpriteName, entry.OriginalSprite);
            if (betaSprite != null && entry.Image.sprite != betaSprite)
            {
                entry.Image.sprite = betaSprite;
                swapped++;
            }
        }

        foreach (var entry in _trackedRawImages.Values)
        {
            if (entry.RawImage == null || !entry.RawImage)
                continue;

            Texture2D betaTex = GetOrLoadTexture(entry.TextureName);
            if (betaTex != null && entry.RawImage.texture != betaTex)
            {
                entry.RawImage.texture = betaTex;
                swapped++;
            }
        }

        if (swapped > 0)
            Plugin.Log.LogInfo($"[BetaLauncherPatch] Applied {swapped} beta launcher sprite(s) live.");
    }

    private static void RestoreVanillaSprites()
    {
        int restored = 0;
        foreach (var entry in _trackedImages.Values)
        {
            if (entry.Image == null || !entry.Image || entry.OriginalSprite == null)
                continue;

            if (entry.Image.sprite != entry.OriginalSprite)
            {
                entry.Image.sprite = entry.OriginalSprite;
                restored++;
            }
        }

        foreach (var entry in _trackedRawImages.Values)
        {
            if (entry.RawImage == null || !entry.RawImage || entry.OriginalTexture == null)
                continue;

            if (entry.RawImage.texture != entry.OriginalTexture)
            {
                entry.RawImage.texture = entry.OriginalTexture;
                restored++;
            }
        }

        if (restored > 0)
            Plugin.Log.LogInfo($"[BetaLauncherPatch] Restored {restored} vanilla launcher sprite(s) live.");
    }

    private static Sprite GetOrLoadSprite(string spriteName, Sprite templateSprite)
    {
        if (_spriteCache.TryGetValue(spriteName, out Sprite cached))
        {
            if (cached != null && cached)
                return cached;
            _spriteCache.Remove(spriteName);
        }

        Texture2D tex = GetOrLoadTexture(spriteName);
        if (tex == null)
            return null;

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
        sprite.name = spriteName + "_Beta";
        UnityEngine.Object.DontDestroyOnLoad(sprite);
        _spriteCache[spriteName] = sprite;
        return sprite;
    }

    private static Texture2D GetOrLoadTexture(string textureName)
    {
        if (_textureCache.TryGetValue(textureName, out Texture2D cached))
        {
            if (cached != null && cached)
                return cached;
            _textureCache.Remove(textureName);
        }

        if (_missingTextures.Contains(textureName))
            return null;

        string filePath = ResolveBetaTexturePath(textureName);
        if (filePath == null)
        {
            _missingTextures.Add(textureName);
            Plugin.Log.LogWarning($"[BetaLauncherPatch] '{textureName}' not found in PKCore/Textures/BetaLauncher/ or PKCore/00-Mods/Launcher-Mod/results/.");
            return null;
        }

        Texture2D tex = LoadTextureFile(filePath, textureName);
        if (tex == null)
        {
            _missingTextures.Add(textureName);
            return null;
        }

        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        UnityEngine.Object.DontDestroyOnLoad(tex);
        _textureCache[textureName] = tex;
        return tex;
    }

    private static string ResolveBetaTexturePath(string textureName)
    {
        string pkRoot = Path.Combine(Paths.GameRootPath, "PKCore");
        string[] searchDirs =
        {
            Path.Combine(pkRoot, "Textures", "BetaLauncher"),
            Path.Combine(pkRoot, "00-Mods", "Launcher-Mod", "results"),
            Path.Combine(pkRoot, "00-Mods", "Launcher-Mod")
        };

        string[] extensions = { ".DDS", ".dds", ".png", ".PNG" };

        foreach (string dir in searchDirs)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (string ext in extensions)
            {
                string candidate = Path.Combine(dir, textureName + ext);
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    private static Texture2D LoadTextureFile(string filePath, string textureName)
    {
        try
        {
            if (filePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
            {
                return DDSLoader.LoadDDS(filePath);
            }

            byte[] bytes = File.ReadAllBytes(filePath);
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(tex, bytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }
            tex.name = textureName;
            return tex;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[BetaLauncherPatch] Failed to load '{filePath}': {ex.Message}");
            return null;
        }
    }
}
