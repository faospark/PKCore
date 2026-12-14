using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Share.UI.Window;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Injects a translation-ready "Launcher" (Default / PSP) choice row into the Title Screen
/// Settings 2 menu (<see cref="UIConfig2Window"/>), allowing players to switch between the
/// default launcher and PSP launcher live without restarting the game.
/// </summary>
[HarmonyPatch]
public static class LauncherSettings2UiPatch
{
    private const string RowObjectName = "PKCore_LauncherStyleItem";
    private const int MaxVanillaItemIndex = (int)UIConfig2Window.ConfigItemType.MAX; // 4

    private sealed class WindowState
    {
        public GameObject RowObject;
        public UIConfig2WindowItem Item;
        public bool IsSelected;
    }

    private static readonly Dictionary<int, WindowState> _windowStates = new();

    private static bool IsTitleScreen => GameDetection.GetCurrentGame() == "Main";

    private static bool TryGetState(UIConfig2Window window, out WindowState state)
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

    private static GameObject FindTemplateItem(UIConfig2Window window)
    {
        if (window.ItemObjectList == null)
            return null;

        GameObject fallback = null;
        for (int i = 0; i < window.ItemObjectList.Length; i++)
        {
            GameObject candidate = window.ItemObjectList[i];
            if (candidate == null)
                continue;

            var comp = candidate.GetComponent<UIConfig2WindowItem>();
            if (comp != null && comp.SelectType == UIConfig2Window.ConfigItemSelectType.Arrow)
                return candidate;

            if (fallback == null)
                fallback = candidate;
        }

        return fallback;
    }

    private static void EnsureCustomRow(UIConfig2Window window)
    {
        if (window == null || window.Content == null || window.ItemObjectList == null)
            return;

        if (TryGetState(window, out var existing))
        {
            SyncRow(window, existing);
            return;
        }

        GameObject template = FindTemplateItem(window);
        if (template == null)
        {
            Plugin.Log.LogWarning("[LauncherSettings2UiPatch] Could not find a template row in UIConfig2Window.");
            return;
        }

        try
        {
            GameObject clone = UnityEngine.Object.Instantiate(template, window.Content);
            clone.name = RowObjectName;
            clone.transform.SetAsLastSibling();

            UIConfig2WindowItem item = clone.GetComponent<UIConfig2WindowItem>();
            if (item == null)
            {
                UnityEngine.Object.Destroy(clone);
                Plugin.Log.LogWarning("[LauncherSettings2UiPatch] Cloned row is missing UIConfig2WindowItem component.");
                return;
            }

            item.Init();
            item.SetSelect(false);

            var state = new WindowState
            {
                RowObject = clone,
                Item = item,
                IsSelected = false
            };

            _windowStates[window.GetInstanceID()] = state;
            SyncRow(window, state);

            Plugin.Log.LogInfo($"[LauncherSettings2UiPatch] Injected Launcher choice row into UIConfig2Window (SelectType={item.SelectType}).");
        }
        catch (Exception ex)
        {
            Plugin.Log.LogError($"[LauncherSettings2UiPatch] Failed to inject Launcher row: {ex}");
        }
    }

    private static void SyncRow(UIConfig2Window window, WindowState state)
    {
        if (window == null || state == null || state.RowObject == null || state.Item == null)
            return;

        bool shouldShow = IsTitleScreen;
        if (state.RowObject.activeSelf != shouldShow)
            state.RowObject.SetActive(shouldShow);

        if (!shouldShow)
        {
            if (state.IsSelected)
                DeselectRow(state);
            return;
        }

        int currentIdx = Plugin.Config?.PSPLauncher?.Value == true ? 1 : 0;
        string title = SettingsUiLocalization.Get("Launcher", "Launcher");
        string defaultLabel = SettingsUiLocalization.Get("Launcher.Default", "Default");
        string pspLabel = SettingsUiLocalization.Get("Launcher.PSP", "PSP");

        state.Item.SetLocalizeText(title);
        state.Item.SetNowText(string.Empty);

        if (state.Item.SelectType == UIConfig2Window.ConfigItemSelectType.Toggle)
        {
            state.Item.SetToggleText(new Il2CppStringArray(new[] { defaultLabel, pspLabel }));
            state.Item.SetToggleSelect(currentIdx);
            state.Item.SetToggleSelectCursor(state.IsSelected ? currentIdx : -1);
        }
        else
        {
            state.Item.arrowSelectMax = 3;
            state.Item.SetArrowMessageText(currentIdx == 1 ? pspLabel : defaultLabel);
            state.Item.SetArrowTypeArrowState(1, false, false);
            state.Item.SetArrowSelectCursor(state.IsSelected ? 0 : -1);
        }

        state.Item.SetSelect(state.IsSelected);

        if (state.IsSelected)
        {
            string desc = SettingsUiLocalization.Get(
                "Launcher.Description",
                "Switches between the default launcher and the PSP-inspired launcher.");
            SettingsUiLocalization.SetCustomTooltipText(window.TIPS_TEXT, desc);
        }
    }

    private static void SelectRow(UIConfig2Window window, WindowState state)
    {
        // Clear any active vanilla row / bottom button focus
        if (window.currentItemType < MaxVanillaItemIndex)
            window.SetItemInSelectCursor(window.currentItemType, -1);

        window.SetBottomButtonSelect(-1);
        window.SetItemSelect(-1);
        window.SelectConfigButtonType = UIConfig2Window.ConfigButtonType.NONE;

        state.IsSelected = true;
        SyncRow(window, state);
    }

    private static void DeselectRow(WindowState state)
    {
        if (state == null || state.Item == null)
            return;

        state.IsSelected = false;
        state.Item.SetSelect(false);
        if (state.Item.SelectType == UIConfig2Window.ConfigItemSelectType.Toggle)
            state.Item.SetToggleSelectCursor(-1);
        else
            state.Item.SetArrowSelectCursor(-1);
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
        EnsureCustomRow(__instance);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.SetLocalize))]
    [HarmonyPostfix]
    private static void SetLocalizePostfix(UIConfig2Window __instance)
    {
        if (TryGetState(__instance, out var state))
            SyncRow(__instance, state);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.Open))]
    [HarmonyPostfix]
    private static void OpenPostfix(UIConfig2Window __instance)
    {
        EnsureCustomRow(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectRow(state);
            SyncRow(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.CommandSetteing00))]
    [HarmonyPostfix]
    private static void CommandSetteing00Postfix(UIConfig2Window __instance)
    {
        EnsureCustomRow(__instance);
        if (TryGetState(__instance, out var state))
        {
            DeselectRow(state);
            SyncRow(__instance, state);
        }
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.SetItemSelect))]
    [HarmonyPostfix]
    private static void SetItemSelectPostfix(UIConfig2Window __instance, int index)
    {
        if (index >= 0 && TryGetState(__instance, out var state) && state.IsSelected)
            DeselectRow(state);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.CommandSetteing01))]
    [HarmonyPrefix]
    private static bool CommandSetteing01Prefix(UIConfig2Window __instance, ref int __result)
    {
        if (__instance == null || !__instance.IsOpen || !__instance.IsChoosable)
            return true;

        if (__instance.IsOpenCommonDialogWindow != null && __instance.IsOpenCommonDialogWindow.Invoke())
            return true;

        if (!IsTitleScreen || !TryGetState(__instance, out var state) || !state.RowObject.activeSelf)
            return true;

        int lastVanilla = FindLastActiveVanillaItem(__instance);

        // Case 1: Custom row is not yet selected
        if (!state.IsSelected)
        {
            // Moving Down from the last vanilla item -> land on our Launcher row
            if (lastVanilla >= 0 &&
                __instance.SelectConfigButtonType == UIConfig2Window.ConfigButtonType.NONE &&
                __instance.currentItemType == lastVanilla &&
                GRInputManager.IsRepeat(GRInputManager.Type.Down))
            {
                __instance.SD_MOVE?.Invoke();
                SelectRow(__instance, state);
                __result = 0;
                return false;
            }

            // Moving Up from the bottom Reset button -> land on our Launcher row
            if ((__instance.SelectConfigButtonType != UIConfig2Window.ConfigButtonType.NONE ||
                 __instance.currentItemType >= MaxVanillaItemIndex) &&
                GRInputManager.IsRepeat(GRInputManager.Type.Up))
            {
                __instance.SD_MOVE?.Invoke();
                SelectRow(__instance, state);
                __result = 0;
                return false;
            }

            return true;
        }

        // Case 2: Our Launcher row IS currently selected
        // Pass Cancel / Menu through so closing Settings 2 works normally
        if (GRInputManager.IsOn(GRInputManager.Type.Cancel) ||
            GRInputManager.IsOn(GRInputManager.Type.Menu))
        {
            DeselectRow(state);
            if (lastVanilla >= 0)
                __instance.currentItemType = (byte)lastVanilla;
            return true;
        }

        // Navigate Up -> back to last active vanilla item
        if (GRInputManager.IsRepeat(GRInputManager.Type.Up))
        {
            __instance.SD_MOVE?.Invoke();
            DeselectRow(state);
            FocusVanillaItem(__instance, lastVanilla);
            __result = 0;
            return false;
        }

        // Navigate Down -> bottom Reset button
        if (GRInputManager.IsRepeat(GRInputManager.Type.Down))
        {
            __instance.SD_MOVE?.Invoke();
            DeselectRow(state);
            FocusVanillaItem(__instance, MaxVanillaItemIndex);
            __result = 0;
            return false;
        }

        // Toggle Left / Right between Default (0) and PSP (1)
        if (GRInputManager.IsRepeat(GRInputManager.Type.Left) ||
            GRInputManager.IsRepeat(GRInputManager.Type.Right))
        {
            bool nextPsp = !(Plugin.Config?.PSPLauncher?.Value == true);
            __instance.SD_MOVE?.Invoke();
            PSPLauncherPatch.SetPSPLauncherEnabled(nextPsp);
            SyncRow(__instance, state);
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
