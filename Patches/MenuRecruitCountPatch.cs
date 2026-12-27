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

            Transform existing = parent.Find(RecruitTextObjectName);
            TextMeshProUGUI recruitTmp;
            RectTransform dstRect;

            if (existing != null)
            {
                recruitTmp = existing.GetComponent<TextMeshProUGUI>();
                dstRect = existing.GetComponent<RectTransform>();
            }
            else
            {
                GameObject go = new GameObject(RecruitTextObjectName);
                go.layer = refTmp.gameObject.layer;
                go.transform.SetParent(parent, false);

                dstRect = go.AddComponent<RectTransform>();
                recruitTmp = go.AddComponent<TextMeshProUGUI>();
                recruitTmp.raycastTarget = false;
                recruitTmp.enableWordWrapping = false;
                recruitTmp.enableAutoSizing = false;
            }

            if (recruitTmp == null || dstRect == null)
                return;

            // Match exact font, shader material, weight, spacing, and color of the potch text
            recruitTmp.font = refTmp.font;
            if (refTmp.fontSharedMaterial != null)
                recruitTmp.fontSharedMaterial = refTmp.fontSharedMaterial;
            recruitTmp.fontSize = refTmp.fontSize;
            recruitTmp.fontStyle = refTmp.fontStyle;
            recruitTmp.fontWeight = refTmp.fontWeight;
            recruitTmp.color = refTmp.color;
            recruitTmp.characterSpacing = refTmp.characterSpacing;
            recruitTmp.alignment = refTmp.alignment;

            // Align directly underneath moneyText (top-aligned so 1 or 2 lines grow downward cleanly)
            float lineHeight = Mathf.Max(srcRect.rect.height, refTmp.fontSize * 1.15f);
            dstRect.anchorMin = srcRect.anchorMin;
            dstRect.anchorMax = srcRect.anchorMax;
            dstRect.pivot = new Vector2(srcRect.pivot.x, 1f);
            dstRect.sizeDelta = new Vector2(srcRect.sizeDelta.x, lineHeight * 2.4f);
            dstRect.localScale = srcRect.localScale;
            dstRect.localRotation = srcRect.localRotation;

            float srcBottomY = srcRect.anchoredPosition.y - (srcRect.rect.height * srcRect.pivot.y);
            dstRect.anchoredPosition = new Vector2(srcRect.anchoredPosition.x, srcBottomY - 2f);
            recruitTmp.alignment = TextAlignmentOptions.TopRight;
            recruitTmp.lineSpacing = 8f;

            bool hasStar = FontHasGlyph(recruitTmp.font, '\u2605');
            string starLine = hasStar ? $"\u2605 {stars}/108" : $"{stars}/108";
            bool isFullStars = stars >= 108;
            if (isFullStars)
                starLine = $"<color=#FFD700>{starLine}</color>";

            int castleLevel = GetCurrentCastleLevel();
            string hqLine = castleLevel > 0 ? GetLocalizedHqLevelText(castleLevel) : null;

            recruitTmp.richText = isFullStars;
            recruitTmp.text = hqLine != null ? $"{starLine}\n{hqLine}" : starLine;
            recruitTmp.gameObject.layer = refTmp.gameObject.layer;
            recruitTmp.gameObject.SetActive(true);
            dstRect.SetAsLastSibling();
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
