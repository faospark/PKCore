using System;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace PKCore.Patches;

/// <summary>
/// Adds virtual language pack selection to the launcher's Language Select screen (LauncherView / GSDTitleSelect)
/// without modifying the compiled TextMasterData.Lang enum or save-file language byte.
///
/// While the launcher language dialog is open and one or more packs exist in PKCore/Languages/:
/// - Press Q / E (or LB / RB) to cycle between the built-in game languages and installed custom packs.
/// - Confirming a custom pack activates it and passes its safe baseLanguage (default "en") to GSDTitleSelect.LangChange,
///   triggering a clean native reload of TextMasterData, fonts, and launcher UI.
/// - Confirming a built-in language clears the active custom pack so the game runs 100% vanilla.
/// </summary>
[HarmonyPatch]
public static class LauncherVirtualLanguagePatch
{
    private static int _virtualPackIndex = -1; // -1 = built-in language, 0..N-1 = CustomLanguagePackPatch.AvailablePacks
    private static bool _langMenuOpen;
    private static int _lastSeenSelectNo = -1;
    private static TextMeshProUGUI _virtualLabel;
    private static TextMeshProUGUI _hintLabel;

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.ChangeLanguage))]
    [HarmonyPostfix]
    private static void LauncherView_ChangeLanguage_Postfix(LauncherView __instance, bool toActive)
    {
        try
        {
            _langMenuOpen = toActive;
            _lastSeenSelectNo = -1;
            if (!toActive || __instance == null)
            {
                if (_virtualLabel != null) _virtualLabel.gameObject.SetActive(false);
                if (_hintLabel != null) _hintLabel.gameObject.SetActive(false);
                if (__instance?.languageName != null) __instance.languageName.enabled = true;
                return;
            }

            CustomLanguagePackPatch.RefreshAvailablePacks();
            if (CustomLanguagePackPatch.AvailablePacks.Count == 0)
            {
                _virtualPackIndex = -1;
                if (_virtualLabel != null) _virtualLabel.gameObject.SetActive(false);
                if (_hintLabel != null) _hintLabel.gameObject.SetActive(false);
                if (__instance.languageName != null) __instance.languageName.enabled = true;
                return;
            }

            int activeIdx = CustomLanguagePackPatch.GetCurrentPackIndex(); // 0 = off, 1..N = pack
            _virtualPackIndex = activeIdx > 0 ? activeIdx - 1 : -1;

            EnsureOverlayLabels(__instance);
            RefreshOverlay(__instance);
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LauncherVirtualLang] ChangeLanguage error: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(LauncherView), nameof(LauncherView.SelectLanguageName))]
    [HarmonyPostfix]
    private static void LauncherView_SelectLanguageName_Postfix(LauncherView __instance, byte selectNo)
    {
        if (!_langMenuOpen || __instance == null || CustomLanguagePackPatch.AvailablePacks.Count == 0)
            return;

        // First call after opening initializes the vanilla sprite index without overriding the active custom pack display.
        if (_lastSeenSelectNo == -1)
        {
            _lastSeenSelectNo = selectNo;
            RefreshOverlay(__instance);
            return;
        }

        // User pressed Left/Right to choose a built-in language -> leave virtual pack mode so native sprites show normally.
        if (selectNo != _lastSeenSelectNo)
        {
            _lastSeenSelectNo = selectNo;
            if (_virtualPackIndex >= 0)
            {
                _virtualPackIndex = -1;
            }
            EnsureOverlayLabels(__instance);
            RefreshOverlay(__instance);
        }
    }

    [HarmonyPatch(typeof(GSDTitleSelect), "Update")]
    [HarmonyPostfix]
    private static void GSDTitleSelect_Update_Postfix(GSDTitleSelect __instance)
    {
        if (!_langMenuOpen || __instance == null || __instance.launcherView == null)
            return;

        var packs = CustomLanguagePackPatch.AvailablePacks;
        if (packs.Count == 0)
            return;

        var view = __instance.launcherView;
        if (view.LanguageSelect == null || !view.LanguageSelect.activeInHierarchy)
        {
            _langMenuOpen = false;
            return;
        }

        int delta = 0;
        if (GRInputManager.IsOn(GRInputManager.Type.L1))
            delta = -1;
        else if (GRInputManager.IsOn(GRInputManager.Type.R1))
            delta = 1;

        if (delta == 0)
            return;

        int totalStates = packs.Count + 1; // index 0 -> -1 (built-in), 1..N -> 0..N-1 (packs)
        int state = (_virtualPackIndex + 1 + delta + totalStates) % totalStates;
        _virtualPackIndex = state - 1;

        EnsureOverlayLabels(view);
        RefreshOverlay(view);
    }

    [HarmonyPatch(typeof(GSDTitleSelect), "LangChange")]
    [HarmonyPrefix]
    private static void GSDTitleSelect_LangChange_Prefix(ref byte __0)
    {
        try
        {
            var packs = CustomLanguagePackPatch.AvailablePacks;
            if (_virtualPackIndex >= 0 && _virtualPackIndex < packs.Count)
            {
                var pack = packs[_virtualPackIndex];
                CustomLanguagePackPatch.SetActivePack(pack.FolderName, saveConfig: true);

                byte baseLangByte = (byte)CustomLanguagePackPatch.ParseBaseLanguageEnum(pack.Manifest?.BaseLanguage);
                __0 = baseLangByte;

                Plugin.Log.LogInfo(
                    $"[LauncherVirtualLang] Selected custom pack '{pack.Manifest?.DisplayName ?? pack.FolderName}' " +
                    $"(using base language byte {baseLangByte}).");
            }
            else if (CustomLanguagePackPatch.IsActive)
            {
                CustomLanguagePackPatch.SetActivePack("", saveConfig: true);
                Plugin.Log.LogInfo($"[LauncherVirtualLang] Switched to built-in language byte {__0}; deactivated custom pack.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.LogWarning($"[LauncherVirtualLang] LangChange prefix error: {ex.Message}");
        }
    }

    private static void EnsureOverlayLabels(LauncherView view)
    {
        if (view == null || view.LanguageSelect == null)
            return;

        if (_virtualLabel != null && _virtualLabel.gameObject != null &&
            _hintLabel != null && _hintLabel.gameObject != null)
            return;

        var template = view.langSelText;
        if (template == null)
            return;

        if (_virtualLabel == null && view.languageName != null)
        {
            var go = UnityEngine.Object.Instantiate(template.gameObject, view.languageName.transform.parent);
            go.name = "PKCore_VirtualLangLabel";
            _virtualLabel = go.GetComponent<TextMeshProUGUI>();
            if (_virtualLabel != null)
            {
                _virtualLabel.alignment = TextAlignmentOptions.Center;
                _virtualLabel.fontSize = Mathf.Max(28f, template.fontSize);
                _virtualLabel.color = new Color(1f, 0.9f, 0.55f, 1f);
                var rt = _virtualLabel.rectTransform;
                var nameRt = view.languageName.rectTransform;
                rt.anchorMin = nameRt.anchorMin;
                rt.anchorMax = nameRt.anchorMax;
                rt.pivot = nameRt.pivot;
                rt.anchoredPosition = nameRt.anchoredPosition;
                rt.sizeDelta = new Vector2(Mathf.Max(500f, nameRt.sizeDelta.x), Mathf.Max(60f, nameRt.sizeDelta.y));
            }
        }

        if (_hintLabel == null)
        {
            var go = UnityEngine.Object.Instantiate(template.gameObject, view.LanguageSelect.transform);
            go.name = "PKCore_VirtualLangHint";
            _hintLabel = go.GetComponent<TextMeshProUGUI>();
            if (_hintLabel != null)
            {
                _hintLabel.alignment = TextAlignmentOptions.Center;
                _hintLabel.fontSize = Mathf.Max(18f, template.fontSize * 0.65f);
                _hintLabel.color = new Color(0.85f, 0.85f, 0.85f, 0.9f);
                var rt = _hintLabel.rectTransform;
                rt.anchorMin = new Vector2(0.5f, 0.12f);
                rt.anchorMax = new Vector2(0.5f, 0.12f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(720f, 36f);
            }
        }
    }

    private static void RefreshOverlay(LauncherView view)
    {
        var packs = CustomLanguagePackPatch.AvailablePacks;
        bool isVirtual = _virtualPackIndex >= 0 && _virtualPackIndex < packs.Count;

        if (view.languageName != null)
            view.languageName.enabled = !isVirtual;

        if (_virtualLabel != null)
        {
            _virtualLabel.gameObject.SetActive(isVirtual);
            if (isVirtual)
            {
                var pack = packs[_virtualPackIndex];
                string displayName = !string.IsNullOrWhiteSpace(pack.Manifest?.DisplayName)
                    ? pack.Manifest.DisplayName
                    : pack.FolderName;
                _virtualLabel.text = displayName;
            }
        }

        if (_hintLabel != null)
        {
            _hintLabel.gameObject.SetActive(packs.Count > 0);
            string currentMode = isVirtual
                ? $"Custom Pack ({_virtualPackIndex + 1}/{packs.Count})"
                : "Built-in Language";
            _hintLabel.text = $"[L1 / R1] Switch Custom Pack  •  {currentMode}";
        }
    }
}
