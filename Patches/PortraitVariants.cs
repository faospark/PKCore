using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;

namespace PKCore.Patches;

/// <summary>
/// Manages portrait variant system - character name mappings and expression variants.
/// Works independently and can be used for any portrait system.
/// Searches for portrait files across all portrait directories (shared, GSD1, GSD2).
/// </summary>
public static class PortraitVariants
{
    // Character name → Portrait filename mapping (e.g., "Luc" → "fp_053")
    private static Dictionary<string, string> portraitMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // Portrait filename → Expression variants (e.g., "fp_053" → {"angry": "fp_053_angry.png"})
    private static Dictionary<string, Dictionary<string, string>> portraitVariants = new Dictionary<string, Dictionary<string, string>>();

    // Game-specific overrides from 00-Mods GSD1/ or GSD2/ subfolders
    private static Dictionary<string, string> gsd1PortraitMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> gsd2PortraitMappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, Dictionary<string, string>> gsd1PortraitVariants = new Dictionary<string, Dictionary<string, string>>();
    private static Dictionary<string, Dictionary<string, string>> gsd2PortraitVariants = new Dictionary<string, Dictionary<string, string>>();

    // Cross-language localized speaker name -> canonical English portrait key
    private static Dictionary<string, string> gsd1NameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> gsd2NameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> sharedNameAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // Per-game canonical speaker key -> localized display name (S1SpeakerNames.json / S2SpeakerNames.json)
    private static LocalizedOverrideMap s1SpeakerNames = new LocalizedOverrideMap();
    private static LocalizedOverrideMap s2SpeakerNames = new LocalizedOverrideMap();

    private static string configDir;
    private static string portraitMappingsPath;
    private static string portraitVariantsPath;
    private static string portraitNameAliasesPath;
    private static string s1SpeakerNamesPath;
    private static string s2SpeakerNamesPath;

    // All portrait directories to search (in priority order)
    private static List<string> portraitDirectories = new List<string>();

    private static bool isInitialized = false;

    /// <summary>
    /// Initialize the variant portrait system
    /// </summary>
    public static void Initialize()
    {
        if (isInitialized)
            return;

        configDir = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Config");
        Directory.CreateDirectory(configDir);

        portraitMappingsPath = Path.Combine(configDir, "PortraitMappings.json");
        portraitVariantsPath = Path.Combine(configDir, "PortraitVariants.json");
        portraitNameAliasesPath = Path.Combine(configDir, "PortraitNameAliases.json");
        s1SpeakerNamesPath = Path.Combine(configDir, "S1SpeakerNames.json");
        s2SpeakerNamesPath = Path.Combine(configDir, "S2SpeakerNames.json");

        // Discover all portrait directories under Textures and 00-Mods (searches recursively)
        string texturesPath = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Textures");
        string modsPath = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "00-Mods");

        portraitDirectories.Clear();

        // 00-Mods folders (highest priority)
        if (Directory.Exists(modsPath))
        {
            foreach (var modDir in Directory.GetDirectories(modsPath))
            {
                portraitDirectories.Add(modDir);
                foreach (var subdir in Directory.GetDirectories(modDir, "*", SearchOption.AllDirectories))
                {
                    portraitDirectories.Add(subdir);
                }
            }
        }

        // Add all subdirectories under Textures/ that could contain portraits
        // Priority: GSD1 folders first, then GSD2, then root-level folders
        if (Directory.Exists(texturesPath))
        {
            // GSD1 folders (highest priority)
            string gsd1Path = Path.Combine(texturesPath, "GSD1");
            if (Directory.Exists(gsd1Path))
            {
                portraitDirectories.Add(gsd1Path);
                foreach (var dir in Directory.GetDirectories(gsd1Path, "*", SearchOption.AllDirectories))
                {
                    portraitDirectories.Add(dir);
                }
            }

            // GSD2 folders (medium priority)
            string gsd2Path = Path.Combine(texturesPath, "GSD2");
            if (Directory.Exists(gsd2Path))
            {
                portraitDirectories.Add(gsd2Path);
                foreach (var dir in Directory.GetDirectories(gsd2Path, "*", SearchOption.AllDirectories))
                {
                    portraitDirectories.Add(dir);
                }
            }

            // Root-level folders (lowest priority)
            foreach (var dir in Directory.GetDirectories(texturesPath, "*", SearchOption.TopDirectoryOnly))
            {
                if (!dir.EndsWith("GSD1", StringComparison.OrdinalIgnoreCase) && !dir.EndsWith("GSD2", StringComparison.OrdinalIgnoreCase))
                {
                    portraitDirectories.Add(dir);
                    // Also add subdirectories
                    foreach (var subdir in Directory.GetDirectories(dir, "*", SearchOption.AllDirectories))
                    {
                        portraitDirectories.Add(subdir);
                    }
                }
            }

            // Also add Textures root itself
            portraitDirectories.Add(texturesPath);
        }

        LoadPortraitMappings();
        LoadPortraitVariants();
        LoadNameAliases();
        LoadSpeakerNames();
        LoadPortraitFilesFromMods();

        isInitialized = true;
        // Plugin.Log.LogInfo($"[PortraitVariants] System initialized - searching {portraitDirectories.Count} directories");
    }

    /// <summary>
    /// Hot-reload all portrait JSON configs (mappings, variants, aliases, speaker names)
    /// without re-scanning texture directories.
    /// </summary>
    public static void ReloadJsonConfigs()
    {
        if (!isInitialized)
            return;

        portraitMappings.Clear();
        portraitVariants.Clear();
        gsd1PortraitMappings.Clear();
        gsd2PortraitMappings.Clear();
        gsd1PortraitVariants.Clear();
        gsd2PortraitVariants.Clear();
        gsd1NameAliases.Clear();
        gsd2NameAliases.Clear();
        sharedNameAliases.Clear();
        s1SpeakerNames.Clear();
        s2SpeakerNames.Clear();

        LoadPortraitMappings();
        LoadPortraitVariants();
        LoadNameAliases();
        LoadSpeakerNames();
        LoadPortraitFilesFromMods();
    }

    /// <summary>
    /// Load character name → portrait filename mappings
    /// </summary>
    private static void LoadPortraitMappings()
    {
        if (!File.Exists(portraitMappingsPath))
        {
            CreateMappingsTemplate();
            return;
        }

        try
        {
            var loaded = AssetLoader.LoadJsonSync<Dictionary<string, string>>(portraitMappingsPath);
            if (loaded != null)
            {
                portraitMappings = new Dictionary<string, string>(loaded, StringComparer.OrdinalIgnoreCase);
                // Plugin.Log.LogInfo($"[PortraitVariants] Loaded {portraitMappings.Count} portrait mappings");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading portrait mappings: {ex.Message}");
        }
    }

    /// <summary>
    /// Load portrait filename → expression variants mappings
    /// </summary>
    private static void LoadPortraitVariants()
    {
        if (!File.Exists(portraitVariantsPath))
        {
            CreateVariantsTemplate();
            return;
        }

        try
        {
            var loaded = AssetLoader.LoadJsonSync<Dictionary<string, Dictionary<string, string>>>(portraitVariantsPath);
            if (loaded != null)
            {
                portraitVariants = loaded;
                // Plugin.Log.LogInfo($"[PortraitVariants] Loaded {portraitVariants.Count} portrait variant sets");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading portrait variants: {ex.Message}");
        }
    }

    /// <summary>
    /// Scans PKCore/00-Mods/&lt;ModName&gt;/ for PortraitMappings.json and PortraitVariants.json.
    /// Supports GSD1/ and GSD2/ subfolders for game-specific loading.
    /// Mods processed in alphabetical order; alphabetically-last mod wins on key conflicts.
    /// Folder conventions:
    ///   00-Mods/&lt;ModName&gt;/PortraitMappings.json         — both games
    ///   00-Mods/&lt;ModName&gt;/GSD1/PortraitMappings.json    — GSD1 only
    ///   00-Mods/&lt;ModName&gt;/GSD2/PortraitMappings.json    — GSD2 only
    ///   00-Mods/&lt;ModName&gt;/PortraitVariants.json         — both games
    ///   00-Mods/&lt;ModName&gt;/GSD1/PortraitVariants.json    — GSD1 only
    ///   00-Mods/&lt;ModName&gt;/GSD2/PortraitVariants.json    — GSD2 only
    /// </summary>
    private static void LoadPortraitFilesFromMods()
    {
        string modsRoot = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "00-Mods");
        if (!Directory.Exists(modsRoot)) return;

        var modDirs = Directory.GetDirectories(modsRoot)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase);

        foreach (var modDir in modDirs)
        {
            string modName = Path.GetFileName(modDir);

            // PortraitMappings
            MergeMappingsFromFile(Path.Combine(modDir, "PortraitMappings.json"), portraitMappings, modName);
            MergeMappingsFromFile(Path.Combine(modDir, "GSD1", "PortraitMappings.json"), gsd1PortraitMappings, modName + "/GSD1");
            MergeMappingsFromFile(Path.Combine(modDir, "GSD2", "PortraitMappings.json"), gsd2PortraitMappings, modName + "/GSD2");

            // PortraitVariants
            MergeVariantsFromFile(Path.Combine(modDir, "PortraitVariants.json"), portraitVariants, modName);
            MergeVariantsFromFile(Path.Combine(modDir, "GSD1", "PortraitVariants.json"), gsd1PortraitVariants, modName + "/GSD1");
            MergeVariantsFromFile(Path.Combine(modDir, "GSD2", "PortraitVariants.json"), gsd2PortraitVariants, modName + "/GSD2");

            // PortraitNameAliases (optional mod-provided cross-language aliases)
            MergeAliasesFromFile(Path.Combine(modDir, "PortraitNameAliases.json"), null, modName);
            MergeAliasesFromFile(Path.Combine(modDir, "GSD1", "PortraitNameAliases.json"), gsd1NameAliases, modName + "/GSD1");
            MergeAliasesFromFile(Path.Combine(modDir, "GSD2", "PortraitNameAliases.json"), gsd2NameAliases, modName + "/GSD2");

            // Per-game localized speaker display names (S1SpeakerNames.json / S2SpeakerNames.json)
            MergeSpeakerNamesFromFile(Path.Combine(modDir, "S1SpeakerNames.json"), s1SpeakerNames, modName);
            MergeSpeakerNamesFromFile(Path.Combine(modDir, "GSD1", "S1SpeakerNames.json"), s1SpeakerNames, modName + "/GSD1");
            MergeSpeakerNamesFromFile(Path.Combine(modDir, "S2SpeakerNames.json"), s2SpeakerNames, modName);
            MergeSpeakerNamesFromFile(Path.Combine(modDir, "GSD2", "S2SpeakerNames.json"), s2SpeakerNames, modName + "/GSD2");
        }
    }

    private static void LoadSpeakerNames()
    {
        s1SpeakerNames.LoadFromFile(s1SpeakerNamesPath, "Config/S1SpeakerNames");
        s2SpeakerNames.LoadFromFile(s2SpeakerNamesPath, "Config/S2SpeakerNames");
    }

    private static void MergeSpeakerNamesFromFile(string filePath, LocalizedOverrideMap target, string logLabel)
    {
        if (target != null && File.Exists(filePath))
        {
            target.LoadFromFile(filePath, logLabel);
        }
    }

    /// <summary>
    /// Resolve a canonical speaker key (e.g. "Grady", "Luca", "Ted's Granpa") to its localized display name
    /// for the active game and active language using S1SpeakerNames.json / S2SpeakerNames.json.
    /// Returns the input unchanged if no entry exists.
    /// </summary>
    public static string ResolveLocalizedDisplayName(string speakerKey)
    {
        if (string.IsNullOrWhiteSpace(speakerKey))
            return speakerKey;

        string trimmed = speakerKey.Trim();
        if (GameDetection.IsMain())
        {
            if (s1SpeakerNames.TryGetValue(trimmed, out string s1Val) && !string.IsNullOrEmpty(s1Val))
                return s1Val;
            if (s2SpeakerNames.TryGetValue(trimmed, out string s2Val) && !string.IsNullOrEmpty(s2Val))
                return s2Val;
            return trimmed;
        }

        var map = GameDetection.IsGSD1() ? s1SpeakerNames : s2SpeakerNames;
        if (map.TryGetValue(trimmed, out string localized) && !string.IsNullOrEmpty(localized))
            return localized;

        return trimmed;
    }

    /// <summary>
    /// Load built-in cross-language name aliases (embedded in PKCore.dll) plus optional user overrides
    /// in PKCore/Config/PortraitNameAliases.json.
    /// </summary>
    private static void LoadNameAliases()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            const string resourceName = "PKCore.Resources.PortraitNameAliases.json";
            using Stream stream = asm.GetManifestResourceStream(resourceName);
            if (stream != null)
            {
                using var reader = new StreamReader(stream);
                string json = reader.ReadToEnd();
                MergeAliasesFromJson(json, null, "Embedded/PortraitNameAliases");
            }
            else if (Plugin.Config.DetailedLogs.Value)
            {
                Plugin.Log.LogWarning($"[PortraitVariants] Embedded resource '{resourceName}' not found.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading embedded name aliases: {ex.Message}");
        }

        // Optional user overrides in Config/PortraitNameAliases.json
        MergeAliasesFromFile(portraitNameAliasesPath, null, "Config/PortraitNameAliases");
    }

    private static void MergeAliasesFromFile(string filePath, Dictionary<string, string> fixedTarget, string logLabel)
    {
        if (!File.Exists(filePath)) return;
        try
        {
            string json = File.ReadAllText(filePath);
            MergeAliasesFromJson(json, fixedTarget, logLabel);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading aliases from {filePath}: {ex.Message}");
        }
    }

    private static void MergeAliasesFromJson(string json, Dictionary<string, string> fixedTarget, string logLabel)
    {
        if (string.IsNullOrWhiteSpace(json)) return;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return;

        int count = 0;
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.Object && fixedTarget == null)
            {
                Dictionary<string, string> target = prop.Name.Equals("GSD1", StringComparison.OrdinalIgnoreCase)
                    ? gsd1NameAliases
                    : prop.Name.Equals("GSD2", StringComparison.OrdinalIgnoreCase)
                        ? gsd2NameAliases
                        : sharedNameAliases;

                foreach (var entry in prop.Value.EnumerateObject())
                {
                    if (entry.Value.ValueKind == JsonValueKind.String)
                    {
                        string val = entry.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(entry.Name) && !string.IsNullOrWhiteSpace(val))
                        {
                            target[entry.Name.Trim()] = val.Trim();
                            count++;
                        }
                    }
                }
            }
            else if (prop.Value.ValueKind == JsonValueKind.String)
            {
                string val = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(prop.Name) && !string.IsNullOrWhiteSpace(val))
                {
                    (fixedTarget ?? sharedNameAliases)[prop.Name.Trim()] = val.Trim();
                    count++;
                }
            }
        }

        if (Plugin.Config.DetailedLogs.Value && count > 0)
            Plugin.Log.LogInfo($"[PortraitVariants] [{logLabel}] Loaded {count} cross-language name aliases");
    }

    /// <summary>
    /// Resolve a localized character/NPC name (JA/FR/IT/DE/ES/ZH-Hans/ZH-Hant) to its canonical English name.
    /// Returns the input unchanged if no alias exists.
    /// </summary>
    public static string ResolveCanonicalName(string characterName)
    {
        if (string.IsNullOrWhiteSpace(characterName))
            return characterName;

        string trimmed = characterName.Trim();
        string currentGame = GameDetection.GetCurrentGame();

        if (currentGame == "GSD1")
        {
            if (gsd1NameAliases.TryGetValue(trimmed, out var gsd1Alias))
                return gsd1Alias;
            if (sharedNameAliases.TryGetValue(trimmed, out var sharedAlias))
                return sharedAlias;
            return trimmed;
        }

        if (currentGame == "GSD2")
        {
            if (gsd2NameAliases.TryGetValue(trimmed, out var gsd2Alias))
                return gsd2Alias;
            if (sharedNameAliases.TryGetValue(trimmed, out var sharedAlias))
                return sharedAlias;
            return trimmed;
        }

        // Main/unknown scene: check S2, S1, then Shared
        if (gsd2NameAliases.TryGetValue(trimmed, out var s2Alias))
            return s2Alias;
        if (gsd1NameAliases.TryGetValue(trimmed, out var s1Alias))
            return s1Alias;
        if (sharedNameAliases.TryGetValue(trimmed, out var shAlias))
            return shAlias;

        return trimmed;
    }

    private static void MergeMappingsFromFile(string filePath, Dictionary<string, string> target, string logLabel)
    {
        if (!File.Exists(filePath)) return;
        try
        {
            var loaded = AssetLoader.LoadJsonSync<Dictionary<string, string>>(filePath);
            if (loaded == null || loaded.Count == 0) return;
            foreach (var kvp in loaded)
                target[kvp.Key] = kvp.Value;
            Plugin.Log.LogInfo($"[PortraitVariants] [{logLabel}] Loaded {loaded.Count} mappings from {Path.GetFileName(filePath)}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading {filePath}: {ex.Message}");
        }
    }

    private static void MergeVariantsFromFile(string filePath, Dictionary<string, Dictionary<string, string>> target, string logLabel)
    {
        if (!File.Exists(filePath)) return;
        try
        {
            var loaded = AssetLoader.LoadJsonSync<Dictionary<string, Dictionary<string, string>>>(filePath);
            if (loaded == null || loaded.Count == 0) return;
            foreach (var kvp in loaded)
            {
                if (!target.ContainsKey(kvp.Key))
                    target[kvp.Key] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                // Deep-merge: add/overwrite individual expression keys
                foreach (var expr in kvp.Value)
                    target[kvp.Key][expr.Key] = expr.Value;
            }
            Plugin.Log.LogInfo($"[PortraitVariants] [{logLabel}] Loaded {loaded.Count} variant sets from {Path.GetFileName(filePath)}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error loading {filePath}: {ex.Message}");
        }
    }

    /// <summary>
    /// Create template PortraitMappings.json file
    /// </summary>
    private static void CreateMappingsTemplate()
    {
        var template = new Dictionary<string, string>
        {
            { "Luc", "fp_053" },
            { "Viktor", "fp_001" },
            { "Flik", "fp_002" },
            { "Nanami", "fp_019" }
        };

        try
        {
            var options = new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            File.WriteAllText(portraitMappingsPath, System.Text.Json.JsonSerializer.Serialize(template, options));
            Plugin.Log.LogInfo($"[PortraitVariants] Created template: {portraitMappingsPath}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error creating mappings template: {ex.Message}");
        }
    }

    /// <summary>
    /// Create template PortraitVariants.json file
    /// </summary>
    private static void CreateVariantsTemplate()
    {
        var template = new Dictionary<string, Dictionary<string, string>>
        {
            {
                "fp_053",
                new Dictionary<string, string>
                {
                    { "angry", "fp_053_angry.png" },
                    { "sad", "fp_053_sad.png" },
                    { "happy", "fp_053_happy.png" }
                }
            },
            {
                "fp_001",
                new Dictionary<string, string>
                {
                    { "determined", "fp_001_determined.png" },
                    { "worried", "fp_001_worried.png" }
                }
            }
        };

        try
        {
            var options = new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            File.WriteAllText(portraitVariantsPath, System.Text.Json.JsonSerializer.Serialize(template, options));
            Plugin.Log.LogInfo($"[PortraitVariants] Created template: {portraitVariantsPath}");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[PortraitVariants] Error creating variants template: {ex.Message}");
        }
    }

    private static bool TryGetExplicitMapping(string characterName, out string mapped)
    {
        string currentGame = GameDetection.GetCurrentGame();
        if (currentGame == "GSD1" && gsd1PortraitMappings.TryGetValue(characterName, out mapped))
            return true;
        if (currentGame == "GSD2" && gsd2PortraitMappings.TryGetValue(characterName, out mapped))
            return true;
        if (portraitMappings.TryGetValue(characterName, out mapped))
            return true;

        mapped = null;
        return false;
    }

    /// <summary>
    /// Convert character name to portrait filename using explicit mappings and cross-language aliases.
    /// Priority: explicit mapping (raw name) -> explicit mapping (canonical alias) -> canonical alias -> raw name.
    /// </summary>
    public static string GetPortraitFilename(string characterName)
    {
        if (string.IsNullOrEmpty(characterName))
            return null;

        if (TryGetExplicitMapping(characterName, out var directMapped))
            return directMapped;

        string canonical = ResolveCanonicalName(characterName);
        if (!string.Equals(canonical, characterName, StringComparison.OrdinalIgnoreCase))
        {
            if (TryGetExplicitMapping(canonical, out var aliasMapped))
                return aliasMapped;
            return canonical;
        }

        // Fallback: use character name as filename (backwards compatibility)
        return characterName;
    }

    /// <summary>
    /// Get variant filename for a portrait and expression.
    /// GSD-specific overrides (from 00-Mods GSD1/ or GSD2/ subfolders) take priority.
    /// Returns null if variant doesn't exist.
    /// </summary>
    public static string GetVariantFilename(string portraitFile, string expression)
    {
        if (string.IsNullOrEmpty(portraitFile) || string.IsNullOrEmpty(expression))
            return null;

        string currentGame = GameDetection.GetCurrentGame();
        if (currentGame == "GSD1" && gsd1PortraitVariants.TryGetValue(portraitFile, out var gsd1vars) &&
            gsd1vars.TryGetValue(expression, out var gsd1varFile))
            return gsd1varFile;
        if (currentGame == "GSD2" && gsd2PortraitVariants.TryGetValue(portraitFile, out var gsd2vars) &&
            gsd2vars.TryGetValue(expression, out var gsd2varFile))
            return gsd2varFile;

        if (portraitVariants.TryGetValue(portraitFile, out var variants) &&
            variants.TryGetValue(expression, out var variantFileName))
            return variantFileName;

        return null;
    }

    /// <summary>
    /// Find portrait file path across all portrait directories
    /// Searches recursively in ALL folders under PKCore/00-Mods/ and PKCore/Textures/
    /// Priority: .dds > .png > .jpg > .jpeg
    /// </summary>
    public static string FindPortraitPath(string filename)
    {
        if (string.IsNullOrEmpty(filename))
            return null;

        string nameWithoutExt = Path.GetFileNameWithoutExtension(filename);
        string originalExt = Path.GetExtension(filename);

        // Priority: .dds > .png > .jpg > .jpeg
        var extensionsToTry = new List<string>();
        if (!string.IsNullOrEmpty(originalExt))
        {
            extensionsToTry.Add(originalExt);
        }
        if (!extensionsToTry.Contains(".dds", StringComparer.OrdinalIgnoreCase))
            extensionsToTry.Insert(0, ".dds");
        if (!extensionsToTry.Contains(".png", StringComparer.OrdinalIgnoreCase))
            extensionsToTry.Add(".png");
        if (!extensionsToTry.Contains(".jpg", StringComparer.OrdinalIgnoreCase))
            extensionsToTry.Add(".jpg");
        if (!extensionsToTry.Contains(".jpeg", StringComparer.OrdinalIgnoreCase))
            extensionsToTry.Add(".jpeg");

        // Search all directories in priority order
        foreach (var dir in portraitDirectories)
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var ext in extensionsToTry)
            {
                string fullPath = Path.Combine(dir, nameWithoutExt + ext);
                if (File.Exists(fullPath))
                {
                    if (Plugin.Config.DetailedLogs.Value)
                    {
                        string relativePath = fullPath.Replace(Path.Combine(BepInEx.Paths.GameRootPath, "PKCore"), "PKCore");
                        Plugin.Log.LogInfo($"[PortraitVariants] Found: {relativePath}");
                    }
                    return fullPath;
                }
            }
        }

        return null;
    }

    private static string ResolvePortraitFileOnDisk(string portraitFile, string expression, string logName)
    {
        if (string.IsNullOrEmpty(portraitFile))
            return null;

        // Try expression variant first if specified
        if (!string.IsNullOrEmpty(expression))
        {
            string variantFileName = GetVariantFilename(portraitFile, expression);
            if (variantFileName != null)
            {
                string variantPath = FindPortraitPath(variantFileName);
                if (variantPath != null)
                {
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo($"[PortraitVariants] Using variant: {logName} ({expression}) -> {variantFileName}");
                    return variantPath;
                }
                else if (Plugin.Config.DetailedLogs.Value)
                {
                    Plugin.Log.LogWarning($"[PortraitVariants] Variant not found: {variantFileName}");
                }
            }
        }

        // Fall back to default portrait
        string defaultPath = FindPortraitPath(portraitFile);
        if (defaultPath != null)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogInfo($"[PortraitVariants] Using default: {logName} -> {portraitFile}");
            return defaultPath;
        }

        return null;
    }

    /// <summary>
    /// Get portrait path with full variant and multi-language alias support.
    /// Resolution order:
    ///   1. Explicit PortraitMappings.json entry for characterName
    ///   2. Direct localized filename match on disk (e.g. エース.png)
    ///   3. Cross-language alias lookup (PortraitNameAliases.json) -> explicit mapping or canonical English filename
    /// </summary>
    public static string GetPortraitPath(string characterName, string expression = null)
    {
        if (string.IsNullOrEmpty(characterName))
            return null;

        // 1. Explicit mapping for raw name (highest priority)
        if (TryGetExplicitMapping(characterName, out var directMapped))
        {
            string mappedPath = ResolvePortraitFileOnDisk(directMapped, expression, characterName);
            if (mappedPath != null)
                return mappedPath;
        }

        // 2. Direct filename match for raw name (supports localized filenames if a mod provides them)
        string directPath = ResolvePortraitFileOnDisk(characterName, expression, characterName);
        if (directPath != null)
            return directPath;

        // 3. Cross-language alias -> canonical English key (then check explicit mapping + disk)
        string canonical = ResolveCanonicalName(characterName);
        if (!string.Equals(canonical, characterName, StringComparison.OrdinalIgnoreCase))
        {
            string canonicalFile = TryGetExplicitMapping(canonical, out var aliasMapped) ? aliasMapped : canonical;
            string aliasPath = ResolvePortraitFileOnDisk(canonicalFile, expression, $"{characterName} -> {canonical}");
            if (aliasPath != null)
                return aliasPath;
        }

        if (Plugin.Config.DetailedLogs.Value)
            Plugin.Log.LogWarning($"[PortraitVariants] Portrait not found on disk: {characterName} (canonical: {canonical})");

        return null;
    }

    /// <summary>
    /// Parsed speaker override / &lt;speaker:...&gt; directive supporting decoupled display name, portrait key, and expression.
    /// </summary>
    public readonly struct SpeakerDirective
    {
        public readonly string DisplayName;
        public readonly string PortraitKey;
        public readonly string Expression;
        public readonly bool KeepNativeName;

        public SpeakerDirective(string displayName, string portraitKey, string expression, bool keepNativeName)
        {
            DisplayName = displayName;
            PortraitKey = portraitKey;
            Expression = expression;
            KeepNativeName = keepNativeName;
        }
    }

    /// <summary>
    /// Parse a speaker directive with optional '@' portrait-key decoupling, '#' text-ID display name, and '|' expression.
    /// Supported formats:
    ///   "Ace"                      -> Display="Ace",  PortraitKey="Ace",  Expr=null
    ///   "Ace|angry"                -> Display="Ace",  PortraitKey="Ace",  Expr="angry"
    ///   "エース@Ace|angry"          -> Display="エース", PortraitKey="Ace", Expr="angry"
    ///   "@Ace|angry"               -> KeepNativeName=true, PortraitKey="Ace", Expr="angry"
    ///   "#1078@Shopkeeper|happy"   -> Display=TextMasterData(1078), PortraitKey="Shopkeeper", Expr="happy"
    /// </summary>
    public static SpeakerDirective ParseSpeakerDirective(string speakerData)
    {
        if (string.IsNullOrWhiteSpace(speakerData))
            return new SpeakerDirective(null, null, null, false);

        string left = speakerData.Trim();
        string expression = null;

        int pipeIdx = left.IndexOf('|');
        if (pipeIdx >= 0)
        {
            expression = left.Substring(pipeIdx + 1).Trim();
            if (string.IsNullOrEmpty(expression)) expression = null;
            left = left.Substring(0, pipeIdx).Trim();
        }

        int atIdx = left.IndexOf('@');
        if (atIdx >= 0)
        {
            string rawDisplay = left.Substring(0, atIdx).Trim();
            string portraitKey = left.Substring(atIdx + 1).Trim();
            if (string.IsNullOrEmpty(portraitKey)) portraitKey = null;

            if (string.IsNullOrEmpty(rawDisplay))
            {
                // "@PortraitKey|expr" -> keep game's native localized speaker name untouched
                return new SpeakerDirective(null, portraitKey, expression, true);
            }

            string resolvedDisplay = ResolveDisplayNameToken(rawDisplay);
            return new SpeakerDirective(resolvedDisplay, portraitKey ?? resolvedDisplay, expression, false);
        }

        // Backward-compatible format: "Name" or "Name|expr" (also supports "#1078" alone)
        // PortraitKey stays canonical ("Name"), while DisplayName auto-resolves via S1SpeakerNames/S2SpeakerNames for the active language.
        if (!string.IsNullOrEmpty(left) && left[0] == '#')
        {
            string resolved = ResolveDisplayNameToken(left);
            return new SpeakerDirective(resolved, resolved, expression, false);
        }

        string localizedDisplay = ResolveLocalizedDisplayName(left);
        return new SpeakerDirective(localizedDisplay, left, expression, false);
    }

    /// <summary>
    /// Resolves optional "#<id>" or "#<tableId>:<index>" tokens from TextMasterData using the active language.
    /// </summary>
    private static string ResolveDisplayNameToken(string rawDisplay)
    {
        if (string.IsNullOrEmpty(rawDisplay) || rawDisplay[0] != '#')
            return rawDisplay;

        string spec = rawDisplay.Substring(1).Trim();
        if (string.IsNullOrEmpty(spec))
            return rawDisplay;

        string tableId = "message";
        string indexStr = spec;

        int colonIdx = spec.IndexOf(':');
        if (colonIdx > 0)
        {
            tableId = spec.Substring(0, colonIdx).Trim();
            indexStr = spec.Substring(colonIdx + 1).Trim();
        }

        if (!int.TryParse(indexStr, out int index))
            return rawDisplay;

        try
        {
            string resolved = TextDatabasePatch.LookupLocalizedTextSafe(tableId, index);
            if (!string.IsNullOrWhiteSpace(resolved))
                return resolved.Trim();
        }
        catch (Exception ex)
        {
            if (Plugin.Config.DetailedLogs.Value)
                Plugin.Log.LogWarning($"[PortraitVariants] Failed to resolve display text token '{rawDisplay}': {ex.Message}");
        }

        return rawDisplay;
    }

    /// <summary>
    /// Parse speaker string with optional expression (backward-compatible wrapper around ParseSpeakerDirective).
    /// </summary>
    public static (string characterName, string expression) ParseSpeakerString(string speakerData)
    {
        var directive = ParseSpeakerDirective(speakerData);
        return (directive.PortraitKey ?? directive.DisplayName, directive.Expression);
    }

    /// <summary>
    /// Reload configuration files (useful after editing JSON files)
    /// </summary>
    public static void Reload()
    {
        Plugin.Log.LogInfo("[PortraitVariants] Reloading configuration...");
        portraitMappings.Clear();
        portraitVariants.Clear();
        gsd1PortraitMappings.Clear();
        gsd2PortraitMappings.Clear();
        gsd1PortraitVariants.Clear();
        gsd2PortraitVariants.Clear();
        gsd1NameAliases.Clear();
        gsd2NameAliases.Clear();
        sharedNameAliases.Clear();
        s1SpeakerNames.Clear();
        s2SpeakerNames.Clear();
        LoadPortraitMappings();
        LoadPortraitVariants();
        LoadNameAliases();
        LoadSpeakerNames();
        LoadPortraitFilesFromMods();
        PortraitSystemPatch.ClearSpriteCache();
    }
}
