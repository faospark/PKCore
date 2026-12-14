using System;
using System.Collections.Generic;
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
public class ButtonPromptSettingsUiPatch
{
    private const int ControllerTypeIndex = (int)UIConfigWindow.ConfigItemType.ControllerType; // 7
    private const int MaxVanillaItemIndex = (int)UIConfigWindow.ConfigItemType.MAX;            // 14 (Default button)

    private sealed class CustomRowDefinition
    {
        public string ObjectName;
        public string TitleKey;
        public string TitleFallback;
        public string DescriptionKey;
        public string DescriptionFallback;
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
        new CustomRowDefinition
        {
            ObjectName = "PKCore_ButtonPromptsItem",
            TitleKey = "ButtonPrompts",
            TitleFallback = "Button Prompts",
            DescriptionKey = "ButtonPrompts.Description",
            DescriptionFallback = "Changes the controller button prompt icons shown in-game.",
            GetCurrentIndex = GlobalControllerPromptPatch.GetCurrentPresetIndex,
            GetOptionCount = () => GlobalControllerPromptPatch.PresetCount,
            GetDisplayName = GlobalControllerPromptPatch.GetPresetDisplayName,
            ApplyByIndex = GlobalControllerPromptPatch.ApplyPresetByIndex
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
        }
    };

    private static readonly Dictionary<int, WindowCustomRowsState> _windowStates = new();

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
            Plugin.Log.LogWarning("[ButtonPromptSettingsUiPatch] Could not find an Arrow row template in UIConfigWindow.");
            return;
        }

        try
        {
            var state = new WindowCustomRowsState();
            int baseSibling = -1;
            if (window.ItemObjectList.Length > ControllerTypeIndex &&
                window.ItemObjectList[ControllerTypeIndex] != null)
            {
                baseSibling = window.ItemObjectList[ControllerTypeIndex].transform.GetSiblingIndex();
            }

            for (int i = 0; i < RowDefinitions.Length; i++)
            {
                var def = RowDefinitions[i];
                GameObject clone = UnityEngine.Object.Instantiate(template, window.Content);
                clone.name = def.ObjectName;

                if (baseSibling >= 0)
                    clone.transform.SetSiblingIndex(baseSibling + 1 + i);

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

            Plugin.Log.LogInfo($"[ButtonPromptSettingsUiPatch] Injected {state.Rows.Count} PKCore setting row(s) into UIConfigWindow.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[ButtonPromptSettingsUiPatch] Failed to inject PKCore setting rows: {ex}");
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

    private static void SyncRowsVisibilityAndText(UIConfigWindow window, WindowCustomRowsState state)
    {
        if (window == null || state == null)
            return;

        bool shouldShow = window.isActiveContent(ControllerTypeIndex);

        for (int i = 0; i < state.Rows.Count; i++)
        {
            var row = state.Rows[i];
            if (row.RowObject == null || row.Item == null)
                continue;

            if (row.RowObject.activeSelf != shouldShow)
                row.RowObject.SetActive(shouldShow);

            int idx = row.Definition.GetCurrentIndex();
            string displayName = row.Definition.GetDisplayName(idx);

            row.Item.SetLocalizeText(SettingsUiLocalization.Get(row.Definition.TitleKey, row.Definition.TitleFallback));
            row.Item.SetArrowMessageText(displayName);
            row.Item.SetArrowTypeArrowState(1, false, false);
            row.Item.SetItemNameColor(window.DefaultColor);
            row.Item.SetArrowMessageTextColor(window.DefaultColor);
        }

        if (!shouldShow && state.SelectedRowIndex >= 0)
        {
            DeselectAllCustomRows(state);
        }
        else if (shouldShow && state.SelectedRowIndex >= 0 && state.SelectedRowIndex < state.Rows.Count)
        {
            var selectedDef = state.Rows[state.SelectedRowIndex].Definition;
            string desc = SettingsUiLocalization.Get(selectedDef.DescriptionKey, selectedDef.DescriptionFallback);
            SettingsUiLocalization.SetCustomTooltipText(window.TIPS_TEXT, desc);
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
        float itemHeight = UIConfigWindow.ItemHeightNum;
        if (itemHeight <= 0f)
            itemHeight = 80f;

        float unitsBefore = 0f;
        for (int i = 0; i <= ControllerTypeIndex; i++)
        {
            if (window.isActiveContent(i))
                unitsBefore += GetItemRowUnits(i);
        }

        unitsBefore += customRowIndex;
        float topY = unitsBefore * itemHeight;
        float bottomY = (unitsBefore + 1f) * itemHeight;
        ScrollToRowRange(window, topY, bottomY, unitsBefore + 1f);
    }

    private static bool IsVanillaItemNavigableBelowControls(UIConfigWindow window, int itemType)
    {
        if (itemType <= ControllerTypeIndex || itemType >= MaxVanillaItemIndex)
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

    private static int FindFirstActiveVanillaItemAfterControls(UIConfigWindow window)
    {
        for (int i = ControllerTypeIndex + 1; i < MaxVanillaItemIndex; i++)
        {
            if (IsVanillaItemNavigableBelowControls(window, i))
                return i;
        }

        return MaxVanillaItemIndex; // Default (Reset) bottom button
    }

    private static bool WouldUpFromCurrentLandOnControls(UIConfigWindow window)
    {
        int current = window.currentItemType;
        if (current <= ControllerTypeIndex || current > MaxVanillaItemIndex)
            return false;

        for (int i = current - 1; i > ControllerTypeIndex; i--)
        {
            if (IsVanillaItemNavigableBelowControls(window, i))
                return false;
        }

        return true;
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

            // Vanilla SetItemSelect does not know about our inserted rows below ControllerType,
            // so adjust the scroll position for items below ControllerType (+visibleCustomCount rows).
            if (index > ControllerTypeIndex && index < MaxVanillaItemIndex)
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

                unitsBefore += visibleCustomCount;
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

        // Case 1: No custom row is selected yet — intercept Down from Controls or Up from the item below them
        if (state.SelectedRowIndex < 0)
        {
            if (__instance.currentItemType == ControllerTypeIndex &&
                GRInputManager.IsRepeat(GRInputManager.Type.Down))
            {
                __instance.SD_MOVE?.Invoke();
                SelectCustomRow(__instance, state, 0);
                __result = 0;
                return false;
            }

            if (WouldUpFromCurrentLandOnControls(__instance) &&
                GRInputManager.IsRepeat(GRInputManager.Type.Up))
            {
                __instance.SD_MOVE?.Invoke();
                SelectCustomRow(__instance, state, state.Rows.Count - 1);
                __result = 0;
                return false;
            }

            return true;
        }

        // Case 2: A custom row IS currently selected
        // Allow Cancel / Menu to pass through cleanly so closing/saving Settings works normally
        if (GRInputManager.IsOn(GRInputManager.Type.Cancel) ||
            GRInputManager.IsOn(GRInputManager.Type.Menu))
        {
            DeselectAllCustomRows(state);
            __instance.currentItemType = ControllerTypeIndex;
            return true;
        }

        // Navigate Up -> previous custom row or back to Controls
        if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
        {
            __instance.SD_MOVE?.Invoke();
            if (state.SelectedRowIndex > 0)
            {
                SelectCustomRow(__instance, state, state.SelectedRowIndex - 1);
            }
            else
            {
                DeselectAllCustomRows(state);
                FocusVanillaItem(__instance, ControllerTypeIndex);
            }
            __result = 0;
            return false;
        }

        // Navigate Down -> next custom row or next active vanilla item after Controls (or Default button)
        if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
        {
            __instance.SD_MOVE?.Invoke();
            if (state.SelectedRowIndex + 1 < state.Rows.Count)
            {
                SelectCustomRow(__instance, state, state.SelectedRowIndex + 1);
            }
            else
            {
                DeselectAllCustomRows(state);
                int nextItem = FindFirstActiveVanillaItemAfterControls(__instance);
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
