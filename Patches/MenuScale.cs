extern alias GSD1;

using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ShareUI.Menu;
using ShareUI.Battle;
using Share.UI.Window;
using DG.Tweening;

namespace PKCore.Patches;

/// <summary>
/// Patches to apply custom scaling and positioning to UI menu elements
/// Hooks into both UIMainTopMenu and UIMainItemMenu OpenWindow to apply transformations
/// </summary>
public class MenuScalePatch
{
    private const string S1PartyChangeContainerName = "S1_PartyChange_ScaleRoot";
    private static bool _inS1PartyChange;
    private static readonly Dictionary<int, (Vector3 scale, Vector3 pos)> _originalTransforms = new();

    private static void ApplyOrRestoreTransform(
        Transform target,
        Vector3 scaledScale,
        Vector3? scaledPosition,
        bool enabled,
        bool animate = true)
    {
        if (target == null)
            return;

        int id = target.GetInstanceID();
        if (enabled)
        {
            if (!_originalTransforms.ContainsKey(id))
                _originalTransforms[id] = (target.localScale, target.localPosition);

            target.DOKill();
            if (animate)
            {
                target.DOScale(scaledScale, 0.2f).SetEase(Ease.OutCubic);
                if (scaledPosition.HasValue)
                    target.DOLocalMove(scaledPosition.Value, 0.2f).SetEase(Ease.OutCubic);
            }
            else
            {
                target.localScale = scaledScale;
                if (scaledPosition.HasValue)
                    target.localPosition = scaledPosition.Value;
            }
        }
        else if (_originalTransforms.TryGetValue(id, out var orig))
        {
            target.DOKill();
            if (animate)
            {
                target.DOScale(orig.scale, 0.2f).SetEase(Ease.OutCubic);
                if (scaledPosition.HasValue)
                    target.DOLocalMove(orig.pos, 0.2f).SetEase(Ease.OutCubic);
            }
            else
            {
                target.localScale = orig.scale;
                if (scaledPosition.HasValue)
                    target.localPosition = orig.pos;
            }
        }
    }

    /// <summary>
    /// Applies or restores Scaled-Down Menu live immediately when toggled in Settings.
    /// </summary>
    public static void ApplyLive()
    {
        bool enabled = IsScaledDownMenuEnabled();

        var uiCanvasRootObj = GameObject.Find("UI_Canvas_Root");
        if (uiCanvasRootObj != null)
            ApplyMenuTransformationsToCanvasRoot(uiCanvasRootObj.transform, enabled);

        if (GameDetection.IsMain())
            ApplyLauncherConfigScaling();
    }

    /// <summary>
    /// Shared method to apply menu transformations
    /// </summary>
    private static void ApplyMenuTransformations(GameObject menuObject, string menuType)
    {
        bool enabled = IsScaledDownMenuEnabled();
        if (!enabled)
            return;

        // Navigate to UI_Set: UIMainMenu -> UI_Canvas_Root -> UIMainMenu(Clone) -> UI_Set
        // First go up to UI_Canvas_Root
        Transform uiCanvasRoot = menuObject.transform.parent;
        // In battle, the parent might be different or we might be deeper. 
        // Let's try to find UI_Canvas_Root by name if parent is not it.
        if (uiCanvasRoot == null || uiCanvasRoot.name != "UI_Canvas_Root")
        {
            Transform current = menuObject.transform;
            while (current.parent != null)
            {
                if (current.parent.name == "UI_Canvas_Root")
                {
                    uiCanvasRoot = current.parent;
                    break;
                }
                current = current.parent;
            }
        }

        if (uiCanvasRoot == null)
        {
            Plugin.Log.LogWarning($"[MenuScale] Could not find UI_Canvas_Root for {menuObject.name}");
            return;
        }

        ApplyMenuTransformationsToCanvasRoot(uiCanvasRoot, enabled);
    }

    private static void ApplyMenuTransformationsToCanvasRoot(Transform uiCanvasRoot, bool enabled)
    {
        if (uiCanvasRoot == null)
            return;

        // Apply transformations to elements directly under UI_Canvas_Root

        // Header: Apply scale and position
        Transform header = uiCanvasRoot.Find("UI_Com_Header(Clone)") ?? uiCanvasRoot.Find("UI_Com_Header");
        ApplyOrRestoreTransform(header, new Vector3(0.8f, 0.8f, 1f), new Vector3(194.4f, 108f, 0f), enabled);

        // BackLog: Apply scale and position to Set01 child
        Transform backLog = uiCanvasRoot.Find("UI_Com_BackLog01(Clone)") ?? uiCanvasRoot.Find("UI_Com_BackLog01");
        if (backLog != null)
            ApplyOrRestoreTransform(backLog.Find("Set01"), new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 86.4f, 0f), enabled);

        // Config: Apply scale and position (handles both 01 and 02)
        Transform config01 = uiCanvasRoot.Find("UI_Config_01(Clone)") ?? uiCanvasRoot.Find("UI_Config_01");
        ApplyOrRestoreTransform(config01, new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 86.4f, 0f), enabled);

        Transform config02 = uiCanvasRoot.Find("UI_Config_02(Clone)") ?? uiCanvasRoot.Find("UI_Config_02");
        ApplyOrRestoreTransform(config02, new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 86.4f, 0f), enabled);

        // Battle Result: Apply scale and position to Result_layout child
        Transform battleresult = uiCanvasRoot.Find("UI_Battle_Result_Main(Clone)") ?? uiCanvasRoot.Find("UI_Battle_Result_Main");
        if (battleresult != null)
            ApplyOrRestoreTransform(battleresult.Find("Result_layout"), new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 86.4f, 0f), enabled);

        // Now look for UIMainMenu(Clone) -> UI_Set for specific menu items
        Transform uiMainMenuClone = uiCanvasRoot.Find("UIMainMenu(Clone)");
        if (uiMainMenuClone != null)
        {
            Transform uiSet = uiMainMenuClone.Find("UI_Set");
            if (uiSet != null)
            {
                // TopMenu: Apply scale only (no position change)
                ApplyOrRestoreTransform(uiSet.Find("TopMenu"), new Vector3(0.8f, 0.8f, 1f), null, enabled);

                // Other menus: Apply both scale and position
                string[] menuNames = { "ItemMenu", "EmblemMenu", "Equipment_Set", "State_Set", "Formation_Set" };
                foreach (string menuName in menuNames)
                {
                    ApplyOrRestoreTransform(uiSet.Find(menuName), new Vector3(0.8f, 0.8f, 1f), new Vector3(0f, 75.6f, 0f), enabled);
                }

                // Handle Formation_Set's Set_01 child after parent transformations
                Transform formationSet = uiSet.Find("Formation_Set");
                if (formationSet != null)
                {
                    Transform set01 = formationSet.Find("Set_01");
                    if (set01 != null)
                        ApplyOrRestoreTransform(set01, set01.localScale, new Vector3(0f, -162f, 0f), enabled);
                }

                // Footer Container: Apply scale and position to UI_Com_Footer/Img_Bg/Container
                Transform footerPath = uiSet.Find("UI_Com_Footer");
                if (footerPath != null)
                {
                    Transform imgBg = footerPath.Find("Img_Bg");
                    if (imgBg != null)
                        ApplyOrRestoreTransform(imgBg.Find("Container"), new Vector3(0.8f, 0.8f, 1f), new Vector3(-171.5999f, 0f, 0f), enabled);
                }
            }
        }

        // Suikoden 1 Party Change (Add/Remove) wrapper container — scales Q_window_c list windows
        // via parent Transform without mutating win.ui.rect.localScale or Q_window_c.SetFrameXY math.
        Transform s1PartyContainer = uiCanvasRoot.Find(S1PartyChangeContainerName);
        if (s1PartyContainer != null)
            ApplyS1PartyContainerTransform(s1PartyContainer, enabled);
    }

    private static void ApplyS1PartyContainerTransform(Transform container, bool enabled)
    {
        if (container == null)
            return;

        container.localScale = enabled ? new Vector3(0.8f, 0.8f, 1f) : Vector3.one;
        container.localPosition = enabled ? new Vector3(0f, 75.6f, 0f) : Vector3.zero;
    }

    private static Transform GetOrCreateS1PartyChangeContainer(Transform uiCanvasRoot, bool enabled)
    {
        if (uiCanvasRoot == null)
            return null;

        Transform existing = uiCanvasRoot.Find(S1PartyChangeContainerName);
        if (existing != null)
        {
            ApplyS1PartyContainerTransform(existing, enabled);
            return existing;
        }

        var go = new GameObject(S1PartyChangeContainerName);
        var rect = go.AddComponent<RectTransform>();
        rect.SetParent(uiCanvasRoot, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.zero;
        ApplyS1PartyContainerTransform(rect, enabled);
        return rect;
    }

    [HarmonyPatch(typeof(GSD1::Teventf4_c), nameof(GSD1::Teventf4_c.member_entry01))]
    [HarmonyPrefix]
    public static void Teventf4_member_entry01_Prefix() => _inS1PartyChange = true;

    [HarmonyPatch(typeof(GSD1::Teventf4_c), nameof(GSD1::Teventf4_c.member_entry01))]
    [HarmonyFinalizer]
    public static void Teventf4_member_entry01_Finalizer() => _inS1PartyChange = false;

    [HarmonyPatch(typeof(GSD1::Teventf4_c), nameof(GSD1::Teventf4_c.member_eliminate01))]
    [HarmonyPrefix]
    public static void Teventf4_member_eliminate01_Prefix() => _inS1PartyChange = true;

    [HarmonyPatch(typeof(GSD1::Teventf4_c), nameof(GSD1::Teventf4_c.member_eliminate01))]
    [HarmonyFinalizer]
    public static void Teventf4_member_eliminate01_Finalizer() => _inS1PartyChange = false;

    [HarmonyPatch(typeof(GSD1::Q_window_c), nameof(GSD1::Q_window_c.QCreateWindowLocalize))]
    [HarmonyPostfix]
    public static void Q_window_c_QCreateWindowLocalize_Postfix(GSD1::WIN __result)
    {
        if (!_inS1PartyChange || __result == null || __result.ui == null)
            return;

        Transform uiTransform = __result.ui.transform;
        if (uiTransform == null || uiTransform.parent == null)
            return;

        Transform container = GetOrCreateS1PartyChangeContainer(uiTransform.parent, IsScaledDownMenuEnabled());
        if (container != null)
            uiTransform.SetParent(container, false);
    }
    
    /// <summary>
    /// Patch for GameObject.SetActive to catch menu activations
    /// This approach catches UI elements when they become active, providing broader coverage
    /// </summary>
    [HarmonyPatch(typeof(GameObject), nameof(GameObject.SetActive))]
    [HarmonyPostfix]
    public static void GameObject_SetActive_Postfix(GameObject __instance, bool value)
    {
        // Only process when activating (not deactivating)
        if (!value) return;
        
        // Check configuration setting first
        string menuScaleSetting = Plugin.Config.ScaledDownMenu.Value.ToLower();
        if (menuScaleSetting != "true") return;
        
        // Check if this is a UI object we care about
        string objectName = __instance.name;
        
        bool isTargetUI = objectName.Contains("UIMainMenu") || 
                         objectName.Contains("UI_Battle_Result") ||
                         objectName.Contains("UI_Com_Header") ||
                         objectName.Contains("UI_Com_BackLog") ||
                         objectName.Contains("UI_Config_01") ||
                         objectName.Contains("UI_Config_02") ||
                         objectName.Contains("UI_Com_Footer") ||
                         objectName.StartsWith("TopMenu") ||
                         objectName.StartsWith("ItemMenu") ||
                         objectName.StartsWith("EmblemMenu") ||
                         objectName.StartsWith("Equipment_Set") ||
                         objectName.StartsWith("State_Set") ||
                         objectName.StartsWith("Formation_Set") ||
                         objectName == "Set_01" ||
                         (objectName == "Container" && IsFooterContainer(__instance));
        
        if (!isTargetUI) return;
        
        if (Plugin.Config.DetailedLogs.Value)
        {
            Plugin.Log.LogInfo($"[MenuScale] Detected UI activation: {objectName}");
        }
        
        // Apply transformations directly
        ApplyMenuTransformations(__instance, objectName);
    }
    
    /// <summary>
    /// Scales launcher config and language-select windows when LauncherView initializes.
    /// Replaces per-frame GameObject.Find polling.
    /// </summary>
    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.Initialize))]
    [HarmonyPostfix]
    public static void LauncherView_Initialize_Postfix(LauncherView __instance)
    {
        ApplyLauncherConfigScaling(__instance);
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.LangWindowFade))]
    [HarmonyPrefix]
    public static void LauncherView_LangWindowFade_Prefix(LauncherView __instance)
    {
        if (__instance == null || !IsScaledDownMenuEnabled()) return;
        if (__instance.langWindowCG != null)
        {
            ApplyLauncherWindowTransform(__instance.langWindowCG.transform);
        }
        else
        {
            ApplyLauncherConfigScaling(__instance);
        }
    }

    [HarmonyPatch(typeof(UIConfigWindow), nameof(UIConfigWindow.Open))]
    [HarmonyPostfix]
    public static void UIConfigWindow_Open_Postfix(UIConfigWindow __instance)
    {
        if (__instance == null || !IsScaledDownMenuEnabled() || !GameDetection.IsMain()) return;
        ApplyLauncherWindowTransform(__instance.transform);
    }

    [HarmonyPatch(typeof(UIConfig2Window), nameof(UIConfig2Window.Open))]
    [HarmonyPostfix]
    public static void UIConfig2Window_Open_Postfix(UIConfig2Window __instance)
    {
        if (__instance == null || !IsScaledDownMenuEnabled() || !GameDetection.IsMain()) return;
        ApplyLauncherWindowTransform(__instance.transform);
    }

    /// <summary>
    /// Counter-scales UIManual back to full-screen when opened in-game as a child of a scaled-down
    /// Settings window (UI_Config_01/02), while leaving Title Screen / unscaled parents untouched.
    /// </summary>
    [HarmonyPatch(typeof(UIManual), nameof(UIManual.OnEnable))]
    [HarmonyPostfix]
    public static void UIManual_OnEnable_Postfix(UIManual __instance)
    {
        EnsureManualFullScreen(__instance);
    }

    [HarmonyPatch(typeof(UIManual), nameof(UIManual.Setup))]
    [HarmonyPostfix]
    public static void UIManual_Setup_Postfix(UIManual __instance)
    {
        EnsureManualFullScreen(__instance);
    }

    [HarmonyPatch(typeof(UIManual), nameof(UIManual.OnDisable))]
    [HarmonyPostfix]
    public static void UIManual_OnDisable_Postfix(UIManual __instance)
    {
        if (__instance == null) return;
        __instance.transform.localScale = Vector3.one;
        __instance.transform.localPosition = Vector3.zero;
    }

    private static void EnsureManualFullScreen(UIManual manual)
    {
        if (manual == null) return;

        Transform t = manual.transform;
        Transform parent = t.parent;
        Canvas rootCanvas = manual.GetComponentInParent<Canvas>()?.rootCanvas;

        if (!IsScaledDownMenuEnabled() || parent == null || rootCanvas == null || parent == rootCanvas.transform)
        {
            t.localScale = Vector3.one;
            t.localPosition = Vector3.zero;
            return;
        }

        Vector3 parentLossy = parent.lossyScale;
        Vector3 canvasLossy = rootCanvas.transform.lossyScale;
        if (Mathf.Abs(canvasLossy.x) < 0.0001f || Mathf.Abs(canvasLossy.y) < 0.0001f)
            return;

        float relScaleX = parentLossy.x / canvasLossy.x;
        float relScaleY = parentLossy.y / canvasLossy.y;

        if (relScaleX > 0.01f && relScaleY > 0.01f &&
            (Mathf.Abs(relScaleX - 1f) > 0.01f || Mathf.Abs(relScaleY - 1f) > 0.01f))
        {
            t.localScale = new Vector3(1f / relScaleX, 1f / relScaleY, 1f);
            t.position = rootCanvas.transform.position;
        }
        else
        {
            t.localScale = Vector3.one;
            t.localPosition = Vector3.zero;
        }
    }

    private static bool IsScaledDownMenuEnabled()
    {
        return Plugin.Config?.ScaledDownMenu?.Value?.Equals("true", System.StringComparison.OrdinalIgnoreCase) == true;
    }

    private static void ApplyLauncherWindowTransform(Transform windowTransform)
    {
        if (windowTransform == null) return;
        bool enabled = IsScaledDownMenuEnabled();
        ApplyOrRestoreTransform(
            windowTransform,
            new Vector3(0.8f, 0.8f, 1f),
            new Vector3(windowTransform.localPosition.x, 86.4f, windowTransform.localPosition.z),
            enabled,
            animate: false);
    }

    /// <summary>
    /// Applies or restores config/lang-select scaling for the LauncherView UI hierarchy.
    /// </summary>
    public static void ApplyLauncherConfigScaling(LauncherView launcherView = null)
    {
        if (launcherView != null)
        {
            if (launcherView.uiConfigWindow != null)
                ApplyLauncherWindowTransform(launcherView.uiConfigWindow.transform);
            if (launcherView.uiConfig2Window != null)
                ApplyLauncherWindowTransform(launcherView.uiConfig2Window.transform);
            if (launcherView.langWindowCG != null)
                ApplyLauncherWindowTransform(launcherView.langWindowCG.transform);

            Transform canvas = launcherView.transform.Find("Launcher_Root_UI/UI_Canvas") ?? launcherView.transform;
            ApplyLauncherCanvasChildren(canvas);
            return;
        }

        if (!GameDetection.IsMain()) return;
        var launcherCanvas = GameObject.Find("Launcher_Root_Variant(Clone)/Launcher_Root_UI/UI_Canvas");
        if (launcherCanvas != null)
            ApplyLauncherCanvasChildren(launcherCanvas.transform);
    }

    private static void ApplyLauncherCanvasChildren(Transform launcherCanvas)
    {
        if (launcherCanvas == null) return;

        var config01 = launcherCanvas.Find("UI_Config_01") ?? launcherCanvas.Find("UI_Config_01(Clone)");
        ApplyLauncherWindowTransform(config01);

        var config02 = launcherCanvas.Find("UI_Config_02") ?? launcherCanvas.Find("UI_Config_02(Clone)");
        ApplyLauncherWindowTransform(config02);

        var langSelect = launcherCanvas.Find("LangSelectWindow") ?? launcherCanvas.Find("LangSelectWindow(Clone)");
        ApplyLauncherWindowTransform(langSelect);
    }

    /// <summary>
    /// Check if a Container object is the footer container we care about
    /// </summary>
    private static bool IsFooterContainer(GameObject container)
    {
        // Check if this Container is in the footer hierarchy:
        // UI_Com_Footer/Img_Bg/Container
        Transform parent = container.transform.parent;
        if (parent != null && parent.name == "Img_Bg")
        {
            Transform grandparent = parent.parent;
            return grandparent != null && grandparent.name == "UI_Com_Footer";
        }
        return false;
    }
}
