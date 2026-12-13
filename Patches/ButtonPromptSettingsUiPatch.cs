using System;
using System.Collections.Generic;
using HarmonyLib;
using Share.UI.Window;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Injects a "Button Prompts" Arrow selector row into the in-game Settings menu
/// (<see cref="UIConfigWindow"/>) right below Controls so players can cycle through
/// controller button prompt sets live without editing config files.
/// </summary>
[HarmonyPatch]
public class ButtonPromptSettingsUiPatch
{
    private const int ControllerTypeIndex = (int)UIConfigWindow.ConfigItemType.ControllerType; // 7
    private const int MaxVanillaItemIndex = (int)UIConfigWindow.ConfigItemType.MAX;            // 14 (Default button)
    private const string RowTitle = "Button Prompts";

    private sealed class CustomRowState
    {
        public GameObject RowObject;
        public UIConfigWindow.ConfigWindowItem Item;
        public bool IsSelected;
    }

    private static readonly Dictionary<int, CustomRowState> _windowStates = new();

    private static bool TryGetState(UIConfigWindow window, out CustomRowState state)
    {
        state = null;
        if (window == null)
            return false;

        if (_windowStates.TryGetValue(window.GetInstanceID(), out state) &&
            state != null &&
            state.RowObject != null &&
            state.Item != null)
        {
            return true;
        }

        state = null;
        return false;
    }

    private static void EnsureCustomRow(UIConfigWindow window)
    {
        if (window == null || window.Content == null || window.ItemObjectList == null)
            return;

        if (TryGetState(window, out var existing))
        {
            SyncRowVisibilityAndText(window, existing);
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
            GameObject clone = UnityEngine.Object.Instantiate(template, window.Content);
            clone.name = "PKCore_ButtonPromptsItem";

            // Position directly underneath Controls (ControllerType)
            if (window.ItemObjectList.Length > ControllerTypeIndex &&
                window.ItemObjectList[ControllerTypeIndex] != null)
            {
                int controlsSibling = window.ItemObjectList[ControllerTypeIndex].transform.GetSiblingIndex();
                clone.transform.SetSiblingIndex(controlsSibling + 1);
            }

            // Strip any secondary "now_*" text cloned from DisplayMode/Vsync if fallback template was used
            var item = new UIConfigWindow.ConfigWindowItem(clone);
            item.arrowSelectMax = 3; // Keep both left & right arrows visible for wrap-around cycling
            item.SetLocalizeText(RowTitle);
            item.SetSelect(false);
            item.SetArrowSelectCursor(-1);

            var state = new CustomRowState
            {
                RowObject = clone,
                Item = item,
                IsSelected = false
            };

            _windowStates[window.GetInstanceID()] = state;
            SyncRowVisibilityAndText(window, state);

            Plugin.Log.LogInfo("[ButtonPromptSettingsUiPatch] Injected 'Button Prompts' row into UIConfigWindow.");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[ButtonPromptSettingsUiPatch] Failed to inject Button Prompts row: {ex}");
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

    private static void SyncRowVisibilityAndText(UIConfigWindow window, CustomRowState state)
    {
        if (window == null || state == null || state.RowObject == null || state.Item == null)
            return;

        bool shouldShow = window.isActiveContent(ControllerTypeIndex);
        if (state.RowObject.activeSelf != shouldShow)
            state.RowObject.SetActive(shouldShow);

        if (!shouldShow && state.IsSelected)
        {
            state.IsSelected = false;
            state.Item.SetSelect(false);
            state.Item.SetArrowSelectCursor(-1);
        }

        int presetIdx = GlobalControllerPromptPatch.GetCurrentPresetIndex();
        string displayName = GlobalControllerPromptPatch.GetPresetDisplayName(presetIdx);

        state.Item.SetLocalizeText(RowTitle);
        state.Item.SetArrowMessageText(displayName);
        state.Item.SetArrowTypeArrowState(1, false, false);
        state.Item.SetItemNameColor(window.DefaultColor);
        state.Item.SetArrowMessageTextColor(window.DefaultColor);
    }

    private static void SelectCustomRow(UIConfigWindow window, CustomRowState state)
    {
        // Deselect any currently focused vanilla row / bottom button
        window.SetItemInSelectCursor(window.currentItemType, -1);
        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(-1);

        state.IsSelected = true;
        SyncRowVisibilityAndText(window, state);
        state.Item.SetSelect(true);
        state.Item.SetArrowSelectCursor(0);

        ScrollToCustomRow(window);
    }

    private static void DeselectCustomRow(CustomRowState state)
    {
        if (state == null)
            return;

        state.IsSelected = false;
        if (state.Item != null)
        {
            state.Item.SetSelect(false);
            state.Item.SetArrowSelectCursor(-1);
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

    private static void ScrollToCustomRow(UIConfigWindow window)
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
            return;
        }

        window.SelectConfigButtonType = UIConfigWindow.ConfigButtonType.NONE;
        var tuple = window.CurrentIndexAndNum((byte)targetItemType);
        window.currentIndex = tuple.Item1;
        window.select_num = tuple.Item2;

        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(targetItemType);
        window.SetItemInSelectCursor(targetItemType, window.currentIndex);
    }

    // -------------------------------------------------------------------------
    // Harmony Patches
    // -------------------------------------------------------------------------

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.Initialize))]
    [HarmonyPostfix]
    static void InitializePostfix(UIConfigWindow __instance)
    {
        EnsureCustomRow(__instance);
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.SetLocalize))]
    [HarmonyPostfix]
    static void SetLocalizePostfix(UIConfigWindow __instance)
    {
        if (TryGetState(__instance, out var state))
            SyncRowVisibilityAndText(__instance, state);
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.Open))]
    [HarmonyPostfix]
    static void OpenPostfix(UIConfigWindow __instance)
    {
        EnsureCustomRow(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectCustomRow(state);
            SyncRowVisibilityAndText(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.CommandSetteing00))]
    [HarmonyPostfix]
    static void CommandSetteing00Postfix(UIConfigWindow __instance)
    {
        EnsureCustomRow(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectCustomRow(state);
            SyncRowVisibilityAndText(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.SetItemSelect))]
    [HarmonyPostfix]
    static void SetItemSelectPostfix(UIConfigWindow __instance, int index)
    {
        if (!TryGetState(__instance, out var state) || !state.RowObject.activeSelf)
            return;

        if (index >= 0)
        {
            // Keep our custom row visually deselected whenever a vanilla item is selected
            if (state.IsSelected)
                DeselectCustomRow(state);

            // Vanilla SetItemSelect does not know about our inserted row below ControllerType,
            // so adjust the scroll position for items below ControllerType (+1 row height).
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

                // Account for our injected 1-unit row immediately after ControllerType
                unitsBefore += 1f;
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

        if (!TryGetState(__instance, out var state) || !state.RowObject.activeSelf)
            return true;

        // Case 1: Custom row is NOT selected yet — intercept Down from Controls or Up from the item below it
        if (!state.IsSelected)
        {
            if (__instance.currentItemType == ControllerTypeIndex &&
                GRInputManager.IsRepeat(GRInputManager.Type.Down))
            {
                __instance.SD_MOVE?.Invoke();
                SelectCustomRow(__instance, state);
                __result = 0;
                return false;
            }

            if (WouldUpFromCurrentLandOnControls(__instance) &&
                GRInputManager.IsRepeat(GRInputManager.Type.Up))
            {
                __instance.SD_MOVE?.Invoke();
                SelectCustomRow(__instance, state);
                __result = 0;
                return false;
            }

            return true;
        }

        // Case 2: Custom row IS currently selected
        // Allow Cancel / Menu to pass through cleanly so closing/saving Settings works normally
        if (GRInputManager.IsOn(GRInputManager.Type.Cancel) ||
            GRInputManager.IsOn(GRInputManager.Type.Menu))
        {
            DeselectCustomRow(state);
            __instance.currentItemType = ControllerTypeIndex;
            return true;
        }

        // Navigate Up -> back to Controls
        if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
        {
            __instance.SD_MOVE?.Invoke();
            DeselectCustomRow(state);
            FocusVanillaItem(__instance, ControllerTypeIndex);
            __result = 0;
            return false;
        }

        // Navigate Down -> next active item after Controls (or Default button)
        if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
        {
            __instance.SD_MOVE?.Invoke();
            DeselectCustomRow(state);
            int nextItem = FindFirstActiveVanillaItemAfterControls(__instance);
            FocusVanillaItem(__instance, nextItem);
            __result = 0;
            return false;
        }

        // Cycle Left / Right through Button Prompt presets
        bool left = GRInputManager.IsRepeat(GRInputManager.Type.Left);
        bool right = GRInputManager.IsRepeat(GRInputManager.Type.Right);
        if (left || right)
        {
            int count = GlobalControllerPromptPatch.PresetCount;
            int current = GlobalControllerPromptPatch.GetCurrentPresetIndex();
            int next = right
                ? (current + 1) % count
                : (current - 1 + count) % count;

            __instance.SD_MOVE?.Invoke();
            GlobalControllerPromptPatch.ApplyPresetByIndex(next);
            SyncRowVisibilityAndText(__instance, state);
            state.Item.SetSelect(true);
            state.Item.SetArrowSelectCursor(0);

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
