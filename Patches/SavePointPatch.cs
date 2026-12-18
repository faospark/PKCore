using HarmonyLib;
using UnityEngine;
using UnityEngine.U2D;
using System;

namespace PKCore.Patches;

/// <summary>
/// Patches for save point sprite replacement
/// Handles preloading and Resources.Load interception for save point animation frames
/// </summary>
public partial class CustomTexturePatch
{
    private static bool _loggedSavePointColor = false;
    private static string _activeSavePointColorVariant;
    private static int _lastRandomRollFrame = -1000;

    private static readonly System.Collections.Generic.Dictionary<string, Sprite[]> savePointVariantSpriteCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Collections.Generic.HashSet<int> savePointCustomSpriteIds = new();
    private static System.Collections.Generic.List<string> _cachedAvailableSpectrumVariants;
    private static System.Collections.Generic.List<string> _cachedAvailableStandardVariants;
    private static int _cachedVariantsIndexCount = -1;
    private static string _cachedVariantsGame;

    private static readonly string[] SavePointColorVariants =
    {
        "black", "blue", "cyan", "green", "navy", "pink", "purple", "red", "white", "yellow"
    };

    // Spectrum-ordered list for Continuous mode so all 10 variants play in a smooth sequence
    private static readonly string[] SavePointContinuousOrder =
    {
        "red", "yellow", "green", "cyan", "blue", "navy", "purple", "pink", "white", "black"
    };

    private static readonly (string DisplayName, string ConfigValue)[] SavePointColorOptions =
    {
        ("Default", "default"),
        ("Black", "black"),
        ("Blue", "blue"),
        ("Cyan", "cyan"),
        ("Green", "green"),
        ("Navy", "navy"),
        ("Pink", "pink"),
        ("Purple", "purple"),
        ("Red", "red"),
        ("White", "white"),
        ("Yellow", "yellow"),
        ("Random", "random"),
        ("Continuous", "continuous"),
    };

    public static bool IsSavePointDefaultMode()
    {
        string configured = Plugin.Config.SavePointColor.Value?.Trim();
        return string.IsNullOrEmpty(configured) || configured.Equals("default", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSavePointRandomMode()
    {
        string configured = Plugin.Config.SavePointColor.Value?.Trim();
        return string.Equals(configured, "random", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsSavePointContinuousMode()
    {
        string configured = Plugin.Config.SavePointColor.Value?.Trim();
        return string.Equals(configured, "continuous", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsCustomSavePointSprite(Sprite sprite)
    {
        return sprite != null && savePointCustomSpriteIds.Contains(sprite.GetInstanceID());
    }

    internal static System.Collections.Generic.List<string> GetAvailableSavePointVariants(bool spectrumOrder)
    {
        string currentGame = GameDetection.GetCurrentGame();
        int indexCount = texturePathIndex.Count;

        if (_cachedVariantsIndexCount == indexCount && _cachedVariantsGame == currentGame)
        {
            var cached = spectrumOrder ? _cachedAvailableSpectrumVariants : _cachedAvailableStandardVariants;
            if (cached != null)
                return cached;
        }
        else
        {
            _cachedAvailableSpectrumVariants = null;
            _cachedAvailableStandardVariants = null;
            _cachedVariantsIndexCount = indexCount;
            _cachedVariantsGame = currentGame;
        }

        string[] source = spectrumOrder ? SavePointContinuousOrder : SavePointColorVariants;
        var available = new System.Collections.Generic.List<string>(source.Length);

        for (int i = 0; i < source.Length; i++)
        {
            string variant = source[i];
            string key = $"t_obj_savePoint_ball_{variant}";
            bool exists = texturePathIndex.ContainsKey(key);
            if (!exists && (currentGame == "GSD1" || currentGame == "GSD2"))
                exists = texturePathIndex.ContainsKey($"{currentGame}:{key}");

            if (exists)
                available.Add(variant);
        }

        if (spectrumOrder)
            _cachedAvailableSpectrumVariants = available;
        else
            _cachedAvailableStandardVariants = available;

        return available;
    }

    public static int SavePointColorOptionCount => SavePointColorOptions.Length;

    public static string GetSavePointColorDisplayName(int index)
    {
        if (index < 0 || index >= SavePointColorOptions.Length)
            index = 0;
        string displayName = SavePointColorOptions[index].DisplayName;
        return SettingsUiLocalization.Get($"SavePointColor.{displayName}", displayName);
    }

    public static int GetCurrentSavePointColorIndex()
    {
        string configured = Plugin.Config.SavePointColor.Value?.Trim();
        if (string.IsNullOrEmpty(configured))
            return 0;

        if (configured.Equals("dark", StringComparison.OrdinalIgnoreCase))
            configured = "black";

        for (int i = 0; i < SavePointColorOptions.Length; i++)
        {
            if (SavePointColorOptions[i].ConfigValue.Equals(configured, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return 0;
    }

    /// <summary>
    /// Updates SavePointColor config, saves it, and clears save point caches so the new color applies cleanly.
    /// </summary>
    public static void ApplySavePointColorByIndex(int index)
    {
        if (index < 0 || index >= SavePointColorOptions.Length)
            return;

        var option = SavePointColorOptions[index];
        Plugin.Config.SavePointColor.Value = option.ConfigValue;

        try
        {
            Plugin.Config.SavePointColor.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SavePoint Color] Failed to save config: {ex.Message}");
        }

        _activeSavePointColorVariant = null;
        _loggedSavePointColor = false;
        _lastRandomRollFrame = -1000;

        if (option.ConfigValue.Equals("random", StringComparison.OrdinalIgnoreCase))
        {
            SelectRandomSavePointColor();
        }

        // Notify any active SavePointSpriteMonitor in the current scene so nearby orbs update immediately
        try
        {
            var monitors = UnityEngine.Object.FindObjectsOfType<SavePointSpriteMonitor>(true);
            foreach (var monitor in monitors)
            {
                if (monitor != null)
                    monitor.OnSavePointColorSettingChanged();
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SavePoint Color] Error refreshing save point monitors: {ex.Message}");
        }

        Plugin.Log.LogInfo($"[SavePoint Color] Switched to: {option.DisplayName}");
    }

    /// <summary>
    /// Returns the currently active save point color variant.
    /// In Random mode this value is selected per room/scene entry.
    /// In Continuous mode returns the first available variant as a fallback for static lookups.
    /// </summary>
    internal static string GetActiveSavePointColorVariant()
    {
        string configured = Plugin.Config.SavePointColor.Value?.Trim();
        if (string.IsNullOrEmpty(configured))
            return "default";

        if (configured.Equals("random", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(_activeSavePointColorVariant))
                SelectRandomSavePointColor();

            return _activeSavePointColorVariant;
        }

        if (configured.Equals("continuous", StringComparison.OrdinalIgnoreCase))
        {
            var available = GetAvailableSavePointVariants(spectrumOrder: true);
            return available.Count > 0 ? available[0] : "default";
        }

        if (configured.Equals("dark", StringComparison.OrdinalIgnoreCase))
            return "black";

        return configured.ToLowerInvariant();
    }

    /// <summary>
    /// Refresh save point color state when entering a new room/scene.
    /// </summary>
    public static void RefreshSavePointColorForRoomEntry(string roomName)
    {
        NotifySavePointRoomEntered(roomName);
    }

    /// <summary>
    /// Re-rolls Random save point color on room/map entry (debounced per frame window so multiple hooks don't double-roll).
    /// </summary>
    public static void NotifySavePointRoomEntered(string source)
    {
        if (!IsSavePointRandomMode())
            return;

        int currentFrame = Time.frameCount;
        if (currentFrame - _lastRandomRollFrame <= 5 && !string.IsNullOrEmpty(_activeSavePointColorVariant))
            return;

        _lastRandomRollFrame = currentFrame;
        SelectRandomSavePointColor();

        if (Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"[SavePoint Color] Room '{source}' selected: {_activeSavePointColorVariant}");
        }
    }

    /// <summary>
    /// Pick a random save point color variant.
    /// Guaranteed not to repeat the previous color when more than one variant is available.
    /// </summary>
    private static void SelectRandomSavePointColor()
    {
        var available = GetAvailableSavePointVariants(spectrumOrder: false);
        if (available.Count == 0)
        {
            _activeSavePointColorVariant = SavePointColorVariants[UnityEngine.Random.Range(0, SavePointColorVariants.Length)];
            _loggedSavePointColor = false;
            return;
        }

        string previous = _activeSavePointColorVariant;
        int prevIdx = (available.Count > 1 && !string.IsNullOrEmpty(previous))
            ? available.FindIndex(v => v.Equals(previous, StringComparison.OrdinalIgnoreCase))
            : -1;

        int chosenIdx;
        if (prevIdx >= 0)
        {
            chosenIdx = UnityEngine.Random.Range(0, available.Count - 1);
            if (chosenIdx >= prevIdx)
                chosenIdx++;
        }
        else
        {
            chosenIdx = UnityEngine.Random.Range(0, available.Count);
        }

        _activeSavePointColorVariant = available[chosenIdx];
        _loggedSavePointColor = false;
    }

    /// <summary>
    /// Clears save point-related texture/sprite caches.
    /// </summary>
    public static void ClearSavePointVariantCaches()
    {
        var textureKeys = new System.Collections.Generic.List<string>();
        foreach (var key in customTextureCache.Keys)
        {
            if (key.StartsWith("t_obj_savePoint_ball", StringComparison.OrdinalIgnoreCase))
                textureKeys.Add(key);
        }

        foreach (var key in textureKeys)
        {
            if (customTextureCache.TryGetValue(key, out Texture2D tex) && tex)
                UnityEngine.Object.Destroy(tex);

            customTextureCache.Remove(key);
        }

        var spriteKeys = new System.Collections.Generic.List<string>();
        foreach (var key in customSpriteCache.Keys)
        {
            if (key.StartsWith("t_obj_savePoint_ball", StringComparison.OrdinalIgnoreCase))
                spriteKeys.Add(key);
        }

        foreach (var key in spriteKeys)
        {
            if (customSpriteCache.TryGetValue(key, out Sprite sprite) && sprite)
                UnityEngine.Object.Destroy(sprite);

            customSpriteCache.Remove(key);
        }

        foreach (var kvp in savePointVariantSpriteCache)
        {
            if (kvp.Value == null) continue;
            for (int i = 0; i < kvp.Value.Length; i++)
            {
                if (kvp.Value[i] != null && kvp.Value[i])
                    UnityEngine.Object.Destroy(kvp.Value[i]);
            }
        }
        savePointVariantSpriteCache.Clear();
        savePointCustomSpriteIds.Clear();

        preloadedSavePointSprites.Clear();
    }

    /// <summary>
    /// Intercept Resources.Load<Sprite>() to replace save point animation frames
    /// The Animator loads sprite frames via Resources.Load, not through sprite property setters
    /// </summary>
    [HarmonyPatch(typeof(Resources))]
    [HarmonyPatch(nameof(Resources.Load))]
    [HarmonyPatch(new Type[] { typeof(string) }, new ArgumentType[] { ArgumentType.Normal })]
    [HarmonyPatch(MethodType.Normal)]
    public static class Resources_Load_Sprite_Patch
    {
        [HarmonyPostfix]
        [HarmonyPatch]
        public static void Postfix(string path, ref UnityEngine.Object __result)
        {
            // Only process if result is a Sprite
            if (__result == null || !(__result is Sprite))
                return;

            Sprite sprite = __result as Sprite;
            string spriteName = sprite.name;

            // DIAGNOSTIC: Log save point sprite loads
            bool isSavePoint = spriteName.Contains("savePoint", StringComparison.OrdinalIgnoreCase);
            if (isSavePoint)
            {
                Plugin.Log.LogInfo($"[SavePoint] Resources.Load<Sprite>() called for: {spriteName}");
                Plugin.Log.LogInfo($"[SavePoint]   Path: {path}");
            }

            // Check if this is a save point animation frame
            if (spriteName.StartsWith("t_obj_savePoint_ball_") && preloadedSavePointSprites.TryGetValue(spriteName, out Sprite customSprite))
            {
                Plugin.Log.LogInfo($"[SavePoint] ✓ Replacing Resources.Load sprite: {spriteName}");
                __result = customSprite;
            }
            else if (isSavePoint)
            {
                Plugin.Log.LogWarning($"[SavePoint] ✗ No preloaded sprite found for: {spriteName}");
            }
        }
    }



    /// <summary>
    /// Intercept GameObject.SetActive to replace save point sprites when bgManagerHD activates
    /// This handles the initial sprite replacement when save point objects are first activated
    /// </summary>
    [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
    [HarmonyPostfix]
    public static void GameObject_SetActive_SavePoint_Postfix(GameObject __instance, bool value)
    {
        // Only scan when activating
        if (!value || !Plugin.Config.EnableCustomTextures.Value)
            return;

        // Check if this is a bgManagerHD object OR if it's a save point itself
        string objectPath = GetGameObjectPath(__instance);
        bool isBgManager = objectPath.Contains("bgManagerHD") || objectPath.Contains("MapBackGround");
        bool isSavePointObj = __instance.name.Contains("savePoint", StringComparison.OrdinalIgnoreCase);

        if (!isBgManager && !isSavePointObj)
            return;

        // Scan for save point sprites in this object's children
        var spriteRenderers = __instance.GetComponentsInChildren<SpriteRenderer>(true);
        foreach (var sr in spriteRenderers)
        {
            if (sr.sprite != null)
            {
                string spriteName = sr.sprite.name;

                // Only process save point sprites
                bool isSavePoint = spriteName.Contains("savePoint", StringComparison.OrdinalIgnoreCase);
                if (!isSavePoint)
                    continue;

                if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogInfo($"[SavePoint GameObject] Found sprite: {spriteName} in {objectPath}");
                }

                if (spriteName.StartsWith("t_obj_savePoint_ball_"))
                {
                    if (IsSavePointRandomMode())
                    {
                        NotifySavePointRoomEntered(objectPath);
                    }

                    // Always attach monitor for animated save point balls so glow toggle and live color switching work
                    try
                    {
                        var existingMonitor = sr.GetComponent<SavePointSpriteMonitor>();
                        if (existingMonitor == null)
                        {
                            sr.gameObject.AddComponent<SavePointSpriteMonitor>();
                            if (Plugin.Config.DetailedLogs.Value)
                            {
                                Plugin.Log.LogInfo($"[SavePoint Monitor] Added monitor to: {sr.gameObject.name}");
                            }
                        }
                        else if (!IsSavePointDefaultMode())
                        {
                            existingMonitor.enabled = true;
                        }
                    }
                    catch (System.Exception ex)
                    {
                        if (!ex.Message.Contains("already has"))
                        {
                            Plugin.Log.LogWarning($"[SavePoint Monitor] Note: {ex.Message}");
                        }
                    }

                    if (IsSavePointDefaultMode())
                        continue;
                }

                Sprite customSprite = LoadCustomSprite(spriteName, sr.sprite);
                if (customSprite != null)
                {
                    sr.sprite = customSprite;
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        Plugin.Log.LogInfo($"[SavePoint GameObject] ✓ SET custom sprite: {spriteName}");
                    }
                }
                else
                {
                    Plugin.Log.LogWarning($"[SavePoint GameObject] ✗ LoadCustomSprite returned null for: {spriteName}");
                }
            }
        }
    }

    /// <summary>
    /// Try to load a save point sprite (returns null if not a save point sprite, default mode, or atlas not found)
    /// </summary>
    private static Sprite TryLoadSavePointSprite(string spriteName, Sprite originalSprite)
    {
        // Only process save point sprites
        if (!spriteName.StartsWith("t_obj_savePoint_ball_"))
            return null;

        if (IsSavePointDefaultMode())
            return null;

        string frameNumStr = spriteName.Substring("t_obj_savePoint_ball_".Length);
        if (!int.TryParse(frameNumStr, out int frameNum))
            return null;

        string variant = GetActiveSavePointColorVariant();
        if (string.IsNullOrEmpty(variant) || variant.Equals("default", StringComparison.OrdinalIgnoreCase))
            return null;

        return GetSavePointSpriteForVariant(variant, frameNum, originalSprite);
    }

    /// <summary>
    /// Returns a cached custom Sprite for a specific save point color variant and animation frame (0..7).
    /// Lazily loads the variant atlas and builds its 8 frame sprites once so Random and Continuous modes
    /// switch colors with zero per-loop allocation or disk I/O.
    /// </summary>
    internal static Sprite GetSavePointSpriteForVariant(string variant, int frameNum, Sprite originalSprite)
    {
        if (string.IsNullOrEmpty(variant) || variant.Equals("default", StringComparison.OrdinalIgnoreCase))
            return null;

        int frameIndex = ((frameNum % 8) + 8) % 8;

        if (savePointVariantSpriteCache.TryGetValue(variant, out Sprite[] cachedFrames) &&
            cachedFrames != null &&
            cachedFrames.Length == 8 &&
            cachedFrames[frameIndex] != null &&
            cachedFrames[frameIndex])
        {
            return cachedFrames[frameIndex];
        }

        string atlasKey = $"t_obj_savePoint_ball_{variant}";
        Texture2D atlasTexture = LoadCustomTexture(atlasKey);
        if (atlasTexture == null)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogWarning($"[SavePoint] Atlas texture '{atlasKey}' not found or failed to load");
            return null;
        }

        // Atlas is 400x200 with 8 frames in a 4x2 grid (each frame is 100x100)
        int frameWidth = 100;
        int frameHeight = 100;
        int columns = 4;

        Vector2 customPivot = originalSprite != null ? originalSprite.pivot / originalSprite.rect.size : new Vector2(0.5f, 0.5f);
        float customPPU = originalSprite != null ? originalSprite.pixelsPerUnit : 100f;
        if (originalSprite != null && originalSprite.rect.width > 0f)
        {
            float scaleRatio = frameWidth / originalSprite.rect.width;
            customPPU = originalSprite.pixelsPerUnit * scaleRatio;
        }

        UnityEngine.Object.DontDestroyOnLoad(atlasTexture);

        Sprite[] frames = new Sprite[8];
        for (int i = 0; i < 8; i++)
        {
            int col = i % columns;
            int row = i / columns;
            float x = col * frameWidth;
            float y = atlasTexture.height - (row + 1) * frameHeight;

            Sprite customSprite = Sprite.Create(
                atlasTexture,
                new Rect(x, y, frameWidth, frameHeight),
                customPivot,
                customPPU,
                0,
                SpriteMeshType.FullRect
            );

            if (customSprite != null)
            {
                customSprite.name = $"t_obj_savePoint_ball_{i}";
                UnityEngine.Object.DontDestroyOnLoad(customSprite);
                savePointCustomSpriteIds.Add(customSprite.GetInstanceID());
                frames[i] = customSprite;
            }
        }

        savePointVariantSpriteCache[variant] = frames;

        if (Plugin.Config.DetailedLogs.Value && !_loggedSavePointColor)
        {
            Plugin.Log.LogInfo($"[SavePoint] Custom {variant} atlas cached (8 frames)");
            _loggedSavePointColor = true;
        }

        return frames[frameIndex];
    }
}

