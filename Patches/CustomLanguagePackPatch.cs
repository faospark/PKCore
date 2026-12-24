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
        public string BaseLanguage { get; set; } = "en";
        public string Author { get; set; } = "";
        public string Version { get; set; } = "";
        public string FontFile { get; set; } = "";
        public string FontMode { get; set; } = "fallback"; // "fallback" or "replace"
    }

    public sealed class PackInfo
    {
        public string FolderName { get; set; } = "";
        public string DirectoryPath { get; set; } = "";
        public PackManifest Manifest { get; set; }
    }

    public static bool IsActive { get; private set; }
    internal static bool HasGsd2Override(uint id) => IsActive && _gsd2Overrides.ContainsKey(id);
    public static string ActivePackFolder { get; private set; } = "";
    public static PackManifest ActiveManifest { get; private set; }
    public static IReadOnlyList<PackInfo> AvailablePacks => _availablePacks;
    public static int AvailablePackOptionCount => _availablePacks.Count + 1;

    private static Harmony _harmony;
    private static bool _hooksPatched;
    private static bool _languageSubscribed;
    private static bool _autoMatchEnabled;
    private static string _languagesRoot;
    private static string _activePackDir;

    private static readonly List<PackInfo> _availablePacks = new();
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
            _harmony = harmony;
            _languagesRoot = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Languages");
            Directory.CreateDirectory(_languagesRoot);
            EnsureModderReadme(_languagesRoot);

            RefreshAvailablePacks();

            if (!_languageSubscribed)
            {
                LanguageSelectionPatch.OnLanguageDetected += OnGameLanguageDetected;
                _languageSubscribed = true;
            }

            string requestedPack = Plugin.Config?.CustomLanguagePack?.Value?.Trim() ?? "";
            if (string.Equals(requestedPack, "off", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(requestedPack, "none", StringComparison.OrdinalIgnoreCase))
            {
                _autoMatchEnabled = false;
                IsActive = false;
                if (_availablePacks.Count > 0)
                    Plugin.Log.LogInfo($"[LanguagePack] Discovered {_availablePacks.Count} pack(s) in PKCore/Languages/ (disabled via config).");
                return;
            }

            if (string.IsNullOrEmpty(requestedPack) ||
                string.Equals(requestedPack, "auto", StringComparison.OrdinalIgnoreCase))
            {
                _autoMatchEnabled = true;
                IsActive = false;
                if (_availablePacks.Count > 0)
                {
                    Plugin.Log.LogInfo($"[LanguagePack] Discovered {_availablePacks.Count} pack(s) in PKCore/Languages/ (auto-override by built-in language enabled).");
                    if (!string.IsNullOrEmpty(LanguageSelectionPatch.ActiveLanguageCode) &&
                        !string.Equals(LanguageSelectionPatch.ActiveLanguageCode, "unknown", StringComparison.OrdinalIgnoreCase))
                    {
                        ApplyAutoMatchForLanguage(LanguageSelectionPatch.ActiveLanguageCode);
                    }
                }
                return;
            }

            _autoMatchEnabled = false;
            SetActivePack(requestedPack, saveConfig: false);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LanguagePack] Initialization failed: {ex}");
            IsActive = false;
        }
    }

    public static void RefreshAvailablePacks()
    {
        _availablePacks.Clear();
        if (string.IsNullOrEmpty(_languagesRoot) || !Directory.Exists(_languagesRoot))
            return;

        try
        {
            foreach (string dir in Directory.GetDirectories(_languagesRoot))
            {
                string folderName = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(folderName) ||
                    folderName.Equals("dump", StringComparison.OrdinalIgnoreCase))
                    continue;

                var manifest = LoadManifest(dir, folderName);
                bool hasContent =
                    File.Exists(Path.Combine(dir, "text_gsd1.json")) ||
                    File.Exists(Path.Combine(dir, "text_gsd2.json")) ||
                    File.Exists(Path.Combine(dir, "text_add.json")) ||
                    File.Exists(Path.Combine(dir, "settings_ui.json")) ||
                    !string.IsNullOrEmpty(ResolveFontPath(dir, manifest));

                if (!hasContent)
                    continue;

                _availablePacks.Add(new PackInfo
                {
                    FolderName = folderName,
                    DirectoryPath = dir,
                    Manifest = manifest
                });
            }

            _availablePacks.Sort((a, b) =>
                string.Compare(a.Manifest?.DisplayName ?? a.FolderName, b.Manifest?.DisplayName ?? b.FolderName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LanguagePack] Error scanning packs folder: {ex.Message}");
        }
    }

    public static int GetCurrentPackIndex()
    {
        if (!IsActive || string.IsNullOrEmpty(ActivePackFolder))
            return 0;

        for (int i = 0; i < _availablePacks.Count; i++)
        {
            if (string.Equals(_availablePacks[i].FolderName, ActivePackFolder, StringComparison.OrdinalIgnoreCase))
                return i + 1;
        }

        return 0;
    }

    public static string GetPackDisplayName(int optionIndex)
    {
        if (optionIndex <= 0 || optionIndex > _availablePacks.Count)
            return SettingsUiLocalization.Get("Off", "Off");

        var pack = _availablePacks[optionIndex - 1];
        return !string.IsNullOrWhiteSpace(pack.Manifest?.DisplayName)
            ? pack.Manifest.DisplayName
            : pack.FolderName;
    }

    public static void SetActivePackByIndex(int optionIndex)
    {
        if (optionIndex <= 0 || optionIndex > _availablePacks.Count)
        {
            SetActivePack("", saveConfig: true);
            return;
        }

        SetActivePack(_availablePacks[optionIndex - 1].FolderName, saveConfig: true);
    }

    private static void OnGameLanguageDetected(string languageCode, string languageName)
    {
        if (!_autoMatchEnabled)
            return;

        ApplyAutoMatchForLanguage(languageCode);
    }

    private static void ApplyAutoMatchForLanguage(string languageCode)
    {
        if (_availablePacks.Count == 0 || string.IsNullOrWhiteSpace(languageCode))
            return;

        string targetLang = LanguageSelectionPatch.NormalizeLanguageTag(languageCode);
        if (string.Equals(targetLang, "unknown", StringComparison.OrdinalIgnoreCase))
            return;

        PackInfo matched = null;
        for (int i = 0; i < _availablePacks.Count; i++)
        {
            if (MatchesBuiltInLanguage(_availablePacks[i], targetLang))
            {
                matched = _availablePacks[i];
                break;
            }
        }

        if (matched != null)
        {
            if (IsActive && string.Equals(ActivePackFolder, matched.FolderName, StringComparison.OrdinalIgnoreCase))
                return;

            Plugin.Log.LogInfo($"[LanguagePack] Auto-matched '{matched.FolderName}' for built-in language '{targetLang}'.");
            SetActivePack(matched.FolderName, saveConfig: false, keepAutoMatch: true);
        }
        else if (IsActive)
        {
            SetActivePack("", saveConfig: false, keepAutoMatch: true);
        }
    }

    private static bool MatchesBuiltInLanguage(PackInfo pack, string targetLang)
    {
        if (pack == null || string.IsNullOrWhiteSpace(targetLang))
            return false;

        if (TagPrefixMatches(pack.FolderName, targetLang))
            return true;

        if (!string.IsNullOrWhiteSpace(pack.Manifest?.Code) && TagPrefixMatches(pack.Manifest.Code, targetLang))
            return true;

        return false;
    }

    private static bool TagPrefixMatches(string rawTag, string targetLang)
    {
        if (string.IsNullOrWhiteSpace(rawTag))
            return false;

        string cleaned = rawTag.Trim().Replace('_', '-');
        string direct = LanguageSelectionPatch.NormalizeLanguageTag(cleaned);
        if (string.Equals(direct, targetLang, StringComparison.OrdinalIgnoreCase))
            return true;

        // Check multi-segment Chinese tags first (e.g., zh-TW-custom, zh-Hant-reworded, zh-CN-fan)
        string lower = cleaned.ToLowerInvariant();
        if (lower.StartsWith("zh-tw-") || lower.StartsWith("zh-hant-"))
            return string.Equals(targetLang, "zh-TW", StringComparison.OrdinalIgnoreCase);
        if (lower.StartsWith("zh-cn-") || lower.StartsWith("zh-hans-"))
            return string.Equals(targetLang, "zh-CN", StringComparison.OrdinalIgnoreCase);

        int dashIdx = cleaned.IndexOf('-');
        if (dashIdx > 0)
        {
            string prefix = LanguageSelectionPatch.NormalizeLanguageTag(cleaned.Substring(0, dashIdx));
            if (string.Equals(prefix, targetLang, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    public static void SetActivePack(string folderName, bool saveConfig = true, bool keepAutoMatch = false)
    {
        if (!keepAutoMatch)
            _autoMatchEnabled = false;

        string normalized = folderName?.Trim() ?? "";
        if (string.IsNullOrEmpty(normalized) ||
            string.Equals(normalized, "off", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "none", StringComparison.OrdinalIgnoreCase))
        {
            _gsd1Overrides.Clear();
            _gsd2Overrides.Clear();
            _addOverrides.Clear();
            _settingsUiOverrides.Clear();
            _patchedTextSets.Clear();
            _customFontPath = null;
            _loadedTmpFont = null;
            _loadedUnityFont = null;
            _fontLoadAttempted = false;
            _activePackDir = null;
            ActivePackFolder = "";
            ActiveManifest = null;
            IsActive = false;

            if (saveConfig && Plugin.Config?.CustomLanguagePack != null)
            {
                Plugin.Config.CustomLanguagePack.Value = "off";
                try { Plugin.Config.CustomLanguagePack.ConfigFile.Save(); }
                catch (Exception ex) { Plugin.Log.LogWarning($"[LanguagePack] Failed to save config: {ex.Message}"); }
            }

            Plugin.Log.LogInfo("[LanguagePack] Deactivated (using built-in game language).");
            return;
        }

        if (string.IsNullOrEmpty(_languagesRoot))
            return;

        string packDir = Path.Combine(_languagesRoot, normalized);
        if (!Directory.Exists(packDir))
        {
            Plugin.Log.LogWarning($"[LanguagePack] Configured pack '{normalized}' not found at: {packDir}");
            IsActive = false;
            return;
        }

        _loadedTmpFont = null;
        _loadedUnityFont = null;
        LoadPack(normalized, packDir);

        if (IsActive)
        {
            if (!_hooksPatched && _harmony != null)
            {
                _harmony.PatchAll(typeof(CustomLanguagePackPatch));
                _hooksPatched = true;
            }

            if (saveConfig && Plugin.Config?.CustomLanguagePack != null)
            {
                Plugin.Config.CustomLanguagePack.Value = normalized;
                try { Plugin.Config.CustomLanguagePack.ConfigFile.Save(); }
                catch (Exception ex) { Plugin.Log.LogWarning($"[LanguagePack] Failed to save config: {ex.Message}"); }
            }

            Plugin.Log.LogInfo(
                $"[LanguagePack] Active: '{ActiveManifest.DisplayName}' ({ActiveManifest.Code}, base={ActiveManifest.BaseLanguage}) | " +
                $"S1={_gsd1Overrides.Count:N0}, S2={_gsd2Overrides.Count:N0}, Shared={_addOverrides.Count:N0}, " +
                $"SettingsUI={_settingsUiOverrides.Count:N0}" +
                (!string.IsNullOrEmpty(_customFontPath) ? $", Font={Path.GetFileName(_customFontPath)} ({ActiveManifest.FontMode})" : ""));
        }
    }

    public static TextMasterData.Lang ParseBaseLanguageEnum(string code)
    {
        string norm = LanguageSelectionPatch.NormalizeLanguageTag(code);
        return norm.ToLowerInvariant() switch
        {
            "ja" => TextMasterData.Lang.Japanese,
            "en" => TextMasterData.Lang.English,
            "fr" => TextMasterData.Lang.French,
            "it" => TextMasterData.Lang.Italian,
            "de" => TextMasterData.Lang.German,
            "es" => TextMasterData.Lang.Spanish,
            "zh-tw" => TextMasterData.Lang.ChineseZhHant,
            "zh-cn" => TextMasterData.Lang.ChineseZhHans,
            _ => TextMasterData.Lang.English
        };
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
            BaseLanguage = "en",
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
            if (TryGetStringProp(root, "baseLanguage", out string baseLang) && !string.IsNullOrWhiteSpace(baseLang))
                manifest.BaseLanguage = LanguageSelectionPatch.NormalizeLanguageTag(baseLang.Trim());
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

    private static string GetCurrentLanguageCode()
    {
        try
        {
            return TextMasterData.CurrentLanguage switch
            {
                TextMasterData.Lang.Japanese => "ja",
                TextMasterData.Lang.English => "en",
                TextMasterData.Lang.French => "fr",
                TextMasterData.Lang.Italian => "it",
                TextMasterData.Lang.German => "de",
                TextMasterData.Lang.Spanish => "es",
                TextMasterData.Lang.ChineseZhHant => "zh-TW",
                TextMasterData.Lang.ChineseZhHans => "zh-CN",
                _ => "unknown"
            };
        }
        catch
        {
            return "unknown";
        }
    }

    private static bool ShouldApplyForCurrentLanguage()
    {
        if (!IsActive)
            return false;

        string targetBase = string.IsNullOrWhiteSpace(ActiveManifest?.BaseLanguage)
            ? "en"
            : ActiveManifest.BaseLanguage;

        return string.Equals(GetCurrentLanguageCode(), targetBase, StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryGetSettingsUiText(string key, out string text)
    {
        if (ShouldApplyForCurrentLanguage() && !string.IsNullOrEmpty(key) && _settingsUiOverrides.TryGetValue(key, out text))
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
        if (!ShouldApplyForCurrentLanguage() || string.IsNullOrEmpty(id))
            return;

        EnsureTextSetPatched(id, gsdHint: 0);
    }

    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.GetSystemTextEx))]
    [HarmonyPriority(Priority.First)]
    [HarmonyPrefix]
    private static void GetSystemTextEx_Prefix(string id, int gsd)
    {
        if (!ShouldApplyForCurrentLanguage() || string.IsNullOrEmpty(id))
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
        if (!ShouldApplyForCurrentLanguage() || string.IsNullOrEmpty(_customFontPath) || __result == null)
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
