using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Community Custom Language Pack loader for PKCore.
/// Loads translator packs from:
///   PKCore/Languages/{packFolder}/
///     manifest.json      (optional metadata + fontFile / fontMode)
///     text_gsd1.json     (Suikoden I text overrides — matches DumpAllLanguageTexts format)
///     text_gsd2.json     (Suikoden II text overrides — matches DumpAllLanguageTexts format)
///     text_add.json      (Shared / Launcher / Remaster UI overrides)
///     settings_ui.json   (optional PKCore Settings UI overrides)
///     *.ttf / *.otf      (optional custom font for missing glyphs such as Thai, Vietnamese, Cyrillic, etc.)
///
/// Leaves the game's built-in launcher language selector and save-file language byte intact,
/// overlaying custom strings directly into TextMasterData.TextSet.fileNodes on load (zero per-frame overhead).
/// </summary>
public static class CustomLanguagePackPatch
{
    public sealed class PackManifest
    {
        public string DisplayName { get; set; } = "";
        public string Code { get; set; } = "";
        public string Author { get; set; } = "";
        public string Version { get; set; } = "";
        public string FontFile { get; set; } = "";
        public string FontMode { get; set; } = "fallback"; // "fallback" or "replace"
    }

    public static bool IsActive { get; private set; }
    public static string ActivePackFolder { get; private set; } = "";
    public static PackManifest ActiveManifest { get; private set; }

    private static string _languagesRoot;
    private static string _activePackDir;

    private static readonly Dictionary<uint, string> _gsd1Overrides = new();
    private static readonly Dictionary<uint, string> _gsd2Overrides = new();
    private static readonly Dictionary<uint, string> _addOverrides = new();
    private static readonly Dictionary<string, string> _settingsUiOverrides = new(StringComparer.OrdinalIgnoreCase);

    // Tracks native pointers of TextSet instances we have already patched (cleared on TextMasterData.Clear)
    private static readonly HashSet<IntPtr> _patchedTextSets = new();

    private static string _customFontPath;
    private static Font _loadedUnityFont;
    private static TMP_FontAsset _loadedTmpFont;
    private static bool _fontLoadAttempted;

    public static void Initialize(Harmony harmony)
    {
        try
        {
            _languagesRoot = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Languages");
            Directory.CreateDirectory(_languagesRoot);
            EnsureModderReadme(_languagesRoot);

            string requestedPack = Plugin.Config?.CustomLanguagePack?.Value?.Trim() ?? "";
            if (string.IsNullOrEmpty(requestedPack) ||
                string.Equals(requestedPack, "off", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requestedPack, "none", StringComparison.OrdinalIgnoreCase))
            {
                IsActive = false;
                return;
            }

            string packDir = Path.Combine(_languagesRoot, requestedPack);
            if (!Directory.Exists(packDir))
            {
                Plugin.Log.LogWarning($"[LanguagePack] Configured pack '{requestedPack}' not found at: {packDir}");
                IsActive = false;
                return;
            }

            LoadPack(requestedPack, packDir);

            if (IsActive)
            {
                harmony.PatchAll(typeof(CustomLanguagePackPatch));
                Plugin.Log.LogInfo(
                    $"[LanguagePack] Active: '{ActiveManifest.DisplayName}' ({ActiveManifest.Code}) | " +
                    $"S1={_gsd1Overrides.Count:N0}, S2={_gsd2Overrides.Count:N0}, Shared={_addOverrides.Count:N0}, " +
                    $"SettingsUI={_settingsUiOverrides.Count:N0}" +
                    (!string.IsNullOrEmpty(_customFontPath) ? $", Font={Path.GetFileName(_customFontPath)} ({ActiveManifest.FontMode})" : ""));
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Initialization failed: {ex}");
            IsActive = false;
        }
    }

    private static void LoadPack(string folderName, string packDir)
    {
        _gsd1Overrides.Clear();
        _gsd2Overrides.Clear();
        _addOverrides.Clear();
        _settingsUiOverrides.Clear();
        _patchedTextSets.Clear();

        _activePackDir = packDir;
        ActivePackFolder = folderName;
        ActiveManifest = LoadManifest(packDir, folderName);

        LoadTextTable(Path.Combine(packDir, "text_gsd1.json"), _gsd1Overrides);
        LoadTextTable(Path.Combine(packDir, "text_gsd2.json"), _gsd2Overrides);
        LoadTextTable(Path.Combine(packDir, "text_add.json"), _addOverrides);
        LoadSettingsUiOverrides(Path.Combine(packDir, "settings_ui.json"));

        _customFontPath = ResolveFontPath(packDir, ActiveManifest);
        _fontLoadAttempted = false;

        bool hasAnyContent = _gsd1Overrides.Count > 0 ||
                             _gsd2Overrides.Count > 0 ||
                             _addOverrides.Count > 0 ||
                             _settingsUiOverrides.Count > 0 ||
                             !string.IsNullOrEmpty(_customFontPath);

        if (!hasAnyContent)
        {
            Plugin.Log.LogWarning($"[LanguagePack] Pack folder '{folderName}' has no text JSONs or font files. Nothing to apply.");
            IsActive = false;
            return;
        }

        IsActive = true;
    }

    private static PackManifest LoadManifest(string packDir, string folderName)
    {
        var manifest = new PackManifest
        {
            DisplayName = folderName,
            Code = folderName,
            FontMode = "fallback"
        };

        string manifestPath = Path.Combine(packDir, "manifest.json");
        if (!File.Exists(manifestPath))
            return manifest;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath, Encoding.UTF8));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return manifest;

            if (TryGetStringProp(root, "displayName", out string dn) && !string.IsNullOrWhiteSpace(dn))
                manifest.DisplayName = dn.Trim();
            if (TryGetStringProp(root, "code", out string code) && !string.IsNullOrWhiteSpace(code))
                manifest.Code = code.Trim();
            if (TryGetStringProp(root, "author", out string author))
                manifest.Author = author.Trim();
            if (TryGetStringProp(root, "version", out string version))
                manifest.Version = version.Trim();
            if (TryGetStringProp(root, "fontFile", out string fontFile))
                manifest.FontFile = fontFile.Trim();
            if (TryGetStringProp(root, "fontMode", out string fontMode) && !string.IsNullOrWhiteSpace(fontMode))
                manifest.FontMode = fontMode.Trim().ToLowerInvariant();
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LanguagePack] Could not parse manifest.json in '{folderName}': {ex.Message}");
        }

        return manifest;
    }

    private static bool TryGetStringProp(JsonElement obj, string propName, out string value)
    {
        value = null;
        foreach (var prop in obj.EnumerateObject())
        {
            if (string.Equals(prop.Name, propName, StringComparison.OrdinalIgnoreCase) &&
                prop.Value.ValueKind == JsonValueKind.String)
            {
                value = prop.Value.GetString();
                return true;
            }
        }
        return false;
    }

    private static string ResolveFontPath(string packDir, PackManifest manifest)
    {
        if (!string.IsNullOrWhiteSpace(manifest.FontFile))
        {
            string explicitPath = Path.Combine(packDir, manifest.FontFile);
            if (File.Exists(explicitPath))
                return explicitPath;
            Plugin.Log.LogWarning($"[LanguagePack] Specified fontFile not found: {explicitPath}");
        }

        // Auto-detect font.ttf / font.otf if present in the pack root
        string defaultTtf = Path.Combine(packDir, "font.ttf");
        if (File.Exists(defaultTtf)) return defaultTtf;

        string defaultOtf = Path.Combine(packDir, "font.otf");
        if (File.Exists(defaultOtf)) return defaultOtf;

        return null;
    }

    /// <summary>
    /// Parses either the native game format:
    ///   { "textList": [ { "id": 1, "text": "..." }, ... ] }
    /// or a flat dictionary format:
    ///   { "1": "...", "2": "..." }
    /// </summary>
    private static void LoadTextTable(string filePath, Dictionary<uint, string> target)
    {
        if (!File.Exists(filePath))
            return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(filePath, Encoding.UTF8));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return;

            if (root.TryGetProperty("textList", out var listEl) && listEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in listEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    if (!item.TryGetProperty("id", out var idEl) || !item.TryGetProperty("text", out var textEl))
                        continue;

                    uint id;
                    if (idEl.ValueKind == JsonValueKind.Number && idEl.TryGetUInt32(out id))
                    {
                        // ok
                    }
                    else if (idEl.ValueKind == JsonValueKind.String && uint.TryParse(idEl.GetString(), out id))
                    {
                        // ok
                    }
                    else
                    {
                        continue;
                    }

                    if (textEl.ValueKind == JsonValueKind.String)
                    {
                        target[id] = textEl.GetString() ?? "";
                    }
                }
            }
            else
            {
                // Flat dictionary: { "123": "Translated string" }
                foreach (var prop in root.EnumerateObject())
                {
                    if (uint.TryParse(prop.Name, out uint id) && prop.Value.ValueKind == JsonValueKind.String)
                    {
                        target[id] = prop.Value.GetString() ?? "";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Failed to parse {Path.GetFileName(filePath)}: {ex.Message}");
        }
    }

    private static void LoadSettingsUiOverrides(string filePath)
    {
        if (!File.Exists(filePath))
            return;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(filePath, Encoding.UTF8));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                return;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind == JsonValueKind.String)
                {
                    string val = prop.Value.GetString();
                    if (!string.IsNullOrEmpty(val))
                        _settingsUiOverrides[prop.Name] = val;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LanguagePack] Failed to parse settings_ui.json: {ex.Message}");
        }
    }

    public static bool TryGetSettingsUiText(string key, out string text)
    {
        if (IsActive && !string.IsNullOrEmpty(key) && _settingsUiOverrides.TryGetValue(key, out text))
            return true;

        text = null;
        return false;
    }

    // ── TextMasterData Hooks ────────────────────────────────────────────────────

    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.Clear))]
    [HarmonyPostfix]
    private static void TextMasterData_Clear_Postfix()
    {
        _patchedTextSets.Clear();
    }

    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemText))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    private static void GetSystemText_Prefix(string id)
    {
        if (!IsActive || string.IsNullOrEmpty(id))
            return;

        EnsureTextSetPatched(id, gsdHint: 0);
    }

    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    private static void GetSystemTextEx_Prefix(string id, int gsd)
    {
        if (!IsActive || string.IsNullOrEmpty(id))
            return;

        EnsureTextSetPatched(id, gsdHint: gsd);
    }

    private static void EnsureTextSetPatched(string tableId, int gsdHint)
    {
        try
        {
            var stay = TextMasterData.stayTextSet;
            if (stay == null || !stay.ContainsKey(tableId))
                return;

            var textSet = stay[tableId];
            if (textSet == null || textSet.Pointer == IntPtr.Zero || !textSet.IsLoaded)
                return;

            if (_patchedTextSets.Contains(textSet.Pointer))
                return;

            // Mark immediately to avoid re-running even if override table is empty
            _patchedTextSets.Add(textSet.Pointer);

            var overrides = SelectOverrideTable(tableId, gsdHint);
            if (overrides == null || overrides.Count == 0)
                return;

            var nodes = textSet.fileNodes;
            if (nodes == null)
                return;

            int applied = 0;
            foreach (var kvp in overrides)
            {
                nodes[kvp.Key] = kvp.Value;
                applied++;
            }

            Plugin.Log.LogInfo($"[LanguagePack] Applied {applied:N0} overrides to TextSet '{tableId}' (gsdHint={gsdHint})");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Error applying overrides to '{tableId}': {ex.Message}");
        }
    }

    private static Dictionary<uint, string> SelectOverrideTable(string tableId, int gsdHint)
    {
        if (tableId.Equals("add_message", StringComparison.OrdinalIgnoreCase) ||
            tableId.StartsWith("text_add", StringComparison.OrdinalIgnoreCase))
        {
            return _addOverrides;
        }

        if (gsdHint == 1 || tableId.IndexOf("gsd1", StringComparison.OrdinalIgnoreCase) >= 0)
            return _gsd1Overrides;

        if (gsdHint == 2 || tableId.IndexOf("gsd2", StringComparison.OrdinalIgnoreCase) >= 0)
            return _gsd2Overrides;

        string currentGame = GameDetection.GetCurrentGame();
        if (currentGame == "GSD1") return _gsd1Overrides;
        if (currentGame == "GSD2") return _gsd2Overrides;

        return null;
    }

    // ── FontManager Hook (Dynamic TTF/OTF -> TMP_FontAsset) ─────────────────────

    [HarmonyPatch(typeof(FontManager), nameof(FontManager.CreateFont))]
    [HarmonyPostfix]
    private static void FontManager_CreateFont_Postfix(ref TMP_FontAsset __result)
    {
        if (!IsActive || string.IsNullOrEmpty(_customFontPath) || __result == null)
            return;

        try
        {
            var customTmp = GetOrCreateCustomTmpFont();
            if (customTmp == null)
                return;

            if (string.Equals(ActiveManifest?.FontMode, "replace", StringComparison.OrdinalIgnoreCase))
            {
                __result = customTmp;
                return;
            }

            // Default "fallback" mode: keep game's native font styling and pull missing glyphs from custom .ttf/.otf
            var fallbacks = __result.fallbackFontAssetTable;
            if (fallbacks == null)
            {
                fallbacks = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
                __result.fallbackFontAssetTable = fallbacks;
            }

            bool alreadyAdded = false;
            for (int i = 0; i < fallbacks.Count; i++)
            {
                var existing = fallbacks[i];
                if (existing != null && existing.Pointer == customTmp.Pointer)
                {
                    alreadyAdded = true;
                    break;
                }
            }

            if (!alreadyAdded)
            {
                fallbacks.Add(customTmp);
                Plugin.Log.LogInfo($"[LanguagePack] Attached fallback TMP_FontAsset '{Path.GetFileName(_customFontPath)}' to '{__result.name}'.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Failed to apply custom font: {ex.Message}");
        }
    }

    private static TMP_FontAsset GetOrCreateCustomTmpFont()
    {
        if (_loadedTmpFont != null)
            return _loadedTmpFont;

        if (_fontLoadAttempted)
            return null;

        _fontLoadAttempted = true;

        try
        {
            _loadedUnityFont = new Font(_customFontPath);
            _loadedUnityFont.hideFlags = HideFlags.HideAndDontSave;

            _loadedTmpFont = TMP_FontAsset.CreateFontAsset(_loadedUnityFont);
            if (_loadedTmpFont != null)
            {
                _loadedTmpFont.name = $"PKCore_LangFont_{ActivePackFolder}";
                _loadedTmpFont.hideFlags = HideFlags.HideAndDontSave;
                Plugin.Log.LogInfo($"[LanguagePack] Created dynamic TMP_FontAsset from '{_customFontPath}'.");
            }
            else
            {
                Plugin.Log.LogWarning($"[LanguagePack] TMP_FontAsset.CreateFontAsset returned null for '{_customFontPath}'.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Error loading custom font '{_customFontPath}': {ex}");
        }

        return _loadedTmpFont;
    }

    private static void EnsureModderReadme(string languagesRoot)
    {
        try
        {
            string readmePath = Path.Combine(languagesRoot, "README.txt");
            if (File.Exists(readmePath))
                return;

            const string readme = """
PKCore Custom Language Packs (Modder Guide)
===========================================

1. Getting the Base Text Templates
----------------------------------
In BepInEx\config\faospark.pkcore.cfg under [zz - Diagnostics], set:
  DumpAllLanguageTexts = true

Launch the game once. PKCore will export pretty-printed UTF-8 JSONs for all
8 built-in languages into:
  PKCore\Languages\dump\s1\<lang>\text_gsd1.json
  PKCore\Languages\dump\s2\<lang>\text_gsd2.json
  PKCore\Languages\dump\shared\<lang>\text_add.json

DumpAllLanguageTexts automatically resets to false when done.

2. Creating a Custom Language Pack
----------------------------------
Create a folder named with a BCP-47 language code (e.g. pt-BR, id, th, pl, ru):

  PKCore\Languages\pt-BR\
    manifest.json        (optional)
    text_gsd1.json       (Suikoden I — copy from dump\s1\en\text_gsd1.json)
    text_gsd2.json       (Suikoden II — copy from dump\s2\en\text_gsd2.json)
    text_add.json        (Shared / Launcher / UI — copy from dump\shared\en\text_add.json)
    settings_ui.json     (optional — PKCore Settings UI key/value translations)
    font.ttf             (optional — custom TTF/OTF for scripts with missing glyphs)

All files are optional and support partial translations — any missing ID
automatically falls back to the game's selected launcher language.

Example manifest.json:
{
  "displayName": "Português (Brasil)",
  "code": "pt-BR",
  "author": "YourName",
  "version": "1.0",
  "fontFile": "font.ttf",
  "fontMode": "fallback"
}
- fontMode: "fallback" (default, keeps game font & fills missing glyphs from your TTF/OTF)
            "replace"  (replaces the game font entirely with your TTF/OTF)

3. Activating Your Pack
-----------------------
In BepInEx\config\faospark.pkcore.cfg under [02 User Interface], set:
  CustomLanguagePack = pt-BR

Leave blank ("") to use the game's built-in launcher language without overrides.
""";
            File.WriteAllText(readmePath, readme, Encoding.UTF8);
        }
        catch
        {
            // Non-fatal
        }
    }
}
