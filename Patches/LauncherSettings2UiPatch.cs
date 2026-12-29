using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Share.UI.Window;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Injects PKCore choice rows ("Launcher" and "Sprite Mode") into the Title Screen
/// Settings 2 menu (<see cref="UIConfig2Window"/>), allowing players to switch launcher
/// style and Smooth/Pixel sprites cleanly before entering either game.
/// </summary>
[HarmonyPatch]
public static class LauncherSettings2UiPatch
{
    private const int MaxVanillaItemIndex = (int)UIConfig2Window.ConfigItemType.MAX; // 4

    private sealed class CustomRowDefinition
    {
        public string ObjectName;
        public string TitleKey;
        public string TitleFallback;
        public string[] OptionKeys;
        public string[] OptionFallbacks;
        public string DescriptionKey;
        public string DescriptionFallback;
        public Func<int> GetCurrentIndex;
        public Action<int> ApplyByIndex;

        public int OptionCount => OptionKeys != null ? OptionKeys.Length : 0;
    }

    private sealed class CustomRowInstance
    {
        public CustomRowDefinition Definition;
        public GameObject RowObject;
        public UIConfig2WindowItem Item;
    }

    private sealed class WindowState
    {
        public readonly List<CustomRowInstance> Rows = new();
        public int SelectedRowIndex = -1;
    }

    private static readonly CustomRowDefinition[] RowDefinitions =
    {
        new CustomRowDefinition
        {
            ObjectName = "PKCore_NewGamePlusItem",
            TitleKey = "NewGamePlus",
            TitleFallback = "New Game+",
            OptionKeys = new[] { "Off", "On" },
            OptionFallbacks = new[] { "Off", "On" },
            DescriptionKey = "NewGamePlus.Description",
            DescriptionFallback = "Enables New Game+ on the Suikoden I & II Title Screens when a cleared save exists.",
            GetCurrentIndex = () => Plugin.Config?.EnableNewGamePlus?.Value == true ? 1 : 0,
            ApplyByIndex = idx =>
            {
                bool enabled = idx == 1;
                Plugin.Config.EnableNewGamePlus.Value = enabled;
                try
                {
                    Plugin.Config.EnableNewGamePlus.ConfigFile.Save();
                }
                catch (Exception ex)
                {
                    Plugin.Log.LogWarning($"[NewGamePlus] Failed to save config: {ex.Message}");
                }
                Plugin.Log.LogInfo($"[NewGamePlus] Switched to: {(enabled ? "On" : "Off")}");
            }
        },
        new CustomRowDefinition
        {
            ObjectName = "PKCore_SpriteModeItem",
            TitleKey = "SpriteMode",
            TitleFallback = "PK Sprite",
            OptionKeys = new[] { "SpriteMode.Smooth", "SpriteMode.Pixel" },
            OptionFallbacks = new[] { "On", "Off" },
            DescriptionKey = "SpriteMode.Description",
            DescriptionFallback = "Turns Project Kyaro HD sprites (filtering + SMAA) On or Off. Automatically turns Off when a Sprite Upscaler is selected.",
            GetCurrentIndex = () => Plugin.Config.IsSmoothSprites ? 0 : 1,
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
            OptionKeys = new[]
            {
                "SpriteUpscaler.Off",
                "SpriteUpscaler.Scale2x", "SpriteUpscaler.MMPX", "SpriteUpscaler.Eagle2x",
                "SpriteUpscaler.SuperEagle",
                "SpriteUpscaler.HQ2x",
                "SpriteUpscaler.xBR", "SpriteUpscaler.xBRZ", "SpriteUpscaler.SuperXBR"
            },
            OptionFallbacks = new[]
            {
                "Off",
                "Scale2x", "MMPX", "Eagle2x",
                "SuperEagle",
                "HQ2x",
                "xBR", "xBRZ", "Super-xBR"
            },
            DescriptionKey = "SpriteUpscaler.Description",
            DescriptionFallback = "Applies a runtime 4x C# upscaler to sprite atlases. Automatically disables PK Sprite when active.",
            GetCurrentIndex = () => (int)(Plugin.Config.SpriteUpscaler?.Value ?? SpriteUpscalerMode.Off),
            ApplyByIndex = idx =>
            {
                var mode = idx >= 0 && idx <= 8 ? (SpriteUpscalerMode)idx : SpriteUpscalerMode.Off;
                SpriteAtlasUpscaler.ApplyUpscalerModeLive(mode);
            }
        }
    };

    private static readonly Dictionary<int, WindowState> _windowStates = new();

    private static bool IsTitleScreen => GameDetection.GetCurrentGame() == "Main";

    private static bool TryGetState(UIConfig2Window window, out WindowState state)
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

    private static GameObject FindTemplateItem(UIConfig2Window window, int desiredOptionCount)
    {
        if (window.ItemObjectList == null)
            return null;

        GameObject arrowMatch = null;
        GameObject exactToggleMatch = null;
        GameObject fallback = null;

        for (int i = 0; i < window.ItemObjectList.Length; i++)
        {
            GameObject candidate = window.ItemObjectList[i];
            if (candidate == null)
                continue;

            var comp = candidate.GetComponent<UIConfig2WindowItem>();
            if (comp == null)
                continue;

            if (comp.SelectType == UIConfig2Window.ConfigItemSelectType.Arrow &&
                comp.leftArrow != null && comp.rightArrow != null)
            {
                arrowMatch ??= candidate;
            }
            else if (comp.SelectType == UIConfig2Window.ConfigItemSelectType.Toggle &&
                     comp.toggleList != null && comp.toggleList.Count >= desiredOptionCount)
            {
                exactToggleMatch ??= candidate;
            }

            if (fallback == null)
                fallback = candidate;
        }

        if (desiredOptionCount > 2)
            return arrowMatch ?? exactToggleMatch ?? fallback;

        return arrowMatch ?? exactToggleMatch ?? fallback;
    }

    private static void EnsureCustomRows(UIConfig2Window window)
    {
        if (window == null || window.Content == null || window.ItemObjectList == null)
            return;

        if (TryGetState(window, out var existing))
        {
            SyncRows(window, existing);
            return;
        }

        try
        {
            var state = new WindowState();

            for (int i = 0; i < RowDefinitions.Length; i++)
            {
                var def = RowDefinitions[i];
                GameObject template = FindTemplateItem(window, Math.Max(2, def.OptionCount));
                if (template == null)
                {
                    Plugin.Log.LogWarning($"[LauncherSettings2UiPatch] Could not find a template row in UIConfig2Window for '{def.ObjectName}'.");
                    continue;
                }

                GameObject clone = UnityEngine.Object.Instantiate(template, window.Content);
                clone.name = def.ObjectName;
                clone.transform.SetAsLastSibling();

                UIConfig2WindowItem item = clone.GetComponent<UIConfig2WindowItem>();
                if (item == null)
                {
                    UnityEngine.Object.Destroy(clone);
                    Plugin.Log.LogWarning($"[LauncherSettings2UiPatch] Cloned row '{def.ObjectName}' is missing UIConfig2WindowItem component.");
                    continue;
                }

                item.Init();
                item.SetSelect(false);

                state.Rows.Add(new CustomRowInstance
                {
                    Definition = def,
                    RowObject = clone,
                    Item = item
                });
            }

            if (state.Rows.Count == 0)
                return;

            _windowStates[window.GetInstanceID()] = state;
            SyncRows(window, state);

            Plugin.Log.LogInfo($"[LauncherSettings2UiPatch] Injected {state.Rows.Count} PKCore choice row(s) into UIConfig2Window.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LauncherSettings2UiPatch] Failed to inject Settings 2 rows: {ex}");
        }
    }

    private static void SyncRows(UIConfig2Window window, WindowState state)
    {
        if (window == null || state == null)
            return;

        bool shouldShow = IsTitleScreen;

        for (int i = 0; i < state.Rows.Count; i++)
        {
            var row = state.Rows[i];
            if (row.RowObject == null || row.Item == null)
                continue;

            if (row.RowObject.activeSelf != shouldShow)
                row.RowObject.SetActive(shouldShow);

            if (!shouldShow)
                continue;

            bool isSelected = (state.SelectedRowIndex == i);
            int optCount = Math.Max(1, row.Definition.OptionCount);
            int currentIdx = Math.Clamp(row.Definition.GetCurrentIndex(), 0, optCount - 1);
            string title = SettingsUiLocalization.Get(row.Definition.TitleKey, row.Definition.TitleFallback);
            string[] localizedOpts = new string[optCount];
            for (int k = 0; k < optCount; k++)
            {
                localizedOpts[k] = SettingsUiLocalization.Get(row.Definition.OptionKeys[k], row.Definition.OptionFallbacks[k]);
            }

            row.Item.SetLocalizeText(title);
            row.Item.SetNowText(string.Empty);

            if (row.Item.SelectType == UIConfig2Window.ConfigItemSelectType.Toggle)
            {
                row.Item.SetToggleText(new Il2CppStringArray(localizedOpts));
                row.Item.SetToggleSelect(currentIdx);
                row.Item.SetToggleSelectCursor(isSelected ? currentIdx : -1);
            }
            else if (row.Item.SelectType == UIConfig2Window.ConfigItemSelectType.Arrow)
            {
                row.Item.arrowSelectMax = Math.Max(3, optCount);
                row.Item.SetArrowMessageText(localizedOpts[currentIdx]);
                if (row.Item.leftArrow != null && row.Item.rightArrow != null)
                    row.Item.SetArrowTypeArrowState(1, false, false);
                row.Item.SetArrowSelectCursor(isSelected ? 0 : -1);
            }

            row.Item.SetSelect(isSelected);
        }

        if (!shouldShow)
        {
            if (state.SelectedRowIndex >= 0)
                DeselectAllRows(state);
            return;
        }

        if (state.SelectedRowIndex >= 0 && state.SelectedRowIndex < state.Rows.Count)
        {
            var def = state.Rows[state.SelectedRowIndex].Definition;
            string desc = SettingsUiLocalization.Get(def.DescriptionKey, def.DescriptionFallback);
            SettingsUiLocalization.SetCustomTooltipText(window.TIPS_TEXT, desc);
        }
    }

    private static void SelectRow(UIConfig2Window window, WindowState state, int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= state.Rows.Count)
            return;

        // Clear any active vanilla row / bottom button focus
        if (window.currentItemType < MaxVanillaItemIndex)
            window.SetItemInSelectCursor(window.currentItemType, -1);

        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(-1);
        window.SelectConfigButtonType = UIConfig2Window.ConfigButtonType.NONE;

        state.SelectedRowIndex = rowIndex;
        SyncRows(window, state);
    }

    private static void DeselectAllRows(WindowState state)
    {
        if (state == null)
            return;

        state.SelectedRowIndex = -1;
        for (int i = 0; i < state.Rows.Count; i++)
        {
            var item = state.Rows[i].Item;
            if (item == null)
                continue;

            item.SetSelect(false);
            if (item.SelectType == UIConfig2Window.ConfigItemSelectType.Toggle)
                item.SetToggleSelectCursor(-1);
            else
                item.SetArrowSelectCursor(-1);
        }
    }

    private static int FindLastActiveVanillaItem(UIConfig2Window window)
    {
        for (int i = MaxVanillaItemIndex - 1; i >= 0; i--)
        {
            if (window.isActiveContent(i))
                return i;
        }
        return -1;
    }

    private static void FocusVanillaItem(UIConfig2Window window, int targetItem)
    {
        if (targetItem < 0 || targetItem >= MaxVanillaItemIndex)
        {
            window.currentItemType = (byte)MaxVanillaItemIndex;
            window.SelectConfigButtonType = UIConfig2Window.ConfigButtonType.Reset;
            window.SetItemSelect(-1);
            window.SetBottomButtonSelect((int)UIConfig2Window.ConfigButtonType.Reset);
            window.TIPS_TEXT?.Invoke(UITips.TIPS_TYPE.CONFIG_RESET);
            return;
        }

        window.SelectConfigButtonType = UIConfig2Window.ConfigButtonType.NONE;
        window.SetBottomButtonSelect(-1);
        window.currentItemType = (byte)targetItem;
        window.SetItemSelect(targetItem);

        var tuple = window.CurrentIndexAndNum((byte)targetItem);
        window.currentIndex = tuple.Item1;
        window.select_num = tuple.Item2;
        window.SetItemInSelectCursor(targetItem, tuple.Item1);

        if (window.TIPS_TYPES != null && targetItem < window.TIPS_TYPES.Length)
            window.TIPS_TEXT?.Invoke(window.TIPS_TYPES[targetItem]);
    }

    // -------------------------------------------------------------------------
    // Harmony Patches
    // -------------------------------------------------------------------------

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.Initialize))]
    [HarmonyPostfix]
    private static void InitializePostfix(UIConfig2Window __instance)
    {
        EnsureCustomRows(__instance);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.SetLocalize))]
    [HarmonyPostfix]
    private static void SetLocalizePostfix(UIConfig2Window __instance)
    {
        if (TryGetState(__instance, out var state))
            SyncRows(__instance, state);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.Open))]
    [HarmonyPostfix]
    private static void OpenPostfix(UIConfig2Window __instance)
    {
        EnsureCustomRows(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectAllRows(state);
            SyncRows(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.CommandSetteing00))]
    [HarmonyPostfix]
    private static void CommandSetteing00Postfix(UIConfig2Window __instance)
    {
        EnsureCustomRows(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectAllRows(state);
            SyncRows(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.SetItemSelect))]
    [HarmonyPostfix]
    private static void SetItemSelectPostfix(UIConfig2Window __instance, int index)
    {
        if (index >= 0 && TryGetState(__instance, out var state) && state.SelectedRowIndex >= 0)
            DeselectAllRows(state);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.CommandSetteing01))]
    [HarmonyPrefix]
    private static bool CommandSetteing01Prefix(UIConfig2Window __instance, ref int __result)
    {
        if (__instance == null || !__instance.IsOpen || !__instance.IsChoosable)
            return true;

        if (__instance.IsOpenCommonDialogWindow != null && __instance.IsOpenCommonDialogWindow.Invoke())
            return true;

        if (!IsTitleScreen || !TryGetState(__instance, out var state) || state.Rows.Count == 0 || !state.Rows[0].RowObject.activeSelf)
            return true;

        int lastVanilla = FindLastActiveVanillaItem(__instance);

        // Case 1: No custom row is selected yet
        if (state.SelectedRowIndex < 0)
        {
            // Moving Down from the last vanilla item -> land on our first custom row
            if (lastVanilla >= 0 &&
                __instance.SelectConfigButtonType == UIConfig2Window.ConfigButtonType.NONE &&
                __instance.currentItemType == lastVanilla &&
                GRInputManager.IsRepeat(GRInputManager.Type.Down))
            {
                __instance.SD_MOVE?.Invoke();
                SelectRow(__instance, state, 0);
                __result = 0;
                return false;
            }

            // Moving Up from the bottom Reset button -> land on our last custom row
            if ((__instance.SelectConfigButtonType != UIConfig2Window.ConfigButtonType.NONE ||
                 __instance.currentItemType >= MaxVanillaItemIndex) &&
                GRInputManager.IsRepeat(GRInputManager.Type.Up))
            {
                __instance.SD_MOVE?.Invoke();
                SelectRow(__instance, state, state.Rows.Count - 1);
                __result = 0;
                return false;
            }

            return true;
        }

        // Case 2: One of our custom rows IS currently selected
        // Pass Cancel / Menu through so closing Settings 2 works normally
        if (GRInputManager.IsOn(GRInputManager.Type.Cancel) ||
            GRInputManager.IsOn(GRInputManager.Type.Menu))
        {
            DeselectAllRows(state);
            if (lastVanilla >= 0)
                __instance.currentItemType = (byte)lastVanilla;
            return true;
        }

        // Navigate Up -> previous custom row or back to last active vanilla item
        if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
        {
            __instance.SD_MOVE?.Invoke();
            if (state.SelectedRowIndex > 0)
            {
                SelectRow(__instance, state, state.SelectedRowIndex - 1);
            }
            else
            {
                DeselectAllRows(state);
                FocusVanillaItem(__instance, lastVanilla);
            }
            __result = 0;
            return false;
        }

        // Navigate Down -> next custom row or bottom Reset button
        if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
        {
            __instance.SD_MOVE?.Invoke();
            if (state.SelectedRowIndex + 1 < state.Rows.Count)
            {
                SelectRow(__instance, state, state.SelectedRowIndex + 1);
            }
            else
            {
                DeselectAllRows(state);
                FocusVanillaItem(__instance, MaxVanillaItemIndex);
            }
            __result = 0;
            return false;
        }

        // Cycle Left / Right across all options in the active row
        bool pressedLeft = GRInputManager.IsRepeat(GRInputManager.Type.Left);
        bool pressedRight = GRInputManager.IsRepeat(GRInputManager.Type.Right);
        if (pressedLeft || pressedRight)
        {
            var activeRow = state.Rows[state.SelectedRowIndex];
            int count = Math.Max(1, activeRow.Definition.OptionCount);
            int curIdx = Math.Clamp(activeRow.Definition.GetCurrentIndex(), 0, count - 1);
            int nextIdx = pressedRight
                ? (curIdx + 1) % count
                : (curIdx - 1 + count) % count;
            __instance.SD_MOVE?.Invoke();
            activeRow.Definition.ApplyByIndex(nextIdx);
            SyncRows(__instance, state);
            __result = 0;
            return false;
        }

        // Swallow other inputs while focused on our row
        __result = 0;
        return false;
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.OnDestroy))]
    [HarmonyPostfix]
    private static void OnDestroyPostfix(UIConfig2Window __instance)
    {
        if (__instance != null)
            _windowStates.Remove(__instance.GetInstanceID());
    }
}
