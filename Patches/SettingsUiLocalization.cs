using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
        ["Launcher.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Switches between the default launcher and the PSP-inspired launcher.",
            ["ja"] = "デフォルトのランチャーとPSP風ランチャーを切り替えます。",
            ["fr"] = "Permet de basculer entre le lanceur par défaut et le lanceur de style PSP.",
            ["de"] = "Wechselt zwischen dem Standard-Launcher und dem PSP-inspirierten Launcher.",
            ["es"] = "Cambia entre el lanzador predeterminado y el lanzador estilo PSP.",
            ["it"] = "Alterna tra il launcher predefinito e il launcher in stile PSP.",
            ["ko"] = "기본 런처와 PSP 스타일 런처 간에 전환합니다.",
            ["zh-TW"] = "在預設啟動畫面與 PSP 風格啟動畫面之間切換。",
            ["zh-CN"] = "在默认启动画面与 PSP 风格启动画面之间切换。",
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
        ["ButtonPrompts.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Changes the controller button prompt icons shown in-game.",
            ["ja"] = "ゲーム内に表示されるコントローラーのボタンアイコンを変更します。",
            ["fr"] = "Modifie les icônes de touches de la manette affichées en jeu.",
            ["de"] = "Ändert die im Spiel angezeigten Controller-Tastensymbole.",
            ["es"] = "Cambia los iconos de botones del mando mostrados en el juego.",
            ["it"] = "Cambia le icone dei tasti del controller mostrate nel gioco.",
            ["ko"] = "게임 내에 표시되는 컨트롤러 버튼 아이콘을 변경합니다.",
            ["zh-TW"] = "變更遊戲中顯示的控制器按鍵圖示。",
            ["zh-CN"] = "更改游戏中显示的控制器按键图标。",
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
        ["SavePointColor.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Changes the color of save point crystals in the game.",
            ["ja"] = "ゲーム内のセーブポイントの色を変更します。",
            ["fr"] = "Modifie la couleur des cristaux de point de sauvegarde dans le jeu.",
            ["de"] = "Ändert die Farbe der Speicherpunkt-Kristalle im Spiel.",
            ["es"] = "Cambia el color de los cristales de punto de guardado en el juego.",
            ["it"] = "Cambia il colore dei cristalli dei punti di salvataggio nel gioco.",
            ["ko"] = "게임 내 세이브 포인트 크리스탈의 색상을 변경합니다.",
            ["zh-TW"] = "變更遊戲中存檔點水晶的顏色。",
            ["zh-CN"] = "更改游戏中存档点水晶的颜色。",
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
        ["LiveMinimap.Description"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = "Toggles the live minimap overlay on or off.",
            ["ja"] = "ライブミニマップの表示を切り替えます。",
            ["fr"] = "Active ou désactive l'affichage de la minicarte en direct.",
            ["de"] = "Schaltet die Live-Minikarte ein oder aus.",
            ["es"] = "Activa o desactiva la superposición del minimapa en vivo.",
            ["it"] = "Attiva o disattiva la minimappa live.",
            ["ko"] = "실시간 미니맵 오버레이 표시를 켜거나 끕니다.",
            ["zh-TW"] = "開啟或關閉即時小地圖顯示。",
            ["zh-CN"] = "开启或关闭实时小地图显示。",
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

    private static UITips _cachedTips;

    public static void SetCustomTooltipText(Il2CppSystem.Action<UITips.TIPS_TYPE> tipsCallback, string text)
    {
        try
        {
            UITips tips = null;

            if (tipsCallback != null && tipsCallback.Target != null)
            {
                tips = tipsCallback.Target.TryCast<UITips>();
            }

            if (tips == null && _cachedTips != null && _cachedTips.gameObject != null && _cachedTips.gameObject.activeInHierarchy)
            {
                tips = _cachedTips;
            }

            if (tips == null)
            {
                var allTips = UnityEngine.Object.FindObjectsOfType<UITips>();
                if (allTips != null)
                {
                    for (int i = 0; i < allTips.Length; i++)
                    {
                        var candidate = allTips[i];
                        if (candidate == null || candidate.gameObject == null)
                            continue;

                        if (candidate.gameObject.activeInHierarchy)
                        {
                            tips = candidate;
                            if (candidate.IsTipsOpented)
                                break;
                        }
                        else if (tips == null)
                        {
                            tips = candidate;
                        }
                    }
                }
            }

            if (tips != null)
            {
                _cachedTips = tips;
                tips.SetTipsText(text ?? string.Empty);
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[SettingsUiLocalization] Failed to update tooltip text: {ex.Message}");
        }
    }
}
