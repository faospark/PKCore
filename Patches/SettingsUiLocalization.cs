using System;
using System.Collections.Generic;
using System.IO;

namespace PKCore.Patches;

/// <summary>
/// Centralized localization helper for PKCore-injected Settings / Settings 2 UI rows.
/// Resolves strings in order:
/// 1. Optional user/translator overrides from PKCore/Config/SettingsUiOverrides.json (via LocalizedOverrideMap).
/// 2. Built-in translations for all 9 game languages (en, ja, fr, de, es, it, ko, zh-TW, zh-CN).
/// 3. English fallback.
/// </summary>
internal static class SettingsUiLocalization
{
    private static bool _loaded = false;
    private static readonly LocalizedOverrideMap _overrides = new();

    private static readonly Dictionary<string, Dictionary<string, string>> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Launcher"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Launcher",
            ["ja"] = "ランチャー",
            ["fr"] = "Lanceur",
            ["de"] = "Launcher",
            ["es"] = "Lanzador",
            ["it"] = "Launcher",
            ["ko"] = "런처",
            ["zh-TW"] = "啟動畫面",
            ["zh-CN"] = "启动画面",
        },
        ["Launcher.Default"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Default",
            ["ja"] = "デフォルト",
            ["fr"] = "Par défaut",
            ["de"] = "Standard",
            ["es"] = "Predeterminado",
            ["it"] = "Predefinito",
            ["ko"] = "기본값",
            ["zh-TW"] = "預設",
            ["zh-CN"] = "默认",
        },
        ["Launcher.PSP"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "PSP",
            ["ja"] = "PSP",
            ["fr"] = "PSP",
            ["de"] = "PSP",
            ["es"] = "PSP",
            ["it"] = "PSP",
            ["ko"] = "PSP",
            ["zh-TW"] = "PSP",
            ["zh-CN"] = "PSP",
        },
        ["ButtonPrompts"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Button Prompts",
            ["ja"] = "ボタン表示",
            ["fr"] = "Icônes de touches",
            ["de"] = "Tastensymbole",
            ["es"] = "Iconos de botones",
            ["it"] = "Icone dei tasti",
            ["ko"] = "버튼 표시",
            ["zh-TW"] = "按鍵圖示",
            ["zh-CN"] = "按键图标",
        },
        ["SavePointColor"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Save Point Color",
            ["ja"] = "セーブポイントの色",
            ["fr"] = "Couleur du point de sauvegarde",
            ["de"] = "Speicherpunkt-Farbe",
            ["es"] = "Color del punto de guardado",
            ["it"] = "Colore punto di salvataggio",
            ["ko"] = "세이브 포인트 색상",
            ["zh-TW"] = "存檔點顏色",
            ["zh-CN"] = "存档点颜色",
        },
        ["LiveMinimap"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Live Minimap",
            ["ja"] = "ライブミニマップ",
            ["fr"] = "Minicarte en direct",
            ["de"] = "Live-Minikarte",
            ["es"] = "Minimapa en vivo",
            ["it"] = "Minimappa live",
            ["ko"] = "실시간 미니맵",
            ["zh-TW"] = "即時小地圖",
            ["zh-CN"] = "实时小地图",
        },
        ["On"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "On",
            ["ja"] = "オン",
            ["fr"] = "Activé",
            ["de"] = "Ein",
            ["es"] = "Sí",
            ["it"] = "Sì",
            ["ko"] = "켜기",
            ["zh-TW"] = "開啟",
            ["zh-CN"] = "开启",
        },
        ["Off"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Off",
            ["ja"] = "オフ",
            ["fr"] = "Désactivé",
            ["de"] = "Aus",
            ["es"] = "No",
            ["it"] = "No",
            ["ko"] = "끄기",
            ["zh-TW"] = "關閉",
            ["zh-CN"] = "关闭",
        },
    };

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            string path = Path.Combine(BepInEx.Paths.GameRootPath, "PKCore", "Config", "SettingsUiOverrides.json");
            _overrides.LoadFromFile(path, "SettingsUiOverrides");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SettingsUiLocalization] Failed to load SettingsUiOverrides.json: {ex.Message}");
        }
    }

    public static string GetActiveLanguageCode()
    {
        try
        {
            return TextMasterData.CurrentLanguage switch
            {
                TextMasterData.Lang.Japanese => "ja",
                TextMasterData.Lang.French => "fr",
                TextMasterData.Lang.German => "de",
                TextMasterData.Lang.Spanish => "es",
                TextMasterData.Lang.Italian => "it",
                TextMasterData.Lang.ChineseZhHant => "zh-TW",
                TextMasterData.Lang.ChineseZhHans => "zh-CN",
                TextMasterData.Lang.English => "en",
                _ => LocalizedOverrideMap.NormalizeTag(LanguageSelectionPatch.ActiveLanguageCode)
            };
        }
        catch
        {
            return LocalizedOverrideMap.NormalizeTag(LanguageSelectionPatch.ActiveLanguageCode);
        }
    }

    public static string Get(string key, string fallback = null)
    {
        EnsureLoaded();

        if (_overrides.TryGetValue(key, out string custom) && !string.IsNullOrEmpty(custom))
            return custom;

        string lang = GetActiveLanguageCode();
        if (BuiltIn.TryGetValue(key, out var langDict))
        {
            if (!string.IsNullOrEmpty(lang) && langDict.TryGetValue(lang, out string localized))
                return localized;
            if (langDict.TryGetValue("en", out string en))
                return en;
        }

        return fallback ?? key;
    }
}
