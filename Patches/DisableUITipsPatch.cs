using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Disables the UITips UI element (UI_Root/UI_Canvas_Root/UITips/) during battles.
/// This hides the control/button tips overlay shown in Suikoden 1 and 2 battles,
/// while keeping UITips visible whenever the in-game Manual (UIManual) is open.
/// </summary>
public static class DisableUITipsPatch
{
    private static bool _isProcessing = false;
    private static readonly HashSet<int> _openManualIds = new();

    public static void Initialize(Harmony harmony)
    {
        harmony.PatchAll(typeof(DisableUITipsPatch));
    }

    /// <summary>
    /// Only suppress UITips while in an active battle in Suikoden 1 or 2,
    /// and never while viewing the Manual.
    /// </summary>
    private static bool ShouldDisable()
    {
        if (_openManualIds.Count > 0)
            return false;

        if (Plugin.Config == null || !Plugin.Config.DisableUITips.Value)
            return false;

        if (GameDetection.IsGSD1())
            return BattleCameraZoomPatch.IsInBattleS1();

        if (GameDetection.IsGSD2())
            return BattleCameraZoomPatch.IsInBattleS2();

        return false;
    }

    private static void EnsureUITipsVisible(UIManual manual)
    {
        if (_isProcessing)
            return;

        try
        {
            _isProcessing = true;

            Canvas rootCanvas = manual != null ? manual.GetComponentInParent<Canvas>()?.rootCanvas : null;
            Transform manualRoot = null;
            if (manual != null && rootCanvas != null)
            {
                manualRoot = manual.transform;
                while (manualRoot.parent != null && manualRoot.parent != rootCanvas.transform)
                    manualRoot = manualRoot.parent;

                if (manualRoot.parent != rootCanvas.transform)
                    manualRoot = null;
            }

            var allTips = UnityEngine.Object.FindObjectsOfType<UITips>(true);
            if (allTips == null)
                return;

            foreach (var tips in allTips)
            {
                if (tips == null || tips.gameObject == null)
                    continue;

                if (!tips.gameObject.activeSelf)
                {
                    tips.gameObject.SetActive(true);
                    if (Plugin.Config != null && Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo("[DisableUITips] Re-enabled UITips while viewing Manual");
                }

                if (!tips.IsTipsOpented)
                {
                    tips.OpenTips();
                }

                if (rootCanvas != null && manualRoot != null &&
                    tips.transform.parent == rootCanvas.transform &&
                    tips.transform.GetSiblingIndex() < manualRoot.GetSiblingIndex())
                {
                    tips.transform.SetSiblingIndex(manualRoot.GetSiblingIndex());
                    if (Plugin.Config != null && Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo("[DisableUITips] Raised UITips above Manual in UI_Canvas_Root");
                }
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    private static void ReapplyBattleSuppressionIfNeeded()
    {
        if (_isProcessing || !ShouldDisable())
            return;

        try
        {
            _isProcessing = true;

            var allTips = UnityEngine.Object.FindObjectsOfType<UITips>(true);
            if (allTips == null)
                return;

            foreach (var tips in allTips)
            {
                if (tips == null || tips.gameObject == null || !tips.gameObject.activeSelf)
                    continue;

                Transform parent = tips.transform.parent;
                if (parent != null && (parent.name == "UI_Canvas_Root" || parent.name.StartsWith("UI_Canvas_Root")))
                {
                    tips.gameObject.SetActive(false);
                    if (Plugin.Config != null && Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo("[DisableUITips] Re-disabled UITips after closing Manual in battle");
                }
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    [HarmonyPatch(typeof(UIManual), nameof(UIManual.OnEnable))]
    [HarmonyPostfix]
    public static void UIManual_OnEnable_Postfix(UIManual __instance)
    {
        if (__instance == null)
            return;

        _openManualIds.Add(__instance.GetInstanceID());
        EnsureUITipsVisible(__instance);
    }

    [HarmonyPatch(typeof(UIManual), nameof(UIManual.OnDisable))]
    [HarmonyPostfix]
    public static void UIManual_OnDisable_Postfix(UIManual __instance)
    {
        if (__instance == null)
            return;

        _openManualIds.Remove(__instance.GetInstanceID());
        ReapplyBattleSuppressionIfNeeded();
    }

    [HarmonyPatch(typeof(UIManual), nameof(UIManual.OnDestroy))]
    [HarmonyPostfix]
    public static void UIManual_OnDestroy_Postfix(UIManual __instance)
    {
        if (__instance == null)
            return;

        _openManualIds.Remove(__instance.GetInstanceID());
        ReapplyBattleSuppressionIfNeeded();
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
    [HarmonyPostfix]
    public static void GameObject_SetActive_Postfix(GameObject __instance, bool value)
    {
        if (_isProcessing || !value || !ShouldDisable())
            return;

        try
        {
            _isProcessing = true;

            // Direct activation of UITips
            if (__instance.name == "UITips" || __instance.name == "UITips(Clone)")
            {
                Transform parent = __instance.transform.parent;
                if (parent != null && (parent.name == "UI_Canvas_Root" || parent.name.StartsWith("UI_Canvas_Root")))
                {
                    __instance.SetActive(false);
                    if (Plugin.Config.DetailedLogs.Value)
                        Plugin.Log.LogInfo("[DisableUITips] Disabled UITips on direct activation");
                    return;
                }
            }
            // Activation of UI_Canvas_Root parent
            else if (__instance.name == "UI_Canvas_Root" || __instance.name.StartsWith("UI_Canvas_Root"))
            {
                for (int i = 0; i < __instance.transform.childCount; i++)
                {
                    Transform child = __instance.transform.GetChild(i);
                    if (child.name == "UITips" || child.name.StartsWith("UITips"))
                    {
                        if (child.gameObject.activeSelf)
                        {
                            child.gameObject.SetActive(false);
                            if (Plugin.Config.DetailedLogs.Value)
                                Plugin.Log.LogInfo("[DisableUITips] Disabled UITips child on UI_Canvas_Root activation");
                        }
                    }
                }
            }
            // Activation of UI_Root parent
            else if (__instance.name == "UI_Root" || __instance.name.StartsWith("UI_Root"))
            {
                Transform canvasRoot = __instance.transform.Find("UI_Canvas_Root");
                if (canvasRoot != null)
                {
                    for (int i = 0; i < canvasRoot.childCount; i++)
                    {
                        Transform child = canvasRoot.GetChild(i);
                        if (child.name == "UITips" || child.name.StartsWith("UITips"))
                        {
                            if (child.gameObject.activeSelf)
                            {
                                child.gameObject.SetActive(false);
                                if (Plugin.Config.DetailedLogs.Value)
                                    Plugin.Log.LogInfo("[DisableUITips] Disabled UITips child on UI_Root activation");
                            }
                        }
                    }
                }
            }
        }
        finally
        {
            _isProcessing = false;
        }
    }

    [HarmonyPatch(typeof(UITips), nameof(UITips.OpenTips))]
    [HarmonyPrefix]
    public static bool UITips_OpenTips_Prefix(UITips __instance)
    {
        if (ShouldDisable())
        {
            if (__instance != null && __instance.gameObject != null && __instance.gameObject.activeSelf)
            {
                __instance.gameObject.SetActive(false);
            }
            return false;
        }

        if (__instance != null && __instance.gameObject != null && !__instance.gameObject.activeSelf)
        {
            bool prevProcessing = _isProcessing;
            try
            {
                _isProcessing = true;
                __instance.gameObject.SetActive(true);
            }
            finally
            {
                _isProcessing = prevProcessing;
            }
        }

        return true;
    }

    [HarmonyPatch(typeof(UITips), "Update")]
    [HarmonyPrefix]
    public static bool UITips_Update_Prefix(UITips __instance)
    {
        if (ShouldDisable())
        {
            if (__instance != null && __instance.gameObject != null && __instance.gameObject.activeSelf)
            {
                __instance.gameObject.SetActive(false);
            }
            return false;
        }

        return true;
    }
}
