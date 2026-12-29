extern alias GSD1;
extern alias GSD2;

using System;
using HarmonyLib;
using Share.UI;
using ShareUI.Menu;
using TMPro;
using UnityEngine;

namespace PKCore.Patches
{
    /// <summary>
    /// Displays the live recruited Stars of Destiny count (e.g. "★ 42/108")
    /// directly below the potch text in the in-game menu header (Share.UI.UIHeader).
    /// </summary>
    public static class MenuRecruitCountPatch
    {
        private const string RecruitTextObjectName = "PK_RecruitCountText";
        private const string HqLevelTextObjectName = "PK_HqLevelText";

        private static bool s_isMainMenuOpen;
        private static UIHeader s_lastHeader;

        [HarmonyPatch(typeof(UIMainMenu), nameof(UIMainMenu.Open))]
        [HarmonyPostfix]
        public static void UIMainMenu_Open_Postfix()
        {
            s_isMainMenuOpen = true;
            if (s_lastHeader != null)
                UpdateRecruitText(s_lastHeader);
        }

        [HarmonyPatch(typeof(UIMainMenu), nameof(UIMainMenu.Close))]
        [HarmonyPostfix]
        public static void UIMainMenu_Close_Postfix()
        {
            s_isMainMenuOpen = false;
            HideRecruitText(s_lastHeader);
        }

        [HarmonyPatch(typeof(UIHeader), nameof(UIHeader.SetTextMessage))]
        [HarmonyPostfix]
        public static void UIHeader_SetTextMessage_Postfix(UIHeader __instance)
        {
            s_lastHeader = __instance;
            UpdateRecruitText(__instance);
        }

        [HarmonyPatch(typeof(UIHeader), nameof(UIHeader.Open))]
        [HarmonyPostfix]
        public static void UIHeader_Open_Postfix(UIHeader __instance)
        {
            s_lastHeader = __instance;
            UpdateRecruitText(__instance);
        }

        [HarmonyPatch(typeof(UIHeader), nameof(UIHeader.Close))]
        [HarmonyPostfix]
        public static void UIHeader_Close_Postfix(UIHeader __instance)
        {
            HideRecruitText(__instance);
        }

        private static int GetCurrentRecruitCount()
        {
            try
            {
                if (GameDetection.IsGSD1())
                {
                    int count = GSD1::Event_c.get_member_sum();
                    return Math.Clamp(count, 0, 108);
                }

                if (GameDetection.IsGSD2())
                {
                    int count = GSD2::G2_SYS.Mem108Chk(1);
                    return Math.Clamp(count, 0, 108);
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"[MenuRecruitCount] Failed to read recruit count: {ex.Message}");
            }

            return -1;
        }

        private static int GetCurrentCastleLevel()
        {
            try
            {
                if (GameDetection.IsGSD1())
                {
                    var gameWork = GSD1::OldSrcBase.global_work?.game_work;
                    return gameWork?.shiro_data != null ? gameWork.shiro_data.level : 0;
                }

                if (GameDetection.IsGSD2())
                {
                    var gw = GSD2::OldSrcBase.game_work;
                    return gw?.game_data != null ? (int)gw.game_data.base_lv : 0;
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug($"[MenuRecruitCount] Failed to read castle level: {ex.Message}");
            }

            return 0;
        }

        private static string GetLocalizedHqLevelText(int level)
        {
            try
            {
                return TextMasterData.CurrentLanguage switch
                {
                    TextMasterData.Lang.Japanese => $"本拠地 Lv.{level}",
                    TextMasterData.Lang.French => $"QG Niv.{level}",
                    TextMasterData.Lang.Italian => $"QG Lv.{level}",
                    TextMasterData.Lang.German => $"HQ Lv.{level}",
                    TextMasterData.Lang.Spanish => $"CG Nv.{level}",
                    TextMasterData.Lang.ChineseZhHant => $"據點 Lv.{level}",
                    TextMasterData.Lang.ChineseZhHans => $"据点 Lv.{level}",
                    _ => $"HQ Lv.{level}"
                };
            }
            catch
            {
                return $"HQ Lv.{level}";
            }
        }

        private static void HideRecruitText(UIHeader header)
        {
            if (header == null || header.moneyText == null)
                return;

            Transform parent = header.moneyText.transform.parent;
            if (parent == null)
                return;

            Transform existing = parent.Find(RecruitTextObjectName);
            if (existing != null)
                existing.gameObject.SetActive(false);

            Transform existingHq = parent.Find(HqLevelTextObjectName);
            if (existingHq != null)
                existingHq.gameObject.SetActive(false);
        }

        private static TextMeshProUGUI GetOrCreateRow(Transform parent, string name, TextMeshProUGUI refTmp, out RectTransform dstRect)
        {
            Transform existing = parent.Find(name);
            TextMeshProUGUI tmp;

            if (existing != null)
            {
                tmp = existing.GetComponent<TextMeshProUGUI>();
                dstRect = existing.GetComponent<RectTransform>();
            }
            else
            {
                GameObject go = new GameObject(name);
                go.layer = refTmp.gameObject.layer;
                go.transform.SetParent(parent, false);

                dstRect = go.AddComponent<RectTransform>();
                tmp = go.AddComponent<TextMeshProUGUI>();
                tmp.raycastTarget = false;
                tmp.enableWordWrapping = false;
                tmp.enableAutoSizing = false;
            }

            return tmp;
        }

        private static float GetRenderedFontSize(TextMeshProUGUI refTmp)
        {
            if (refTmp.enableAutoSizing)
            {
                try
                {
                    refTmp.ForceMeshUpdate();
                    if (refTmp.textInfo != null && refTmp.textInfo.characterCount > 0)
                    {
                        float rendered = refTmp.textInfo.characterInfo[0].pointSize;
                        if (rendered > 0f)
                            return rendered;
                    }
                }
                catch { }
            }

            return refTmp.fontSize;
        }

        private static void ConfigureRow(TextMeshProUGUI tmp, RectTransform dstRect, TextMeshProUGUI refTmp, RectTransform srcRect, float fontSize, float offsetY)
        {
            // Match exact font, shader material, weight, spacing, margins, alignment, and color of the potch text
            tmp.font = refTmp.font;
            if (refTmp.fontSharedMaterial != null)
                tmp.fontSharedMaterial = refTmp.fontSharedMaterial;
            tmp.fontSize = fontSize;
            tmp.fontStyle = refTmp.fontStyle;
            tmp.fontWeight = refTmp.fontWeight;
            tmp.color = refTmp.color;
            tmp.characterSpacing = refTmp.characterSpacing;
            tmp.wordSpacing = refTmp.wordSpacing;
            tmp.margin = refTmp.margin;
            tmp.extraPadding = refTmp.extraPadding;
            tmp.alignment = refTmp.alignment;
            tmp.lineSpacing = 0f;

            // Mirror the exact RectTransform of moneyText shifted down by offsetY
            // so horizontal right-edge alignment and baseline-to-baseline spacing match identically
            dstRect.anchorMin = srcRect.anchorMin;
            dstRect.anchorMax = srcRect.anchorMax;
            dstRect.pivot = srcRect.pivot;
            dstRect.sizeDelta = srcRect.sizeDelta;
            dstRect.localScale = srcRect.localScale;
            dstRect.localRotation = srcRect.localRotation;
            dstRect.anchoredPosition = new Vector2(srcRect.anchoredPosition.x, srcRect.anchoredPosition.y - offsetY);
        }

        private static void UpdateRecruitText(UIHeader header)
        {
            if (header == null || header.moneyText == null)
                return;

            Transform parent = header.moneyText.transform.parent;
            if (parent == null)
                return;

            bool shouldShow = s_isMainMenuOpen
                && header.moneyText.gameObject.activeInHierarchy
                && !string.IsNullOrWhiteSpace(header.moneyText.text);

            if (!shouldShow)
            {
                HideRecruitText(header);
                return;
            }

            int stars = GetCurrentRecruitCount();
            if (stars < 0)
            {
                HideRecruitText(header);
                return;
            }

            TextMeshProUGUI refTmp = header.moneyText;
            RectTransform srcRect = refTmp.GetComponent<RectTransform>();
            if (srcRect == null)
                return;

            float actualFontSize = GetRenderedFontSize(refTmp);
            float lineStep = actualFontSize * 1.35f;

            // Row 1 below potch: Stars of Destiny count
            TextMeshProUGUI recruitTmp = GetOrCreateRow(parent, RecruitTextObjectName, refTmp, out RectTransform recruitRect);
            if (recruitTmp != null && recruitRect != null)
            {
                ConfigureRow(recruitTmp, recruitRect, refTmp, srcRect, actualFontSize, lineStep);

                bool hasStar = FontHasGlyph(recruitTmp.font, '\u2605');
                string starLine = hasStar ? $"\u2605 {stars}/108" : $"{stars}/108";
                bool isFullStars = stars >= 108;
                if (isFullStars)
                    starLine = $"<color=#FFD700>{starLine}</color>";

                recruitTmp.richText = isFullStars;
                recruitTmp.text = starLine;
                recruitTmp.gameObject.layer = refTmp.gameObject.layer;
                recruitTmp.gameObject.SetActive(true);
                recruitRect.SetAsLastSibling();
            }

            // Row 2 below potch: HQ level (only shown when castle is unlocked)
            int castleLevel = GetCurrentCastleLevel();
            if (castleLevel > 0)
            {
                TextMeshProUGUI hqTmp = GetOrCreateRow(parent, HqLevelTextObjectName, refTmp, out RectTransform hqRect);
                if (hqTmp != null && hqRect != null)
                {
                    ConfigureRow(hqTmp, hqRect, refTmp, srcRect, actualFontSize, lineStep * 2f);
                    hqTmp.richText = false;
                    hqTmp.text = GetLocalizedHqLevelText(castleLevel);
                    hqTmp.gameObject.layer = refTmp.gameObject.layer;
                    hqTmp.gameObject.SetActive(true);
                    hqRect.SetAsLastSibling();
                }
            }
            else
            {
                Transform existingHq = parent.Find(HqLevelTextObjectName);
                if (existingHq != null)
                    existingHq.gameObject.SetActive(false);
            }
        }

        private static bool FontHasGlyph(TMP_FontAsset font, char ch)
        {
            if (font == null)
                return false;

            try
            {
                return font.HasCharacter(ch, true, true);
            }
            catch
            {
                return false;
            }
        }
    }
}
