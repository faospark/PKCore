using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Share.UI.Window;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Injects PKCore Arrow selector rows ("Button Prompts" and "Save Point Color") into the in-game
/// Settings menu (<see cref="UIConfigWindow"/>) right below Controls so players can cycle through
/// them live without editing config files.
/// </summary>
[HarmonyPatch]
public class InGameSettingsUiPatch
{
    private const int ControllerTypeIndex = (int)UIConfigWindow.ConfigItemType.ControllerType; // 7
    private const int ResolutionIndex = (int)UIConfigWindow.ConfigItemType.Resolution;         // 10
    private const int MaxVanillaItemIndex = (int)UIConfigWindow.ConfigItemType.MAX;            // 14 (Default button)
    private static readonly Color HeaderTextColor = new(1f, 0.86f, 0.42f, 1f);

    private sealed class CustomRowDefinition
    {
        public string ObjectName;
        public string TitleKey;
        public string TitleFallback;
        public string DescriptionKey;
        public string DescriptionFallback;
        public int AnchorAfterItemType = ControllerTypeIndex;
        public bool IsHeader;
        public Func<bool> IsVisible;
        public Func<int> GetCurrentIndex;
        public Func<int> GetOptionCount;
        public Func<int, string> GetDisplayName;
        public Action<int> ApplyByIndex;
    }

    private sealed class CustomRowInstance
    {
        public CustomRowDefinition Definition;
        public GameObject RowObject;
        public UIConfigWindow.ConfigWindowItem Item;
    }

    private sealed class WindowCustomRowsState
    {
        public readonly List<CustomRowInstance> Rows = new();
        public int SelectedRowIndex = -1;
    }

    private static readonly CustomRowDefinition[] RowDefinitions =
    {
        // --- Controls (anchored right after vanilla Controls) ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ButtonPromptsItem",
            TitleKey = "ButtonPrompts",
            TitleFallback = "Button Prompts",
            DescriptionKey = "ButtonPrompts.Description",
            DescriptionFallback = "Changes the controller button prompt icons shown in-game.",
            IsVisible = () => !Plugin.HasExternalButtonPrompts,
            GetCurrentIndex = GlobalControllerPromptPatch.GetCurrentPresetIndex,
            GetOptionCount = () => GlobalControllerPromptPatch.PresetCount,
            GetDisplayName = GlobalControllerPromptPatch.GetPresetDisplayName,
            ApplyByIndex = GlobalControllerPromptPatch.ApplyPresetByIndex
        },

        // --- Visuals ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_Visuals",
            TitleKey = "Header.Visuals",
            TitleFallback = "Visuals",
            IsHeader = true
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_SpriteModeItem",
            TitleKey = "SpriteMode",
            TitleFallback = "PK Sprite",
            DescriptionKey = "SpriteMode.Description",
            DescriptionFallback = "Turns Project Kyaro HD sprites (filtering + SMAA) On or Off. Automatically turns Off when a Sprite Upscaler is selected.",
            GetCurrentIndex = () => Plugin.Config.IsSmoothSprites ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 0
                ? SettingsUiLocalization.Get("SpriteMode.Smooth", "On")
                : SettingsUiLocalization.Get("SpriteMode.Pixel", "Off"),
            ApplyByIndex = idx =>
            {
                SpriteRenderMode mode = idx == 0 ? SpriteRenderMode.Smooth : SpriteRenderMode.Pixel;
                CustomTexturePatch.ApplySpriteModeLive(mode);
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_SpriteUpscalerItem",
            TitleKey = "SpriteUpscaler",
            TitleFallback = "Sprite Upscaler",
            DescriptionKey = "SpriteUpscaler.Description",
            DescriptionFallback = "Applies a runtime 4x C# upscaler to sprite atlases. Automatically disables PK Sprite when active.",
            GetCurrentIndex = () => (int)(Plugin.Config.SpriteUpscaler?.Value ?? SpriteUpscalerMode.Off),
            GetOptionCount = () => 9,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("SpriteUpscaler.Scale2x", "Scale2x"),
                2 => SettingsUiLocalization.Get("SpriteUpscaler.MMPX", "MMPX"),
                3 => SettingsUiLocalization.Get("SpriteUpscaler.Eagle2x", "Eagle2x"),
                4 => SettingsUiLocalization.Get("SpriteUpscaler.SuperEagle", "SuperEagle"),
                5 => SettingsUiLocalization.Get("SpriteUpscaler.HQ2x", "HQ2x"),
                6 => SettingsUiLocalization.Get("SpriteUpscaler.xBR", "xBR"),
                7 => SettingsUiLocalization.Get("SpriteUpscaler.xBRZ", "xBRZ"),
                8 => SettingsUiLocalization.Get("SpriteUpscaler.SuperXBR", "Super-xBR"),
                _ => SettingsUiLocalization.Get("SpriteUpscaler.Off", "Off"),
            },
            ApplyByIndex = idx =>
            {
                var mode = idx >= 0 && idx <= 8 ? (SpriteUpscalerMode)idx : SpriteUpscalerMode.Off;
                SpriteAtlasUpscaler.ApplyUpscalerModeLive(mode);
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_SavePointColorItem",
            TitleKey = "SavePointColor",
            TitleFallback = "Save Point Color",
            DescriptionKey = "SavePointColor.Description",
            DescriptionFallback = "Changes the color of save point crystals in the game.",
            GetCurrentIndex = CustomTexturePatch.GetCurrentSavePointColorIndex,
            GetOptionCount = () => CustomTexturePatch.SavePointColorOptionCount,
            GetDisplayName = CustomTexturePatch.GetSavePointColorDisplayName,
            ApplyByIndex = CustomTexturePatch.ApplySavePointColorByIndex
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_SavePointGlowItem",
            TitleKey = "SavePointGlow",
            TitleFallback = "Save Point Glow",
            DescriptionKey = "SavePointGlow.Description",
            DescriptionFallback = "Sets the save point crystal glow: Enhanced (color-matched pulsing halo), Vanilla (original glow), or Off.",
            GetCurrentIndex = () => (int)Plugin.Config.SavePointGlow.Value,
            GetOptionCount = () => 3,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("SavePointGlow.Vanilla", "Vanilla"),
                2 => SettingsUiLocalization.Get("SavePointGlow.Enhanced", "Enhanced"),
                _ => SettingsUiLocalization.Get("Off", "Off")
            },
            ApplyByIndex = idx =>
            {
                var mode = idx switch
                {
                    1 => SavePointGlowMode.Vanilla,
                    2 => SavePointGlowMode.Enhanced,
                    _ => SavePointGlowMode.Off
                };
                Plugin.Config.SavePointGlow.Value = mode;
                try
                {
                    Plugin.Config.SavePointGlow.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[SavePointGlow] Failed to save config: {ex.Message}");
                }
                SavePointSpriteMonitor.ApplyGlowLive();
                Plugin.Log.LogInfo($"[SavePointGlow] Switched to: {mode}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_CRTFilterItem",
            TitleKey = "CRTFilter",
            TitleFallback = "CRT Filter",
            DescriptionKey = "CRTFilter.Description",
            DescriptionFallback = "Procedural CRT overlay filter (scanlines, subtle RGB aperture grille, and corner vignette).",
            GetCurrentIndex = () => (int)Plugin.Config.CRTFilter.Value,
            GetOptionCount = () => 4,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("CRTFilter.Subtle", "Subtle"),
                2 => SettingsUiLocalization.Get("CRTFilter.Classic", "Classic"),
                3 => SettingsUiLocalization.Get("CRTFilter.Heavy", "Heavy"),
                _ => SettingsUiLocalization.Get("Off", "Off")
            },
            ApplyByIndex = idx =>
            {
                var mode = idx switch
                {
                    1 => CRTFilterMode.Subtle,
                    2 => CRTFilterMode.Classic,
                    3 => CRTFilterMode.Heavy,
                    _ => CRTFilterMode.Off
                };
                Plugin.Config.CRTFilter.Value = mode;
                try
                {
                    Plugin.Config.CRTFilter.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[CRTFilter] Failed to save config: {ex.Message}");
                }
                CRTEffectPatch.RefreshLive();
                Plugin.Log.LogInfo($"[CRTFilter] Switched to: {mode}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ProjectKyaroColorsItem",
            TitleKey = "ProjectKyaroColors",
            TitleFallback = "Project Kyaro Colors",
            DescriptionKey = "ProjectKyaroColors.Description",
            DescriptionFallback = "Applies the Project Kyaro Colors profile (S-curve contrast + subtle desaturation) without overriding area LUTs.",
            GetCurrentIndex = () => Plugin.Config.ProjectKyaroColors.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ProjectKyaroColors.Value = enabled;
                try
                {
                    Plugin.Config.ProjectKyaroColors.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ProjectKyaroColors] Failed to save config: {ex.Message}");
                }
                ProjectKyaroColorsPatch.RefreshLive();
                Plugin.Log.LogInfo($"[ProjectKyaroColors] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_VideoFrameInterpolationItem",
            TitleKey = "VideoFrameInterpolation",
            TitleFallback = "Video Interpolation (60 FPS)",
            DescriptionKey = "VideoFrameInterpolation.Description",
            DescriptionFallback = "Smooths video playback toward 60 FPS using real-time frame blending.",
            GetCurrentIndex = () => Plugin.Config.VideoFrameInterpolation.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.VideoFrameInterpolation.Value = enabled;
                try
                {
                    Plugin.Config.VideoFrameInterpolation.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[VideoInterpolation] Failed to save config: {ex.Message}");
                }
                VideoFrameInterpolationPatch.RefreshLive();
                Plugin.Log.LogInfo($"[VideoInterpolation] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- UI & Menus ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_UiMenus",
            TitleKey = "Header.UiMenus",
            TitleFallback = "UI & Menus",
            IsHeader = true
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_LauncherStyleItem",
            TitleKey = "Launcher",
            TitleFallback = "Launcher",
            DescriptionKey = "Launcher.Description",
            DescriptionFallback = "Switches between the Default launcher, Beta (unused assets) launcher, and PSP-inspired launcher.",
            GetCurrentIndex = () =>
            {
                if (Plugin.Config?.PSPLauncher?.Value == true)
                    return 2;
                if (Plugin.Config?.BetaLauncher?.Value == true)
                    return 1;
                return 0;
            },
            GetOptionCount = () => 3,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("Launcher.Beta", "Beta"),
                2 => SettingsUiLocalization.Get("Launcher.PSP", "PSP"),
                _ => SettingsUiLocalization.Get("Launcher.Default", "Default")
            },
            ApplyByIndex = idx =>
            {
                bool useBeta = (idx == 1);
                bool usePsp = (idx == 2);

                if (usePsp)
                {
                    BetaLauncherPatch.SetBetaLauncherEnabled(false);
                    PSPLauncherPatch.SetPSPLauncherEnabled(true);
                }
                else
                {
                    PSPLauncherPatch.SetPSPLauncherEnabled(false);
                    BetaLauncherPatch.SetBetaLauncherEnabled(useBeta);
                }

                string label = idx == 2 ? "PSP" : (idx == 1 ? "Beta" : "Default");
                Plugin.Log.LogInfo($"[Launcher] Switched live to: {label} (PSPLauncher={usePsp}, BetaLauncher={useBeta})");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_LanguagePackItem",
            TitleKey = "LanguagePack",
            TitleFallback = "Language Pack",
            DescriptionKey = "LanguagePack.Description",
            DescriptionFallback = "Selects a custom community language pack from PKCore/Languages/. Takes effect when switching languages or restarting.",
            IsVisible = () => CustomLanguagePackPatch.AvailablePacks.Count > 0,
            GetCurrentIndex = CustomLanguagePackPatch.GetCurrentPackIndex,
            GetOptionCount = () => CustomLanguagePackPatch.AvailablePackOptionCount,
            GetDisplayName = CustomLanguagePackPatch.GetPackDisplayName,
            ApplyByIndex = idx =>
            {
                CustomLanguagePackPatch.SetActivePackByIndex(idx);
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ClassicWindowSetItem",
            TitleKey = "ClassicWindowSet",
            TitleFallback = "Classic Window Set",
            DescriptionKey = "ClassicWindowSet.Description",
            DescriptionFallback = "Replaces the modern default window with the classic one.",
            GetCurrentIndex = () => Plugin.Config.ClassicDefaultWindow.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ClassicDefaultWindow.Value = enabled;
                ClassicDefaultWindowPatch.RefreshLiveWindows();
                try
                {
                    Plugin.Config.ClassicDefaultWindow.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ClassicWindowSet] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ClassicWindowSet] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_EnhancedSaveWindowItem",
            TitleKey = "EnhancedSaveWindow",
            TitleFallback = "Enhanced Save Window",
            DescriptionKey = "EnhancedSaveWindow.Description",
            DescriptionFallback = "Enables the enhanced Save/Load screen with classic styling, party portraits, and area screenshots.",
            GetCurrentIndex = () => Plugin.Config.EnhancedSaveWindow.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnhancedSaveWindow.Value = enabled;
                try
                {
                    Plugin.Config.EnhancedSaveWindow.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[EnhancedSaveWindow] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[EnhancedSaveWindow] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_MinimalUIItem",
            TitleKey = "MinimalUI",
            TitleFallback = "Minimal UI",
            DescriptionKey = "MinimalUI.Description",
            DescriptionFallback = "Enables minimal UI texture variants. Takes effect when reopening menus or changing areas.",
            GetCurrentIndex = () => Plugin.Config.MinimalUI.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx => CustomTexturePatch.ApplyMinimalUiLive(idx == 1)
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ScreenshotHotkeyItem",
            TitleKey = "ScreenshotHotkey",
            TitleFallback = "Screenshot Hotkey",
            DescriptionKey = "ScreenshotHotkey.Description",
            DescriptionFallback = "Allows taking native PNG screenshots with Numpad Minus (-), saved to Screenshots/.",
            GetCurrentIndex = () => Plugin.Config.EnableScreenshotHotkey.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableScreenshotHotkey.Value = enabled;
                try
                {
                    Plugin.Config.EnableScreenshotHotkey.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ScreenshotHotkey] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ScreenshotHotkey] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ScaledDownMenuItem",
            TitleKey = "ScaledDownMenu",
            TitleFallback = "Scaled-Down Menu",
            DescriptionKey = "ScaledDownMenu.Description",
            DescriptionFallback = "Scales down in-game menus to a more compact layout. Takes effect when reopening menus.",
            GetCurrentIndex = () =>
                Plugin.Config.ScaledDownMenu.Value?.Equals("true", StringComparison.OrdinalIgnoreCase) == true ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ScaledDownMenu.Value = enabled ? "true" : "false";
                try
                {
                    Plugin.Config.ScaledDownMenu.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ScaledDownMenu] Failed to save config: {ex.Message}");
                }
                MenuScalePatch.ApplyLive();
                Plugin.Log.LogInfo($"[ScaledDownMenu] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_DialogBoxSizeItem",
            TitleKey = "DialogBoxSize",
            TitleFallback = "Dialog Box Size",
            DescriptionKey = "DialogBoxSize.Description",
            DescriptionFallback = "Switches between Normal (100%) and Compact (80%) dialog box size.",
            GetCurrentIndex = () => Plugin.Config.ScaleDownDialogBox.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("DialogBoxSize.Compact", "Compact")
                : SettingsUiLocalization.Get("DialogBoxSize.Normal", "Normal"),
            ApplyByIndex = idx =>
            {
                bool compact = idx == 1;
                Plugin.Config.ScaleDownDialogBox.Value = compact;
                try
                {
                    Plugin.Config.ScaleDownDialogBox.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[DialogBoxSize] Failed to save config: {ex.Message}");
                }
                DialogBoxScalePatch.ApplyLive();
                Plugin.Log.LogInfo($"[DialogBoxSize] Switched to: {(compact ? "Compact" : "Normal")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_StatsUniteBoxItem",
            TitleKey = "StatsUniteBox",
            TitleFallback = "Stats Unite Box",
            DescriptionKey = "StatsUniteBox.Description",
            DescriptionFallback = "Shows or hides the Unite attacks info box on the Stats menu.",
            GetCurrentIndex = () => Plugin.Config.ShowStatsMenuUniteInfo.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowStatsMenuUniteInfo.Value = enabled;
                try
                {
                    Plugin.Config.ShowStatsMenuUniteInfo.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[StatsUniteBox] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[StatsUniteBox] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_RuneAffinitiesBoxItem",
            TitleKey = "RuneAffinitiesBox",
            TitleFallback = "Rune Affinities Box",
            DescriptionKey = "RuneAffinitiesBox.Description",
            DescriptionFallback = "Shows or hides the Elemental Rune Affinities panel on the Suikoden II Runes menu.",
            GetCurrentIndex = () => Plugin.Config.ShowRuneAffinitiesInMenu.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowRuneAffinitiesInMenu.Value = enabled;
                try
                {
                    Plugin.Config.ShowRuneAffinitiesInMenu.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[RuneAffinitiesBox] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[RuneAffinitiesBox] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- World Map ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_WorldMap",
            TitleKey = "Header.WorldMap",
            TitleFallback = "World Map",
            IsHeader = true
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ColorGradingLutItem",
            TitleKey = "ColorGradingLut",
            TitleFallback = "World Map LUT",
            DescriptionKey = "ColorGradingLut.Description",
            DescriptionFallback = "Toggles color grading (LUT), which mainly affects world map grass and structures in both games.",
            GetCurrentIndex = () => Plugin.Config.DisableLUT.Value ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool lutEnabled = idx == 1;
                Plugin.Config.DisableLUT.Value = !lutEnabled;
                try
                {
                    Plugin.Config.DisableLUT.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ColorGradingLut] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ColorGradingLut] Switched to: {(lutEnabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_WorldMapCloudsItem",
            TitleKey = "WorldMapClouds",
            TitleFallback = "World Map Clouds",
            DescriptionKey = "WorldMapClouds.Description",
            DescriptionFallback = "Toggles cloud effects on the world map on or off.",
            GetCurrentIndex = () => Plugin.Config.DisableWorldMapClouds.Value ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool cloudsEnabled = idx == 1;
                Plugin.Config.DisableWorldMapClouds.Value = !cloudsEnabled;
                try
                {
                    Plugin.Config.DisableWorldMapClouds.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[WorldMapClouds] Failed to save config: {ex.Message}");
                }
                WorldMapEffectsPatch.ApplyLive();
                Plugin.Log.LogInfo($"[WorldMapClouds] Switched to: {(cloudsEnabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_WorldMapSunraysItem",
            TitleKey = "WorldMapSunrays",
            TitleFallback = "World Map Sunrays",
            DescriptionKey = "WorldMapSunrays.Description",
            DescriptionFallback = "Toggles sunray glow effects on the world map on or off.",
            GetCurrentIndex = () => Plugin.Config.DisableWorldMapSunrays.Value ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool sunraysEnabled = idx == 1;
                Plugin.Config.DisableWorldMapSunrays.Value = !sunraysEnabled;
                try
                {
                    Plugin.Config.DisableWorldMapSunrays.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[WorldMapSunrays] Failed to save config: {ex.Message}");
                }
                WorldMapEffectsPatch.ApplyLive();
                Plugin.Log.LogInfo($"[WorldMapSunrays] Switched to: {(sunraysEnabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_LiveMiniMapItem",
            TitleKey = "LiveMinimap",
            TitleFallback = "Live Minimap",
            DescriptionKey = "LiveMinimap.Description",
            DescriptionFallback = "Toggles the live minimap overlay on or off.",
            GetCurrentIndex = () => Plugin.Config.EnableLiveMiniMap.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableLiveMiniMap.Value = enabled;
                try
                {
                    Plugin.Config.EnableLiveMiniMap.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[LiveMiniMap] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[LiveMiniMap] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- Battle ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_Battle",
            TitleKey = "Header.Battle",
            TitleFallback = "Battle",
            IsHeader = true
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_BattleCameraZoomItem",
            TitleKey = "BattleCameraZoom",
            TitleFallback = "Battle Camera Zoom",
            DescriptionKey = "BattleCameraZoom.Description",
            DescriptionFallback = "Adjusts battle camera zoom-out (100% to 125% in 5% steps) for a wider view of the battlefield in both games.",
            GetCurrentIndex = BattleCameraZoomPatch.GetCurrentZoomIndex,
            GetOptionCount = () => BattleCameraZoomPatch.ZoomOptionCount,
            GetDisplayName = BattleCameraZoomPatch.GetZoomDisplayName,
            ApplyByIndex = BattleCameraZoomPatch.ApplyZoomByIndex
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_BattlePositionItem",
            TitleKey = "BattlePosition",
            TitleFallback = "Battle Position",
            DescriptionKey = "BattlePosition.Description",
            DescriptionFallback = "Adjusts party formation spacing in battles for both games. Takes effect in the next battle.",
            GetCurrentIndex = BattlePositionPatch.GetCurrentPresetIndex,
            GetOptionCount = () => BattlePositionPatch.PresetCount,
            GetDisplayName = BattlePositionPatch.GetPresetDisplayName,
            ApplyByIndex = BattlePositionPatch.ApplyPresetByIndex
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_BattleUITipsItem",
            TitleKey = "BattleUITips",
            TitleFallback = "Battle UI Tips",
            DescriptionKey = "BattleUITips.Description",
            DescriptionFallback = "Shows or hides the control button tips bar during battles.",
            GetCurrentIndex = () => Plugin.Config.DisableUITips.Value ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool tipsEnabled = idx == 1;
                Plugin.Config.DisableUITips.Value = !tipsEnabled;
                try
                {
                    Plugin.Config.DisableUITips.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[BattleUITips] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[BattleUITips] Switched to: {(tipsEnabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ShowBattleMaxHPItem",
            TitleKey = "ShowBattleMaxHP",
            TitleFallback = "Battle Max HP",
            DescriptionKey = "ShowBattleMaxHP.Description",
            DescriptionFallback = "Displays both current and maximum HP in the battle party window.",
            IsVisible = () => !Plugin.HasExternalBattlePatch,
            GetCurrentIndex = () => Plugin.Config.ShowBattleMaxHP.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowBattleMaxHP.Value = enabled;
                try
                {
                    Plugin.Config.ShowBattleMaxHP.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ShowBattleMaxHP] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ShowBattleMaxHP] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ShowEnemyLevelItem",
            TitleKey = "ShowEnemyLevel",
            TitleFallback = "Enemy Level",
            DescriptionKey = "ShowEnemyLevel.Description",
            DescriptionFallback = "Displays enemy levels in the battle target selection window.",
            IsVisible = () => !Plugin.HasExternalBattlePatch,
            GetCurrentIndex = () => Plugin.Config.ShowEnemyLevelInBattle.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowEnemyLevelInBattle.Value = enabled;
                try
                {
                    Plugin.Config.ShowEnemyLevelInBattle.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ShowEnemyLevel] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ShowEnemyLevel] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ShowEnemyHpItem",
            TitleKey = "ShowEnemyHp",
            TitleFallback = "Enemy HP",
            DescriptionKey = "ShowEnemyHp.Description",
            DescriptionFallback = "Displays enemy current and maximum HP in the battle target selection window.",
            IsVisible = () => !Plugin.HasExternalBattlePatch,
            GetCurrentIndex = () => Plugin.Config.ShowEnemyHpInBattle.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowEnemyHpInBattle.Value = enabled;
                try
                {
                    Plugin.Config.ShowEnemyHpInBattle.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ShowEnemyHp] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ShowEnemyHp] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- Game-Exclusive: Suikoden I ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_Suikoden1",
            TitleKey = "Header.Suikoden1",
            TitleFallback = "Suikoden I",
            IsHeader = true,
            IsVisible = () => GameDetection.IsGSD1() || GameDetection.IsMain()
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1AlternativeRunItem",
            TitleKey = "AlternativeRun",
            TitleFallback = "Alternative Run",
            DescriptionKey = "AlternativeRun.Description",
            DescriptionFallback = "Uses Tir's alternative running animation (works with both Smooth and Pixel sprites).",
            IsVisible = () => GameDetection.IsGSD1(),
            GetCurrentIndex = () => TextureOptions.IsTirAlternativeRunEnabled() ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx => CustomTexturePatch.ApplyTirAlternativeRunLive(idx == 1)
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1ScaledDownWorldMapItem",
            TitleKey = "S1ScaledDownWorldMap",
            TitleFallback = "Scaled-Down World Map",
            DescriptionKey = "S1ScaledDownWorldMap.Description",
            DescriptionFallback = "Scales down the Suikoden I world map UI to 80% for better visibility.",
            IsVisible = () => GameDetection.IsGSD1(),
            GetCurrentIndex = () => Plugin.Config.S1ScaledDownWorldMap.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.S1ScaledDownWorldMap.Value = enabled;
                try
                {
                    Plugin.Config.S1ScaledDownWorldMap.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S1ScaledDownWorldMap] Failed to save config: {ex.Message}");
                }
                S1WorldMapScaleUIPatch.ApplyLive();
                Plugin.Log.LogInfo($"[S1ScaledDownWorldMap] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1ApplePartySwitchItem",
            TitleKey = "S1ApplePartySwitch",
            TitleFallback = "Apple Party Switch",
            DescriptionKey = "S1ApplePartySwitch.Description",
            DescriptionFallback = "Allows Apple in Toran Castle HQ to open the party-switching menu after her dialogue.",
            IsVisible = () => GameDetection.IsGSD1(),
            GetCurrentIndex = () => Plugin.Config.EnableS1ApplePartySwitch.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableS1ApplePartySwitch.Value = enabled;
                try
                {
                    Plugin.Config.EnableS1ApplePartySwitch.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S1ApplePartySwitch] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[S1ApplePartySwitch] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1ExtraEventViewerItem",
            TitleKey = "S1ExtraEventViewer",
            TitleFallback = "Extra Event Viewer",
            DescriptionKey = "S1ExtraEventViewer.Description",
            DescriptionFallback = "Adds 8 extra Suikoden I story scenes to the Gallery Event Viewer.",
            IsVisible = () => GameDetection.IsGSD1() || GameDetection.IsMain(),
            GetCurrentIndex = () => Plugin.Config.EnableS1ExtraEventViewer.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableS1ExtraEventViewer.Value = enabled;
                try
                {
                    Plugin.Config.EnableS1ExtraEventViewer.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S1ExtraEventViewer] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[S1ExtraEventViewer] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1AdditionalEventEffectsItem",
            TitleKey = "S1AdditionalEventEffects",
            TitleFallback = "Additional Event Effects",
            DescriptionKey = "S1AdditionalEventEffects.Description",
            DescriptionFallback = "Enables enhanced Suikoden I story cutscene visuals and continuous montage BGM.",
            IsVisible = () => GameDetection.IsGSD1(),
            GetCurrentIndex = () => Plugin.Config.EnableS1AdditionalEventEffects.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableS1AdditionalEventEffects.Value = enabled;
                try
                {
                    Plugin.Config.EnableS1AdditionalEventEffects.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S1AdditionalEventEffects] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[S1AdditionalEventEffects] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S1WarDebugBootMenuItem",
            TitleKey = "S1WarDebugBootMenu",
            TitleFallback = "War Debug Boot Menu (F9)",
            DescriptionKey = "S1WarDebugBootMenu.Description",
            DescriptionFallback = "Restores Suikoden I's unused WarDebugBootMenu (9-battle launcher with live HD/Classic toggle). Press F9 to toggle.",
            IsVisible = () => GameDetection.IsGSD1(),
            GetCurrentIndex = () => Plugin.Config.EnableS1WarDebugBootMenu.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableS1WarDebugBootMenu.Value = enabled;
                try
                {
                    Plugin.Config.EnableS1WarDebugBootMenu.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S1WarDebugBootMenu] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[S1WarDebugBootMenu] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- Game-Exclusive: Suikoden II ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_Suikoden2",
            TitleKey = "Header.Suikoden2",
            TitleFallback = "Suikoden II",
            IsHeader = true,
            IsVisible = () => GameDetection.IsGSD2() || GameDetection.IsMain()
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ColoredIntroItem",
            TitleKey = "ColoredIntro",
            TitleFallback = "Colored Intro",
            DescriptionKey = "ColoredIntro.Description",
            DescriptionFallback = "Unlocks the native 108-battle full-color opening intro without modifying shaders.",
            IsVisible = () => GameDetection.IsGSD2() || GameDetection.IsMain(),
            GetCurrentIndex = () => Plugin.Config.ColoredIntro.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ColoredIntro.Value = enabled;
                try
                {
                    Plugin.Config.ColoredIntro.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ColoredIntro] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ColoredIntro] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ColoredFlashbacksItem",
            TitleKey = "ColoredFlashbacks",
            TitleFallback = "Colored Flashbacks",
            DescriptionKey = "ColoredFlashbacks.Description",
            DescriptionFallback = "Restores full color to sepia and monotone flashback cutscenes.",
            IsVisible = () => GameDetection.IsGSD2() || GameDetection.IsMain(),
            GetCurrentIndex = () => Plugin.Config.ColoredFlashbacks.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ColoredFlashbacks.Value = enabled;
                try
                {
                    Plugin.Config.ColoredFlashbacks.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[ColoredFlashbacks] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[ColoredFlashbacks] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2RopeHoldR1Item",
            TitleKey = "RopeClimbHoldR1",
            TitleFallback = "Rope Climb: Hold R1 = 6",
            DescriptionKey = "RopeClimbHoldR1.Description",
            DescriptionFallback = "Holding R1 while rolling the die in the Rope Climbing minigame always rolls a 6.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.S2RopeClimbingHoldR1RollSix.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.S2RopeClimbingHoldR1RollSix.Value = enabled;
                try
                {
                    Plugin.Config.S2RopeClimbingHoldR1RollSix.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[RopeClimbHoldR1] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[RopeClimbHoldR1] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2RopeWinnerTakesAllItem",
            TitleKey = "RopeClimbWinnerTakesAll",
            TitleFallback = "Rope Climb: Winner Takes All",
            DescriptionKey = "RopeClimbWinnerTakesAll.Description",
            DescriptionFallback = "Enables Winner-Takes-All mode in the Rope Climbing minigame.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.S2RopeClimbingWinnerTakesAll.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.S2RopeClimbingWinnerTakesAll.Value = enabled;
                try
                {
                    Plugin.Config.S2RopeClimbingWinnerTakesAll.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[RopeClimbWinnerTakesAll] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[RopeClimbWinnerTakesAll] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2IndependentBathUpgradeItem",
            TitleKey = "IndependentBathUpgrade",
            TitleFallback = "Independent Bath Upgrade",
            DescriptionKey = "IndependentBathUpgrade.Description",
            DescriptionFallback = "Unlocks castle bathhouse remodel tiers based on total recruits (including non-Stars) independently of HQ level.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableIndependentBathUpgrade.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableIndependentBathUpgrade.Value = enabled;
                try
                {
                    Plugin.Config.EnableIndependentBathUpgrade.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[IndependentBathUpgrade] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[IndependentBathUpgrade] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2RepeatStatueRewardsItem",
            TitleKey = "RepeatStatueRewards",
            TitleFallback = "Repeat Statue Rewards",
            DescriptionKey = "RepeatStatueRewards.Description",
            DescriptionFallback = "Re-arms the Guardian Deity statue blessing reward whenever the statue is rebuilt or altered.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableRepeatStatueRewards.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableRepeatStatueRewards.Value = enabled;
                try
                {
                    Plugin.Config.EnableRepeatStatueRewards.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[RepeatStatueRewards] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[RepeatStatueRewards] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2AlwaysKeepStatueAssembledItem",
            TitleKey = "AlwaysKeepStatueAssembled",
            TitleFallback = "Keep Statue Assembled",
            DescriptionKey = "AlwaysKeepStatueAssembled.Description",
            DescriptionFallback = "Keeps the Guardian Deity statue's assembled 3D model instead of reverting to plain stone.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.AlwaysKeepStatueAssembled.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.AlwaysKeepStatueAssembled.Value = enabled;
                try
                {
                    Plugin.Config.AlwaysKeepStatueAssembled.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[AlwaysKeepStatueAssembled] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[AlwaysKeepStatueAssembled] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2LoopCliveQuestItem",
            TitleKey = "LoopCliveQuest",
            TitleFallback = "Loop Clive's Quest",
            DescriptionKey = "LoopCliveQuest.Description",
            DescriptionFallback = "Resets Clive's pursuit quest upon entering Lakewest after completing Sajah Village so it can be replayed.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.LoopCliveQuest.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.LoopCliveQuest.Value = enabled;
                try
                {
                    Plugin.Config.LoopCliveQuest.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[LoopCliveQuest] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[LoopCliveQuest] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2LoopFinalBossGauntletItem",
            TitleKey = "LoopFinalBossGauntlet",
            TitleFallback = "Loop Final Boss Gauntlet",
            DescriptionKey = "LoopFinalBossGauntlet.Description",
            DescriptionFallback = "Automatically resets enabled L'Renouille boss encounters upon entering the outer gates after victory.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.LoopFinalBossGauntlet.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.LoopFinalBossGauntlet.Value = enabled;
                try
                {
                    Plugin.Config.LoopFinalBossGauntlet.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[LoopFinalBossGauntlet] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[LoopFinalBossGauntlet] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2LeonaPostFinalBossItem",
            TitleKey = "LeonaPostFinalBoss",
            TitleFallback = "Post-Game Leona",
            DescriptionKey = "LeonaPostFinalBoss.Description",
            DescriptionFallback = "Restores Leona and party switching in Dunan Castle's tavern after defeating the final boss.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableLeonaPostFinalBoss.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableLeonaPostFinalBoss.Value = enabled;
                try
                {
                    Plugin.Config.EnableLeonaPostFinalBoss.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[LeonaPostFinalBoss] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[LeonaPostFinalBoss] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2CastleMinigamesPostFinalBossItem",
            TitleKey = "CastleMinigamesPostFinalBoss",
            TitleFallback = "Post-Game Castle Minigames",
            DescriptionKey = "CastleMinigamesPostFinalBoss.Description",
            DescriptionFallback = "Keeps Dunan Castle minigames accessible during the post-final-boss epilogue.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableCastleMinigamesPostFinalBoss.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableCastleMinigamesPostFinalBoss.Value = enabled;
                try
                {
                    Plugin.Config.EnableCastleMinigamesPostFinalBoss.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[CastleMinigamesPostFinalBoss] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[CastleMinigamesPostFinalBoss] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2MemoryAutoBattleItem",
            TitleKey = "MemoryAutoBattle",
            TitleFallback = "Memory Auto-Battle",
            DescriptionKey = "MemoryAutoBattle.Description",
            DescriptionFallback = "Remembers each character's last manually chosen action and replays it during Auto-Battle.",
            IsVisible = () => (GameDetection.IsGSD1() || GameDetection.IsGSD2()) && !Plugin.HasExternalBattlePatch,
            GetCurrentIndex = () => Plugin.Config.EnableMemoryAutoBattle.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableMemoryAutoBattle.Value = enabled;
                try
                {
                    Plugin.Config.EnableMemoryAutoBattle.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[MemoryAutoBattle] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[MemoryAutoBattle] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2SmartHealingItem",
            TitleKey = "SmartHealing",
            TitleFallback = "Smart Healing",
            DescriptionKey = "SmartHealing.Description",
            DescriptionFallback = "Automatically revives fallen allies, cures poison, and heals wounds after battle using party items.",
            IsVisible = () => (GameDetection.IsGSD1() || GameDetection.IsGSD2()) && !Plugin.HasExternalBattlePatch,
            GetCurrentIndex = () => Plugin.Config.EnableSmartHealing.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableSmartHealing.Value = enabled;
                try
                {
                    Plugin.Config.EnableSmartHealing.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[SmartHealing] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[SmartHealing] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2LargeEncounterModeItem",
            TitleKey = "S2LargeEncounterMode",
            TitleFallback = "Large Encounters",
            DescriptionKey = "S2LargeEncounterMode.Description",
            DescriptionFallback = "Adjusts Suikoden 1 & 2 random encounter sizes: Normal, Increased (75% for 5-6 enemies), or Highest (largest available in the area).",
            IsVisible = () => GameDetection.IsGSD1() || GameDetection.IsGSD2(),
            GetCurrentIndex = () => (int)Plugin.Config.S2LargeEncounterMode.Value,
            GetOptionCount = () => 3,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("S2LargeEncounterMode.Increased", "Increased"),
                2 => SettingsUiLocalization.Get("S2LargeEncounterMode.Highest", "Highest"),
                _ => SettingsUiLocalization.Get("S2LargeEncounterMode.Normal", "Normal")
            },
            ApplyByIndex = idx =>
            {
                var mode = idx switch
                {
                    1 => S2LargeEncounterMode.Increased,
                    2 => S2LargeEncounterMode.Highest,
                    _ => S2LargeEncounterMode.Normal
                };
                Plugin.Config.S2LargeEncounterMode.Value = mode;
                try
                {
                    Plugin.Config.S2LargeEncounterMode.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[S2LargeEncounterMode] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[S2LargeEncounterMode] Switched to: {mode}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2NpcBathVisitorsItem",
            TitleKey = "NpcBathVisitors",
            TitleFallback = "NPC Bath Visitors",
            DescriptionKey = "NpcBathVisitors.Description",
            DescriptionFallback = "Allows recruited castle companions to visit and join you in the castle bathhouse.",
            IsVisible = () => GameDetection.IsGSD2() && TryGetBathNpcVisitorsEntry(out _),
            GetCurrentIndex = () => TryGetBathNpcVisitorsEntry(out var entry) && entry.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                if (!TryGetBathNpcVisitorsEntry(out var entry))
                    return;

                bool enabled = idx == 1;
                entry.Value = enabled;
                try
                {
                    entry.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[NpcBathVisitors] Failed to save PKS2BathNPCPatch config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[NpcBathVisitors] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2KrakenDialogueItem",
            TitleKey = "KrakenDialogue",
            TitleFallback = "Kraken Dialogue",
            DescriptionKey = "KrakenDialogue.Description",
            DescriptionFallback = "Selects Kraken family dialogue in SquidFam: On (Bright Shield readable dialogue) or Legacy (original kraken noises).",
            IsVisible = () => GameDetection.IsGSD2() && TryGetSquidFamDialogueEntry(out _),
            GetCurrentIndex = () => TryGetSquidFamDialogueEntry(out var brightShield) && brightShield.Value ? 0 : 1,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 0
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("KrakenDialogue.Legacy", "Legacy"),
            ApplyByIndex = idx =>
            {
                if (!TryGetSquidFamDialogueEntry(out var brightShield))
                    return;

                bool enabled = (idx == 0);
                brightShield.Value = enabled;
                try
                {
                    brightShield.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[KrakenDialogue] Failed to save SquidFam config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[KrakenDialogue] Switched to: {(enabled ? "On" : "Legacy")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_KyaroDebugRunesItem",
            TitleKey = "KyaroDebugRunes",
            TitleFallback = "Kyaro Debug Runes (F9)",
            DescriptionKey = "KyaroDebugRunes.Description",
            DescriptionFallback = "Restores Kyaro Town's unused developer debug event granting Bright Shield & Black Sword orbs. Press F9 to toggle.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableKyaroDebugRunes.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableKyaroDebugRunes.Value = enabled;
                try
                {
                    Plugin.Config.EnableKyaroDebugRunes.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[KyaroDebugRunes] Failed to save config: {ex.Message}");
                }
                S2KyaroDebugRunesPatch.ApplyCurrentState();
                Plugin.Log.LogInfo($"[KyaroDebugRunes] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- Game-Exclusive: Suikoden II — Cooking ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_Header_Cooking",
            TitleKey = "Header.Cooking",
            TitleFallback = "Cooking",
            IsHeader = true,
            IsVisible = () => GameDetection.IsGSD2()
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2CookOffHelperItem",
            TitleKey = "CookOffHelper",
            TitleFallback = "Cooking Helper",
            DescriptionKey = "CookOffHelper.Description",
            DescriptionFallback = "Displays real-time scoring predictions and optimal menu recommendations during cook-off battles.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.ShowCookOffScoreHelper.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.ShowCookOffScoreHelper.Value = enabled;
                try
                {
                    Plugin.Config.ShowCookOffScoreHelper.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[CookOffHelper] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[CookOffHelper] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2LoopCookOffMatchesItem",
            TitleKey = "LoopCookOffMatches",
            TitleFallback = "Loop Cook-Off Matches",
            DescriptionKey = "LoopCookOffMatches.Description",
            DescriptionFallback = "Allows replaying all 12 Hai Yo cook-off battles after completing the questline.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.LoopCookOffMatches.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.LoopCookOffMatches.Value = enabled;
                try
                {
                    Plugin.Config.LoopCookOffMatches.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[LoopCookOffMatches] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[LoopCookOffMatches] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2CookOffCooldownItem",
            TitleKey = "CookOffCooldown",
            TitleFallback = "Cook-Off Cooldown",
            DescriptionKey = "CookOffCooldown.Description",
            DescriptionFallback = "Controls cooldown between Hai Yo cook-off challenges: Off (vanilla), Instant, or Menu Board.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => (int)Plugin.Config.ReduceCookOffCooldown.Value,
            GetOptionCount = () => 3,
            GetDisplayName = idx => idx switch
            {
                1 => SettingsUiLocalization.Get("CookOffCooldown.Instant", "Instant"),
                2 => SettingsUiLocalization.Get("CookOffCooldown.MenuBoard", "Menu Board"),
                _ => SettingsUiLocalization.Get("Off", "Off")
            },
            ApplyByIndex = idx =>
            {
                var mode = idx switch
                {
                    1 => CookOffCooldownMode.Instant,
                    2 => CookOffCooldownMode.MenuBoard,
                    _ => CookOffCooldownMode.Off
                };
                Plugin.Config.ReduceCookOffCooldown.Value = mode;
                try
                {
                    Plugin.Config.ReduceCookOffCooldown.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[CookOffCooldown] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[CookOffCooldown] Switched to: {mode}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_S2HaiYoAllSeasoningsItem",
            TitleKey = "HaiYoAllSeasonings",
            TitleFallback = "Hai Yo All Seasonings",
            DescriptionKey = "HaiYoAllSeasonings.Description",
            DescriptionFallback = "Unlocks all 5 seasonings in Hai Yo's kitchen without needing trade items in inventory.",
            IsVisible = () => GameDetection.IsGSD2(),
            GetCurrentIndex = () => Plugin.Config.EnableHaiYoAllSeasonings.Value ? 1 : 0,
            GetOptionCount = () => 2,
            GetDisplayName = idx => idx == 1
                ? SettingsUiLocalization.Get("On", "On")
                : SettingsUiLocalization.Get("Off", "Off"),
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableHaiYoAllSeasonings.Value = enabled;
                try
                {
                    Plugin.Config.EnableHaiYoAllSeasonings.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[HaiYoAllSeasonings] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[HaiYoAllSeasonings] Switched to: {(enabled ? "On" : "Off")}");
            }
        },

        // --- Display (anchored right after vanilla Resolution) ---
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ResolutionScaleItem",
            TitleKey = "ResolutionScale",
            TitleFallback = "Resolution Scale",
            DescriptionKey = "ResolutionScale.Description",
            DescriptionFallback = "Adjusts world render resolution scale (50% to 200% in 5% steps) while keeping UI at native resolution.",
            AnchorAfterItemType = ResolutionIndex,
            GetCurrentIndex = ResolutionPatch.GetCurrentScaleIndex,
            GetOptionCount = () => ResolutionPatch.ScaleOptionCount,
            GetDisplayName = ResolutionPatch.GetScaleDisplayName,
            ApplyByIndex = ResolutionPatch.ApplyScaleByIndex
        }
    };

    private static readonly Dictionary<int, WindowCustomRowsState> _windowStates = new();

    private static bool _bathNpcChecked = false;
    private static ConfigEntry<bool> _bathNpcVisitorsEntry;

    private static bool TryGetBathNpcVisitorsEntry(out ConfigEntry<bool> entry)
    {
        if (_bathNpcChecked)
        {
            entry = _bathNpcVisitorsEntry;
            return entry != null;
        }

        _bathNpcChecked = true;
        try
        {
            var plugins = IL2CPPChainloader.Instance?.Plugins;
            if (plugins != null && plugins.TryGetValue("faospark.pks2bathnpcpatch", out var pluginInfo) && pluginInfo?.Instance != null)
            {
                var pluginType = pluginInfo.Instance.GetType();
                var configField = pluginType.GetField("Config", BindingFlags.Public | BindingFlags.Static);
                object modConfig = configField?.GetValue(null);
                if (modConfig != null)
                {
                    var prop = modConfig.GetType().GetProperty("EnableNPCBathVisitors", BindingFlags.Public | BindingFlags.Instance);
                    _bathNpcVisitorsEntry = prop?.GetValue(modConfig) as ConfigEntry<bool>;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[InGameSettingsUiPatch] Failed to resolve PKS2BathNPCPatch config: {ex.Message}");
        }

        entry = _bathNpcVisitorsEntry;
        return entry != null;
    }

    private static bool _squidFamChecked = false;
    private static ConfigEntry<bool> _squidFamBrightShieldEntry;

    private static bool TryGetSquidFamDialogueEntry(out ConfigEntry<bool> brightShield)
    {
        if (_squidFamChecked)
        {
            brightShield = _squidFamBrightShieldEntry;
            return brightShield != null;
        }

        _squidFamChecked = true;
        try
        {
            var plugins = IL2CPPChainloader.Instance?.Plugins;
            if (plugins != null && plugins.TryGetValue("faospark.SquidFam", out var pluginInfo) && pluginInfo?.Instance != null)
            {
                var pluginType = pluginInfo.Instance.GetType();
                var configField = pluginType.GetField("Config", BindingFlags.Public | BindingFlags.Static);
                object modConfig = configField?.GetValue(null);
                if (modConfig != null)
                {
                    var modConfigType = modConfig.GetType();
                    _squidFamBrightShieldEntry = modConfigType.GetField("KrakenBrightShieldDialogue", BindingFlags.Public | BindingFlags.Instance)?.GetValue(modConfig) as ConfigEntry<bool>;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[InGameSettingsUiPatch] Failed to resolve SquidFam config: {ex.Message}");
        }

        brightShield = _squidFamBrightShieldEntry;
        return brightShield != null;
    }

    private static bool TryGetState(UIConfigWindow window, out WindowCustomRowsState state)
    {
        state = null;
        if (window == null)
            return false;

        if (_windowStates.TryGetValue(window.GetInstanceID(), out state) &&
            state != null &&
            state.Rows.Count > 0 &&
            state.Rows[0].RowObject != null &&
            state.Rows[0].Item != null)
        {
            return true;
        }

        state = null;
        return false;
    }

    private static void EnsureCustomRows(UIConfigWindow window)
    {
        if (window == null || window.Content == null || window.ItemObjectList == null)
            return;

        if (TryGetState(window, out var existing))
        {
            SyncRowsVisibilityAndText(window, existing);
            return;
        }

        // Prefer Language (index 6) as the template because it is a clean single-line Arrow row
        // without secondary "current value" labels; fall back to DisplayMode (9) or Vsync (11).
        GameObject template = GetTemplateItem(window);
        if (template == null)
        {
            Plugin.Log.LogWarning("[InGameSettingsUiPatch] Could not find an Arrow row template in UIConfigWindow.");
            return;
        }

        try
        {
            var state = new WindowCustomRowsState();
            var insertedPerAnchor = new Dictionary<int, int>();

            for (int i = 0; i < RowDefinitions.Length; i++)
            {
                var def = RowDefinitions[i];
                GameObject clone = UnityEngine.Object.Instantiate(template, window.Content);
                clone.name = def.ObjectName;

                int anchor = def.AnchorAfterItemType;
                if (anchor >= 0 && anchor < window.ItemObjectList.Length && window.ItemObjectList[anchor] != null)
                {
                    int anchorSibling = window.ItemObjectList[anchor].transform.GetSiblingIndex();
                    insertedPerAnchor.TryGetValue(anchor, out int offset);
                    clone.transform.SetSiblingIndex(anchorSibling + 1 + offset);
                    insertedPerAnchor[anchor] = offset + 1;
                }

                var item = new UIConfigWindow.ConfigWindowItem(clone);
                item.arrowSelectMax = 3; // Keep both left & right arrows visible for wrap-around cycling
                item.SetLocalizeText(SettingsUiLocalization.Get(def.TitleKey, def.TitleFallback));
                item.SetSelect(false);
                item.SetArrowSelectCursor(-1);

                state.Rows.Add(new CustomRowInstance
                {
                    Definition = def,
                    RowObject = clone,
                    Item = item
                });
            }

            _windowStates[window.GetInstanceID()] = state;
            SyncRowsVisibilityAndText(window, state);

            Plugin.Log.LogInfo($"[InGameSettingsUiPatch] Injected {state.Rows.Count} PKCore setting row(s) into UIConfigWindow.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[InGameSettingsUiPatch] Failed to inject PKCore setting rows: {ex}");
        }
    }

    private static GameObject GetTemplateItem(UIConfigWindow window)
    {
        int[] candidates =
        {
            (int)UIConfigWindow.ConfigItemType.Language,    // 6 (pure Arrow row)
            (int)UIConfigWindow.ConfigItemType.DisplayMode, // 9
            (int)UIConfigWindow.ConfigItemType.Vsync        // 11
        };

        foreach (int idx in candidates)
        {
            if (idx < window.ItemObjectList.Length && window.ItemObjectList[idx] != null)
                return window.ItemObjectList[idx];
        }

        return null;
    }

    private static int GetVisibleCustomRowCount(WindowCustomRowsState state)
    {
        if (state == null)
            return 0;

        int count = 0;
        for (int i = 0; i < state.Rows.Count; i++)
        {
            if (state.Rows[i].RowObject != null && state.Rows[i].RowObject.activeSelf)
                count++;
        }
        return count;
    }

    private static bool IsAnchorVisible(UIConfigWindow window, int anchorItemType)
    {
        if (window == null || anchorItemType < 0 || anchorItemType >= MaxVanillaItemIndex)
            return false;

        if (!window.isActiveContent(anchorItemType))
            return false;

        if (window.ItemObjectList != null &&
            anchorItemType < window.ItemObjectList.Length &&
            window.ItemObjectList[anchorItemType] != null &&
            !window.ItemObjectList[anchorItemType].activeSelf)
        {
            return false;
        }

        return true;
    }

    private static void SyncRowsVisibilityAndText(UIConfigWindow window, WindowCustomRowsState state)
    {
        if (window == null || state == null)
            return;

        for (int i = 0; i < state.Rows.Count; i++)
        {
            var row = state.Rows[i];
            if (row.RowObject == null || row.Item == null)
                continue;

            bool shouldShow = IsAnchorVisible(window, row.Definition.AnchorAfterItemType) &&
                              (row.Definition.IsVisible == null || row.Definition.IsVisible());
            if (row.RowObject.activeSelf != shouldShow)
                row.RowObject.SetActive(shouldShow);

            if (row.Definition.IsHeader)
            {
                string headerTitle = SettingsUiLocalization.Get(row.Definition.TitleKey, row.Definition.TitleFallback);
                row.Item.SetLocalizeText($"— {headerTitle} —");
                row.Item.SetItemNameColor(HeaderTextColor);
                row.Item.SetArrowMessageText(string.Empty);
                row.Item.SetSelect(false);
                row.Item.SetArrowSelectCursor(-1);
                if (row.Item.leftArrow != null && row.Item.leftArrow.gameObject.activeSelf)
                    row.Item.leftArrow.gameObject.SetActive(false);
                if (row.Item.rightArrow != null && row.Item.rightArrow.gameObject.activeSelf)
                    row.Item.rightArrow.gameObject.SetActive(false);
                if (row.Item.arrowMessageText != null && row.Item.arrowMessageText.gameObject.activeSelf)
                    row.Item.arrowMessageText.gameObject.SetActive(false);
                continue;
            }

            int idx = row.Definition.GetCurrentIndex();
            string displayName = row.Definition.GetDisplayName(idx);

            row.Item.SetLocalizeText(SettingsUiLocalization.Get(row.Definition.TitleKey, row.Definition.TitleFallback));
            row.Item.SetArrowMessageText(displayName);
            row.Item.SetArrowTypeArrowState(1, false, false);
            row.Item.SetItemNameColor(window.DefaultColor);
            row.Item.SetArrowMessageTextColor(window.DefaultColor);
        }

        if (state.SelectedRowIndex >= 0 && state.SelectedRowIndex < state.Rows.Count)
        {
            var selectedRow = state.Rows[state.SelectedRowIndex];
            if (selectedRow.RowObject == null || !selectedRow.RowObject.activeSelf)
            {
                DeselectAllCustomRows(state);
            }
            else
            {
                string desc = SettingsUiLocalization.Get(selectedRow.Definition.DescriptionKey, selectedRow.Definition.DescriptionFallback);
                SettingsUiLocalization.SetCustomTooltipText(window.TIPS_TEXT, desc);
            }
        }
    }

    private static void SelectCustomRow(UIConfigWindow window, WindowCustomRowsState state, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= state.Rows.Count)
            return;

        // Deselect any currently focused vanilla row / bottom button
        window.SetItemInSelectCursor(window.currentItemType, -1);
        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(-1);

        state.SelectedRowIndex = rowIndex;
        SyncRowsVisibilityAndText(window, state);

        for (int i = 0; i < state.Rows.Count; i++)
        {
            bool selected = (i == rowIndex);
            state.Rows[i].Item.SetSelect(selected);
            state.Rows[i].Item.SetArrowSelectCursor(selected ? 0 : -1);
        }

        ScrollToCustomRow(window, rowIndex);
    }

    private static void DeselectAllCustomRows(WindowCustomRowsState state)
    {
        if (state == null)
            return;

        state.SelectedRowIndex = -1;
        for (int i = 0; i < state.Rows.Count; i++)
        {
            var item = state.Rows[i].Item;
            if (item != null)
            {
                item.SetSelect(false);
                item.SetArrowSelectCursor(-1);
            }
        }
    }

    private static float GetItemRowUnits(int itemType)
    {
        return itemType switch
        {
            (int)UIConfigWindow.ConfigItemType.ControllerType => 4f,
            (int)UIConfigWindow.ConfigItemType.EventTimer => 2f,
            _ => 1f
        };
    }

    private static void ScrollToRowRange(UIConfigWindow window, float topY, float bottomY, float totalUnitsUpToRow)
    {
        if (window == null || window.Content == null)
            return;

        float itemHeight = UIConfigWindow.ItemHeightNum;
        if (itemHeight <= 0f)
            itemHeight = 80f;

        int viewItems = UIConfigWindow.ViewItemNum;
        if (viewItems <= 0)
            viewItems = 6;

        float viewHeight = viewItems * itemHeight;
        Vector3 pos = window.Content.localPosition;
        float currentY = pos.y;

        if (topY < currentY)
        {
            pos.y = topY;
            window.Content.localPosition = pos;
        }
        else if (bottomY > currentY + viewHeight)
        {
            pos.y = Math.Max(0f, (totalUnitsUpToRow - viewItems) * itemHeight);
            window.Content.localPosition = pos;
        }
    }

    private static void ScrollToCustomRow(UIConfigWindow window, int customRowIndex)
    {
        if (!TryGetState(window, out var state) || customRowIndex < 0 || customRowIndex >= state.Rows.Count)
            return;

        float itemHeight = UIConfigWindow.ItemHeightNum;
        if (itemHeight <= 0f)
            itemHeight = 80f;

        int targetAnchor = state.Rows[customRowIndex].Definition.AnchorAfterItemType;

        float unitsBefore = 0f;
        for (int i = 0; i <= targetAnchor; i++)
        {
            if (window.isActiveContent(i))
                unitsBefore += GetItemRowUnits(i);
        }

        for (int i = 0; i < state.Rows.Count; i++)
        {
            var r = state.Rows[i];
            if (r.RowObject == null || !r.RowObject.activeSelf)
                continue;

            int rAnchor = r.Definition.AnchorAfterItemType;
            if (rAnchor < targetAnchor || (rAnchor == targetAnchor && i < customRowIndex))
                unitsBefore += 1f;
        }

        float headerOffset = 0f;
        for (int i = customRowIndex - 1; i >= 0; i--)
        {
            var prev = state.Rows[i];
            if (prev.RowObject == null || !prev.RowObject.activeSelf)
                continue;
            if (prev.Definition.AnchorAfterItemType == targetAnchor && prev.Definition.IsHeader)
                headerOffset = 1f;
            break;
        }

        float topY = Math.Max(0f, (unitsBefore - headerOffset) * itemHeight);
        float bottomY = (unitsBefore + 1f) * itemHeight;
        ScrollToRowRange(window, topY, bottomY, unitsBefore + 1f);
    }

    private static bool IsVanillaItemNavigable(UIConfigWindow window, int itemType)
    {
        if (itemType < 0 || itemType >= MaxVanillaItemIndex)
            return false;

        if (!window.isActiveContent(itemType))
            return false;

        // Guard against items whose GameObject is hidden in this build/mode (e.g. Vsync on non-PC)
        if (window.ItemObjectList != null &&
            itemType < window.ItemObjectList.Length &&
            window.ItemObjectList[itemType] != null &&
            !window.ItemObjectList[itemType].activeSelf)
        {
            return false;
        }

        return true;
    }

    private static int FindFirstActiveVanillaItemAfter(UIConfigWindow window, int anchorItemType)
    {
        for (int i = anchorItemType + 1; i < MaxVanillaItemIndex; i++)
        {
            if (IsVanillaItemNavigable(window, i))
                return i;
        }

        return MaxVanillaItemIndex; // Default (Reset) bottom button
    }

    private static int FindPrevActiveVanillaItemBefore(UIConfigWindow window, int currentItemType)
    {
        for (int i = currentItemType - 1; i >= 0; i--)
        {
            if (IsVanillaItemNavigable(window, i))
                return i;
        }

        return -1;
    }

    private static int FindFirstVisibleCustomRowForAnchor(WindowCustomRowsState state, int anchorItemType)
    {
        for (int i = 0; i < state.Rows.Count; i++)
        {
            var r = state.Rows[i];
            if (r.RowObject != null && r.RowObject.activeSelf && !r.Definition.IsHeader && r.Definition.AnchorAfterItemType == anchorItemType)
                return i;
        }
        return -1;
    }

    private static int FindLastVisibleCustomRowForAnchor(WindowCustomRowsState state, int anchorItemType)
    {
        for (int i = state.Rows.Count - 1; i >= 0; i--)
        {
            var r = state.Rows[i];
            if (r.RowObject != null && r.RowObject.activeSelf && !r.Definition.IsHeader && r.Definition.AnchorAfterItemType == anchorItemType)
                return i;
        }
        return -1;
    }

    private static int FindAdjacentVisibleCustomRowInGroup(WindowCustomRowsState state, int currentIndex, int direction)
    {
        if (currentIndex < 0 || currentIndex >= state.Rows.Count)
            return -1;

        int anchor = state.Rows[currentIndex].Definition.AnchorAfterItemType;
        for (int i = currentIndex + direction; i >= 0 && i < state.Rows.Count; i += direction)
        {
            var r = state.Rows[i];
            if (r.RowObject != null && r.RowObject.activeSelf && !r.Definition.IsHeader && r.Definition.AnchorAfterItemType == anchor)
                return i;
        }
        return -1;
    }

    private static void FocusVanillaItem(UIConfigWindow window, int targetItemType)
    {
        window.currentItemType = (byte)targetItemType;

        if (targetItemType >= MaxVanillaItemIndex)
        {
            window.SelectConfigButtonType = UIConfigWindow.ConfigButtonType.Reset;
            window.SetItemSelect(-1);
            window.SetBottomButtonSelect((int)UIConfigWindow.ConfigButtonType.Reset);
            window.TIPS_TEXT?.Invoke(UITips.TIPS_TYPE.CONFIG_RESET);
            return;
        }

        window.SelectConfigButtonType = UIConfigWindow.ConfigButtonType.NONE;
        var tuple = window.CurrentIndexAndNum((byte)targetItemType);
        window.currentIndex = tuple.Item1;
        window.select_num = tuple.Item2;

        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(targetItemType);
        window.SetItemInSelectCursor(targetItemType, window.currentIndex);

        if (window.TIPS_TYPES != null && targetItemType >= 0 && targetItemType < window.TIPS_TYPES.Length)
            window.TIPS_TEXT?.Invoke(window.TIPS_TYPES[targetItemType]);
    }

    // -------------------------------------------------------------------------
    // Harmony Patches
    // -------------------------------------------------------------------------

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.Initialize))]
    [HarmonyPostfix]
    static void InitializePostfix(UIConfigWindow __instance)
    {
        EnsureCustomRows(__instance);
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.SetLocalize))]
    [HarmonyPostfix]
    static void SetLocalizePostfix(UIConfigWindow __instance)
    {
        if (TryGetState(__instance, out var state))
            SyncRowsVisibilityAndText(__instance, state);
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.Open))]
    [HarmonyPostfix]
    static void OpenPostfix(UIConfigWindow __instance)
    {
        EnsureCustomRows(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectAllCustomRows(state);
            SyncRowsVisibilityAndText(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.CommandSetteing00))]
    [HarmonyPostfix]
    static void CommandSetteing00Postfix(UIConfigWindow __instance)
    {
        EnsureCustomRows(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectAllCustomRows(state);
            SyncRowsVisibilityAndText(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.SetItemSelect))]
    [HarmonyPostfix]
    static void SetItemSelectPostfix(UIConfigWindow __instance, int index)
    {
        if (!TryGetState(__instance, out var state))
            return;

        int visibleCustomCount = GetVisibleCustomRowCount(state);
        if (visibleCustomCount <= 0)
            return;

        if (index >= 0)
        {
            // Keep our custom rows visually deselected whenever a vanilla item is selected
            if (state.SelectedRowIndex >= 0)
                DeselectAllCustomRows(state);

            // Vanilla SetItemSelect does not know about our inserted custom rows,
            // so adjust the scroll position by counting all visible custom rows above this vanilla item.
            int customAbove = 0;
            for (int i = 0; i < state.Rows.Count; i++)
            {
                var r = state.Rows[i];
                if (r.RowObject != null && r.RowObject.activeSelf && r.Definition.AnchorAfterItemType < index)
                    customAbove++;
            }

            if (customAbove > 0 && index < MaxVanillaItemIndex)
            {
                float itemHeight = UIConfigWindow.ItemHeightNum;
                if (itemHeight <= 0f)
                    itemHeight = 80f;

                float unitsBefore = 0f;
                for (int i = 0; i < index; i++)
                {
                    if (__instance.isActiveContent(i))
                        unitsBefore += GetItemRowUnits(i);
                }

                unitsBefore += customAbove;
                float rowUnits = GetItemRowUnits(index);
                ScrollToRowRange(__instance, unitsBefore * itemHeight, (unitsBefore + rowUnits) * itemHeight, unitsBefore + rowUnits);
            }
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.CommandSetteing01))]
    [HarmonyPrefix]
    static bool CommandSetteing01Prefix(UIConfigWindow __instance, ref int __result)
    {
        if (__instance == null || !__instance.IsOpen || !__instance.IsChoosable)
            return true;

        if (__instance.m_IsOpenManul || __instance.m_IsInChangeScreen)
            return true;

        if (__instance.IsOpenCommonDialogWindow != null && __instance.IsOpenCommonDialogWindow.Invoke())
            return true;

        if (!TryGetState(__instance, out var state) || GetVisibleCustomRowCount(state) <= 0)
            return true;

        // Case 1: No custom row is selected yet — intercept Down from any anchor item or Up from the item below a custom group
        if (state.SelectedRowIndex < 0)
        {
            if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
            {
                int firstInGroup = FindFirstVisibleCustomRowForAnchor(state, __instance.currentItemType);
                if (firstInGroup >= 0)
                {
                    __instance.SD_MOVE?.Invoke();
                    SelectCustomRow(__instance, state, firstInGroup);
                    __result = 0;
                    return false;
                }
            }

            if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
            {
                int prevVanilla = FindPrevActiveVanillaItemBefore(__instance, __instance.currentItemType);
                if (prevVanilla >= 0)
                {
                    int lastInGroup = FindLastVisibleCustomRowForAnchor(state, prevVanilla);
                    if (lastInGroup >= 0)
                    {
                        __instance.SD_MOVE?.Invoke();
                        SelectCustomRow(__instance, state, lastInGroup);
                        __result = 0;
                        return false;
                    }
                }
            }

            return true;
        }

        int currentAnchor = state.Rows[state.SelectedRowIndex].Definition.AnchorAfterItemType;

        // Case 2: A custom row IS currently selected
        // Allow Cancel / Menu to pass through cleanly so closing/saving Settings works normally
        if (GRInputManager.IsOn(GRInputManager.Type.Cancel) ||
            GRInputManager.IsOn(GRInputManager.Type.Menu))
        {
            DeselectAllCustomRows(state);
            __instance.currentItemType = (byte)currentAnchor;
            return true;
        }

        // Navigate Up -> previous custom row in this anchor group or back to the anchor item
        if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
        {
            __instance.SD_MOVE?.Invoke();
            int prevRow = FindAdjacentVisibleCustomRowInGroup(state, state.SelectedRowIndex, -1);
            if (prevRow >= 0)
            {
                SelectCustomRow(__instance, state, prevRow);
            }
            else
            {
                DeselectAllCustomRows(state);
                FocusVanillaItem(__instance, currentAnchor);
            }
            __result = 0;
            return false;
        }

        // Navigate Down -> next custom row in this anchor group or next active vanilla item after the anchor (or Default button)
        if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
        {
            __instance.SD_MOVE?.Invoke();
            int nextRow = FindAdjacentVisibleCustomRowInGroup(state, state.SelectedRowIndex, +1);
            if (nextRow >= 0)
            {
                SelectCustomRow(__instance, state, nextRow);
            }
            else
            {
                DeselectAllCustomRows(state);
                int nextItem = FindFirstActiveVanillaItemAfter(__instance, currentAnchor);
                FocusVanillaItem(__instance, nextItem);
            }
            __result = 0;
            return false;
        }

        // Cycle Left / Right through the focused custom row's options
        bool left = GRInputManager.IsRepeat(GRInputManager.Type.Left);
        bool right = GRInputManager.IsRepeat(GRInputManager.Type.Right);
        if (left || right)
        {
            var activeRow = state.Rows[state.SelectedRowIndex];
            int count = activeRow.Definition.GetOptionCount();
            int current = activeRow.Definition.GetCurrentIndex();
            int next = right
                ? (current + 1) % count
                : (current - 1 + count) % count;

            __instance.SD_MOVE?.Invoke();
            activeRow.Definition.ApplyByIndex(next);
            SyncRowsVisibilityAndText(__instance, state);
            activeRow.Item.SetSelect(true);
            activeRow.Item.SetArrowSelectCursor(0);

            __result = 0;
            return false;
        }

        // Swallow other inputs while focused on our custom row so vanilla doesn't mutate Controls
        __result = 0;
        return false;
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.OnDestroy))]
    [HarmonyPostfix]
    static void OnDestroyPostfix(UIConfigWindow __instance)
    {
        if (__instance != null)
            _windowStates.Remove(__instance.GetInstanceID());
    }
}
