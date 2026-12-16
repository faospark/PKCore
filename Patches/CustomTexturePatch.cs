using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using BepInEx;

namespace PKCore.Patches;

/// <summary>
/// Core texture replacement system - shared state and helper functions
/// Actual patches are in separate files: SpriteRendererPatch, SpriteAtlasPatch, etc.
/// </summary>
[HarmonyPatch]
public partial class CustomTexturePatch
{
    #region Shared State
    
    // Caches
    internal static Dictionary<string, Sprite> customSpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
    internal static Dictionary<string, Texture2D> customTextureCache = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
    internal static Dictionary<string, byte[]> rawFileBytesCache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
    internal static Dictionary<string, string> texturePathIndex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // Maps texture name -> full file path
    internal static Dictionary<string, string> pathTextureIndex = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // Maps GameAssets path key -> full file path

    internal static string NormalizeAddressToPathKey(string address)
    {
        if (string.IsNullOrEmpty(address)) return null;
        string key = address.Replace('\\', '/');
        if (key.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            key = key.Substring(7); // strip "Assets/"
        return key;
    }
    
    // Tracking for persistent textures that shouldn't be cleared on scene change
    internal static HashSet<string> persistentTextures = new HashSet<string> { "window_", "t_obj_savePoint_ball", "sactx" };
    
    // Tracking
    internal static HashSet<string> loggedTextures = new HashSet<string>();
    internal static HashSet<string> replacedTextures = new HashSet<string>();
    internal static HashSet<int> processedTextureIds = new HashSet<int>();
    internal static HashSet<string> processedAtlases = new HashSet<string>();
    internal static HashSet<string> pkSpriteCacheKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    internal static HashSet<int> createdCustomSpriteIds = new HashSet<int>();
    
    // Preloaded sprites
    internal static Dictionary<string, Sprite> preloadedBathSprites = new Dictionary<string, Sprite>();
    internal static Dictionary<string, Sprite> preloadedSavePointSprites = new Dictionary<string, Sprite>();
    
    // State tracking
    internal static int lastBathBGInstanceID = -1;
    internal static int bathBackgroundScanAttempts = 0;
    internal static string customTexturesPath;
    
    #endregion
    
    #region Helper Functions
    
    /// <summary>
    /// Get a deduplication key for logging to reduce spam.
    /// Strips (Clone) and numeric suffixes like _00, _01_02 etc.
    /// </summary>
    internal static string GetLogDedupKey(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        string clean = CleanTextureName(name); // Removes (Clone), (Instance)
        // Strip trailing underscore+digit sequences (e.g. _00, _13_02)
        return System.Text.RegularExpressions.Regex.Replace(clean, @"(_\d+)+$", "");
    }

    /// <summary>
    /// Check if a texture has already been logged (using deduplicated key)
    /// </summary>
    internal static bool IsTextureLogged(string textureName) => !string.IsNullOrEmpty(textureName) && loggedTextures.Contains(GetLogDedupKey(textureName));
    
    /// <summary>
    /// Check if we have a custom texture for the given name
    /// </summary>
    internal static bool HasCustomTexture(string textureName) => texturePathIndex.ContainsKey(textureName);
    
    /// <summary>
    /// Log a replaceable texture/sprite (only once per texture variant group)
    /// </summary>
    internal static void LogReplaceableTexture(string textureName, string category, string context = null)
    {
        if (!Plugin.Config.LogReplaceableTextures.Value)
            return;

        string dedupKey = GetLogDedupKey(textureName);
        if (loggedTextures.Contains(dedupKey))
            return;

        loggedTextures.Add(dedupKey);

        string message = string.IsNullOrEmpty(context) 
            ? $"[Replaceable {category}] {textureName}"
            : $"[Replaceable {category}] {textureName} ({context})";
        Plugin.Log.LogInfo(message);
    }
    
    /// <summary>
    /// Get full hierarchy path of a GameObject for debugging
    /// </summary>
    internal static string GetGameObjectPath(GameObject obj)
    {
        if (obj == null) return "null";
        string path = obj.name;
        Transform current = obj.transform.parent;
        while (current != null)
        {
            path = current.name + "/" + path;
            current = current.parent;
        }
        return path;
    }

    /// <summary>
    /// Clean texture names by removing (Clone), (Instance) suffixes
    /// </summary>
    public static string CleanTextureName(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        return name.Replace("(Clone)", "").Replace("(Instance)", "").Trim();
    }
    
    /// <summary>
    /// Try to replace bath sprites in the BathBG GameObject
    /// </summary>
    internal static int TryReplaceBathSprites()
    {
        if (!Plugin.Config.EnableCustomTextures.Value)
            return -1;

        var bathBG = GameObject.Find("AppRoot/BathBG");
        if (bathBG == null)
            return -1;

        int currentInstanceID = bathBG.GetInstanceID();
        
        // Only replace if this is a NEW BathBG instance
        if (currentInstanceID == lastBathBGInstanceID)
            return -1;

        if (Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"New BathBG instance detected (ID: {currentInstanceID}, previous: {lastBathBGInstanceID})");
        }
        
        lastBathBGInstanceID = currentInstanceID;
        
        var bathRenderers = bathBG.GetComponentsInChildren<SpriteRenderer>(true);
        int replaced = 0;
        
        foreach (var sr in bathRenderers)
        {
            if (sr.sprite != null)
            {
                string spriteName = sr.sprite.name;
                
                if (spriteName.StartsWith("bath_") && texturePathIndex.ContainsKey(spriteName))
                {
                    Sprite customSprite = LoadCustomSprite(spriteName, sr.sprite);
                    if (customSprite != null)
                    {
                        sr.sprite = customSprite;
                        
                        if (Plugin.Config.DetailedLogs.Value)
                        {
                            Plugin.Log.LogInfo($"Replaced bath sprite: {spriteName} in new BathBG instance");
                        }
                        
                        replaced++;
                    }
                }
            }
        }
        
        return replaced;
    }
    
    /// <summary>
    /// Check if a texture is a window-ui texture that should use Point filtering
    /// </summary>
    internal static bool IsWindowUITexture(string textureName, string filePath)
    {
        // Check if texture name starts with "window_"
        if (textureName.StartsWith("window_", StringComparison.OrdinalIgnoreCase))
            return true;
        
        // Check if file path contains "window-ui" folder
        if (filePath.Contains("\\window-ui\\", StringComparison.OrdinalIgnoreCase) ||
            filePath.Contains("/window-ui/", StringComparison.OrdinalIgnoreCase))
            return true;
        
        return false;
    }

    /// <summary>
    /// Check if a texture should use pixel-art filtering.
    /// Matches explicit _pixel suffixes and any parent folder whose name starts with "pixel".
    /// </summary>
    internal static bool IsPixelTexture(string textureName, string filePath)
    {
        if (!string.IsNullOrEmpty(textureName) &&
            textureName.EndsWith("_pixel", StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.IsNullOrEmpty(filePath))
            return false;

        string directoryPath = Path.GetDirectoryName(filePath);
        if (string.IsNullOrEmpty(directoryPath))
            return false;

        string[] segments = directoryPath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (string segment in segments)
        {
            if (segment.StartsWith("pixel", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
    
    /// <summary>
    /// Check if a file path is allowed to be loaded for the current game.
    /// Prevents GSD1 textures from loading in GSD2 and vice versa.
    /// Also applies recursively within 00-Mods subdirectories.
    /// </summary>
    internal static bool IsPathAllowedForCurrentGame(string filePath)
    {
        if (string.IsNullOrEmpty(filePath)) return false;
        
        string currentGame = GameDetection.GetCurrentGame();
        
        // If not in a specific game (launcher/menu), allow all textures
        if (currentGame != "GSD1" && currentGame != "GSD2")
            return true;
        
        // Normalize path separators for consistent checking
        string normalizedPath = filePath.Replace('/', '\\');
        
        // Check for game-specific restrictions in main folders and recursively in 00-Mods
        bool isGSD1Path = normalizedPath.Contains("\\GSD1\\", StringComparison.OrdinalIgnoreCase);
        bool isGSD2Path = normalizedPath.Contains("\\GSD2\\", StringComparison.OrdinalIgnoreCase);
        
        // Block GSD2 textures when in GSD1
        if (currentGame == "GSD1" && isGSD2Path)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Isolation] Blocked GSD2 texture in GSD1: {Path.GetFileName(filePath)}");
            return false;
        }
        
        // Block GSD1 textures when in GSD2
        if (currentGame == "GSD2" && isGSD1Path)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[Isolation] Blocked GSD1 texture in GSD2: {Path.GetFileName(filePath)}");
            return false;
        }
        
        return true;
    }

    
    #endregion
    
    #region Core Texture/Sprite Loading
    
    /// <summary>
    /// Load a custom sprite from PNG file
    /// </summary>
    internal static Sprite LoadCustomSprite(string spriteName, Sprite originalSprite)
    {
        // Try save point sprite loading first (handled by SavePointPatch)
        Sprite savePointSprite = TryLoadSavePointSprite(spriteName, originalSprite);
        if (savePointSprite != null)
            return savePointSprite;
        
        // Check cache
        if (customSpriteCache.TryGetValue(spriteName, out Sprite cachedSprite))
        {
            if (cachedSprite != null && cachedSprite && cachedSprite.texture != null)
            {
                return cachedSprite;
            }
            else
            {
                customSpriteCache.Remove(spriteName);
            }
        }

        string assetAddress = null;
        if (originalSprite != null)
        {
            AssetAddressTracker.TryGetAddress(originalSprite, originalSprite.texture, out assetAddress);
        }

        // Load texture
        Texture2D texture = LoadCustomTexture(spriteName, assetAddress);
        if (texture == null)
            return null;

        // Preserve original sprite properties
        Vector2 pivot = originalSprite != null ? originalSprite.pivot / originalSprite.rect.size : new Vector2(0.5f, 0.5f);
        float pixelsPerUnit = originalSprite != null ? originalSprite.pixelsPerUnit : 100f;
        Vector4 border = originalSprite != null ? originalSprite.border : Vector4.zero;

        // Auto-scale pixelsPerUnit to maintain original display size
        if (originalSprite != null)
        {
            float scaleRatio = texture.width / originalSprite.rect.width;
            pixelsPerUnit = originalSprite.pixelsPerUnit * scaleRatio;
        }

        // Create sprite
        Sprite sprite = Sprite.Create(
            texture,
            new Rect(0, 0, texture.width, texture.height),
            pivot,
            pixelsPerUnit,
            0,
            SpriteMeshType.FullRect,
            border
        );

        UnityEngine.Object.DontDestroyOnLoad(sprite);
        UnityEngine.Object.DontDestroyOnLoad(texture);

        createdCustomSpriteIds.Add(sprite.GetInstanceID());
        customSpriteCache[spriteName] = sprite;
        
        return sprite;
    }

    /// <summary>
    /// Load a custom texture from image file, optionally resolving by addressable assetAddress
    /// </summary>
    internal static Texture2D LoadCustomTexture(string textureName, string assetAddress = null)
    {
        if (string.IsNullOrEmpty(textureName)) return null;

        // Check cache with original name first
        if (customTextureCache.TryGetValue(textureName, out Texture2D cachedTexture))
        {
            if (cachedTexture != null && cachedTexture)
                return cachedTexture;
            else
                customTextureCache.Remove(textureName);
        }

        string resolvedPath = null;
        string targetKey = null;

        // Try path-based resolution first
        if (!string.IsNullOrEmpty(assetAddress))
        {
            string pathKey = NormalizeAddressToPathKey(assetAddress);
            if (pathKey != null && pathTextureIndex.TryGetValue(pathKey, out string filePath))
            {
                resolvedPath = filePath;
                targetKey = pathKey;
            }
        }

        if (resolvedPath == null)
        {
            // 1. Try with original name (and its variants)
            string lookupName = TextureOptions.GetTextureNameWithVariant(textureName);

            // Try game-specific texture first (GSD1: or GSD2: prefix)
            string currentGame = GameDetection.GetCurrentGame();

            if (currentGame == "GSD1" || currentGame == "GSD2")
            {
                string gameSpecificKey = $"{currentGame}:{lookupName}";
                if (texturePathIndex.ContainsKey(gameSpecificKey))
                    targetKey = gameSpecificKey;
            }

            if (targetKey == null && texturePathIndex.ContainsKey(lookupName))
                targetKey = lookupName;

            if (targetKey == null) return null;

            // Verify the resolved path is allowed for current game
            if (!texturePathIndex.TryGetValue(targetKey, out resolvedPath))
                return null;
        }

        if (!IsPathAllowedForCurrentGame(resolvedPath))
            return null;

        // Use decentralized AssetLoader for unified loading logic
        Texture2D texture = AssetLoader.LoadTextureSync(targetKey, textureName != targetKey ? textureName : null);
        
        if (texture != null)
        {
            if (IsProjectKyaroSpritePath(resolvedPath))
                pkSpriteCacheKeys.Add(textureName);

            customTextureCache[textureName] = texture;
            return texture;
        }

        return null;
    }

    internal static bool ReplaceTextureInPlace(Texture2D originalTexture, string textureName)
    {
        if (originalTexture == null || string.IsNullOrEmpty(textureName))
            return false;

        // Skip if already replaced
        if (originalTexture.name != null && originalTexture.name.EndsWith("_Custom"))
        {
            processedTextureIds.Add(originalTexture.GetInstanceID());
            return true;
        }

        int originalId = originalTexture.GetInstanceID();
        if (processedTextureIds.Contains(originalId))
            return true;

        string filePath = null;
        string targetKey = null;

        // Try path-based resolution first
        string assetAddress = null;
        if (AssetAddressTracker.TryGetAddress(null, originalTexture, out assetAddress))
        {
            string pathKey = NormalizeAddressToPathKey(assetAddress);
            if (pathKey != null && pathTextureIndex.TryGetValue(pathKey, out string pathFile))
            {
                filePath = pathFile;
                targetKey = pathKey;
            }
        }

        if (filePath == null)
        {
            string lookupName = TextureOptions.GetTextureNameWithVariant(textureName);
            string currentGame = GameDetection.GetCurrentGame();

            // 1. Try exact match (and game-specific version)
            if (currentGame == "GSD1" || currentGame == "GSD2")
            {
                string gameKey = $"{currentGame}:{lookupName}";
                if (texturePathIndex.ContainsKey(gameKey))
                    targetKey = gameKey;
            }

            if (targetKey == null && texturePathIndex.ContainsKey(lookupName))
                targetKey = lookupName;

            if (targetKey == null || !texturePathIndex.TryGetValue(targetKey, out filePath))
            {
                if (textureName.Contains("m_gat") || textureName.Contains("Summon"))
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogDebug($"[ReplaceInPlace] No match for: {textureName} (Lookup: {lookupName}, Game: {currentGame})");
                }
                return false;
            }
        }

        // Verify the resolved path is allowed for current game
        if (!IsPathAllowedForCurrentGame(filePath))
            return false;

        try
        {
            // Use cached file bytes or read once
            if (!rawFileBytesCache.TryGetValue(filePath, out byte[] fileData))
            {
                fileData = File.ReadAllBytes(filePath);
                rawFileBytesCache[filePath] = fileData;
            }
            
            // Handle DDS files separately
            bool isDDS = filePath.EndsWith(".dds", StringComparison.OrdinalIgnoreCase);
            bool loaded = false;
            
            if (isDDS)
            {
                // Pass null for texture name so temporary object is not indexed or found by searches
                Texture2D ddsTexture = DDSLoader.LoadDDSFromBytes(fileData, null);
                if (ddsTexture != null)
                {
                    try
                    {
                        // Copy DDS texture data to original texture
                        byte[] ddsPixels = ddsTexture.GetRawTextureData();
                        originalTexture.LoadRawTextureData(ddsPixels);
                        originalTexture.Apply(false, false);
                        
                        originalTexture.name = textureName + "_Custom";
                        UnityEngine.Object.DontDestroyOnLoad(originalTexture);
                        loaded = true;
                        
                        if (Plugin.Config.DetailedLogs.Value)
                        {
                            Plugin.Log.LogInfo($"Replaced raw DDS texture in-place: {textureName} ({ddsTexture.width}x{ddsTexture.height}, {ddsTexture.format})");
                        }
                    }
                    finally
                    {
                        // Explicitly destroy temporary Texture2D to avoid memory leaks & duplicate scans
                        UnityEngine.Object.DestroyImmediate(ddsTexture);
                    }
                }
                else
                {
                    Plugin.Log.LogError($"Failed to load DDS texture: {filePath}");
                    return false;
                }
            }
            else
            {
                // Standard image formats (PNG, JPG, TGA)
                if (!UnityEngine.ImageConversion.LoadImage(originalTexture, fileData))
                {
                    Plugin.Log.LogError($"Failed to load image data into texture: {filePath}");
                    return false;
                }
                loaded = true;
            }
            
            if (!loaded)
                return false;

            // Window-UI and pixel-art textures use Point filtering
            bool isWindowUI = IsWindowUITexture(textureName, filePath);
            bool isPixel = IsPixelTexture(textureName, filePath);
            originalTexture.filterMode = (isWindowUI || isPixel) ? FilterMode.Point : FilterMode.Bilinear;
            originalTexture.wrapMode = TextureWrapMode.Clamp;
            originalTexture.anisoLevel = (isWindowUI || isPixel) ? 0 : 4;
            
            originalTexture.Apply(true, false);
            
            // Rename to avoid repeated replacements and for tracking
            if (!originalTexture.name.EndsWith("_Custom"))
            {
                originalTexture.name = textureName + "_Custom";
            }
            
            UnityEngine.Object.DontDestroyOnLoad(originalTexture);
            processedTextureIds.Add(originalId);
            processedTextureIds.Add(originalTexture.GetInstanceID());
            
            bool shouldSkipLog = textureName.StartsWith("sactx") || filePath.ToLower().Contains("characters");
            if (!shouldSkipLog && Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogInfo($"Replaced raw texture in-place: {textureName} ({originalTexture.width}x{originalTexture.height})");
            }
            
            return true;
        }
        catch (Exception ex)
        {
            if (!ex.Message.Contains("not readable"))
            {
                Plugin.Log.LogError($"Error replacing texture {textureName} in-place: {ex.Message}");
            }
            return false;
        }
    }
    
    #endregion
    
    #region Initialization
    
    /// <summary>
    /// Build index of all texture files
    /// Prioritizes DDS files over PNG/JPG to avoid duplicate counting
    /// </summary>
    private static void BuildTextureIndex()
    {
        texturePathIndex.Clear();
        pathTextureIndex.Clear();
        
        if (!Directory.Exists(customTexturesPath))
            return;

        // Try to load from manifest cache first (if enabled)
        if (Plugin.Config.EnableTextureManifestCache.Value && TryLoadManifestIndex())
            return;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        
        // Scan all files in one pass
        HashSet<string> validExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".tga", ".dds" };
        
        string modsFolder = Path.Combine(Paths.GameRootPath, "PKCore", "00-Mods");
        string gsd1Folder = Path.Combine(customTexturesPath, "GSD1");
        string gsd2Folder = Path.Combine(customTexturesPath, "GSD2");

        // Scan Textures folder + 00-Mods folder (now sibling of Textures, not a child)
        string[] textureFiles = Directory.GetFiles(customTexturesPath, "*.*", SearchOption.AllDirectories);
        string[] modsFiles = Directory.Exists(modsFolder)
            ? Directory.GetFiles(modsFolder, "*.*", SearchOption.AllDirectories)
            : Array.Empty<string>();
        string[] allFiles = textureFiles.Concat(modsFiles).ToArray();
        
        // Helper to extract path key relative to GameAssets
        string ExtractGameAssetsPathKey(string filePath)
        {
            string normalized = filePath.Replace('\\', '/');
            const string marker = "/GameAssets/";
            int idx = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                string pathKey = normalized.Substring(idx + 1);
                int dotIdx = pathKey.LastIndexOf('.');
                if (dotIdx > 0)
                {
                    pathKey = pathKey.Substring(0, dotIdx);
                }
                return pathKey;
            }
            return null;
        }
        
        // Helper to add texture to index with priority
        void AddToIndex(string path, string key, bool allowOverride)
        {
            // Check if this texture should be loaded based on current settings
            if (!TextureOptions.ShouldLoadTexture(path)) return;
            
            if (allowOverride || !texturePathIndex.ContainsKey(key))
            {
                texturePathIndex[key] = path;
            }

            // Also add to pathTextureIndex if under GameAssets
            string pathKey = ExtractGameAssetsPathKey(path);
            if (!string.IsNullOrEmpty(pathKey))
            {
                if (allowOverride || !pathTextureIndex.ContainsKey(pathKey))
                {
                    pathTextureIndex[pathKey] = path;
                }
            }
        }

        // Process files in layers to handle overrides correctly
        // Layers processed in ASCENDING priority order (later layers override earlier ones)
        
        // Layer 1: Base folder (Lowest priority)
        foreach (var file in allFiles)
        {
            string ext = Path.GetExtension(file);
            if (!validExtensions.Contains(ext)) continue;
            if (!TextureOptions.ShouldLoadTexture(file)) continue;

            string fileName = Path.GetFileNameWithoutExtension(file);
            
            bool isSpecial = file.StartsWith(modsFolder, StringComparison.OrdinalIgnoreCase) ||
                             file.StartsWith(gsd1Folder, StringComparison.OrdinalIgnoreCase) ||
                             file.StartsWith(gsd2Folder, StringComparison.OrdinalIgnoreCase);

            if (!isSpecial)
            {
                // DDS takes priority over other formats if both exist in same folder
                bool isDDS = ext.Equals(".dds", StringComparison.OrdinalIgnoreCase);
                AddToIndex(file, fileName, isDDS);
            }
        }

        // Layer 2: GSD1 / GSD2 (Medium priority - overrides base folder)
        foreach (var file in allFiles)
        {
            string ext = Path.GetExtension(file);
            if (!validExtensions.Contains(ext)) continue;
            
            string fileName = Path.GetFileNameWithoutExtension(file);
            bool isDDS = ext.Equals(".dds", StringComparison.OrdinalIgnoreCase);

            if (file.StartsWith(gsd1Folder, StringComparison.OrdinalIgnoreCase))
            {
                AddToIndex(file, $"GSD1:{fileName}", true); // Always override
                AddToIndex(file, fileName, true); // Always override base
            }
            else if (file.StartsWith(gsd2Folder, StringComparison.OrdinalIgnoreCase))
            {
                AddToIndex(file, $"GSD2:{fileName}", true); // Always override
                AddToIndex(file, fileName, true); // Always override base + GSD1
            }
        }

        // Layer 3: 00-Mods (HIGHEST PRIORITY - loaded LAST to override everything)
        foreach (var file in allFiles)
        {
            string ext = Path.GetExtension(file);
            if (!validExtensions.Contains(ext)) continue;

            if (file.StartsWith(modsFolder, StringComparison.OrdinalIgnoreCase))
            {
                string fileName = Path.GetFileNameWithoutExtension(file);
                AddToIndex(file, fileName, true); // ALWAYS OVERRIDE - highest priority
                
                // Determine if this mod file is specific to GSD1 or GSD2 based on folder structure
                string normalizedPath = file.Replace('/', '\\');
                bool isGSD1 = normalizedPath.Contains("\\GSD1\\", StringComparison.OrdinalIgnoreCase);
                bool isGSD2 = normalizedPath.Contains("\\GSD2\\", StringComparison.OrdinalIgnoreCase);

                // Add GSD1 override if this is a GSD1 mod OR a generic mod (not specifically GSD2)
                if (isGSD1 || !isGSD2)
                {
                    AddToIndex(file, $"GSD1:{fileName}", true);
                }

                // Add GSD2 override if this is a GSD2 mod OR a generic mod (not specifically GSD1)
                if (isGSD2 || !isGSD1)
                {
                    AddToIndex(file, $"GSD2:{fileName}", true);
                }
            }
        }
        
        sw.Stop();
        if (Plugin.Config.DetailedLogs.Value)
        {
            //({texturePathIndex.Count} variants) if you want variants reported
            int uniqueFiles = texturePathIndex.Values.Distinct().Count();
            Plugin.Log.LogInfo($"Indexed {uniqueFiles} files in {sw.ElapsedMilliseconds}ms");
        }
        
        // Only save cache if caching is enabled
        if (Plugin.Config.EnableTextureManifestCache.Value)
        {
            SaveManifestIndex();
        }
    }

    /// <summary>
    /// Initialize custom texture system
    /// </summary>
    [HarmonyPatch(typeof(Plugin), "Load")]
    [HarmonyPostfix]
    public static void Initialize()
    {
        customTexturesPath = Path.Combine(Paths.GameRootPath, "PKCore", "Textures");
        
        if (!Plugin.Config.EnableCustomTextures.Value)
        {
            Plugin.Log.LogInfo("Custom textures disabled");
            return;
        }

        InitializeCaching();
        BuildTextureIndex();
        
        // Clear runtime texture cache to remove any old textures from memory
        customTextureCache.Clear();
        
        if (Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"Custom texture system ready ({texturePathIndex.Count} variants available)");
        }

        // Initialize save point color state early so first room can use Random mode immediately.
        RefreshSavePointColorForRoomEntry(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        
        // Register for scene loaded to clear caches
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += (Action<UnityEngine.SceneManagement.Scene, UnityEngine.SceneManagement.LoadSceneMode>)OnSceneLoaded;

        // Preload bath sprites
        PreloadBathSprites();
    }

    /// <summary>
    /// Check if a texture/sprite key matches persistent patterns
    /// </summary>
    private static bool IsPersistentKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        
        foreach (var prefix in persistentTextures)
        {
            if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
    
    /// <summary>
    /// Log a summary of all persistent textures and sprites currently in cache
    /// </summary>
    private static void LogPersistentTextureSummary(string sceneName)
    {
        if (!Plugin.Config.DetailedLogs.Value) return;
        
        var persistentTextureNames = customTextureCache.Keys.Where(IsPersistentKey).ToList();
        var persistentSpriteNames = customSpriteCache.Keys.Where(IsPersistentKey).ToList();
        
        if (persistentTextureNames.Count > 0 || persistentSpriteNames.Count > 0)
        {
            Plugin.Log.LogInfo($"[Persistent Summary] {persistentTextureNames.Count} textures, {persistentSpriteNames.Count} sprites surviving transition to {sceneName}");
            
            foreach (var name in persistentTextureNames)
                Plugin.Log.LogInfo($"  [Texture] {name}");
            
            foreach (var name in persistentSpriteNames)
                Plugin.Log.LogInfo($"  [Sprite] {name}");
        }
    }
    
    /// <summary>
    /// Clear non-persistent caches on scene change to save memory
    /// </summary>
    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
    {
        if (mode == UnityEngine.SceneManagement.LoadSceneMode.Additive)
            return;

        // In Random mode, choose a new save point color whenever entering a new room/scene.
        RefreshSavePointColorForRoomEntry(scene.name);

        // Log persistent textures BEFORE clearing
        LogPersistentTextureSummary(scene.name);

        int texturesCleared = 0;
        int spritesCleared = 0;

        // Identify non-persistent textures
        List<string> texturesToRemove = new List<string>();
        foreach (var kvp in customTextureCache)
        {
            if (!IsPersistentKey(kvp.Key))
                texturesToRemove.Add(kvp.Key);
        }

        // Identify non-persistent sprites
        List<string> spritesToRemove = new List<string>();
        foreach (var kvp in customSpriteCache)
        {
            if (!IsPersistentKey(kvp.Key))
                spritesToRemove.Add(kvp.Key);
        }

        // Perform cleanup
        foreach (var key in texturesToRemove)
        {
            if (customTextureCache.TryGetValue(key, out Texture2D tex) && tex)
            {
                UnityEngine.Object.Destroy(tex);
                texturesCleared++;
            }
            customTextureCache.Remove(key);
        }

        foreach (var key in spritesToRemove)
        {
            if (customSpriteCache.TryGetValue(key, out Sprite sprite) && sprite)
            {
                if (sprite.texture) UnityEngine.Object.Destroy(sprite.texture);
                UnityEngine.Object.Destroy(sprite);
                spritesCleared++;
            }
            customSpriteCache.Remove(key);
        }

        if ((texturesCleared > 0 || spritesCleared > 0) && Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"[Memory] Cleared {texturesCleared} textures and {spritesCleared} sprites on scene transition to {scene.name}");
        }

        // Reset tracking
        processedTextureIds.Clear();
        processedAtlases.Clear();
        replacedTextures.Clear();
        rawFileBytesCache.Clear();
        GRSpriteRendererPatch.ClearOriginalSpriteTracking();
    }

    internal static bool IsProjectKyaroSpritePath(string filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return false;

        return filePath.Contains("PKS1", StringComparison.OrdinalIgnoreCase) ||
               filePath.Contains("PKS2", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsCustomSprite(Sprite sprite)
    {
        return sprite != null && createdCustomSpriteIds.Contains(sprite.GetInstanceID());
    }

    private enum SpriteModeFadeState
    {
        Idle,
        FadingOut,
        PendingSwap,
        HoldBlack,
        FadingIn
    }

    private const float SpriteModeFadeOutDuration = 0.12f;
    private const float SpriteModeFadeInDuration = 0.18f;

    private static SpriteModeFadeState _fadeState = SpriteModeFadeState.Idle;
    private static SpriteRenderMode _pendingSpriteMode;
    private static float _fadeAlpha = 0f;
    private static GameObject _fadeCanvasObj;
    private static Image _fadeImage;

    private static bool EnsureSpriteModeFadeOverlay()
    {
        if (_fadeCanvasObj != null && _fadeImage != null)
            return true;

        try
        {
            _fadeCanvasObj = new GameObject("PKCore_SpriteModeFadeOverlay");
            UnityEngine.Object.DontDestroyOnLoad(_fadeCanvasObj);
            _fadeCanvasObj.hideFlags = HideFlags.HideAndDontSave;

            var canvas = _fadeCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;

            var imgObj = new GameObject("FadeImage");
            imgObj.transform.SetParent(_fadeCanvasObj.transform, false);

            var rt = imgObj.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            _fadeImage = imgObj.AddComponent<Image>();
            _fadeImage.color = new Color(0f, 0f, 0f, 0f);
            _fadeImage.raycastTarget = false;

            _fadeCanvasObj.SetActive(false);
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SpriteMode] Failed to create fade overlay: {ex.Message}");
            _fadeCanvasObj = null;
            _fadeImage = null;
            return false;
        }
    }

    private static void SetFadeOverlayAlpha(float alpha)
    {
        _fadeAlpha = Mathf.Clamp01(alpha);
        if (_fadeImage != null)
        {
            float smooth = _fadeAlpha * _fadeAlpha * (3f - 2f * _fadeAlpha);
            _fadeImage.color = new Color(0f, 0f, 0f, smooth);
        }
    }

    /// <summary>
    /// Advances the short black-screen fade transition when switching Sprite Mode live.
    /// Driven from Plugin.Update() using unscaled time so it animates smoothly while paused in menus.
    /// </summary>
    public static void UpdateSpriteModeTransition()
    {
        if (_fadeState == SpriteModeFadeState.Idle)
            return;

        if (_fadeCanvasObj == null || _fadeImage == null)
        {
            _fadeState = SpriteModeFadeState.Idle;
            ExecuteSpriteModeSwap(_pendingSpriteMode);
            return;
        }

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        switch (_fadeState)
        {
            case SpriteModeFadeState.FadingOut:
                SetFadeOverlayAlpha(_fadeAlpha + (dt / SpriteModeFadeOutDuration));
                if (_fadeAlpha >= 1f)
                {
                    SetFadeOverlayAlpha(1f);
                    // Defer swap by one frame so the solid black frame is presented before the blocking reload
                    _fadeState = SpriteModeFadeState.PendingSwap;
                }
                break;

            case SpriteModeFadeState.PendingSwap:
                ExecuteSpriteModeSwap(_pendingSpriteMode);
                // Hold black for one frame so the refreshed scene renders cleanly and absorbs the swap frame delta
                _fadeState = SpriteModeFadeState.HoldBlack;
                break;

            case SpriteModeFadeState.HoldBlack:
                _fadeState = SpriteModeFadeState.FadingIn;
                break;

            case SpriteModeFadeState.FadingIn:
                SetFadeOverlayAlpha(_fadeAlpha - (dt / SpriteModeFadeInDuration));
                if (_fadeAlpha <= 0f)
                {
                    SetFadeOverlayAlpha(0f);
                    _fadeCanvasObj.SetActive(false);
                    _fadeState = SpriteModeFadeState.Idle;
                }
                break;
        }
    }

    /// <summary>
    /// Unified live switcher for Sprite Mode (Smooth vs Pixel).
    /// Updates config immediately and runs a short black-screen refresh transition
    /// around the texture index rebuild, sprite swap, filtering, and SMAA updates.
    /// </summary>
    public static void ApplySpriteModeLive(SpriteRenderMode mode)
    {
        Plugin.Config.SpriteMode.Value = mode;
        try
        {
            Plugin.Config.SpriteMode.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SpriteMode] Failed to save config: {ex.Message}");
        }

        _pendingSpriteMode = mode;

        if (EnsureSpriteModeFadeOverlay())
        {
            if (!_fadeCanvasObj.activeSelf)
                _fadeCanvasObj.SetActive(true);

            // If already solid black waiting to swap, keep PendingSwap; otherwise fade smoothly to black
            if (_fadeState != SpriteModeFadeState.PendingSwap)
                _fadeState = SpriteModeFadeState.FadingOut;
            return;
        }

        // Fallback if UI overlay couldn't be created
        ExecuteSpriteModeSwap(mode);
    }

    private static void ExecuteSpriteModeSwap(SpriteRenderMode mode)
    {
        // Rebuild texture index so PKS1/PKS2 entries are included (Smooth) or excluded (Pixel)
        BuildTextureIndex();

        // Evict cached PKS1/PKS2 textures and sprites so they don't linger across mode switches
        foreach (string key in pkSpriteCacheKeys.ToList())
        {
            if (customSpriteCache.TryGetValue(key, out Sprite spr) && spr != null)
            {
                createdCustomSpriteIds.Remove(spr.GetInstanceID());
                if (spr.texture != null)
                    UnityEngine.Object.Destroy(spr.texture);
                UnityEngine.Object.Destroy(spr);
            }
            customSpriteCache.Remove(key);

            if (customTextureCache.TryGetValue(key, out Texture2D tex) && tex != null)
            {
                UnityEngine.Object.Destroy(tex);
            }
            customTextureCache.Remove(key);
        }
        pkSpriteCacheKeys.Clear();

        // Also evict Tir alternative run cache (pixel variant lives outside PKS1)
        EvictTirRunTextureCache();

        processedTextureIds.Clear();
        processedAtlases.Clear();
        replacedTextures.Clear();

        // Swap active scene sprites, then apply filtering, post-processing, and SMAA
        GRSpriteRendererPatch.RefreshSpriteModeLive();
        SpriteFilteringPatch.RefreshLive();
        DisableSpritePostProcessingPatch.RefreshLive();
        SMAAPatch.RefreshLive();

        Plugin.Log.LogInfo($"[SpriteMode] Switched live to: {mode}");
    }

    private static void EvictTirRunTextureCache()
    {
        var tirSpriteKeys = customSpriteCache.Keys
            .Where(k => k != null && k.IndexOf("shu_field_01_atlas", StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();

        foreach (string key in tirSpriteKeys)
        {
            if (customSpriteCache.TryGetValue(key, out Sprite spr) && spr != null)
            {
                createdCustomSpriteIds.Remove(spr.GetInstanceID());
                if (spr.texture != null)
                    UnityEngine.Object.Destroy(spr.texture);
                UnityEngine.Object.Destroy(spr);
            }
            customSpriteCache.Remove(key);
            pkSpriteCacheKeys.Remove(key);
        }

        var tirTextureKeys = customTextureCache.Keys
            .Where(k => k != null && k.IndexOf("shu_field_01_atlas", StringComparison.OrdinalIgnoreCase) >= 0)
            .ToList();

        foreach (string key in tirTextureKeys)
        {
            if (customTextureCache.TryGetValue(key, out Texture2D tex) && tex != null)
            {
                UnityEngine.Object.Destroy(tex);
            }
            customTextureCache.Remove(key);
            pkSpriteCacheKeys.Remove(key);
        }
    }

    /// <summary>
    /// Live switcher for Suikoden 1's Alternative Run animation (works for both Smooth and Pixel sprites).
    /// </summary>
    public static void ApplyTirAlternativeRunLive(bool enabled)
    {
        Plugin.Config.TirRunTexture.Value = enabled ? "alt" : "default";
        try
        {
            Plugin.Config.TirRunTexture.ConfigFile.Save();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[TirRun] Failed to save config: {ex.Message}");
        }

        EvictTirRunTextureCache();
        processedTextureIds.Clear();
        processedAtlases.Clear();
        replacedTextures.Clear();

        GRSpriteRendererPatch.RefreshSpriteModeLive();
        SpriteFilteringPatch.RefreshLive();

        Plugin.Log.LogInfo($"[TirRun] Alternative Run switched to: {(enabled ? "On" : "Off")} (SpriteMode={Plugin.Config.SpriteMode.Value})");
    }
    
    #endregion
}
