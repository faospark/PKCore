using System;
using System.Collections.Generic;
using HarmonyLib;
using Share.UI.Panel;

namespace PKCore.Patches;

/// <summary>
/// Patch for TitlePanel and TextMasterData to detect active launcher language on startup and on manual change.
/// </summary>
public static class LanguageSelectionPatch
{
    /// <summary>
    /// Event fired when the active language is detected at startup or changed.
    /// Parameters: (languageCode, languageName)
    /// </summary>
    public static event Action<string, string> OnLanguageDetected;

    /// <summary>
    /// Event fired whenever the user manually selects a language button/index.
    /// </summary>
    public static event Action<int> OnLanguageSelected;

    /// <summary>
    /// Detected language code ("en", "zh-TW", "zh-CN", "ja", "fr", "de", "es", "it", "ko", or "unknown")
    /// </summary>
    public static string ActiveLanguageCode { get; private set; } = "unknown";

    /// <summary>
    /// Human-readable detected language name
    /// </summary>
    public static string ActiveLanguageName { get; private set; } = "Unknown";

    /// <summary>
    /// Most recently selected language button index (-1 if none selected yet)
    /// </summary>
    public static int LastSelectedLanguageIndex { get; private set; } = -1;

    private static bool _hasLoggedInitialLanguage = false;

    /// <summary>
    /// Known language tags recognized as delimiters or wrapper sections in override JSON files.
    /// </summary>
    public static readonly HashSet<string> RecognizedLanguageTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "zh-TW", "zh-Hant", "zh-CN", "zh-Hans", "zh",
        "en", "en-US", "en-GB", "english",
        "ja", "ja-JP", "japanese",
        "fr", "fr-FR", "french",
        "de", "de-DE", "german",
        "es", "es-ES", "spanish",
        "it", "it-IT", "italian",
        "ko", "ko-KR", "korean"
    };

    public static string NormalizeLanguageTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "default";
        string t = tag.Trim().Replace('_', '-');

        if (string.Equals(t, "english", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "en-US", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "en-GB", StringComparison.OrdinalIgnoreCase))
            return "en";
        if (string.Equals(t, "spanish", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "es-ES", StringComparison.OrdinalIgnoreCase))
            return "es";
        if (string.Equals(t, "french", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "fr-FR", StringComparison.OrdinalIgnoreCase))
            return "fr";
        if (string.Equals(t, "german", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "de-DE", StringComparison.OrdinalIgnoreCase))
            return "de";
        if (string.Equals(t, "italian", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "it-IT", StringComparison.OrdinalIgnoreCase))
            return "it";
        if (string.Equals(t, "japanese", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "ja-JP", StringComparison.OrdinalIgnoreCase))
            return "ja";
        if (string.Equals(t, "korean", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "ko-KR", StringComparison.OrdinalIgnoreCase))
            return "ko";
        if (string.Equals(t, "zh-Hant", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "traditional chinese", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "traditionalchinese", StringComparison.OrdinalIgnoreCase))
            return "zh-TW";
        if (string.Equals(t, "zh-Hans", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "simplified chinese", StringComparison.OrdinalIgnoreCase) || string.Equals(t, "simplifiedchinese", StringComparison.OrdinalIgnoreCase))
            return "zh-CN";

        return t;
    }

    public static bool IsRecognizedLanguageTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string norm = NormalizeLanguageTag(tag);
        return RecognizedLanguageTags.Contains(tag) || RecognizedLanguageTags.Contains(norm);
    }

    /// <summary>
    /// Reads the active language directly from TextMasterData.CurrentLanguage (native enum, zero string probing).
    /// </summary>
    public static void EnsureLanguageDetected()
    {
        SyncFromTextMasterData("TextMasterData.CurrentLanguage");
    }

    private static (string Code, string Name) MapLangEnum(TextMasterData.Lang lang) => lang switch
    {
        TextMasterData.Lang.Japanese => ("ja", "Japanese"),
        TextMasterData.Lang.English => ("en", "English"),
        TextMasterData.Lang.French => ("fr", "French"),
        TextMasterData.Lang.Italian => ("it", "Italian"),
        TextMasterData.Lang.German => ("de", "German"),
        TextMasterData.Lang.Spanish => ("es", "Spanish"),
        TextMasterData.Lang.ChineseZhHant => ("zh-TW", "Traditional Chinese"),
        TextMasterData.Lang.ChineseZhHans => ("zh-CN", "Simplified Chinese"),
        _ => ("unknown", "Unknown")
    };

    private static void SyncFromTextMasterData(string sourceLabel)
    {
        try
        {
            var lang = TextMasterData.CurrentLanguage;
            var (newCode, newName) = MapLangEnum(lang);
            if (newCode != "unknown" && (!string.Equals(ActiveLanguageCode, newCode, StringComparison.OrdinalIgnoreCase) || !_hasLoggedInitialLanguage))
            {
                ActiveLanguageCode = newCode;
                ActiveLanguageName = newName;
                _hasLoggedInitialLanguage = true;

                if (Plugin.Config?.DetailedLogs?.Value == true)
                    Plugin.Log.LogInfo($"[LanguageSelection] Active language synced via {sourceLabel}: {ActiveLanguageName} ({ActiveLanguageCode})");
                OnLanguageDetected?.Invoke(ActiveLanguageCode, ActiveLanguageName);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LanguageSelection] Could not read TextMasterData.CurrentLanguage: {ex.Message}");
        }
    }

    /// <summary>
    /// Hook TextMasterData.CurrentLanguage setter to immediately track language initialization and changes.
    /// </summary>
    [HarmonyPatch(typeof(TextMasterData), nameof(TextMasterData.CurrentLanguage), MethodType.Setter)]
    [HarmonyPostfix]
    public static void CurrentLanguage_Set_Postfix(TextMasterData.Lang value)
    {
        SyncFromTextMasterData($"TextMasterData.CurrentLanguage = {value}");
    }

    /// <summary>
    /// Sync on TitlePanel.SetLocalizeText as a safety net when launcher UI refreshes.
    /// </summary>
    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.SetLocalizeText))]
    [HarmonyPostfix]
    public static void SetLocalizeText_Postfix()
    {
        SyncFromTextMasterData("TitlePanel.SetLocalizeText");
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.SelectLanguageButton))]
    [HarmonyPostfix]
    public static void SelectLanguageButton_Postfix(int selectNo)
    {
        LastSelectedLanguageIndex = selectNo;
        if (Plugin.Config?.DetailedLogs?.Value == true)
            Plugin.Log.LogInfo($"[LanguageSelection] User selected language button index: {selectNo}");

        SyncFromTextMasterData($"TitlePanel.SelectLanguageButton({selectNo})");
        OnLanguageSelected?.Invoke(selectNo);
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.SelectLanguageName))]
    [HarmonyPostfix]
    public static void SelectLanguageName_Postfix(byte selectNo)
    {
        LastSelectedLanguageIndex = selectNo;
        if (Plugin.Config?.DetailedLogs?.Value == true)
            Plugin.Log.LogInfo($"[LanguageSelection] User confirmed language name byte: {selectNo}");

        SyncFromTextMasterData($"TitlePanel.SelectLanguageName({selectNo})");
        OnLanguageSelected?.Invoke(selectNo);
    }

    [HarmonyPatch(typeof(TitlePanel), nameof(TitlePanel.ShowScreen))]
    [HarmonyPostfix]
    public static void ShowScreen_Postfix(TitlePanel.ScreenType screenType)
    {
        if (screenType == TitlePanel.ScreenType.LangageSelect && Plugin.Config?.DetailedLogs?.Value == true)
        {
            Plugin.Log.LogInfo("[LanguageSelection] Language selection screen opened.");
        }
    }
}
